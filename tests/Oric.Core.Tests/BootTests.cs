using Oric.Asm;
using Oric.Dsk;

namespace Oric.Core.Tests;

public class BootTests
{
    private static byte[] Pattern(int length) =>
        Enumerable.Range(0, length).Select(static i => (byte)((i * 7) & 0xFF)).ToArray();

    [Fact]
    public void BootSectorSitsAtTrackZeroSectorTwo()
    {
        var disk = BootableDisk.Create(Pattern(300));

        var boot = disk.ReadSector(BootableDisk.BootTrack, BootableDisk.BootSector);
        Assert.NotEqual(new byte[256], boot);
        Assert.True(BootableDisk.IsBootSector(boot));
        Assert.Equal(0x78, boot[0]);
        Assert.Equal(0xA9, boot[1]);
    }

    [Fact]
    public void ProgramFollowsTheBootSectorOneSectorPerPage()
    {
        var program = Pattern(600);
        var disk = BootableDisk.Create(program);

        Assert.Equal(program[..256], disk.ReadSector(0, 3));
        Assert.Equal(program[256..512], disk.ReadSector(0, 4));
        Assert.Equal(program[512..].Concat(new byte[256 - 88]), disk.ReadSector(0, 5));
    }

    [Fact]
    public void BootSectorAssemblesSmallerThanOneSector()
    {
        var source = BootableDisk.Source(0x0600, 0, 3, 17, 3);
        var result = OricAssembler.BuildFromSource(
            source,
            new BuildOptions { LoadAddress = 0x0400, LinkRuntime = false, EntrySymbol = "boot" },
            "boot.s");

        Assert.True(result.Success, string.Join("; ", result.Diagnostics.Select(static d => d.ToString())));
        Assert.InRange(result.Image.Length, 40, 256);
    }

    [Fact]
    public void LoaderCopiesTheProgramAndJumpsToItFromAnyBaseAddress()
    {
        var program = Pattern(600);
        var disk = BootableDisk.Create(program);
        var loader = disk.ReadSector(BootableDisk.BootTrack, BootableDisk.BootSector);

        // The Microdisc ROM loads sector 2 at a machine dependent address; running the
        // loader from two different bases proves it never depends on its own location.
        foreach (var origin in new ushort[] { 0x0400, 0xA000 })
        {
            var machine = new Mini6502(disk);
            Array.Copy(loader, 0, machine.Memory, origin, loader.Length);
            machine.PC = origin;

            machine.RunUntil(0x0600);

            Assert.Equal(program, machine.Memory[0x0600..(0x0600 + program.Length)]);
        }
    }

    [Fact]
    public void LoaderCrossesTrackBoundaries()
    {
        // 18 sectors: 15 in track 0 (sectors 3..17) and 3 in track 1 (sectors 1..3).
        var program = Pattern(18 * 256);
        var disk = BootableDisk.Create(program);
        var loader = disk.ReadSector(BootableDisk.BootTrack, BootableDisk.BootSector);

        Assert.Equal(program[..256], disk.ReadSector(0, 3));
        Assert.Equal(program[(14 * 256)..(15 * 256)], disk.ReadSector(0, 17));
        Assert.Equal(program[(15 * 256)..(16 * 256)], disk.ReadSector(1, 1));

        var machine = new Mini6502(disk);
        Array.Copy(loader, 0, machine.Memory, 0x0400, loader.Length);
        machine.PC = 0x0400;
        machine.RunUntil(0x0600);

        Assert.Equal(program, machine.Memory[0x0600..(0x0600 + program.Length)]);
    }

    [Fact]
    public void LoaderHonoursANonDefaultLoadAddress()
    {
        var program = Pattern(300);
        var disk = BootableDisk.Create(program, new BootableDiskOptions { LoadAddress = 0x0800 });
        var loader = disk.ReadSector(0, 2);

        var machine = new Mini6502(disk);
        Array.Copy(loader, 0, machine.Memory, 0x0400, loader.Length);
        machine.PC = 0x0400;
        machine.RunUntil(0x0800);

        Assert.Equal(program, machine.Memory[0x0800..(0x0800 + program.Length)]);
    }

    [Fact]
    public void MisalignedLoadAddressIsRejected()
    {
        Assert.Throws<ArgumentException>(() =>
            BootableDisk.Create(Pattern(100), new BootableDiskOptions { LoadAddress = 0x0601 }));
    }

    [Fact]
    public void ProgramsThatDoNotFitAreRejected()
    {
        Assert.Throws<ArgumentException>(() => BootableDisk.Create(Pattern(0x10000 - 0x0600 + 1)));
        Assert.Throws<ArgumentException>(() =>
            BootableDisk.Create(Pattern(84 * 256), new BootableDiskOptions { Tracks = 5 }));
    }

    [Fact]
    public void ProgramCannotStartInTheReservedBootSectors()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            BootableDisk.Create(Pattern(10), new BootableDiskOptions { FirstProgramSector = 2 }));
    }
}
