using Oric.Asm;

namespace Oric.C;

/// <summary>Options for compiling C to an Oric program.</summary>
public sealed class CCompilerOptions
{
    public ushort LoadAddress { get; init; } = 0x0600;

    public string EntrySymbol { get; init; } = "main";

    /// <summary>The machine the program is built for.</summary>
    public OricTarget Target { get; init; } = OricTarget.Default;

    public bool LinkRuntime { get; init; } = true;

    /// <summary>Emit only functions reachable from the entry symbol (and the globals they use).</summary>
    public bool PruneUnusedFunctions { get; init; } = true;

    public IReadOnlyList<string> IncludePaths { get; init; } = [];

    public IReadOnlyDictionary<string, string> Defines { get; init; } =
        new Dictionary<string, string>(StringComparer.Ordinal);
}

/// <summary>
/// The C front end: preprocess, parse and generate assembly for the Oric's 6502, then
/// optionally assemble it into a linked image. Several source files are merged into one
/// program; <c>&lt;oric.h&gt;</c> is compiled once and pruned to the functions in use.
/// C and assembly files can be built together; they share the ABI described in the README.
/// </summary>
public static class CCompiler
{
    public static string GenerateAssembly(string source, string? path = null, CCompilerOptions? options = null) =>
        GenerateAssemblyFromFiles(
            [(source, path)],
            options,
            options?.PruneUnusedFunctions ?? true);

    public static string GenerateAssembly(IEnumerable<string> sources, CCompilerOptions? options = null)
    {
        var files = sources.ToList();
        if (files.Count == 0)
        {
            throw new ArgumentException("At least one C source file is required.", nameof(sources));
        }

        return GenerateAssemblyFromFiles(
            files.Select(static path => (Source: File.ReadAllText(path), Path: (string?)path)),
            options,
            options?.PruneUnusedFunctions ?? true);
    }

    private static string GenerateAssemblyFromFiles(
        IEnumerable<(string Source, string? Path)> sources,
        CCompilerOptions? options,
        bool pruneUnused)
    {
        var units = new List<CTranslationUnit>();
        var usedHeader = false;

        foreach (var (source, path) in sources)
        {
            var directory = path is null ? null : Path.GetDirectoryName(Path.GetFullPath(path));
            var includePaths = new List<string>();

            if (directory is not null)
            {
                includePaths.Add(directory);
            }

            if (options is not null)
            {
                includePaths.AddRange(options.IncludePaths);
            }

            var preprocessor = new CPreprocessor(includePaths, DefineSet(options), CStandardLibrary.Files);
            var text = preprocessor.Process(source, directory);
            usedHeader |= preprocessor.IncludedVirtualFiles.Contains(CStandardLibrary.OricHeaderName);
            units.Add(CParser.Parse(text));
        }

        if (usedHeader)
        {
            var implementation = new CPreprocessor([]).Process(CStandardLibrary.OricImplementation);
            units.Add(CParser.Parse(implementation));
        }

        var unit = units.Count == 1 ? units[0] : CTranslationUnit.Merge(units);
        return CCodeGenerator.Generate(unit, options?.EntrySymbol ?? "main", pruneUnused);
    }

    public static BuildResult Compile(string source, string path = "source.c", CCompilerOptions? options = null) =>
        Build(GenerateAssembly(source, path, options), path, options);

    public static BuildResult CompileFile(string path, CCompilerOptions? options = null) =>
        CompileProject([path], options);

    /// <summary>Compiles C files only. Mixing languages is supported by <see cref="CompileProject"/>.</summary>
    public static BuildResult CompileFiles(IEnumerable<string> paths, CCompilerOptions? options = null) =>
        CompileProject(paths, options);

    /// <summary>
    /// Builds a program from any mix of <c>.c</c>, <c>.s</c> and <c>.asm</c> files.
    /// In a mixed project nothing is pruned, because assembly may call any C function.
    /// </summary>
    public static BuildResult CompileProject(IEnumerable<string> sources, CCompilerOptions? options = null)
    {
        var files = sources.ToList();
        if (files.Count == 0)
        {
            throw new ArgumentException("At least one C or assembly source file is required.", nameof(sources));
        }

        var unknown = files.FirstOrDefault(file => !IsCSource(file) && !IsAssemblySource(file));
        if (unknown is not null)
        {
            throw new ArgumentException($"'{unknown}' is not a C or assembly source file.", nameof(sources));
        }

        var cFiles = files.Where(IsCSource).ToList();
        var assemblyFiles = files.Where(IsAssemblySource).ToList();
        var buildSources = new List<SourceFile>();

        if (cFiles.Count > 0)
        {
            var generated = GenerateAssemblyFromFiles(
                cFiles.Select(static path => (Source: File.ReadAllText(path), Path: (string?)path)),
                options,
                pruneUnused: assemblyFiles.Count == 0 && (options?.PruneUnusedFunctions ?? true));
            buildSources.Add(new SourceFile("c-generated.s", generated));
        }

        foreach (var file in assemblyFiles)
        {
            buildSources.Add(new SourceFile(Path.GetFileName(file), File.ReadAllText(file)));
        }

        return OricAssembler.BuildFromSources(buildSources, CreateBuildOptions(options));
    }

    private static bool IsCSource(string path) =>
        Path.GetExtension(path).Equals(".c", StringComparison.OrdinalIgnoreCase);

    private static bool IsAssemblySource(string path) =>
        Path.GetExtension(path).Equals(".s", StringComparison.OrdinalIgnoreCase)
        || Path.GetExtension(path).Equals(".asm", StringComparison.OrdinalIgnoreCase);

    /// <summary>Machine symbols plus the user's defines, with the explicit ones winning.</summary>
    private static IReadOnlyDictionary<string, string> DefineSet(CCompilerOptions? options)
    {
        var defines = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var (name, value) in (options?.Target ?? OricTarget.Default).PreprocessorDefines)
        {
            defines[name] = value;
        }

        if (options is not null)
        {
            foreach (var (name, value) in options.Defines)
            {
                defines[name] = value;
            }
        }

        return defines;
    }

    private static BuildOptions CreateBuildOptions(CCompilerOptions? options) => new()
    {
        LoadAddress = options?.LoadAddress ?? 0x0600,
        EntrySymbol = options?.EntrySymbol ?? "main",
        LinkRuntime = options?.LinkRuntime ?? true,
        Target = options?.Target ?? OricTarget.Default,
        IncludePaths = (options?.IncludePaths ?? Array.Empty<string>())
            .Append(CAssemblyInterop.IncludeDirectory)
            .Distinct(StringComparer.Ordinal)
            .ToList(),
        Defines = options?.Defines ?? new Dictionary<string, string>(StringComparer.Ordinal),
    };

    private static BuildResult Build(string assembly, string path, CCompilerOptions? options) =>
        OricAssembler.BuildFromSource(assembly, CreateBuildOptions(options), Path.ChangeExtension(path, ".s"));
}
