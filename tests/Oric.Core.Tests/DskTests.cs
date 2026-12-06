using System.Text;
using Oric.Asm;
using Oric.Dsk;
using Oric.Tap;
using static Oric.Core.Tests.TestSupport;

namespace Oric.Core.Tests;

public class DskTests
{
    private static SedoricFile File(string name, byte[]? data = null, bool autoRun = true, ushort start = 0x0600, OricFileKind kind = OricFileKind.MachineCode) => new()
    {
        Name = name,
        Kind = kind,
        AutoRun = autoRun,
        StartAddress = start,
        Data = data ?? [0x60],
    };

    [Fact]
    public void DskImageRoundTripsGeometryAndSectors()
    {
        var image = new DskImage(1, 21, 17);
        image.WriteSector(3, 5, [1, 2, 3, 4]);

        var encoded = image.Encode();
        var decoded = DskImage.Decode(encoded);

        Assert.Equal(1, decoded.Sides);
        Assert.Equal(21, decoded.Tracks);
        Assert.Equal(17, decoded.SectorsPerTrack);
        Assert.Equal([1, 2, 3, 4], decoded.ReadSector(3, 5)[..4]);
        Assert.Equal(encoded, decoded.Encode());
    }

    [Fact]
    public void DskHeaderUsesOricDiskSignatureAndLittleEndianGeometry()
    {
        var image = DskImage.Decode(new DskImage(2, 42, 17).Encode());

        Assert.Equal(2, image.Sides);
        Assert.Equal(42, image.Tracks);
        Assert.Equal(17, image.SectorsPerTrack);
    }

    [Fact]
    public void DskFileSizeMatchesHeader()
    {
        var bytes = new DskImage(1, 21, 17).Encode();
        Assert.Equal(DskImage.HeaderSize + (21 * 17 * DskImage.SectorSize), bytes.Length);
        Assert.Equal("ORICDISK", Encoding.ASCII.GetString(bytes, 0, 8));
    }

    [Fact]
    public void DecodeRejectsBadSignature()
    {
        var bytes = new DskImage(1, 21, 17).Encode();
        bytes[0] = (byte)'X';
        Assert.Throws<DskFormatException>(() => DskImage.Decode(bytes));
    }

    [Fact]
    public void DecodeRejectsMfmImages()
    {
        var bytes = new byte[512];
        Encoding.ASCII.GetBytes("MFM_DISK").CopyTo(bytes, 0);
        var ex = Assert.Throws<DskFormatException>(() => DskImage.Decode(bytes));
        Assert.Contains("ORICDISK", ex.Message);
    }

    [Fact]
    public void DecodeRejectsTruncatedAndOversizedImages()
    {
        var bytes = new DskImage(1, 21, 17).Encode();
        Assert.Throws<DskFormatException>(() => DskImage.Decode(bytes[..^1]));
        Assert.Throws<DskFormatException>(() => DskImage.Decode([..bytes, 0]));
        Assert.Throws<DskFormatException>(() => DskImage.Decode(bytes[..128]));
    }

    [Theory]
    [InlineData(0, 21, 17)]
    [InlineData(3, 21, 17)]
    [InlineData(1, 0, 17)]
    [InlineData(1, 200, 17)]
    [InlineData(1, 21, 0)]
    [InlineData(1, 21, 40)]
    public void ImageRejectsInvalidGeometry(int sides, int tracks, int sectors)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new DskImage(sides, tracks, sectors));
    }

    [Fact]
    public void SectorAccessIsBoundsChecked()
    {
        var image = new DskImage(1, 21, 17);
        Assert.Throws<ArgumentOutOfRangeException>(() => image.ReadSector(21, 1));
        Assert.Throws<ArgumentOutOfRangeException>(() => image.ReadSector(0, 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => image.ReadSector(0, 18));
        Assert.Throws<ArgumentException>(() => image.WriteSector(0, 1, new byte[257]));
    }

    [Fact]
    public void SedoricCreatesMinimumGeometry()
    {
        var disk = SedoricDisk.Create([File("GAME")], new SedoricOptions());

        Assert.Equal(21, disk.Tracks);
        Assert.Equal(17, disk.SectorsPerTrack);
        Assert.Equal(1, disk.Sides);
    }

    [Fact]
    public void SystemSectorCarriesLabelAndInitString()
    {
        var disk = SedoricDisk.Create(
            [File("GAME")],
            new SedoricOptions { Label = "MY DISK", InitString = "CLS:GAME" });

        var system = disk.ReadSector(SedoricDisk.DirectoryTrack, 1);
        Assert.Equal("MY DISK", Encoding.ASCII.GetString(system, 9, 7));
        Assert.Equal("CLS:GAME", Encoding.ASCII.GetString(system, 0x1E, 8));
        Assert.Equal(0xD0, system[0]);
    }

    [Fact]
    public void BitmapDescribesFreeSectorsAndFileCount()
    {
        var disk = SedoricDisk.Create([File("GAME")], new SedoricOptions());
        var bitmap = disk.ReadSector(SedoricDisk.DirectoryTrack, 2);

        Assert.Equal(0xFF, bitmap[0]);
        Assert.Equal(21, bitmap[6]);
        Assert.Equal(17, bitmap[7]);
        Assert.Equal(1, bitmap[4]);
        Assert.Equal(21, bitmap[9]);

        // System sector, VTOC, directory, descriptor and one data sector are used.
        Assert.Equal((21 * 17) - 5, bitmap[2] | (bitmap[3] << 8));
    }

    [Fact]
    public void DirectoryEntryDescribesTheFile()
    {
        var disk = SedoricDisk.Create([File("GAME")], new SedoricOptions());
        var directory = disk.ReadSector(SedoricDisk.DirectoryTrack, 4);

        Assert.Equal(0, directory[0]);
        Assert.Equal(0, directory[1]);
        Assert.Equal(0x20, directory[2]);

        var entry = directory.AsSpan(0x10, 16);
        Assert.Equal("GAME".PadRight(9), Encoding.ASCII.GetString(entry[..9]));
        Assert.Equal("COM", Encoding.ASCII.GetString(entry[9..12]));
        Assert.Equal(0x40, entry[15]);

        var track = entry[12];
        var sector = entry[13];
        Assert.Equal(2, entry[14]);

        // The VTOC bitmap has one bit per sector, set when the sector is free.
        var linear = (track * 17) + (sector - 1);
        var bitmapByte = disk.ReadSector(SedoricDisk.DirectoryTrack, 2)[0x10 + (linear / 8)];
        Assert.Equal(0, (bitmapByte >> (linear % 8)) & 1);

        var descriptor = disk.ReadSector(track, sector);
        Assert.Equal(0xFF, descriptor[2]);
        Assert.Equal(0x41, descriptor[3]);
        Assert.Equal(0x00, descriptor[4]);
        Assert.Equal(0x06, descriptor[5]);
        Assert.Equal(0x00, descriptor[6]);
        Assert.Equal(0x06, descriptor[7]);
        Assert.Equal(0x00, descriptor[8]);
        Assert.Equal(0x06, descriptor[9]);
        Assert.Equal(1, descriptor[10]);

        Assert.Equal(0x60, disk.ReadSector(descriptor[12], descriptor[13])[0]);
    }

    [Fact]
    public void NonAutoRunCodeUsesBinExtensionAndNoExecAddress()
    {
        var disk = SedoricDisk.Create([File("MOD", autoRun: false)], new SedoricOptions());
        var entry = disk.ReadSector(SedoricDisk.DirectoryTrack, 4).AsSpan(0x10, 16);

        Assert.Equal("BIN", Encoding.ASCII.GetString(entry[9..12]));

        var descriptor = disk.ReadSector(entry[12], entry[13]);
        Assert.Equal(0x40, descriptor[3]);
        Assert.Equal(0, descriptor[8]);
        Assert.Equal(0, descriptor[9]);
    }

    [Fact]
    public void BasicFileUsesBasExtensionAndBasicFlag()
    {
        var disk = SedoricDisk.Create(
            [File("PROG", kind: OricFileKind.Basic, autoRun: false, start: 0x0501)],
            new SedoricOptions());

        var entry = disk.ReadSector(SedoricDisk.DirectoryTrack, 4).AsSpan(0x10, 16);
        Assert.Equal("BAS", Encoding.ASCII.GetString(entry[9..12]));

        var descriptor = disk.ReadSector(entry[12], entry[13]);
        Assert.Equal(0x80, descriptor[3]);
    }

    [Fact]
    public void DataLongerThanOneSectorIsSplitAcrossSectors()
    {
        var data = Enumerable.Range(0, 600).Select(static i => (byte)i).ToArray();
        var disk = SedoricDisk.Create([File("BIG", data)], new SedoricOptions());
        var entry = disk.ReadSector(SedoricDisk.DirectoryTrack, 4).AsSpan(0x10, 16);
        var descriptor = disk.ReadSector(entry[12], entry[13]);

        Assert.Equal(3, descriptor[10]);
        Assert.Equal(4, entry[14]);

        var rebuilt = new List<byte>();
        for (var i = 0; i < 3; i++)
        {
            var sector = disk.ReadSector(descriptor[0x0C + (i * 2)], descriptor[0x0D + (i * 2)]);
            rebuilt.AddRange(sector);
        }

        Assert.Equal(data, rebuilt.Take(600).ToArray());
    }

    [Fact]
    public void MultipleFilesGetSeparateEntriesAndData()
    {
        var disk = SedoricDisk.Create(
            [File("ONE", [0x01]), File("TWO", [0x02, 0x03])],
            new SedoricOptions { Label = "TWO FILES" });

        var entries = SedoricDisk.ReadDirectory(disk);
        Assert.Equal(2, entries.Count);
        Assert.Equal("ONE", entries[0].Name);
        Assert.Equal("TWO", entries[1].Name);
        Assert.NotEqual(entries[0].Sector, entries[1].Sector);

        var bitmap = disk.ReadSector(SedoricDisk.DirectoryTrack, 2);
        Assert.Equal(2, bitmap[4]);
    }

    [Fact]
    public void ManyFilesOverflowIntoASecondDirectorySector()
    {
        var files = Enumerable.Range(0, 20).Select(i => File($"F{i}")).ToList();
        var disk = SedoricDisk.Create(files, new SedoricOptions());

        var first = disk.ReadSector(SedoricDisk.DirectoryTrack, 4);
        Assert.NotEqual(0, first[0] | first[1]);

        var entries = SedoricDisk.ReadDirectory(disk);
        Assert.Equal(20, entries.Count);
        Assert.Equal("F0", entries[0].Name);
        Assert.Equal("F19", entries[19].Name);

        Assert.Equal(2, disk.ReadSector(SedoricDisk.DirectoryTrack, 2)[8]);
    }

    [Fact]
    public void DiskGrowsBeyondTheMinimumTrackCount()
    {
        var files = Enumerable.Range(0, 20)
            .Select(i => File($"B{i}", new byte[5000]))
            .ToList();

        var disk = SedoricDisk.Create(files, new SedoricOptions());

        Assert.True(disk.Tracks > 21, $"Expected more than 21 tracks, got {disk.Tracks}.");
        Assert.True(disk.Tracks <= SedoricDisk.MaxTracks);
        Assert.Equal(disk.Tracks, disk.ReadSector(SedoricDisk.DirectoryTrack, 2)[6]);
    }

    [Fact]
    public void TooMuchDataIsRejected()
    {
        var files = Enumerable.Range(0, 70).Select(i => File($"X{i}", new byte[5000])).ToList();
        Assert.Throws<SedoricException>(() => SedoricDisk.Create(files, new SedoricOptions()));
    }

    [Fact]
    public void LongLabelOrInitStringIsRejected()
    {
        Assert.Throws<SedoricException>(() => SedoricDisk.Create(
            [File("A")],
            new SedoricOptions { Label = new string('X', 22) }));

        Assert.Throws<SedoricException>(() => SedoricDisk.Create(
            [File("A")],
            new SedoricOptions { InitString = new string('X', 61) }));
    }

    [Fact]
    public void InvalidSectorCountIsRejected()
    {
        Assert.Throws<SedoricException>(() => SedoricDisk.Create(
            [File("A")],
            new SedoricOptions { SectorsPerTrack = 15 }));
    }

    [Fact]
    public void NamesAreSanitisedForTheCatalogue()
    {
        var disk = SedoricDisk.Create([File("my-game!")], new SedoricOptions());
        var entries = SedoricDisk.ReadDirectory(disk);

        Assert.Equal("MYGAME", entries[0].Name);
        Assert.Equal("COM", entries[0].Extension);
        Assert.Equal(2, entries[0].SectorCount);
    }

    [Fact]
    public void ReadDirectoryRejectsTinyImages()
    {
        Assert.Throws<SedoricException>(() => SedoricDisk.ReadDirectory(new DskImage(1, 10, 17)));
    }

    [Fact]
    public void AssembledProgramRoundTripsThroughTapeAndDisk()
    {
        var result = AssembleOk("main\n  lda #$41\n  rts\n", new BuildOptions());
        var tape = result.ToTapeFile("GAME");
        var disk = SedoricDisk.Create([tape], new SedoricOptions { InitString = "CLS:GAME" });

        var decoded = DskImage.Decode(disk.Encode());
        var entries = SedoricDisk.ReadDirectory(decoded);

        Assert.Single(entries);
        Assert.Equal("GAME", entries[0].Name);

        var descriptor = decoded.ReadSector(entries[0].Track, entries[0].Sector);
        var firstDataSector = decoded.ReadSector(descriptor[12], descriptor[13]);
        Assert.Equal(result.Image, firstDataSector.Take(result.Image.Length).ToArray());
        Assert.Equal(0, descriptor[4]);
        Assert.Equal(0x06, descriptor[5]);
    }
}
