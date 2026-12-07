using Oric.Asm;
using Oric.C;
using Oric.Emulator;

namespace Oric.Core.Tests;

/// <summary>
/// The machine targets: parsing, predefined symbols, the RAM limit and the emulator's
/// memory differences.
/// </summary>
public class TargetTests
{
    [Theory]
    [InlineData("oric1", "Oric-1")]
    [InlineData("Oric-1", "Oric-1")]
    [InlineData("atmos", "Oric Atmos")]
    [InlineData("iq164", "Oric Stratos")]
    [InlineData("TeleStrat", "Oric Telestrat")]
    public void TargetsAreFoundByIdAliasOrSpelling(string text, string name)
    {
        Assert.True(OricTarget.TryParse(text, out var target), text);
        Assert.Equal(name, target.Name);
    }

    [Fact]
    public void UnknownTargetIsRejected()
    {
        Assert.False(OricTarget.TryParse("oric3", out _));
        Assert.Throws<ArgumentException>(() => OricTarget.Parse("oric3"));
        Assert.Equal(OricTarget.Atmos, OricTarget.Default);
    }

    [Fact]
    public void MemorySizesMatchTheMachines()
    {
        Assert.Equal(48 * 1024, OricTarget.Oric1.RamSize);
        Assert.Equal(0xBFFF, OricTarget.Oric1.RamEnd);
        Assert.Equal(48 * 1024, OricTarget.Atmos.RamSize);
        Assert.Equal(0xBFFF, OricTarget.Atmos.RamEnd);
        Assert.Equal(64 * 1024, OricTarget.Stratos.RamSize);
        Assert.Equal(0xFFFF, OricTarget.Stratos.RamEnd);
        Assert.Equal(64 * 1024, OricTarget.Telestrat.RamSize);
        Assert.Equal((ushort?)0x031C, OricTarget.Telestrat.Acia);
        Assert.Equal((ushort?)0x0320, OricTarget.Telestrat.SecondVia);
    }

    [Fact]
    public void TargetSymbolsReachTheAssembler()
    {
        const string source = """
            #ifdef TELESTRAT
              .byte 2
            #else
              .byte 1
            #endif
            """;

        var atmos = OricAssembler.BuildFromSource(source, new BuildOptions { LinkRuntime = false });
        var telestrat = OricAssembler.BuildFromSource(
            source,
            new BuildOptions { LinkRuntime = false, Target = OricTarget.Telestrat });

        Assert.True(atmos.Success, Describe(atmos));
        Assert.True(telestrat.Success, Describe(telestrat));
        Assert.Equal(new byte[] { 1 }, atmos.Image);
        Assert.Equal(new byte[] { 2 }, telestrat.Image);
    }

    [Fact]
    public void TargetSymbolsReachTheCCompiler()
    {
        const string source = """
            int main(void)
            {
            #ifdef TELESTRAT
                return 2;
            #else
                return 1;
            #endif
            }
            """;

        var atmos = CCompiler.Compile(source, "target.c", new CCompilerOptions());
        var telestrat = CCompiler.Compile(
            source,
            "target.c",
            new CCompilerOptions { Target = OricTarget.Telestrat });

        Assert.True(atmos.Success, Describe(atmos));
        Assert.True(telestrat.Success, Describe(telestrat));
        Assert.NotEqual(Convert.ToHexString(atmos.Image), Convert.ToHexString(telestrat.Image));
    }

    [Fact]
    public void AProgramPastTheRamLimitIsRejectedOnThe48KMachines()
    {
        const string source = """
            *= $BF00
              .dsb 512
            """;

        var oric1 = OricAssembler.BuildFromSource(
            source,
            new BuildOptions { LinkRuntime = false, Target = OricTarget.Oric1 });
        var telestrat = OricAssembler.BuildFromSource(
            source,
            new BuildOptions { LinkRuntime = false, Target = OricTarget.Telestrat });

        Assert.False(oric1.Success);
        Assert.Contains(oric1.Diagnostics, diagnostic => diagnostic.Code == "ORIC016");

        Assert.True(telestrat.Success, Describe(telestrat));
        Assert.Contains(telestrat.Diagnostics, diagnostic => diagnostic.Code == "ORIC017");
    }

    [Fact]
    public void Oric1HasNoRamInTheRomWindow()
    {
        var machine = new OricMachine(OricTarget.Oric1);

        machine.Write(0xC000, 0x42);
        Assert.Equal((byte)0x00, machine.Read(0xC000));

        machine.Write(0xBFFF, 0x42);
        Assert.Equal(0x42, machine.Read(0xBFFF));
    }

    [Fact]
    public void AtmosReadsZeroFromIndexed()
    {
        // The C runtime clears the screen through an indexed store; the screen is in RAM.
        var machine = new OricMachine(OricTarget.Atmos);
        machine.ClearScreen();

        Assert.Equal((byte)0x20, machine.Read(OricMachine.TextScreen));
    }

    [Fact]
    public void TelestratOnlyShowsRamInBankZero()
    {
        var machine = new OricMachine(OricTarget.Telestrat);

        // Bank 7 is Telemon at reset, and no cartridge ROM is loaded.
        Assert.Equal((byte)0x00, machine.Read(0xC000));

        machine.Write(0x0321, 0x00); // VIA 2 port A: bank 0 is the top of internal RAM
        machine.Write(0xC000, 0x42);
        machine.Write(0xBFFF, 0x24);
        Assert.Equal(0x42, machine.Read(0xC000));

        machine.Write(0x0321, 0x06); // HyperBASIC bank: low RAM is unaffected
        Assert.Equal((byte)0x00, machine.Read(0xC000));
        Assert.Equal((byte)0x24, machine.Read(0xBFFF));
    }

    private static string Describe(BuildResult result) =>
        string.Join("; ", result.Diagnostics.Select(static diagnostic => diagnostic.ToString()));
}
