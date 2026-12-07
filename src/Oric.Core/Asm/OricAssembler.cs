using Oric.Tap;

namespace Oric.Asm;

/// <summary>
/// Assembles and links 6502 assembly sources into a loadable Oric program.
/// </summary>
/// <remarks>
/// Files are placed in the order given, starting at <see cref="BuildOptions.LoadAddress"/>,
/// exactly like the OSDK linker. Passes repeat until symbol values are stable so forward
/// references work and zero-page versus absolute addressing resolves the same way on
/// every pass.
/// </remarks>
public static class OricAssembler
{
    public static BuildResult BuildFromFiles(IEnumerable<string> paths, BuildOptions options)
    {
        ArgumentNullException.ThrowIfNull(paths);
        ArgumentNullException.ThrowIfNull(options);

        var sources = new List<SourceFile>();
        foreach (var path in paths)
        {
            var fullPath = Path.GetFullPath(path);
            if (!File.Exists(fullPath))
            {
                return Failure(options, new Diagnostic(DiagnosticLevel.Error, "ORIC005", $"Source file '{path}' was not found."));
            }

            sources.Add(new SourceFile(fullPath, File.ReadAllText(fullPath)));
        }

        return BuildFromSources(sources, options);
    }

    public static BuildResult BuildFromSource(string source, BuildOptions options, string name = "source.s") =>
        BuildFromSources([new SourceFile(name, source)], options);

    public static BuildResult BuildFromSources(IEnumerable<SourceFile> sources, BuildOptions options)
    {
        ArgumentNullException.ThrowIfNull(sources);
        ArgumentNullException.ThrowIfNull(options);

        var diagnostics = new DiagnosticBag();
        var preprocessor = new Preprocessor(options, diagnostics);
        var files = new List<IReadOnlyList<SourceLine>>();

        foreach (var source in sources)
        {
            files.Add(preprocessor.Process(source));
        }

        if (diagnostics.HasErrors)
        {
            return Failure(options, [.. diagnostics.All]);
        }

        if (options.LinkRuntime)
        {
            files.Insert(0, RuntimeLines(options));
        }

        var symbols = new Dictionary<string, ushort>(StringComparer.Ordinal);
        var bssStart = (int)options.LoadAddress;
        AssemblyPass? finalPass = null;
        var converged = false;

        for (var passIndex = 0; passIndex < Math.Max(2, options.MaxPasses); passIndex++)
        {
            var pass = new AssemblyPass(options, files, symbols, bssStart);
            pass.Run();

            var snapshot = pass.SnapshotSymbols();
            finalPass = pass;

            if (passIndex > 0 && SymbolsEqual(snapshot, symbols))
            {
                converged = true;
                break;
            }

            symbols = snapshot;
            bssStart = pass.NextBssStart;
        }

        if (finalPass is null)
        {
            return Failure(options, new Diagnostic(DiagnosticLevel.Error, "ORIC013", "Assembly did not run."));
        }

        var passDiagnostics = finalPass.Diagnostics.All.ToList();
        if (!converged && !passDiagnostics.Exists(static d => d.IsError))
        {
            passDiagnostics.Add(new Diagnostic(
                DiagnosticLevel.Warning,
                "ORIC014",
                $"Symbol values did not settle after {options.MaxPasses} passes; the image may be wrong."));
        }

        if (finalPass.ImageStart < 0)
        {
            passDiagnostics.Add(new Diagnostic(DiagnosticLevel.Error, "ORIC015", "No code was generated."));
        }

        ushort? entryAddress = null;
        if (options.LinkRuntime)
        {
            if (finalPass.Globals.TryGetValue(options.EntrySymbol, out var entry))
            {
                entryAddress = entry;
            }
            else
            {
                passDiagnostics.Add(new Diagnostic(
                    DiagnosticLevel.Error,
                    "ORIC007",
                    $"Entry symbol '{options.EntrySymbol}' was not defined. Mark your entry point '{options.EntrySymbol}:' or set the entry symbol option."));
            }
        }

        var bag = new DiagnosticBag();
        bag.AddRange(passDiagnostics);

        // The image and the .bss that follows it have to fit the machine's RAM.
        var target = options.Target;
        var highest = Math.Max(finalPass.ImageEnd, finalPass.BssHighWater - 1);
        if (highest > target.RamEnd)
        {
            bag.AddRange([new Diagnostic(
                DiagnosticLevel.Error,
                "ORIC016",
                $"The program reaches ${highest:X4}, past the top of {target.Name} RAM (${target.RamEnd:X4}). " +
                $"{target.Name} has {target.RamSize / 1024}K of RAM. Link lower, shrink .bss, or build for a machine with more memory.")]);
        }
        else if (highest > 0xBFFF && target.HasBankedMemory)
        {
            bag.AddRange([new Diagnostic(
                DiagnosticLevel.Warning,
                "ORIC017",
                $"The program uses ${highest:X4}, inside the banked $C000-$FFFF window. " +
                $"{target.Name} shows a cartridge ROM there until bank 0 is selected, so switch banks before running it.")]);
        }

        if (bag.HasErrors)
        {
            return new BuildResult
            {
                Success = false,
                Diagnostics = bag.All,
                Symbols = new Dictionary<string, ushort>(finalPass.Globals, StringComparer.Ordinal),
                EntryAddress = entryAddress,
                Map = finalPass.BuildMap(),
            };
        }

        var image = finalPass.BuildImage();
        var load = (ushort)finalPass.ImageStart;
        var end = (ushort)finalPass.ImageEnd;
        entryAddress ??= load;

        return new BuildResult
        {
            Success = true,
            Diagnostics = bag.All,
            Image = image,
            LoadAddress = load,
            EndAddress = end,
            EntryAddress = entryAddress,
            Symbols = new Dictionary<string, ushort>(finalPass.Globals, StringComparer.Ordinal),
            Map = finalPass.BuildMap(),
        };
    }

    /// <summary>The OSDK header.s equivalent: call the entry point, then return to the ROM.</summary>
    private static IReadOnlyList<SourceLine> RuntimeLines(BuildOptions options)
    {
        var text = $".text\n*= ${options.LoadAddress:X4}\n__oric_start\n jsr {options.EntrySymbol}\n rts\n";
        var lines = new List<SourceLine>();
        var number = 1;
        foreach (var line in text.Split('\n'))
        {
            if (line.Length > 0)
            {
                lines.Add(new SourceLine(new SourceLocation("<runtime>", number), line));
            }

            number++;
        }

        return lines;
    }

    private static bool SymbolsEqual(Dictionary<string, ushort> a, Dictionary<string, ushort> b)
    {
        if (a.Count != b.Count)
        {
            return false;
        }

        foreach (var (key, value) in a)
        {
            if (!b.TryGetValue(key, out var other) || other != value)
            {
                return false;
            }
        }

        return true;
    }

    private static BuildResult Failure(BuildOptions options, params Diagnostic[] diagnostics) => new()
    {
        Success = false,
        Diagnostics = diagnostics,
        LoadAddress = options.LoadAddress,
    };
}
