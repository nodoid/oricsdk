namespace Oric.Asm;

/// <summary>
/// Handles the OSDK/XA preprocessing directives: <c>#define</c>, <c>#undef</c>,
/// <c>#include</c>, <c>#ifdef</c>, <c>#ifndef</c>, <c>#if</c>, <c>#else</c>, <c>#endif</c>
/// and <c>#error</c>, plus object-like macro expansion.
/// </summary>
internal sealed class Preprocessor
{
    private const int MaxIncludeDepth = 16;
    private const int MaxMacroDepth = 8;
    private const int MaxMacroExpansionDepth = 16;

    private readonly BuildOptions _options;
    private readonly DiagnosticBag _diagnostics;
    private readonly Dictionary<string, string> _macros = new(StringComparer.Ordinal);
    private readonly Dictionary<string, MacroDefinition> _macroDefinitions = new(StringComparer.OrdinalIgnoreCase);

    private sealed record MacroDefinition(string Name, string[] Parameters, string[] Body);

    public Preprocessor(BuildOptions options, DiagnosticBag diagnostics)
    {
        _options = options;
        _diagnostics = diagnostics;

        // Machine symbols first, so an explicit -D on the command line can override one.
        foreach (var (name, value) in options.Target.PreprocessorDefines)
        {
            _macros[name] = value;
        }

        foreach (var (name, value) in options.Defines)
        {
            _macros[name] = value ?? "1";
        }
    }

    public List<SourceLine> Process(SourceFile file)
    {
        var output = new List<SourceLine>();
        ProcessText(file.Name, file.Text, output, 0, []);
        return output;
    }

    private sealed class Conditional
    {
        public required bool ParentActive { get; init; }
        public bool Active { get; set; }
        public bool Taken { get; set; }
        public bool SeenElse { get; set; }
    }

    private void ProcessText(string path, string text, List<SourceLine> output, int depth, List<string> includeStack) =>
        ProcessLines(path, SplitLines(text), output, depth, includeStack, 0);

    private void ProcessLines(
        string path,
        List<string> lines,
        List<SourceLine> output,
        int depth,
        List<string> includeStack,
        int macroDepth)
    {
        if (depth > MaxIncludeDepth)
        {
            _diagnostics.Error("ORIC020", $"Include nesting deeper than {MaxIncludeDepth} levels.", new SourceLocation(path, 1));
            return;
        }

        var directory = Path.GetDirectoryName(SafeFullPath(path)) ?? Directory.GetCurrentDirectory();
        var conditionals = new Stack<Conditional>();

        for (var i = 0; i < lines.Count; i++)
        {
            var raw = lines[i];
            var location = new SourceLocation(path, i + 1, 1);
            var trimmed = raw.TrimStart();

            // XA also accepts '.include "file"'; normalise it to the # form.
            if (trimmed.StartsWith(".include", StringComparison.OrdinalIgnoreCase) &&
                (trimmed.Length == 8 || char.IsWhiteSpace(trimmed[8])))
            {
                trimmed = "#include" + trimmed[8..];
            }

            var active = IsActive(conditionals);

            if (IsDirective(trimmed, ".macro"))
            {
                i = CaptureMacro(path, lines, i, active, location);
                continue;
            }

            if (IsDirective(trimmed, ".endm"))
            {
                _diagnostics.Error("ORIC031", ".endm without a matching .macro.", location);
                continue;
            }

            if (trimmed.StartsWith('#'))
            {
                HandleDirective(trimmed[1..].TrimStart(), directory, location, output, depth, includeStack, conditionals);
                continue;
            }

            if (active is false)
            {
                continue;
            }

            if (TryInvokeMacro(path, trimmed, location, output, depth, includeStack, macroDepth))
            {
                continue;
            }

            var expanded = ExpandMacros(raw, 0);
            output.Add(new SourceLine(location, expanded));
        }

        if (conditionals.Count > 0)
        {
            _diagnostics.Error("ORIC021", "Unterminated #if/#ifdef block.", new SourceLocation(path, lines.Count));
        }
    }

    private static bool IsDirective(string text, string name) =>
        text.StartsWith(name, StringComparison.OrdinalIgnoreCase) &&
        (text.Length == name.Length || char.IsWhiteSpace(text[name.Length]));

    /// <summary>Reads a <c>.macro name [params]</c> block and returns the index of its <c>.endm</c>.</summary>
    private int CaptureMacro(string path, List<string> lines, int start, bool active, SourceLocation location)
    {
        var header = lines[start].TrimStart()[".macro".Length..].Trim();
        var body = new List<string>();
        var i = start + 1;

        for (; i < lines.Count; i++)
        {
            if (IsDirective(lines[i].TrimStart(), ".endm"))
            {
                break;
            }

            if (active)
            {
                body.Add(lines[i]);
            }
        }

        if (i >= lines.Count)
        {
            _diagnostics.Error("ORIC032", "Unterminated .macro (missing .endm).", location);
            i = lines.Count - 1;
        }

        if (active)
        {
            DefineMacro(header, body, location);
        }

        return i;
    }

    private void DefineMacro(string header, List<string> body, SourceLocation location)
    {
        var tokens = header.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        if (tokens.Length == 0)
        {
            _diagnostics.Error("ORIC033", "Expected a macro name after .macro.", location);
            return;
        }

        var name = tokens[0];
        if (!char.IsLetter(name[0]) && name[0] is not '_')
        {
            _diagnostics.Error("ORIC033", $"'{name}' is not a valid macro name.", location);
            return;
        }

        var parameterText = header[name.Length..].Trim();
        var parameters = parameterText.Length == 0
            ? []
            : parameterText
                .Split(',')
                .SelectMany(static part => part.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries))
                .ToArray();

        foreach (var parameter in parameters)
        {
            if (!char.IsLetter(parameter[0]) && parameter[0] is not '_')
            {
                _diagnostics.Error("ORIC033", $"'{parameter}' is not a valid macro parameter.", location);
                return;
            }
        }

        _macroDefinitions[name] = new MacroDefinition(name, parameters, body.ToArray());
    }

    private bool TryInvokeMacro(
        string path,
        string trimmed,
        SourceLocation location,
        List<SourceLine> output,
        int depth,
        List<string> includeStack,
        int macroDepth)
    {
        var text = StripComment(trimmed).TrimEnd();
        var end = 0;
        while (end < text.Length && !char.IsWhiteSpace(text[end]))
        {
            end++;
        }

        if (!_macroDefinitions.TryGetValue(text[..end], out var macro))
        {
            return false;
        }

        if (macroDepth >= MaxMacroExpansionDepth)
        {
            _diagnostics.Error("ORIC034", $"Macro expansion deeper than {MaxMacroExpansionDepth} levels.", location);
            return true;
        }

        var argumentText = text[end..].Trim();
        var arguments = argumentText.Length == 0
            ? []
            : argumentText.Split(',').Select(static argument => argument.Trim()).ToArray();

        if (arguments.Length != macro.Parameters.Length)
        {
            _diagnostics.Error(
                "ORIC035",
                $"Macro '{macro.Name}' expects {macro.Parameters.Length} argument(s), got {arguments.Length}.",
                location);
            return true;
        }

        var values = new Dictionary<string, string>(StringComparer.Ordinal);
        for (var i = 0; i < macro.Parameters.Length; i++)
        {
            values[macro.Parameters[i]] = arguments[i];
        }

        var expanded = macro.Body.Select(line => SubstituteParameters(line, values)).ToList();
        ProcessLines(path, expanded, output, depth, includeStack, macroDepth + 1);
        return true;
    }

    /// <summary>Replaces parameter names with their arguments, leaving strings and comments alone.</summary>
    private static string SubstituteParameters(string line, Dictionary<string, string> values)
    {
        if (values.Count == 0)
        {
            return line;
        }

        var result = new System.Text.StringBuilder(line.Length);
        var i = 0;
        while (i < line.Length)
        {
            var c = line[i];

            if (c == '"')
            {
                result.Append(c);
                i++;
                while (i < line.Length)
                {
                    result.Append(line[i]);
                    if (line[i] == '"' && line[i - 1] != '\\')
                    {
                        i++;
                        break;
                    }

                    i++;
                }

                continue;
            }

            if (c == ';')
            {
                result.Append(line[i..]);
                break;
            }

            if (char.IsLetter(c) || c == '_')
            {
                var start = i;
                while (i < line.Length && (char.IsLetterOrDigit(line[i]) || line[i] == '_'))
                {
                    i++;
                }

                var word = line[start..i];
                result.Append(values.TryGetValue(word, out var value) ? value : word);
                continue;
            }

            result.Append(c);
            i++;
        }

        return result.ToString();
    }

    private static string StripComment(string text)
    {
        var inString = false;
        for (var i = 0; i < text.Length; i++)
        {
            if (text[i] == '"' && (i == 0 || text[i - 1] != '\\'))
            {
                inString = !inString;
            }
            else if (text[i] == ';' && !inString)
            {
                return text[..i];
            }
        }

        return text;
    }

    private static bool IsActive(Stack<Conditional> conditionals) =>
        conditionals.Count == 0 || conditionals.Peek().Active;

    private void HandleDirective(
        string directiveText,
        string directory,
        SourceLocation location,
        List<SourceLine> output,
        int depth,
        List<string> includeStack,
        Stack<Conditional> conditionals)
    {
        var (name, argument) = SplitDirective(directiveText);
        var active = IsActive(conditionals);

        switch (name.ToLowerInvariant())
        {
            case "include":
                if (!active)
                {
                    return;
                }

                var includePath = ParseIncludePath(argument);
                if (includePath is null)
                {
                    _diagnostics.Error("ORIC022", "Expected a quoted file name after #include.", location);
                    return;
                }

                var resolved = ResolveInclude(includePath, directory);
                if (resolved is null)
                {
                    _diagnostics.Error("ORIC006", $"Include file '{includePath}' was not found.", location);
                    return;
                }

                if (includeStack.Contains(resolved, StringComparer.OrdinalIgnoreCase))
                {
                    _diagnostics.Error("ORIC023", $"Recursive #include of '{includePath}'.", location);
                    return;
                }

                includeStack.Add(resolved);
                ProcessText(resolved, File.ReadAllText(resolved), output, depth + 1, includeStack);
                includeStack.RemoveAt(includeStack.Count - 1);
                return;

            case "define":
                if (!active)
                {
                    return;
                }

                Define(argument, location);
                return;

            case "undef":
                if (active && argument.Length > 0)
                {
                    _macros.Remove(FirstToken(argument));
                }

                return;

            case "ifdef":
            case "ifndef":
                var isIfDef = name.Equals("ifdef", StringComparison.OrdinalIgnoreCase);
                var condition = argument.Length > 0 && _macros.ContainsKey(FirstToken(argument));
                Push(conditionals, active, isIfDef ? condition : !condition);
                return;

            case "if":
                Push(conditionals, active, active && EvaluateCondition(argument, location));
                return;

            case "elif":
            case "elseif":
                if (conditionals.Count == 0)
                {
                    _diagnostics.Error("ORIC024", $"#{name} without a matching #if.", location);
                    return;
                }

                var state = conditionals.Peek();
                if (state.SeenElse)
                {
                    _diagnostics.Error("ORIC025", $"#{name} after #else.", location);
                    return;
                }

                state.Active = state.ParentActive && !state.Taken && EvaluateCondition(argument, location);
                state.Taken |= state.Active;
                return;

            case "else":
                if (conditionals.Count == 0)
                {
                    _diagnostics.Error("ORIC024", "#else without a matching #if.", location);
                    return;
                }

                var elseState = conditionals.Peek();
                elseState.Active = elseState.ParentActive && !elseState.Taken;
                elseState.Taken = true;
                elseState.SeenElse = true;
                return;

            case "endif":
                if (conditionals.Count == 0)
                {
                    _diagnostics.Error("ORIC024", "#endif without a matching #if.", location);
                    return;
                }

                conditionals.Pop();
                return;

            case "error":
                _diagnostics.Error("ORIC026", argument.Length == 0 ? "#error" : $"#error {argument}", location);
                return;

            case "warning":
                _diagnostics.Warning("ORIC027", argument, location);
                return;

            default:
                // Unknown directives (#pragma, #line, ...) are ignored so OSDK
                // sources that carry tool specific hints still assemble.
                return;
        }
    }

    private static void Push(Stack<Conditional> conditionals, bool parentActive, bool condition)
    {
        var active = parentActive && condition;
        conditionals.Push(new Conditional
        {
            ParentActive = parentActive,
            Active = active,
            Taken = active,
        });
    }

    private void Define(string argument, SourceLocation location)
    {
        var name = FirstToken(argument);
        if (name.Length == 0)
        {
            _diagnostics.Error("ORIC028", "Expected a macro name after #define.", location);
            return;
        }

        if (!char.IsLetter(name[0]) && name[0] is not '_')
        {
            _diagnostics.Error("ORIC028", $"'{name}' is not a valid macro name.", location);
            return;
        }

        var body = argument.Length > name.Length ? argument[name.Length..].Trim() : "1";
        if (body.StartsWith('('))
        {
            _diagnostics.Warning("ORIC029", $"Function-like macro '{name}' is not supported; it is treated as an object-like macro.", location);
        }

        _macros[name] = body;
    }

    private bool EvaluateCondition(string argument, SourceLocation location)
    {
        // 'defined(X)' must be resolved before macro expansion, otherwise X is
        // substituted into the operator and the test always fails.
        var resolved = System.Text.RegularExpressions.Regex.Replace(
            argument,
            @"\bdefined\s*\(\s*([A-Za-z_][A-Za-z0-9_]*)\s*\)|\bdefined\s+([A-Za-z_][A-Za-z0-9_]*)",
            match => _macros.ContainsKey(match.Groups[1].Success ? match.Groups[1].Value : match.Groups[2].Value) ? "1" : "0");

        var expanded = ExpandMacros(resolved, 0);

        var lookup = new MacroLookup(_macros);
        var value = ExpressionParser.Evaluate(expanded, lookup, out var error);
        if (error is not null)
        {
            _diagnostics.Warning("ORIC030", $"Could not evaluate '#if {argument}': {error} Assuming false.", location);
            return false;
        }

        return value != 0;
    }

    private sealed class MacroLookup(Dictionary<string, string> macros) : ISymbolLookup
    {
        public ushort CurrentAddress => 0;

        public bool TryGetSymbol(string name, out ushort value)
        {
            value = 0;
            if (!macros.TryGetValue(name, out var text))
            {
                return false;
            }

            var parsed = ExpressionParser.Evaluate(text, this, out _);
            value = (ushort)parsed;
            return true;
        }
    }

    private string ExpandMacros(string text, int depth)
    {
        if (depth > MaxMacroDepth || _macros.Count == 0)
        {
            return text;
        }

        var result = new System.Text.StringBuilder(text.Length);
        var i = 0;

        while (i < text.Length)
        {
            var c = text[i];

            if (c == '"')
            {
                result.Append(c);
                i++;
                while (i < text.Length)
                {
                    result.Append(text[i]);
                    if (text[i] == '"' && text[i - 1] != '\\')
                    {
                        i++;
                        break;
                    }

                    i++;
                }

                continue;
            }

            if (c == ';')
            {
                result.Append(text[i..]);
                break;
            }

            if (char.IsLetter(c) || c == '_')
            {
                var start = i;
                while (i < text.Length && (char.IsLetterOrDigit(text[i]) || text[i] == '_'))
                {
                    i++;
                }

                var word = text[start..i];
                if (_macros.TryGetValue(word, out var replacement))
                {
                    result.Append(ExpandMacros(replacement, depth + 1));
                }
                else
                {
                    result.Append(word);
                }

                continue;
            }

            result.Append(c);
            i++;
        }

        return result.ToString();
    }

    private static string FirstToken(string text)
    {
        var end = 0;
        while (end < text.Length && !char.IsWhiteSpace(text[end]))
        {
            end++;
        }

        return text[..end];
    }

    private static (string Name, string Argument) SplitDirective(string text)
    {
        var end = 0;
        while (end < text.Length && !char.IsWhiteSpace(text[end]))
        {
            end++;
        }

        var name = text[..end];
        return (name, text[end..].Trim());
    }

    private static string? ParseIncludePath(string argument)
    {
        if (argument.Length == 0)
        {
            return null;
        }

        var first = argument[0];
        if (first == '"')
        {
            var end = argument.IndexOf('"', 1);
            return end > 1 ? argument[1..end] : null;
        }

        if (first == '<')
        {
            var end = argument.IndexOf('>', 1);
            return end > 1 ? argument[1..end] : null;
        }

        return null;
    }

    private string? ResolveInclude(string path, string directory)
    {
        if (Path.IsPathRooted(path))
        {
            return File.Exists(path) ? Path.GetFullPath(path) : null;
        }

        var local = Path.GetFullPath(Path.Combine(directory, path));
        if (File.Exists(local))
        {
            return local;
        }

        foreach (var includePath in _options.IncludePaths)
        {
            var candidate = Path.GetFullPath(Path.Combine(includePath, path));
            if (File.Exists(candidate))
            {
                return candidate;
            }
        }

        return null;
    }

    private static string SafeFullPath(string path)
    {
        try
        {
            return Path.GetFullPath(path);
        }
        catch (Exception)
        {
            return path;
        }
    }

    private static List<string> SplitLines(string text)
    {
        var lines = new List<string>();
        using var reader = new StringReader(text);
        while (reader.ReadLine() is { } line)
        {
            lines.Add(line);
        }

        return lines;
    }
}
