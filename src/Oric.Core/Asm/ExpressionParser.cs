namespace Oric.Asm;

/// <summary>Supplies symbol values and the current program counter to expressions.</summary>
public interface ISymbolLookup
{
    bool TryGetSymbol(string name, out ushort value);

    ushort CurrentAddress { get; }
}

/// <summary>
/// Recursive-descent evaluator for the XA/OSDK expression syntax used by the assembler:
/// <c>$FF</c> or <c>0xFF</c> hex, <c>%1010</c> binary, decimal, <c>'c'</c> character
/// literals, <c>&lt;expr</c> for the low byte, <c>&gt;expr</c> for the high byte and
/// <c>*</c> for the current program counter.
/// </summary>
public sealed class ExpressionParser
{
    private readonly ISymbolLookup _lookup;
    private string _text;
    private int _position;

    private ExpressionParser(string text, ISymbolLookup lookup)
    {
        _text = text;
        _lookup = lookup;
    }

    /// <summary>First symbol that could not be resolved, or null when fully resolved.</summary>
    public string? UndefinedSymbol { get; private set; }

    public static int Evaluate(string text, ISymbolLookup lookup, out string? error)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(lookup);

        var parser = new ExpressionParser(text, lookup);
        try
        {
            var value = parser.ParseOr();
            parser.SkipWhitespace();
            if (!parser.AtEnd)
            {
                error = $"Unexpected '{parser._text[parser._position]}' in expression '{text}'.";
                return 0;
            }

            error = null;
            return value;
        }
        catch (FormatException ex)
        {
            error = ex.Message;
            return 0;
        }
    }

    /// <summary>Evaluates and reports the first undefined symbol through <paramref name="undefined"/>.</summary>
    public static int Evaluate(string text, ISymbolLookup lookup, out string? error, out string? undefined)
    {
        var parser = new ExpressionParser(text, lookup);
        try
        {
            var value = parser.ParseOr();
            parser.SkipWhitespace();
            if (!parser.AtEnd)
            {
                error = $"Unexpected '{parser._text[parser._position]}' in expression '{text}'.";
                undefined = parser.UndefinedSymbol;
                return 0;
            }

            error = null;
            undefined = parser.UndefinedSymbol;
            return value;
        }
        catch (FormatException ex)
        {
            error = ex.Message;
            undefined = parser.UndefinedSymbol;
            return 0;
        }
    }

    private bool AtEnd => _position >= _text.Length;

    private int ParseOr()
    {
        var left = ParseXor();
        while (true)
        {
            SkipWhitespace();
            if (Match('|') && !Match('|'))
            {
                left |= ParseXor();
            }
            else
            {
                return left;
            }
        }
    }

    private int ParseXor()
    {
        var left = ParseAnd();
        while (true)
        {
            SkipWhitespace();
            if (Match('^'))
            {
                left ^= ParseAnd();
            }
            else
            {
                return left;
            }
        }
    }

    private int ParseAnd()
    {
        var left = ParseShift();
        while (true)
        {
            SkipWhitespace();
            if (Match('&'))
            {
                left &= ParseShift();
            }
            else
            {
                return left;
            }
        }
    }

    private int ParseShift()
    {
        var left = ParseAdditive();
        while (true)
        {
            SkipWhitespace();
            if (Match('<') && Match('<'))
            {
                left <<= ParseAdditive();
            }
            else if (Match('>') && Match('>'))
            {
                left >>= ParseAdditive();
            }
            else
            {
                return left;
            }
        }
    }

    private int ParseAdditive()
    {
        var left = ParseMultiplicative();
        while (true)
        {
            SkipWhitespace();
            if (Match('+'))
            {
                left += ParseMultiplicative();
            }
            else if (Match('-'))
            {
                left -= ParseMultiplicative();
            }
            else
            {
                return left;
            }
        }
    }

    private int ParseMultiplicative()
    {
        var left = ParseUnary();
        while (true)
        {
            SkipWhitespace();
            if (Match('*'))
            {
                left *= ParseUnary();
            }
            else if (!AtEnd && (_text[_position] == '/' || _text[_position] == '%'))
            {
                var isDivision = _text[_position] == '/';
                _position++;
                var divisor = ParseUnary();
                if (divisor == 0)
                {
                    throw new FormatException("Division by zero in expression.");
                }

                left = isDivision ? left / divisor : left % divisor;
            }
            else
            {
                return left;
            }
        }
    }

    private int ParseUnary()
    {
        SkipWhitespace();
        if (Match('-'))
        {
            return -ParseUnary();
        }

        if (Match('~'))
        {
            return ~ParseUnary();
        }

        if (Match('<'))
        {
            return ParseUnary() & 0xFF;
        }

        if (Match('>'))
        {
            return (ParseUnary() >> 8) & 0xFF;
        }

        if (Match('+'))
        {
            return ParseUnary();
        }

        return ParsePrimary();
    }

    private int ParsePrimary()
    {
        SkipWhitespace();
        if (AtEnd)
        {
            throw new FormatException("Unexpected end of expression.");
        }

        var c = _text[_position];

        if (c == '(')
        {
            _position++;
            var value = ParseOr();
            SkipWhitespace();
            if (!Match(')'))
            {
                throw new FormatException("Missing ')' in expression.");
            }

            return value;
        }

        if (c == '$')
        {
            _position++;
            return ReadDigits(16);
        }

        if (c == '%')
        {
            _position++;
            return ReadDigits(2);
        }

        if (c == '\'')
        {
            _position++;
            if (AtEnd)
            {
                throw new FormatException("Unterminated character literal.");
            }

            var ch = _text[_position++];
            if (Match('\''))
            {
                return ch;
            }

            // XA-style escaped literals: '\n' etc. are not part of the Oric dialect,
            // so a missing quote is a straightforward syntax error.
            throw new FormatException("Unterminated character literal.");
        }

        if (c == '*')
        {
            _position++;
            return _lookup.CurrentAddress;
        }

        if (char.IsDigit(c))
        {
            if (c == '0' && _position + 1 < _text.Length && (_text[_position + 1] is 'x' or 'X'))
            {
                _position += 2;
                return ReadDigits(16);
            }

            if (c == '0' && _position + 1 < _text.Length && (_text[_position + 1] is 'b' or 'B'))
            {
                _position += 2;
                return ReadDigits(2);
            }

            return ReadDigits(10);
        }

        if (IsIdentifierStart(c))
        {
            var name = ReadIdentifier();
            if (_lookup.TryGetSymbol(name, out var value))
            {
                return value;
            }

            UndefinedSymbol ??= name;
            return 0;
        }

        throw new FormatException($"Unexpected '{c}' in expression.");
    }

    private int ReadDigits(int radix)
    {
        var start = _position;
        while (!AtEnd && DigitValue(_text[_position]) is { } d && d < radix)
        {
            _position++;
        }

        if (_position == start)
        {
            throw new FormatException($"Expected a base-{radix} digit in expression.");
        }

        var value = 0;
        for (var i = start; i < _position; i++)
        {
            value = (value * radix) + DigitValue(_text[i])!.Value;
        }

        return value;
    }

    private static int? DigitValue(char c) => c switch
    {
        >= '0' and <= '9' => c - '0',
        >= 'a' and <= 'f' => c - 'a' + 10,
        >= 'A' and <= 'F' => c - 'A' + 10,
        _ => null,
    };

    private bool Match(char c)
    {
        if (!AtEnd && _text[_position] == c)
        {
            _position++;
            return true;
        }

        return false;
    }

    private void SkipWhitespace()
    {
        while (!AtEnd && char.IsWhiteSpace(_text[_position]))
        {
            _position++;
        }
    }

    private static bool IsIdentifierStart(char c) => char.IsLetter(c) || c is '_' or '.' or '@' or '?';

    private bool IsIdentifierPart(char c) => char.IsLetterOrDigit(c) || c is '_' or '.' or '@' or '?' or '#';

    private string ReadIdentifier()
    {
        var start = _position;
        _position++;
        while (!AtEnd && IsIdentifierPart(_text[_position]))
        {
            _position++;
        }

        return _text[start.._position];
    }
}
