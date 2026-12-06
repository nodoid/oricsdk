using System.Text;

namespace Oric.C;

/// <summary>
/// A small C preprocessor: <c>#include</c>, object-like <c>#define</c>/<c>#undef</c>
/// and <c>#ifdef/#ifndef/#if/#else/#endif</c>. Function-like macros are not supported.
/// </summary>
public sealed class CPreprocessor(
    IEnumerable<string> includePaths,
    IReadOnlyDictionary<string, string>? defines = null,
    IReadOnlyDictionary<string, string>? virtualFiles = null)
{
    private readonly List<string> _includePaths = [.. includePaths];
    private readonly IReadOnlyDictionary<string, string> _virtualFiles = virtualFiles ?? new Dictionary<string, string>();

    /// <summary>Names of virtual files (such as <c>oric.h</c>) this source included.</summary>
    public HashSet<string> IncludedVirtualFiles { get; } = new(StringComparer.Ordinal);
    private readonly Dictionary<string, string> _defines = defines is null
        ? new Dictionary<string, string>(StringComparer.Ordinal)
        : new Dictionary<string, string>(defines, StringComparer.Ordinal);

    public string ProcessFile(string path)
    {
        var full = Path.GetFullPath(path);
        var directory = Path.GetDirectoryName(full) ?? ".";
        return Process(File.ReadAllText(full), directory, 0);
    }

    public string Process(string text, string? directory = null, int depth = 0)
    {
        if (depth > 16)
        {
            throw new CCompileException(1, "#include nested too deeply.");
        }

        var output = new StringBuilder();
        var conditions = new Stack<(bool Active, bool Taken)>();

        foreach (var rawLine in text.Split('\n'))
        {
            var line = rawLine.TrimEnd('\r');

            if (line.TrimStart().StartsWith('#'))
            {
                HandleDirective(line.TrimStart()[1..].Trim(), directory, depth, output, conditions);
                continue;
            }

            if (conditions.Count == 0 || conditions.All(static c => c.Active))
            {
                output.AppendLine(Expand(line));
            }
            else
            {
                output.AppendLine();
            }
        }

        return output.ToString();
    }

    private void HandleDirective(
        string directive,
        string? directory,
        int depth,
        StringBuilder output,
        Stack<(bool Active, bool Taken)> conditions)
    {
        var space = directive.IndexOfAny([' ', '\t']);
        var name = space < 0 ? directive : directive[..space];
        var argument = space < 0 ? string.Empty : directive[(space + 1)..].Trim();

        switch (name)
        {
            case "include":
                if (conditions.Count == 0 || conditions.All(static c => c.Active))
                {
                    var include = ResolveInclude(argument, directory);
                    output.Append(Process(include.Text, include.Directory, depth + 1));
                }

                return;

            case "define":
                var separator = argument.IndexOfAny([' ', '\t']);
                var macro = separator < 0 ? argument : argument[..separator];
                if (macro.Contains('('))
                {
                    throw new CCompileException(1, "Function-like macros are not supported.");
                }

                _defines[macro] = separator < 0 ? "1" : argument[(separator + 1)..].Trim();
                return;

            case "undef":
                _defines.Remove(argument);
                return;

            case "ifdef":
                conditions.Push((_defines.ContainsKey(argument), _defines.ContainsKey(argument)));
                return;

            case "ifndef":
                conditions.Push((!_defines.ContainsKey(argument), !_defines.ContainsKey(argument)));
                return;

            case "if":
                var value = EvaluateCondition(argument);
                conditions.Push((value, value));
                return;

            case "else":
                if (conditions.Count == 0)
                {
                    throw new CCompileException(1, "#else without #if.");
                }

                var top = conditions.Pop();
                conditions.Push((!top.Taken, true));
                return;

            case "endif":
                if (conditions.Count == 0)
                {
                    throw new CCompileException(1, "#endif without #if.");
                }

                conditions.Pop();
                return;

            case "line":
            case "pragma":
                return;

            default:
                throw new CCompileException(1, $"Unknown preprocessor directive '#{name}'.");
        }
    }

    private bool EvaluateCondition(string expression)
    {
        expression = expression.Trim();

        if (expression.StartsWith("defined", StringComparison.Ordinal))
        {
            var rest = expression[7..].Trim();
            rest = rest.TrimStart('(').TrimEnd(')').Trim();
            var negated = expression.Contains('!');
            var defined = _defines.ContainsKey(rest);
            return negated ? !defined : defined;
        }

        var expanded = Expand(expression).Trim();
        return expanded switch
        {
            "0" or "" => false,
            _ => true,
        };
    }

    private IncludeFile ResolveInclude(string argument, string? directory)
    {
        var quoted = argument.StartsWith('"');
        var name = argument.Trim().Trim('"', '<', '>');

        if (_virtualFiles.TryGetValue(name, out var virtualText))
        {
            IncludedVirtualFiles.Add(name);
            return new IncludeFile(virtualText, directory);
        }

        if (_virtualFiles.TryGetValue(Path.GetFileName(name), out var basenameText))
        {
            IncludedVirtualFiles.Add(Path.GetFileName(name));
            return new IncludeFile(basenameText, directory);
        }

        var candidates = new List<string>();

        if (quoted && directory is not null)
        {
            candidates.Add(Path.Combine(directory, name));
        }

        candidates.AddRange(_includePaths.Select(path => Path.Combine(path, name)));

        foreach (var candidate in candidates)
        {
            if (File.Exists(candidate))
            {
                return new IncludeFile(File.ReadAllText(candidate), Path.GetDirectoryName(candidate));
            }
        }

        throw new CCompileException(1, $"Cannot find include file '{name}'.");
    }

    private sealed record IncludeFile(string Text, string? Directory);

    /// <summary>Expands object-like macros, leaving strings and character constants alone.</summary>
    private string Expand(string line)
    {
        for (var pass = 0; pass < 16; pass++)
        {
            var builder = new StringBuilder(line.Length);
            var changed = false;
            var index = 0;

            while (index < line.Length)
            {
                var c = line[index];

                if (c is '"' or '\'')
                {
                    var quote = c;
                    builder.Append(c);
                    index++;
                    while (index < line.Length)
                    {
                        builder.Append(line[index]);
                        if (line[index] == '\\' && index + 1 < line.Length)
                        {
                            builder.Append(line[++index]);
                            index++;
                            continue;
                        }

                        if (line[index] == quote)
                        {
                            index++;
                            break;
                        }

                        index++;
                    }

                    continue;
                }

                if (char.IsAsciiLetter(c) || c == '_')
                {
                    var start = index;
                    while (index < line.Length && (char.IsAsciiLetterOrDigit(line[index]) || line[index] == '_'))
                    {
                        index++;
                    }

                    var word = line[start..index];
                    if (_defines.TryGetValue(word, out var replacement))
                    {
                        builder.Append(replacement);
                        changed = true;
                    }
                    else
                    {
                        builder.Append(word);
                    }

                    continue;
                }

                builder.Append(c);
                index++;
            }

            line = builder.ToString();
            if (!changed)
            {
                break;
            }
        }

        return line;
    }
}
