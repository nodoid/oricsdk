namespace Oric.Bas;

/// <summary>
/// The Oric BASIC keyword table, in ROM order. A keyword's token is
/// <c>0x80 + index</c>: END is $80 and MID$ is $F6. Tokens $F7-$FF are error
/// codes and are not keywords.
/// </summary>
public static class BasicTokens
{
    public const int RemIndex = 29;
    public const int DataIndex = 17;
    public const byte RemToken = 0x80 + RemIndex;

    public static IReadOnlyList<string> Keywords { get; } =
    [
        "END", "EDIT", "STORE", "RECALL", "TRON", "TROFF", "POP", "PLOT",
        "PULL", "LORES", "DOKE", "REPEAT", "UNTIL", "FOR", "LLIST", "LPRINT", "NEXT", "DATA",
        "INPUT", "DIM", "CLS", "READ", "LET", "GOTO", "RUN", "IF", "RESTORE", "GOSUB", "RETURN",
        "REM", "HIMEM", "GRAB", "RELEASE", "TEXT", "HIRES", "SHOOT", "EXPLODE", "ZAP", "PING",
        "SOUND", "MUSIC", "PLAY", "CURSET", "CURMOV", "DRAW", "CIRCLE", "PATTERN", "FILL",
        "CHAR", "PAPER", "INK", "STOP", "ON", "WAIT", "CLOAD", "CSAVE", "DEF", "POKE", "PRINT",
        "CONT", "LIST", "CLEAR", "GET", "CALL", "!", "NEW", "TAB(", "TO", "FN", "SPC(", "@",
        "AUTO", "ELSE", "THEN", "NOT", "STEP", "+", "-", "*", "/", "^", "AND", "OR", ">", "=", "<",
        "SGN", "INT", "ABS", "USR", "FRE", "POS", "HEX$", "&", "SQR", "RND", "LN", "EXP", "COS",
        "SIN", "TAN", "ATN", "PEEK", "DEEK", "LOG", "LEN", "STR$", "VAL", "ASC", "CHR$", "PI",
        "TRUE", "FALSE", "KEY$", "SCRN", "POINT", "LEFT$", "RIGHT$", "MID$",
    ];

    /// <summary>
    /// Finds the first keyword whose text is a prefix of <paramref name="text"/>,
    /// which is how the ROM tokeniser and bas2tap behave (order matters).
    /// </summary>
    public static int FindKeyword(ReadOnlySpan<char> text)
    {
        for (var index = 0; index < Keywords.Count; index++)
        {
            var keyword = Keywords[index];
            if (text.Length >= keyword.Length &&
                text[..keyword.Length].Equals(keyword.AsSpan(), StringComparison.OrdinalIgnoreCase))
            {
                return index;
            }
        }

        return -1;
    }

    public static bool TryGetToken(string keyword, out byte token)
    {
        for (var index = 0; index < Keywords.Count; index++)
        {
            if (Keywords[index].Equals(keyword, StringComparison.OrdinalIgnoreCase))
            {
                token = (byte)(0x80 + index);
                return true;
            }
        }

        token = 0;
        return false;
    }
}
