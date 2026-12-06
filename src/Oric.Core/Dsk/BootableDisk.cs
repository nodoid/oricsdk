using Oric.Asm;

namespace Oric.Dsk;

public sealed class BootableDiskOptions
{
    /// <summary>Address the program is loaded to and jumped at. Must be page aligned.</summary>
    public ushort LoadAddress { get; init; } = 0x0600;

    public int Tracks { get; init; } = 21;

    public int SectorsPerTrack { get; init; } = 17;

    /// <summary>Where the program starts. Track 0 sector 2 is the Microdisc boot sector.</summary>
    public int FirstProgramTrack { get; init; } = 0;

    public int FirstProgramSector { get; init; } = 3;
}

/// <summary>
/// Builds a self-booting Microdisc disk: a position independent boot sector at track 0
/// sector 2 reads the program from sequential sectors into RAM and jumps to it.
/// </summary>
/// <remarks>
/// The Microdisc ROM loads sector 2 at a machine dependent address (Atmos and Telestrat
/// differ), so the loader never references its own location: it talks to the WD1793
/// through fixed registers and uses zero page $F0-$F4 as its only workspace.
/// </remarks>
public static class BootableDisk
{
    public const int BootTrack = 0;
    public const int BootSector = 2;
    public const int SectorSize = DskImage.SectorSize;

    public static bool IsBootSector(byte[] sector) => sector.Length == SectorSize && sector[..2] is [0x78, 0xA9];

    public static DskImage Create(byte[] program, BootableDiskOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(program);
        options ??= new BootableDiskOptions();

        if (program.Length == 0)
        {
            throw new ArgumentException("A bootable disk needs a non-empty program.", nameof(program));
        }

        if (options.SectorsPerTrack is < 1 or > 32)
        {
            throw new ArgumentOutOfRangeException(nameof(options), "Sector count must be between 1 and 32.");
        }

        if (options.FirstProgramSector < 3 || options.FirstProgramSector > options.SectorsPerTrack)
        {
            throw new ArgumentOutOfRangeException(
                nameof(options),
                $"The program cannot start at sector {options.FirstProgramSector}: sectors 1 and 2 hold boot code.");
        }

        if ((options.LoadAddress & 0xFF) != 0)
        {
            throw new ArgumentException("The boot loader advances the destination one page at a time, so the load address must end in $00.", nameof(options));
        }

        var pages = (program.Length + SectorSize - 1) / SectorSize;
        if (pages > 255)
        {
            throw new ArgumentException("The boot loader can load at most 255 sectors (65,280 bytes).", nameof(program));
        }

        if (program.Length > 0x10000 - options.LoadAddress)
        {
            throw new ArgumentException(
                $"The program does not fit in memory: {program.Length} bytes from ${options.LoadAddress:X4} overrun $FFFF.",
                nameof(program));
        }

        var capacity = (options.Tracks * options.SectorsPerTrack) -
                       (options.FirstProgramTrack * options.SectorsPerTrack) -
                       (options.FirstProgramSector - 1);
        if (pages > capacity)
        {
            throw new ArgumentException(
                $"The program needs {pages} sectors but the disk only has {capacity} free after track {options.FirstProgramTrack} sector {options.FirstProgramSector}.",
                nameof(program));
        }

        var disk = new DskImage(1, options.Tracks, options.SectorsPerTrack);
        var boot = AssembleBootSector(options, pages);
        disk.WriteSector(BootTrack, BootSector, boot);

        var track = options.FirstProgramTrack;
        var sector = options.FirstProgramSector;
        for (var page = 0; page < pages; page++)
        {
            var chunk = program.AsSpan(page * SectorSize, Math.Min(SectorSize, program.Length - (page * SectorSize)));
            disk.WriteSector(track, sector, chunk);

            if (++sector > options.SectorsPerTrack)
            {
                sector = 1;
                track++;
            }
        }

        return disk;
    }

    public static byte[] AssembleBootSector(BootableDiskOptions options, int pages)
    {
        var source = Source(
            options.LoadAddress,
            options.FirstProgramTrack,
            options.FirstProgramSector,
            options.SectorsPerTrack,
            (byte)pages);

        var result = OricAssembler.BuildFromSource(
            source,
            new BuildOptions { LoadAddress = 0x0400, LinkRuntime = false, EntrySymbol = "boot" },
            "boot.s");

        if (!result.Success)
        {
            throw new InvalidOperationException(
                "The boot sector did not assemble: " +
                string.Join("; ", result.Diagnostics.Select(static d => d.ToString())));
        }

        if (result.Image.Length > SectorSize)
        {
            throw new InvalidOperationException(
                $"The boot sector is {result.Image.Length} bytes but a sector holds {SectorSize}.");
        }

        return result.Image;
    }

    /// <summary>The 6502 source of the loader, also used as documentation.</summary>
    public static string Source(ushort loadAddress, int track, int sector, int sectorsPerTrack, byte pages)
    {
        if (sectorsPerTrack > 255)
        {
            throw new ArgumentOutOfRangeException(nameof(sectorsPerTrack));
        }

        return $$"""
            .text
            ; Self-booting Microdisc loader. Position independent: no label is ever
            ; used as an absolute address, the WD1793 is addressed at $0310-$0318
            ; and the destination pointer lives in zero page.
            boot
                sei
                lda #$84
                sta $0314
                lda #{{track}}
                sta $F3
                lda #{{sector}}
                sta $F2
                lda #${{loadAddress & 0xFF:X2}}
                sta $F0
                lda #${{loadAddress >> 8:X2}}
                sta $F1
                lda #{{pages}}
                sta $F4

            read_sector
                lda $F3
                sta $0311
                lda $F2
                sta $0312
                lda #$84
                sta $0314
                lda #$80
                sta $0310
                ldy #0

            read_byte
                lda $0318
                bmi read_byte
                lda $0313
                sta ($F0),y
                iny
                bne read_byte

                lda $0310
                and #$1C
                bne failed

                inc $F2
                lda $F2
                cmp #{{sectorsPerTrack + 1}}
                bne next_page
                lda #1
                sta $F2
                inc $F3

            next_page
                inc $F1
                dec $F4
                bne read_sector
                jmp ${{loadAddress:X4}}

            failed
                jmp failed
            """;
    }
}
