using System.Globalization;

namespace Oric.C;

public enum CTokenKind
{
    End,
    Identifier,
    Number,
    String,
    Character,
    Punctuation,
}

public sealed class CToken(CTokenKind kind, string text, int line, int value = 0)
{
    public CTokenKind Kind { get; } = kind;
    public string Text { get; } = text;
    public int Line { get; } = line;
    public int Value { get; } = value;

    public bool Is(string text) => Text == text;

    public override string ToString() => $"{Kind} '{Text}' (line {Line})";
}

/// <summary>
/// Lexer for the C subset, including the operators, integer constants (decimal,
/// hex, octal, character escapes) and string literals with escapes.
/// </summary>
public sealed class CLexer
{
    private readonly string _text;
    private readonly List<CToken> _tokens = [];
    private int _position;
    private int _line = 1;

    private CLexer(string text) => _text = text;

    public static List<CToken> Tokenise(string text)
    {
        var lexer = new CLexer(text);
        lexer.Run();
        return lexer._tokens;
    }

    private void Run()
    {
        while (_position < _text.Length)
        {
            var c = _text[_position];

            if (c is ' ' or '\t' or '\r' or '\n')
            {
                if (c == '\n')
                {
                    _line++;
                }

                _position++;
                continue;
            }

            if (c == '/' && Peek(1) == '/')
            {
                while (_position < _text.Length && _text[_position] != '\n')
                {
                    _position++;
                }

                continue;
            }

            if (c == '/' && Peek(1) == '*')
            {
                _position += 2;
                while (_position < _text.Length && !(_text[_position] == '*' && Peek(1) == '/'))
                {
                    if (_text[_position] == '\n')
                    {
                        _line++;
                    }

                    _position++;
                }

                _position = Math.Min(_text.Length, _position + 2);
                continue;
            }

            if (char.IsAsciiLetter(c) || c == '_')
            {
                var start = _position;
                while (_position < _text.Length && (char.IsAsciiLetterOrDigit(_text[_position]) || _text[_position] == '_'))
                {
                    _position++;
                }

                _tokens.Add(new CToken(CTokenKind.Identifier, _text[start.._position], _line));
                continue;
            }

            if (char.IsAsciiDigit(c))
            {
                ReadNumber();
                continue;
            }

            if (c == '"')
            {
                ReadString();
                continue;
            }

            if (c == '\'')
            {
                ReadCharacter();
                continue;
            }

            ReadPunctuation();
        }

        _tokens.Add(new CToken(CTokenKind.End, string.Empty, _line));
    }

    private char Peek(int offset) =>
        _position + offset < _text.Length ? _text[_position + offset] : '\0';

    private void ReadNumber()
    {
        var start = _position;
        int value;

        if (_text[_position] == '0' && Peek(1) is 'x' or 'X')
        {
            _position += 2;
            var digits = _position;
            while (_position < _text.Length && Uri.IsHexDigit(_text[_position]))
            {
                _position++;
            }

            value = int.Parse(_text[digits.._position], NumberStyles.HexNumber, CultureInfo.InvariantCulture);
        }
        else
        {
            while (_position < _text.Length && char.IsAsciiDigit(_text[_position]))
            {
                _position++;
            }

            var text = _text[start.._position];
            value = text.Length > 1 && text[0] == '0'
                ? Convert.ToInt32(text, 8)
                : int.Parse(text, CultureInfo.InvariantCulture);
        }

        while (_position < _text.Length && _text[_position] is 'u' or 'U' or 'l' or 'L')
        {
            _position++;
        }

        _tokens.Add(new CToken(CTokenKind.Number, _text[start.._position], _line, value));
    }

    private void ReadString()
    {
        _position++;
        var value = new List<byte>();

        while (_position < _text.Length && _text[_position] != '"')
        {
            value.Add(ReadEscapeByte());
        }

        _position++;
        _tokens.Add(new CToken(CTokenKind.String, ToAscii(value), _line));
    }

    private void ReadCharacter()
    {
        _position++;
        var value = ReadEscapeByte();
        if (_position < _text.Length && _text[_position] != '\'')
        {
            throw new CCompileException(_line, "Invalid character constant.");
        }

        _position++;
        _tokens.Add(new CToken(CTokenKind.Character, ((char)value).ToString(), _line, value));
    }

    private byte ReadEscapeByte()
    {
        if (_position >= _text.Length)
        {
            throw new CCompileException(_line, "Unterminated literal.");
        }

        var c = _text[_position++];
        if (c != '\\')
        {
            return (byte)c;
        }

        var escape = _position < _text.Length ? _text[_position++] : '\0';
        return escape switch
        {
            'n' => 10,
            'r' => 13,
            't' => 9,
            '0' => 0,
            '\\' => (byte)'\\',
            '\'' => (byte)'\'',
            '"' => (byte)'"',
            'x' => ReadHexEscape(),
            _ => (byte)escape,
        };
    }

    private byte ReadHexEscape()
    {
        var value = 0;
        for (var i = 0; i < 2 && _position < _text.Length && Uri.IsHexDigit(_text[_position]); i++)
        {
            value = (value * 16) + Convert.ToInt32(_text[_position++].ToString(), 16);
        }

        return (byte)value;
    }

    private static string ToAscii(List<byte> bytes) =>
        System.Text.Encoding.Latin1.GetString([.. bytes]);

    private void ReadPunctuation()
    {
        string[] multi = ["<<=", ">>=", "...", "==", "!=", "<=", ">=", "&&", "||", "++", "--",
            "+=", "-=", "*=", "/=", "%=", "&=", "|=", "^=", "<<", ">>", "->"];

        foreach (var candidate in multi)
        {
            if (string.CompareOrdinal(_text, _position, candidate, 0, candidate.Length) == 0)
            {
                _tokens.Add(new CToken(CTokenKind.Punctuation, candidate, _line));
                _position += candidate.Length;
                return;
            }
        }

        _tokens.Add(new CToken(CTokenKind.Punctuation, _text[_position].ToString(), _line));
        _position++;
    }
}
