using Oric.Tap;

namespace Oric.Core.Tests;

public class TapCodecTests
{
    private static TapFile Sample(byte[]? data = null) =>
        TapFile.CreateExecutable("DEMO", 0x0600, data ?? [0x01, 0x02, 0x03]);

    [Fact]
    public void EncodesLeaderSyncHeaderNameAndData()
    {
        var image = TapCodec.Encode(Sample());

        Assert.Equal([0x16, 0x16, 0x16, 0x24], image[..4]);
        Assert.Equal(0x00, image[4]);              // reserved
        Assert.Equal(0x00, image[5]);              // array marker
        Assert.Equal(0x80, image[6]);              // machine code
        Assert.Equal(0xC7, image[7]);              // auto-run
        Assert.Equal(0x06, image[8]);              // end address high
        Assert.Equal(0x02, image[9]);              // end address low
        Assert.Equal(0x06, image[10]);             // start address high
        Assert.Equal(0x00, image[11]);             // start address low
        Assert.Equal(0x00, image[12]);             // header spare
        Assert.Equal("DEMO\0", System.Text.Encoding.ASCII.GetString(image, 13, 5));
        Assert.Equal([0x01, 0x02, 0x03], image[18..]);
    }

    [Fact]
    public void EncodesBasicFileKind()
    {
        var file = new TapFile("HELLO", OricFileKind.Basic, false, 0x0501, [0x0A]);
        var image = TapCodec.Encode(file);

        Assert.Equal(0x00, image[6]);
        Assert.Equal(0x00, image[7]);
    }

    [Fact]
    public void HeaderEndAddressIsInclusive()
    {
        var file = TapFile.CreateExecutable("X", 0x0600, new byte[16]);
        var image = TapCodec.Encode(file);

        Assert.Equal(0x06, image[8]);
        Assert.Equal(0x0F, image[9]);
        Assert.Equal(0x0600, (image[10] << 8) | image[11]);
    }

    [Fact]
    public void RoundTripsMultipleFilesWithDifferentLeaderLengths()
    {
        var first = TapFile.CreateExecutable("FIRST", 0x0600, [1, 2, 3]);
        var second = new TapFile("SECOND", OricFileKind.Basic, false, 0x0501, [9, 9], leaderLength: 7);

        var decoded = TapCodec.Decode(TapCodec.Encode([first, second]));

        Assert.Equal(2, decoded.Count);
        Assert.Equal("FIRST", decoded[0].Name);
        Assert.True(decoded[0].AutoRun);
        Assert.Equal(3, decoded[0].LeaderLength);
        Assert.Equal("SECOND", decoded[1].Name);
        Assert.False(decoded[1].AutoRun);
        Assert.Equal(7, decoded[1].LeaderLength);
        Assert.Equal(OricFileKind.Basic, decoded[1].Kind);
        Assert.Equal(0x0501, decoded[1].StartAddress);
    }

    [Fact]
    public void EncodeThenDecodeIsByteIdentical()
    {
        var image = TapCodec.Encode([Sample(), Sample([0xFF])]);
        Assert.Equal(image, TapCodec.Encode(TapCodec.Decode(image)));
    }

    [Fact]
    public void RejectsMissingLeader()
    {
        var ex = Assert.Throws<TapFormatException>(() => TapCodec.Decode([0x24, 0x00]));
        Assert.Contains("leader", ex.Message);
    }

    [Fact]
    public void RejectsMissingSyncByte()
    {
        Assert.Throws<TapFormatException>(() => TapCodec.Decode([0x16, 0x16, 0x00]));
    }

    [Fact]
    public void RejectsTruncatedHeader()
    {
        Assert.Throws<TapFormatException>(() => TapCodec.Decode([0x16, 0x24, 0x00, 0x00]));
    }

    [Fact]
    public void RejectsUnterminatedName()
    {
        var image = new List<byte> { 0x16, 0x24 };
        image.AddRange(new byte[9]);
        image.AddRange(System.Text.Encoding.ASCII.GetBytes("123456789012345678"));
        Assert.Throws<TapFormatException>(() => TapCodec.Decode(image.ToArray()));
    }

    [Fact]
    public void RejectsReversedAddressRange()
    {
        var bytes = TapCodec.Encode(Sample());
        bytes[8] = 0x05; // end below start
        bytes[9] = 0xFF;
        Assert.Throws<TapFormatException>(() => TapCodec.Decode(bytes));
    }

    [Fact]
    public void RejectsTruncatedData()
    {
        var bytes = TapCodec.Encode(Sample());
        Assert.Throws<TapFormatException>(() => TapCodec.Decode(bytes[..^1]));
    }

    [Fact]
    public void PreservesArrayMarker()
    {
        var file = TapFile.CreateExecutable("ARR", 0x0500, [1]);
        var image = TapCodec.Encode(file);
        image[5] = 0x40;

        var decoded = TapCodec.Decode(image);

        Assert.True(decoded[0].IsArray);
        Assert.Equal(0x40, decoded[0].ArrayMarker);
        Assert.Equal(image, TapCodec.Encode(decoded));
    }

    [Theory]
    [InlineData(17, true)]
    [InlineData(18, false)]
    public void EnforcesNameLengthLimit(int length, bool allowed)
    {
        var name = new string('A', length);
        if (allowed)
        {
            Assert.Equal(name, TapFile.CreateExecutable(name, 0x0600, [1]).Name);
        }
        else
        {
            Assert.Throws<ArgumentException>(() => TapFile.CreateExecutable(name, 0x0600, [1]));
        }
    }

    [Fact]
    public void RejectsEmptyData()
    {
        Assert.Throws<ArgumentException>(() => TapFile.CreateExecutable("X", 0x0600, []));
    }

    [Fact]
    public void RejectsDataOverrunningMemory()
    {
        Assert.Throws<ArgumentException>(() => TapFile.CreateExecutable("X", 0xFFFF, [1, 2]));
    }

    [Fact]
    public void RejectsEmptyTapeImage()
    {
        Assert.Throws<ArgumentException>(() => TapCodec.Encode(Array.Empty<TapFile>()));
    }

    [Fact]
    public void CatalogueListsEveryFile()
    {
        var text = TapCodec.Catalogue([Sample(), new TapFile("BAS", OricFileKind.Basic, false, 0x501, [0x0A])]);

        Assert.Contains("DEMO", text);
        Assert.Contains("BAS", text);
        Assert.Contains("AUTORUN", text);
        Assert.Contains("$0600-$0602", text);
    }

    [Fact]
    public void EndAddressTracksDataLength()
    {
        var file = TapFile.CreateExecutable("X", 0x1000, new byte[0x100]);
        Assert.Equal(0x10FF, file.EndAddress);
    }
}
