namespace Oric.Asm;

/// <summary>A source file to assemble. <paramref name="Name"/> is used in diagnostics.</summary>
public sealed record SourceFile(string Name, string Text);

/// <summary>A preprocessed line, still carrying its original location.</summary>
internal sealed record SourceLine(SourceLocation Location, string Text);

/// <summary>
/// A parsed assembly statement: optional label, operation and operand text.
/// </summary>
internal sealed record Statement(string? Label, string Op, string? Operand, SourceLocation Location, bool IsEquate);

internal static class StatementParser
{
    /// <summary>
    /// Directives recognised at column zero. A leading dot token that is not one of these
    /// is a local label, which is how XA/OSDK sources such as <c>.loop</c> are written.
    /// </summary>
    private static readonly HashSet<string> KnownDirectives = new(StringComparer.OrdinalIgnoreCase)
    {
        "org", "byte", "byt", "db", "dcb", "word", "dw", "text", "asc", "ascii",
        "asciiz", "asciz", "str", "strz", "zero", "bss", "dsb", "fill", "ds", "align",
        "incbin", "include", "equ", "set", "export", "global", "globl", "public",
        "list", "nolist", "title", "end", "error", "if", "else", "endif",
    };

    public static bool IsKnownDirective(string name) => KnownDirectives.Contains(name);

    /// <summary>
    /// Parses one source line using the XA/OSDK column convention: a token in the first
    /// column is a label, an indented token is an operation. Mnemonics and directives are
    /// accepted at column zero too, so pasted snippets still assemble.
    /// </summary>
    public static Statement? Parse(SourceLine line)
    {
        var text = line.Text;
        var index = 0;
        string? label = null;

        if (text.Length > 0 && !char.IsWhiteSpace(text[0]))
        {
            var start = 0;
            while (index < text.Length && !char.IsWhiteSpace(text[index]) && text[index] is not ':' and not ';' and not '=')
            {
                index++;
            }

            var token = text[start..index];
            var isOperation = token == "*"
                || (token.Length > 1 && token[0] == '.' && IsKnownDirective(token[1..]))
                || OpcodeTable.IsKnownMnemonic(token);

            if (token.Length > 0 && !isOperation)
            {
                label = token;
                if (index < text.Length && text[index] == ':')
                {
                    index++;
                }
            }
            else
            {
                index = 0;
            }
        }

        var rest = StripComment(text[index..]).Trim();

        if (rest.Length == 0)
        {
            return label is null ? null : new Statement(label, string.Empty, null, line.Location, false);
        }

        if (rest[0] == '=')
        {
            return new Statement(label, "equ", rest[1..].Trim(), line.Location, true);
        }

        var opEnd = 0;
        while (opEnd < rest.Length && !char.IsWhiteSpace(rest[opEnd]))
        {
            opEnd++;
        }

        var op = rest[..opEnd];
        var operand = rest[opEnd..].Trim();
        return new Statement(label, op, operand.Length == 0 ? null : operand, line.Location, false);
    }

    /// <summary>Removes a <c>;</c> comment, ignoring semicolons inside string literals.</summary>
    public static string StripComment(string text)
    {
        var inString = false;
        for (var i = 0; i < text.Length; i++)
        {
            var c = text[i];
            if (c == '"')
            {
                inString = !inString;
            }
            else if (c == ';' && !inString)
            {
                return text[..i];
            }
        }

        return text;
    }

    /// <summary>Splits operand lists on commas that are outside quotes and parentheses.</summary>
    public static List<string> SplitOperands(string operand)
    {
        var parts = new List<string>();
        var depth = 0;
        var inString = false;
        var start = 0;

        for (var i = 0; i < operand.Length; i++)
        {
            var c = operand[i];
            if (c == '"' && (i == 0 || operand[i - 1] != '\\'))
            {
                inString = !inString;
            }
            else if (!inString)
            {
                if (c == '(')
                {
                    depth++;
                }
                else if (c == ')')
                {
                    depth--;
                }
                else if (c == ',' && depth == 0)
                {
                    parts.Add(operand[start..i].Trim());
                    start = i + 1;
                }
            }
        }

        parts.Add(operand[start..].Trim());
        return parts;
    }
}
