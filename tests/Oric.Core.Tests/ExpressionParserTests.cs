using Oric.Asm;

namespace Oric.Core.Tests;

public class ExpressionParserTests
{
    private sealed class Lookup : ISymbolLookup
    {
        public Dictionary<string, ushort> Symbols { get; } = new(StringComparer.Ordinal);

        public ushort CurrentAddress { get; set; } = 0x0600;

        public bool TryGetSymbol(string name, out ushort value) => Symbols.TryGetValue(name, out value);
    }

    private static int Eval(string text, Lookup? lookup = null, string? expectedUndefined = null)
    {
        lookup ??= new Lookup();
        var value = ExpressionParser.Evaluate(text, lookup, out var error, out var undefined);
        Assert.Null(error);
        Assert.Equal(expectedUndefined, undefined);
        return value;
    }

    [Theory]
    [InlineData("$FF", 255)]
    [InlineData("$ff", 255)]
    [InlineData("0xFF", 255)]
    [InlineData("%1010", 10)]
    [InlineData("0b1010", 10)]
    [InlineData("1234", 1234)]
    [InlineData("'A'", 65)]
    [InlineData("' '", 32)]
    [InlineData("0", 0)]
    public void ParsesNumberFormats(string text, int expected) => Assert.Equal(expected, Eval(text));

    [Theory]
    [InlineData("1+2*3", 7)]
    [InlineData("(1+2)*3", 9)]
    [InlineData("10-4", 6)]
    [InlineData("$1234 & $00FF", 0x34)]
    [InlineData("$1234 | $00FF", 0x12FF)]
    [InlineData("$1234 ^ $00FF", 0x12CB)]
    [InlineData("$FF00 >> 8", 0xFF)]
    [InlineData("1 << 4", 16)]
    [InlineData("10/3", 3)]
    [InlineData("10%3", 1)]
    [InlineData("~0", -1)]
    [InlineData("-1", -1)]
    [InlineData("+5", 5)]
    public void EvaluatesOperators(string text, int expected) => Assert.Equal(expected, Eval(text));

    [Fact]
    public void LowAndHighByteOperators()
    {
        Assert.Equal(0x34, Eval("<$1234"));
        Assert.Equal(0x12, Eval(">$1234"));
        Assert.Equal(0x35, Eval("<($1234+1)"));
    }

    [Fact]
    public void ResolvesSymbols()
    {
        var lookup = new Lookup();
        lookup.Symbols["screen"] = 0xBB80;
        Assert.Equal(0xBB80, Eval("screen", lookup));
        Assert.Equal(0xBB, Eval(">screen", lookup));
        Assert.Equal(0x80, Eval("<screen", lookup));
    }

    [Fact]
    public void StarIsCurrentAddress()
    {
        var lookup = new Lookup { CurrentAddress = 0x1234 };
        Assert.Equal(0x1234, Eval("*", lookup));
        Assert.Equal(0x1236, Eval("*+2", lookup));
    }

    [Fact]
    public void ReportsUndefinedSymbol()
    {
        var lookup = new Lookup();
        var value = ExpressionParser.Evaluate("missing", lookup, out var error, out var undefined);

        Assert.Equal(0, value);
        Assert.Null(error);
        Assert.Equal("missing", undefined);
    }

    [Fact]
    public void UndefinedSymbolDoesNotHideLaterErrors()
    {
        var lookup = new Lookup();
        ExpressionParser.Evaluate("missing +", lookup, out var error, out _);
        Assert.NotNull(error);
    }

    [Fact]
    public void WhitespaceIsIgnored() => Assert.Equal(7, Eval("  1  +  2  *  3  "));

    [Theory]
    [InlineData("1 +")]
    [InlineData("(1+2")]
    [InlineData("$")]
    [InlineData("%")]
    [InlineData("1/0")]
    [InlineData("'A")]
    [InlineData("1 # 2")]
    public void ReportsMalformedExpressions(string text)
    {
        var lookup = new Lookup();
        ExpressionParser.Evaluate(text, lookup, out var error);
        Assert.NotNull(error);
    }
}
