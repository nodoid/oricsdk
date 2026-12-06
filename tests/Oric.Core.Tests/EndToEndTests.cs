using Oric.Asm;
using Oric.Tap;
using static Oric.Core.Tests.TestSupport;

namespace Oric.Core.Tests;

public class EndToEndTests
{
    [Fact]
    public void BuildPackageAndDecodeRoundTrips()
    {
        const string source = """
            main
              lda #$41
              sta $BB80
              rts
            """;

        var result = AssembleOk(source, new BuildOptions());
        var tape = result.ToTapeFile("e2e");
        var image = TapCodec.Encode(tape);
        var decoded = TapCodec.Decode(image);

        Assert.Single(decoded);
        Assert.Equal("E2E", decoded[0].Name);
        Assert.Equal(OricFileKind.MachineCode, decoded[0].Kind);
        Assert.True(decoded[0].AutoRun);
        Assert.Equal(result.LoadAddress, decoded[0].StartAddress);
        Assert.Equal(result.EndAddress, decoded[0].EndAddress);
        Assert.Equal(result.Image, decoded[0].Data);
        Assert.Equal(image, TapCodec.Encode(decoded));
    }

    [Fact]
    public void AutoRunCanBeDisabled()
    {
        var result = AssembleOk("main\n  rts\n", new BuildOptions());
        var tape = result.ToTapeFile("norun", autoRun: false);

        Assert.False(tape.AutoRun);
        Assert.Equal(0x00, TapCodec.Encode(tape)[7]);
    }

    [Fact]
    public void IncbinCopiesBinaryData()
    {
        using var temp = Temp();
        temp.WriteBytes("data.bin", [0xDE, 0xAD, 0xBE, 0xEF]);
        var main = temp.Write("main.s", "  .incbin \"data.bin\",1,2\n");

        var result = OricAssembler.BuildFromFiles([main], new BuildOptions { LinkRuntime = false });

        Assert.True(result.Success, Describe(result));
        Assert.Equal("ADBE", Hex(result.Image));
    }

    [Fact]
    public void IncbinMissingFileIsReported()
    {
        var result = Assemble("  .incbin \"missing.bin\"\n");
        Assert.True(HasCode(result, "ORIC006"), Describe(result));
    }

    [Fact]
    public void SymbolMapIsAvailableAfterSuccessfulBuild()
    {
        var result = AssembleOk("""
            main
              jsr screen_init
              rts
            screen_init
              rts
            """);

        Assert.Equal(0x0600, result.Symbols["main"]);
        Assert.Equal(0x0604, result.Symbols["screen_init"]);
        Assert.Contains("Code ranges", result.Map);
    }

    [Fact]
    public void FailedBuildCannotProduceTape()
    {
        var result = Assemble("  lda #$1234\n");
        Assert.False(result.Success);
        Assert.Throws<InvalidOperationException>(() => result.ToTapeFile("bad"));
    }

    [Fact]
    public void RuntimeStubIsRepositionedByLinkAddress()
    {
        var result = AssembleOk("main\n  rts\n", new BuildOptions { LoadAddress = 0x0800 });

        Assert.Equal(0x0800, result.LoadAddress);
        Assert.Equal(0x0804, (int)result.EntryAddress!.Value);
        Assert.Equal("2004086060", Hex(result.Image));
    }

    [Fact]
    public void LoadAddressBelowScreenIsAccepted()
    {
        var result = AssembleOk("main\n  rts\n", new BuildOptions { LoadAddress = 0x0500 });

        Assert.Equal(0x0500, result.LoadAddress);
        Assert.Equal(0x0500, result.ToTapeFile("low").StartAddress);
    }
}
