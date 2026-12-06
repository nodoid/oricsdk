using Oric.Asm;
using Oric.Tap;
using static Oric.Core.Tests.TestSupport;

namespace Oric.Core.Tests;

public class AssemblerTests
{
    [Fact]
    public void AssemblesSimpleProgram()
    {
        var result = AssembleOk("  lda #$41\n  rts\n");

        Assert.Equal("A94160", Hex(result.Image));
        Assert.Equal(0x0600, result.LoadAddress);
        Assert.Equal(0x0602, result.EndAddress);
        Assert.Equal(3, result.ByteCount);
    }

    [Fact]
    public void EmitsRuntimeStubThatCallsEntryPoint()
    {
        var result = Assemble("main\n  lda #1\n  rts\n", new BuildOptions());

        Assert.True(result.Success, Describe(result));
        Assert.Equal("20040660A90160", Hex(result.Image));
        Assert.Equal(0x0600, result.LoadAddress);
        Assert.Equal(0x0604, (int)result.EntryAddress!.Value);
    }

    [Fact]
    public void RuntimeStubIsSkippedWhenDisabled()
    {
        var result = AssembleOk("main\n  nop\n", new BuildOptions { LinkRuntime = false });

        Assert.Equal("EA", Hex(result.Image));
        Assert.Equal(0x0600, (int)result.EntryAddress!.Value);
    }

    [Theory]
    [InlineData("  lda #$41\n  rts\n", "A94160")]
    [InlineData("  lda $1234\n", "AD3412")]
    [InlineData("  lda $12\n", "A512")]
    [InlineData("  lda $12,x\n", "B512")]
    [InlineData("  lda $1234,x\n", "BD3412")]
    [InlineData("  lda $1234,y\n", "B93412")]
    [InlineData("  lda ($12,x)\n", "A112")]
    [InlineData("  lda ($12),y\n", "B112")]
    [InlineData("  jmp ($1234)\n", "6C3412")]
    [InlineData("  sta $1234\n", "8D3412")]
    [InlineData("  ldx $1234,y\n", "BE3412")]
    [InlineData("  stx $12,y\n", "9612")]
    [InlineData("  asl\n", "0A")]
    [InlineData("  asl a\n", "0A")]
    [InlineData("  asl $1234\n", "0E3412")]
    [InlineData("  nop\n", "EA")]
    [InlineData("  brk\n", "00")]
    public void EncodesAddressingModes(string source, string expected)
    {
        Assert.Equal(expected, Hex(AssembleOk(source).Image));
    }

    [Fact]
    public void SelectsZeroPageModeForZeroPageSymbols()
    {
        const string source = """
            .zero
            zpflag .dsb 1
            .text
            main
              lda zpflag
              rts
            """;

        var result = AssembleOk(source);

        Assert.Equal("A55060", Hex(result.Image));
        Assert.Equal(0x0050, result.Symbols["zpflag"]);
    }

    [Fact]
    public void ZeroPageReservationDoesNotEmitBytes()
    {
        const string source = """
            .zero
            buffer .dsb 8
            .text
            main
              rts
            """;

        var result = AssembleOk(source);

        Assert.Equal("60", Hex(result.Image));
        Assert.Equal(0x0058, result.Symbols["buffer"] + 8);
    }

    [Fact]
    public void ResolvesForwardReferences()
    {
        const string source = """
              jsr sub
              rts
            sub
              lda #$42
              rts
            """;

        var result = AssembleOk(source);

        Assert.Equal("20040660A94260", Hex(result.Image));
        Assert.Equal(0x0604, result.Symbols["sub"]);
    }

    [Fact]
    public void EncodesBackwardBranch()
    {
        const string source = """
            main
              ldx #3
            .loop
              dex
              bne .loop
              rts
            """;

        Assert.Equal("A203CAD0FD60", Hex(AssembleOk(source).Image));
    }

    [Fact]
    public void EncodesForwardBranch()
    {
        const string source = """
              bne ahead
              nop
            ahead
              rts
            """;

        Assert.Equal("D001EA60", Hex(AssembleOk(source).Image));
    }

    [Fact]
    public void ReportsBranchOutOfRange()
    {
        const string source = """
            main
              bne far
              .dsb 200
            far
              rts
            """;

        var result = Assemble(source);
        Assert.False(result.Success);
        Assert.True(HasCode(result, "ORIC003"), Describe(result));
    }

    [Fact]
    public void ReportsImmediateTooLarge()
    {
        var result = Assemble("  lda #$1234\n");
        Assert.True(HasCode(result, "ORIC004"), Describe(result));
    }

    [Fact]
    public void ReportsUnknownMnemonic()
    {
        var result = Assemble("  frobnicate #1\n");
        Assert.True(HasCode(result, "ORIC001"), Describe(result));
    }

    [Fact]
    public void ReportsUnsupportedAddressingMode()
    {
        var result = Assemble("  sta #$10\n");
        Assert.True(HasCode(result, "ORIC005"), Describe(result));
    }

    [Fact]
    public void ReportsUnsupportedIndexedMode()
    {
        var result = Assemble("  ldx $1234,x\n");
        Assert.True(HasCode(result, "ORIC005"), Describe(result));
    }

    [Fact]
    public void ReportsUndefinedSymbol()
    {
        var result = Assemble("  jmp nowhere\n");
        Assert.True(HasCode(result, "ORIC002"), Describe(result));
    }

    [Fact]
    public void ReportsDuplicateLabels()
    {
        var result = Assemble("main\nmain\n  rts\n");
        Assert.True(HasCode(result, "ORIC010"), Describe(result));
    }

    [Fact]
    public void ReportsMissingEntryPoint()
    {
        var result = Assemble("  nop\n", new BuildOptions());
        Assert.True(HasCode(result, "ORIC007"), Describe(result));
    }

    [Fact]
    public void ReportsDoubleWriteToAddress()
    {
        const string source = """
            *= $0600
              nop
            *= $0600
              nop
            """;

        var result = Assemble(source);
        Assert.True(HasCode(result, "ORIC011"), Describe(result));
    }

    [Fact]
    public void EmitsByteListsWithStrings()
    {
        var result = AssembleOk(".byte 1,2,$FF,\"AB\"\n");
        Assert.Equal("0102FF4142", Hex(result.Image));
    }

    [Fact]
    public void EmitsWordsLittleEndian()
    {
        var result = AssembleOk(".word $1234,$ABCD\n");
        Assert.Equal("3412CDAB", Hex(result.Image));
    }

    [Fact]
    public void EmitsTextStrings()
    {
        Assert.Equal("4849", Hex(AssembleOk(".text \"HI\"\n").Image));
        Assert.Equal("413B42", Hex(AssembleOk(".text \"A;B\"\n").Image));
    }

    [Fact]
    public void EmitsZeroTerminatedStrings()
    {
        Assert.Equal("414200", Hex(AssembleOk(".asciz \"AB\"\n").Image));
    }

    [Fact]
    public void ReserveEmitsFillBytes()
    {
        Assert.Equal("AAAAAA", Hex(AssembleOk(".dsb 3,$AA\n").Image));
    }

    [Fact]
    public void AlignPadsToBoundary()
    {
        var result = AssembleOk("  nop\n  .align 16\nhere\n  rts\n");

        Assert.Equal(17, result.ByteCount);
        Assert.Equal(0xEA, result.Image[0]);
        Assert.Equal(0x0610, result.Symbols["here"]);
        Assert.Equal(0x60, result.Image[16]);
    }

    [Fact]
    public void OrgCreatesGapsFilledWithZero()
    {
        const string source = """
            *= $0600
              rts
            *= $0604
              rts
            """;

        var result = AssembleOk(source);

        Assert.Equal(0x0600, result.LoadAddress);
        Assert.Equal(0x0604, result.EndAddress);
        Assert.Equal("6000000060", Hex(result.Image));
    }

    [Fact]
    public void ExpandsDefinesAndEquates()
    {
        Assert.Equal("A942", Hex(AssembleOk("#define VALUE $42\n  lda #VALUE\n").Image));
        Assert.Equal("A510", Hex(AssembleOk("FOO = $10\n  lda FOO\n").Image));
        Assert.Equal("A510", Hex(AssembleOk("FOO .equ $10\n  lda FOO\n").Image));
    }

    [Fact]
    public void ImmediateHighAndLowByteOperatorsWork()
    {
        const string source = """
              lda #>target
              lda #<target
            target
              rts
            """;

        Assert.Equal("A906A90460", Hex(AssembleOk(source).Image));
    }

    [Fact]
    public void LocalLabelsAreScopedToTheirGlobalLabel()
    {
        const string source = """
            first
            .loop
              nop
            second
            .loop
              rts
            """;

        var result = AssembleOk(source);
        Assert.Equal("EA60", Hex(result.Image));
    }

    [Fact]
    public void CommentsAreIgnoredButNotInsideStrings()
    {
        Assert.Equal("A901", Hex(AssembleOk("  lda #1 ; set accumulator\n").Image));
        Assert.Equal("413B42", Hex(AssembleOk("  .text \"A;B\" ; trailing\n").Image));
    }

    [Fact]
    public void MnemonicsAreCaseInsensitive()
    {
        Assert.Equal("A901", Hex(AssembleOk("  LdA #1\n").Image));
    }

    [Fact]
    public void ReportsZeroPageOverflow()
    {
        var result = Assemble(".zero\n  .dsb 300\n");
        Assert.True(HasCode(result, "ORIC012"), Describe(result));
    }

    [Fact]
    public void ReportsProgramOverflow()
    {
        const string source = """
            *= $FFFF
              nop
              nop
            """;

        var result = Assemble(source);
        Assert.True(HasCode(result, "ORIC012"), Describe(result));
    }

    [Fact]
    public void ReportsUnknownDirective()
    {
        var result = Assemble("  .bogus 1\n");
        Assert.True(HasCode(result, "ORIC034"), Describe(result));
    }

    [Fact]
    public void ErrorDirectiveAbortsBuild()
    {
        var result = Assemble("  .error \"stop here\"\n");
        Assert.True(HasCode(result, "ORIC032"), Describe(result));
    }

    [Fact]
    public void BssDoesNotExtendTheImage()
    {
        const string source = """
            .bss
            scratch .dsb 16
            .text
            main
              rts
            """;

        var result = AssembleOk(source);

        Assert.Equal("60", Hex(result.Image));
        Assert.True(result.Symbols["scratch"] > result.EndAddress);
    }

    [Fact]
    public void MultipleFilesLinkInOrderAndShareSymbols()
    {
        using var temp = Temp();
        var a = temp.Write("a.s", "helper\n  rts\n");
        var b = temp.Write("b.s", "  jsr helper\n  rts\n");

        var result = OricAssembler.BuildFromFiles([a, b], new BuildOptions { LinkRuntime = false });

        Assert.True(result.Success, Describe(result));
        Assert.Equal("6020000660", Hex(result.Image));
        Assert.Equal(0x0600, result.Symbols["helper"]);
    }

    [Fact]
    public void MissingSourceFileIsReported()
    {
        var result = OricAssembler.BuildFromFiles(["does-not-exist.s"], new BuildOptions());
        Assert.False(result.Success);
        Assert.True(HasCode(result, "ORIC005"), Describe(result));
    }

    [Fact]
    public void MapListsSymbols()
    {
        var result = AssembleOk("main\n  rts\ndata\n  .byte 1\n");
        Assert.Contains("main", result.Map);
        Assert.Contains("data", result.Map);
        Assert.Contains("$0600", result.Map);
    }

    [Fact]
    public void ToTapeFileProducesLoadableImage()
    {
        var result = AssembleOk("main\n  lda #$41\n  rts\n");
        var tape = result.ToTapeFile("demo");

        Assert.Equal("DEMO", tape.Name);
        Assert.True(tape.AutoRun);
        Assert.Equal(0x0600, tape.StartAddress);

        var decoded = TapCodec.Decode(TapCodec.Encode(tape));
        Assert.Equal(result.Image, decoded[0].Data);
        Assert.Equal(0x0600, decoded[0].StartAddress);
    }

    [Theory]
    [InlineData("my game!", "MY_GAME_")]
    [InlineData("a-very-long-program-name", "A-VERY-LONG-PROGR")]
    [InlineData("!!!", "PROGRAM")]
    public void TapeNamesAreSanitised(string input, string expected)
    {
        Assert.Equal(expected, BuildResult.SanitizeTapeName(input));
        Assert.True(BuildResult.SanitizeTapeName(input).Length <= TapFile.MaxNameLength);
    }

    [Fact]
    public void LostCosmonautsDemoBuildsAndPrints()
    {
        const string source = """
            #define SCREEN $BB80
            #define TEXT   $BBA8

            main
              lda #$07
              ldx #0
            .attributes
              sta SCREEN,x
              inx
              cpx #40
              bne .attributes

              ldx #0
            .copy
              lda message,x
              beq done
              sta TEXT,x
              inx
              bne .copy
            done
              rts

            message
              .text "HELLO ORIC!"
              .byte 0
            """;

        var result = AssembleOk(source, new BuildOptions());

        Assert.Contains("HELLO ORIC!", System.Text.Encoding.ASCII.GetString(result.Image));
        Assert.Equal(0x0600, result.LoadAddress);
        Assert.True(result.Symbols["message"] > 0x0600);
    }
}
