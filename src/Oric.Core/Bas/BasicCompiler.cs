using System.Text;
using Oric.Tap;

namespace Oric.Bas;

public sealed class BasicCompileOptions
{
    /// <summary>Set the tape auto-run flag (the ROM RUNs the program after CLOAD).</summary>
    public bool AutoRun { get; init; } = true;

    public int FirstLineNumber { get; init; } = 10;

    public int LineNumberStep { get; init; } = 10;

    /// <summary>Allow <c>label:</c> prefixes and unnumbered lines, like bas2tap's #labels mode.</summary>
    public bool AllowLabels { get; init; } = true;
}

public sealed class BasicProgram
{
    public const ushort LoadAddress = 0x0501;

    public required byte[] Code { get; init; }

    public bool AutoRun { get; init; } = true;

    public ushort StartAddress => LoadAddress;

    public ushort EndAddress => (ushort)(LoadAddress + Code.Length - 1);

    public TapFile ToTape(string name, bool? autoRun = null) =>
        new(name, OricFileKind.Basic, autoRun ?? AutoRun, LoadAddress, Code);
}

/// <summary>
/// Ports the core of OSDK's <c>bas2tap</c>: numbered or labelled BASIC source is
/// tokenised into the in-memory representation the Oric ROM expects (two byte
/// link, two byte line number, token bytes, NUL), wrapped in a BASIC tape header.
/// </summary>
public static class BasicCompiler
{
    public static BasicProgram Compile(string source, BasicCompileOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(source);
        options ??= new BasicCompileOptions();

        var (lines, defines) = Parse(source, options);
        var code = Emit(lines, defines);
        return new BasicProgram { Code = code, AutoRun = options.AutoRun };
    }

    public static TapFile CompileToTape(string source, string name, BasicCompileOptions? options = null)
    {
        options ??= new BasicCompileOptions();
        return Compile(source, options).ToTape(name, options.AutoRun);
    }

    private sealed record Line(int Number, string Text, int SourceLine, IReadOnlyList<string> Labels);

    private static (List<Line> Lines, Dictionary<string, string> Defines) Parse(string source, BasicCompileOptions options)
    {
        var lines = new List<Line>();
        var labels = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        var defines = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var previous = -1;
        var sourceNumber = 0;

        foreach (var raw in SplitLines(source))
        {
            sourceNumber++;
            var text = raw.Trim();
            if (text.Length == 0)
            {
                continue;
            }

            if (text.StartsWith('#'))
            {
                ParseDirective(text[1..].Trim(), sourceNumber, options, defines);
                continue;
            }

            if (text.StartsWith('\'') || text.StartsWith(';') || text.StartsWith("//", StringComparison.Ordinal))
            {
                continue;
            }

            var pending = new List<string>();
            while (TryReadLabel(text, out var label, out var rest))
            {
                pending.Add(label);
                text = rest.TrimStart();
            }

            int number;
            var digits = 0;
            while (digits < text.Length && char.IsAsciiDigit(text[digits]))
            {
                digits++;
            }

            if (digits > 0)
            {
                if (!int.TryParse(text[..digits], out number) || number is < 0 or > 65535)
                {
                    throw new BasicCompileException(sourceNumber, $"'{text[..digits]}' is not a valid line number.");
                }

                text = text[digits..];
            }
            else
            {
                if (!options.AllowLabels)
                {
                    throw new BasicCompileException(sourceNumber, "Missing line number.");
                }

                number = previous < 0 ? options.FirstLineNumber : previous + options.LineNumberStep;
            }

            if (number <= previous)
            {
                throw new BasicCompileException(
                    sourceNumber,
                    $"Line number {number} is not greater than the previous line ({previous}).");
            }

            foreach (var label in pending)
            {
                if (!labels.TryAdd(label, number))
                {
                    throw new BasicCompileException(sourceNumber, $"Label '{label}' is already defined.");
                }
            }

            previous = number;
            lines.Add(new Line(number, text.TrimStart(), sourceNumber, pending));
        }

        foreach (var name in defines.Keys)
        {
            if (labels.ContainsKey(name))
            {
                throw new BasicCompileException(0, $"'{name}' is both a label and a #define.");
            }
        }

        return (lines, defines);
    }

    private static void ParseDirective(
        string directive,
        int sourceLine,
        BasicCompileOptions options,
        Dictionary<string, string> defines)
    {
        var name = directive;
        var argument = string.Empty;
        var space = directive.IndexOfAny([' ', '\t']);
        if (space >= 0)
        {
            name = directive[..space];
            argument = directive[(space + 1)..].Trim();
        }

        switch (name.ToLowerInvariant())
        {
            case "labels":
            case "optimize":
            case "file":
                // Accepted for bas2tap compatibility; they only change presentation options.
                return;

            case "define":
                var separator = argument.IndexOfAny([' ', '\t']);
                if (separator <= 0)
                {
                    throw new BasicCompileException(sourceLine, "#define needs a name and a value.");
                }

                defines[argument[..separator]] = argument[(separator + 1)..].Trim();
                return;

            default:
                throw new BasicCompileException(sourceLine, $"Unknown preprocessor directive '#{name}'.");
        }
    }

    private static bool TryReadLabel(string text, out string label, out string rest)
    {
        label = string.Empty;
        rest = text;

        if (text.Length == 0 || !(char.IsAsciiLetter(text[0]) || text[0] == '_'))
        {
            return false;
        }

        var index = 0;
        while (index < text.Length && (char.IsAsciiLetterOrDigit(text[index]) || text[index] == '_'))
        {
            index++;
        }

        if (index >= text.Length || text[index] != ':')
        {
            return false;
        }

        label = text[..index];
        rest = text[(index + 1)..];
        return true;
    }

    private static byte[] Emit(List<Line> lines, Dictionary<string, string> defines)
    {
        var output = new List<byte>();
        var labels = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

        foreach (var line in lines)
        {
            foreach (var label in line.Labels)
            {
                labels[label] = line.Number;
            }
        }

        foreach (var line in lines)
        {
            var start = output.Count;
            output.Add(0);
            output.Add(0);
            output.Add((byte)(line.Number & 0xFF));
            output.Add((byte)(line.Number >> 8));

            var before = output.Count;
            Tokenise(line.Text, labels, defines, output);

            if (output.Count == before)
            {
                output.Add(BasicTokens.RemToken);
            }

            output.Add(0);

            var next = BasicProgram.LoadAddress + output.Count;
            output[start] = (byte)(next & 0xFF);
            output[start + 1] = (byte)(next >> 8);
        }

        output.Add(0);
        output.Add(0);
        return [.. output];
    }

    private static void Tokenise(
        string text,
        Dictionary<string, int> labels,
        Dictionary<string, string> defines,
        List<byte> output)
    {
        var index = 0;

        while (index < text.Length)
        {
            var c = text[index];

            if (c == '"')
            {
                output.Add((byte)c);
                index++;
                while (index < text.Length)
                {
                    output.Add((byte)text[index]);
                    if (text[index] == '"')
                    {
                        index++;
                        break;
                    }

                    index++;
                }

                continue;
            }

            if (c == '\'')
            {
                // Apostrophe comments run to the end of the line, stored verbatim.
                while (index < text.Length)
                {
                    output.Add((byte)text[index++]);
                }

                return;
            }

            var keyword = BasicTokens.FindKeyword(text.AsSpan(index));
            if (keyword >= 0)
            {
                output.Add((byte)(0x80 + keyword));
                index += BasicTokens.Keywords[keyword].Length;

                if (keyword == BasicTokens.RemIndex)
                {
                    while (index < text.Length)
                    {
                        output.Add((byte)text[index++]);
                    }

                    return;
                }

                if (keyword == BasicTokens.DataIndex)
                {
                    index = CopyData(text, index, output);
                }

                continue;
            }

            if (char.IsAsciiLetter(c) || c == '_')
            {
                var start = index;
                while (index < text.Length && (char.IsAsciiLetterOrDigit(text[index]) || text[index] == '_'))
                {
                    index++;
                }

                var word = text[start..index];
                if (labels.TryGetValue(word, out var target))
                {
                    foreach (var digit in target.ToString(System.Globalization.CultureInfo.InvariantCulture))
                    {
                        output.Add((byte)digit);
                    }
                }
                else if (defines.TryGetValue(word, out var replacement))
                {
                    foreach (var ch in replacement)
                    {
                        output.Add((byte)ch);
                    }
                }
                else
                {
                    foreach (var ch in word)
                    {
                        output.Add((byte)ch);
                    }
                }

                continue;
            }

            output.Add((byte)c);
            index++;
        }
    }

    /// <summary>Copies DATA contents verbatim, tokenising again after the terminating colon.</summary>
    private static int CopyData(string text, int index, List<byte> output)
    {
        var inString = false;

        while (index < text.Length)
        {
            var c = text[index];
            if (c == '"')
            {
                inString = !inString;
            }
            else if (c == ':' && !inString)
            {
                output.Add((byte)':');
                return index + 1;
            }

            output.Add((byte)c);
            index++;
        }

        return index;
    }

    private static IEnumerable<string> SplitLines(string text)
    {
        using var reader = new StringReader(text);
        while (reader.ReadLine() is { } line)
        {
            yield return line;
        }
    }
}

public sealed class BasicCompileException(int line, string message)
    : Exception(line > 0 ? $"line {line}: {message}" : message)
{
    public int Line { get; } = line;
}
