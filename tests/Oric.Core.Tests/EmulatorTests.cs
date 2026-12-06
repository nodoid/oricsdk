using Oric.Asm;
using Oric.Emulator;

namespace Oric.Core.Tests;

public class EmulatorTests
{
    private const string ScanProgram = """
        .text
        main
            lda #%11110111
            sta $0302
            lda #$0E
            sta $030F
            lda #$FF
            sta $030C
            lda #$DD
            sta $030C
            lda #$FE
            sta $030F
            lda #$FD
            sta $030C
            lda #$DD
            sta $030C
            lda #%11111100
            sta $0300
            ldx #8
        delay
            dex
            bne delay
            lda $0300
            and #$08
            sta $0600
        hang
            jmp hang
        """;

    private static (OricMachine Machine, ushort Address) BuildScanProgram()
    {
        var result = OricAssembler.BuildFromSource(
            ScanProgram,
            new BuildOptions { LoadAddress = 0x0600, LinkRuntime = false, EntrySymbol = "main" });

        Assert.True(result.Success, string.Join("; ", result.Diagnostics.Select(static d => d.ToString())));

        var machine = new OricMachine();
        machine.Load(0x0600, result.Image);
        machine.Cpu.Reset(0x0600);
        return (machine, 0x0600);
    }

    [Fact]
    public void KeyboardScanSeesAPressedKey()
    {
        var (machine, _) = BuildScanProgram();
        machine.PressKey(4, 0, down: true);

        machine.Run(200);

        Assert.Equal((byte)0xFE, machine.KeyboardColumn);
        Assert.Equal((byte)0x08, machine.Read(0x0600));
    }

    [Theory]
    [InlineData(0xFE, 4, 0)] // SPACE
    [InlineData(0xDF, 4, 5)] // LEFT arrow
    [InlineData(0x7F, 4, 7)] // RIGHT arrow
    public void KeyboardScanSeesEachArrowColumn(byte column, int row, int keyColumn)
    {
        var source = ScanProgram.Replace("lda #$FE", $"lda #${column:X2}");
        var result = OricAssembler.BuildFromSource(
            source,
            new BuildOptions { LoadAddress = 0x0600, LinkRuntime = false, EntrySymbol = "main" });

        var machine = new OricMachine();
        machine.Load(0x0600, result.Image);
        machine.Cpu.Reset(0x0600);
        machine.PressKey(row, keyColumn, down: true);
        machine.Run(200);

        Assert.Equal(column, machine.KeyboardColumn);
        Assert.Equal((byte)0x08, machine.Read(0x0600));
    }

    [Fact]
    public void KeyboardScanSeesNoKeyWhenNothingIsPressed()
    {
        var (machine, _) = BuildScanProgram();

        machine.Run(200);

        Assert.Equal((byte)0x00, machine.Read(0x0600));
    }

    [Fact]
    public void CpuRunsArithmeticAndBranches()
    {
        var source = """
            .text
            main
                lda #10
                sta $0600
                ldx #3
                lda #0
            loop
                clc
                adc #5
                dex
                bne loop
                sta $0601
            hang
                jmp hang
            """;

        var result = OricAssembler.BuildFromSource(
            source,
            new BuildOptions { LoadAddress = 0x0600, LinkRuntime = false, EntrySymbol = "main" });

        var machine = new OricMachine();
        machine.Load(0x0600, result.Image);
        machine.Cpu.Reset(0x0600);
        machine.Run(200);

        Assert.Equal((byte)10, machine.Read(0x0600));
        Assert.Equal((byte)15, machine.Read(0x0601));
    }
}
