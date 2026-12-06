using Oric.Bas;
using Oric.Tap;

namespace Oric.Core.Tests;

public class BasTests
{
    [Fact]
    public void KeywordTableMatchesTheRomTokenOrder()
    {
        Assert.Equal(119, BasicTokens.Keywords.Count);
        Assert.True(BasicTokens.TryGetToken("END", out var end));
        Assert.Equal((byte)0x80, end);
        Assert.True(BasicTokens.TryGetToken("MID$", out var mid));
        Assert.Equal((byte)0xF6, mid);
        Assert.True(BasicTokens.TryGetToken("print", out var print));
        Assert.Equal(0xBA, print);
        Assert.True(BasicTokens.TryGetToken("DATA", out var data));
        Assert.Equal(0x91, data);
    }

    [Fact]
    public void CompilesPrintWithTheExactLineLayout()
    {
        var program = BasicCompiler.Compile("10 PRINT \"HI\"");

        Assert.Equal(
            new byte[]
            {
                0x0C, 0x05,             // link to the next line ($0501 + 11)
                0x0A, 0x00,             // line 10
                0xBA,                   // PRINT
                0x20,                   // the space is preserved
                (byte)'"', (byte)'H', (byte)'I', (byte)'"',
                0x00,                   // end of line
                0x00, 0x00,             // end of program
            },
            program.Code);
    }

    [Fact]
    public void SecondLineLinkPointsAtTheFollowingLine()
    {
        var program = BasicCompiler.Compile("10 CLS\n20 END");

        var first = program.Code[0] | (program.Code[1] << 8);
        Assert.Equal(0x0501 + 6, first);
        Assert.Equal(0x94, program.Code[4]);
        Assert.Equal(0x0A, program.Code[2]);
        Assert.Equal(0x14, program.Code[8]);
    }

    [Fact]
    public void TokensAreCaseInsensitiveAndRemainUppercaseFree()
    {
        var program = BasicCompiler.Compile("10 goto 20");

        Assert.Equal(0x97, program.Code[4]);
        Assert.Equal((byte)'2', program.Code[6]);
    }

    [Fact]
    public void KeywordsInsideStringsAreNotTokenised()
    {
        var program = BasicCompiler.Compile("10 PRINT \"FOR NEXT\"");
        var text = program.Code[5..^3];

        Assert.Equal(" \"FOR NEXT\"", System.Text.Encoding.ASCII.GetString(text));
    }

    [Fact]
    public void RemCopiesTheRestOfTheLineVerbatim()
    {
        var program = BasicCompiler.Compile("10 REM PRINT NEXT");
        var text = program.Code[5..^3];

        Assert.Equal(" PRINT NEXT", System.Text.Encoding.ASCII.GetString(text));
        Assert.Equal(0x9D, program.Code[4]);
    }

    [Fact]
    public void DataCopiesVerbatimUntilTheColonAndThenKeepsTokenising()
    {
        var program = BasicCompiler.Compile("10 DATA FOR,\"THEN\":PRINT 1");

        Assert.Equal(0x91, program.Code[4]);
        var body = program.Code[5..^3];
        Assert.Equal(" FOR,\"THEN\":", System.Text.Encoding.ASCII.GetString(body[..12]));
        Assert.Equal(0xBA, body[12]);
    }

    [Fact]
    public void ApostropheCommentsArePreservedAsText()
    {
        var program = BasicCompiler.Compile("10 PRINT 1 ' token FOR");

        Assert.Contains((byte)'\'', program.Code);
        Assert.DoesNotContain((byte)0x8D, program.Code);
    }

    [Fact]
    public void NumberlessLinesAreNumberedAutomatically()
    {
        var program = BasicCompiler.Compile("PRINT 1\nPRINT 2");

        Assert.Equal(0x0A, program.Code[2]);
        var second = program.Code[0] | (program.Code[1] << 8);
        Assert.Equal(0x0501 + 8, second);
        Assert.Equal(0x14, program.Code[second - 0x0501 + 2]);
    }

    [Fact]
    public void LineNumbersCanBeCustomised()
    {
        var program = BasicCompiler.Compile(
            "PRINT 1\nPRINT 2",
            new BasicCompileOptions { FirstLineNumber = 100, LineNumberStep = 50 });

        Assert.Equal(100, program.Code[2] | (program.Code[3] << 8));
        var second = program.Code[0] | (program.Code[1] << 8);
        Assert.Equal(150, program.Code[second - 0x0501 + 2]);
    }

    [Fact]
    public void LabelsResolveToTheirLineNumbers()
    {
        const string source = """
            start: PRINT 1
            GOTO start
            """;

        var program = BasicCompiler.Compile(source);

        Assert.Equal(10, program.Code[2] | (program.Code[3] << 8));
        Assert.Equal(0x97, program.Code[12]);
        Assert.Equal("10", System.Text.Encoding.ASCII.GetString(program.Code, 14, 2));
    }

    [Fact]
    public void LabelsCanBeGivenAnExplicitLineNumber()
    {
        var program = BasicCompiler.Compile("loop: 500 PRINT 1\nGOTO loop");
        Assert.Equal(500, program.Code[2] | (program.Code[3] << 8));
    }

    [Fact]
    public void ForwardLabelsResolve()
    {
        var program = BasicCompiler.Compile("GOTO skip\nskip: PRINT 1");
        var text = System.Text.Encoding.ASCII.GetString(program.Code, 6, 2);
        Assert.Equal("20", text);
    }

    [Fact]
    public void DefinesAreSubstituted()
    {
        var program = BasicCompiler.Compile("#define COUNT 42\n10 PRINT COUNT");
        Assert.Contains((byte)'4', program.Code);
        Assert.Contains((byte)'2', program.Code);
    }

    [Fact]
    public void CommentOnlyLinesAreSkipped()
    {
        var program = BasicCompiler.Compile("' a comment\n; another\n10 END");
        Assert.Equal(0x0A, program.Code[2]);
    }

    [Fact]
    public void NumberedEmptyLineBecomesRem()
    {
        var program = BasicCompiler.Compile("10");
        Assert.Equal(0x9D, program.Code[4]);
    }

    [Fact]
    public void DecreasingLineNumbersAreRejected()
    {
        var error = Assert.Throws<BasicCompileException>(() => BasicCompiler.Compile("20 PRINT 1\n10 PRINT 2"));
        Assert.Contains("not greater", error.Message);
    }

    [Fact]
    public void DuplicateLabelsAreRejected()
    {
        Assert.Throws<BasicCompileException>(() => BasicCompiler.Compile("loop:\nloop:"));
    }

    [Fact]
    public void ProgramRoundTripsThroughATapeFile()
    {
        var program = BasicCompiler.Compile("10 PRINT \"HELLO\"");
        var tape = program.ToTape("HELLO");
        var decoded = TapCodec.Decode(TapCodec.Encode(tape))[0];

        Assert.Equal("HELLO", decoded.Name);
        Assert.Equal(OricFileKind.Basic, decoded.Kind);
        Assert.True(decoded.AutoRun);
        Assert.Equal(0x0501, decoded.StartAddress);
        Assert.Equal(program.EndAddress, decoded.EndAddress);
        Assert.Equal(program.Code, decoded.Data);
    }

    [Fact]
    public void AutoRunCanBeDisabled()
    {
        var program = BasicCompiler.Compile("10 END", new BasicCompileOptions { AutoRun = false });
        var tape = TapCodec.Decode(TapCodec.Encode(program.ToTape("X")))[0];
        Assert.False(tape.AutoRun);
    }
}
