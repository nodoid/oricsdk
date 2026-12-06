using System.Buffers.Binary;
using System.Text;

namespace Oric.Dsk;

/// <summary>
/// A legacy (ORICDISK) Oric disk image: a 256 byte header followed by every sector
/// of every track, each sector 256 bytes, side major.
/// </summary>
public sealed class DskImage
{
    public const string Signature = "ORICDISK";
    public const int HeaderSize = 256;
    public const int SectorSize = 256;
    public const int MaxTracks = 85;

    private readonly byte[] _sectors;

    public DskImage(int sides, int tracks, int sectorsPerTrack)
    {
        if (sides is < 1 or > 2)
        {
            throw new ArgumentOutOfRangeException(nameof(sides), "An Oric disk has one or two sides.");
        }

        if (tracks is < 1 or > MaxTracks)
        {
            throw new ArgumentOutOfRangeException(nameof(tracks), $"Track count must be between 1 and {MaxTracks}.");
        }

        if (sectorsPerTrack is < 1 or > 32)
        {
            throw new ArgumentOutOfRangeException(nameof(sectorsPerTrack), "Sector count must be between 1 and 32.");
        }

        Sides = sides;
        Tracks = tracks;
        SectorsPerTrack = sectorsPerTrack;
        _sectors = new byte[sides * tracks * sectorsPerTrack * SectorSize];
    }

    public int Sides { get; }

    public int Tracks { get; }

    public int SectorsPerTrack { get; }

    public int SectorCount => _sectors.Length / SectorSize;

    public byte[] ReadSector(int track, int sector, int side = 0)
    {
        var offset = Offset(track, sector, side);
        return _sectors.AsSpan(offset, SectorSize).ToArray();
    }

    public void WriteSector(int track, int sector, ReadOnlySpan<byte> data, int side = 0)
    {
        if (data.Length > SectorSize)
        {
            throw new ArgumentException($"A sector holds {SectorSize} bytes, got {data.Length}.", nameof(data));
        }

        var offset = Offset(track, sector, side);
        data.CopyTo(_sectors.AsSpan(offset, SectorSize));
    }

    public byte[] Encode()
    {
        var image = new byte[HeaderSize + _sectors.Length];
        Encoding.ASCII.GetBytes(Signature).CopyTo(image, 0);
        BinaryPrimitives.WriteInt32LittleEndian(image.AsSpan(8), Sides);
        BinaryPrimitives.WriteInt32LittleEndian(image.AsSpan(12), Tracks);
        BinaryPrimitives.WriteInt32LittleEndian(image.AsSpan(16), SectorsPerTrack);
        _sectors.CopyTo(image, HeaderSize);
        return image;
    }

    /// <summary>Parses a legacy Oric DSK image.</summary>
    /// <exception cref="DskFormatException">The image is not a valid ORICDISK file.</exception>
    public static DskImage Decode(ReadOnlySpan<byte> file)
    {
        if (file.Length < HeaderSize)
        {
            throw new DskFormatException("The file is shorter than the 256 byte DSK header.");
        }

        var magic = Encoding.ASCII.GetString(file[..8]);
        if (magic != Signature)
        {
            throw new DskFormatException(
                $"Unsupported disk image signature '{magic}'. Only the legacy ORICDISK format is supported.");
        }

        var sides = BinaryPrimitives.ReadInt32LittleEndian(file[8..]);
        var tracks = BinaryPrimitives.ReadInt32LittleEndian(file[12..]);
        var sectors = BinaryPrimitives.ReadInt32LittleEndian(file[16..]);

        if (sides is < 1 or > 2 || tracks is < 1 or > MaxTracks || sectors is < 1 or > 32)
        {
            throw new DskFormatException($"Invalid geometry: {sides} side(s), {tracks} track(s), {sectors} sector(s).");
        }

        var expected = HeaderSize + (sides * tracks * sectors * SectorSize);
        if (file.Length != expected)
        {
            throw new DskFormatException(
                $"The image declares {sides}x{tracks}x{sectors} (={expected} bytes) but the file is {file.Length} bytes.");
        }

        var image = new DskImage(sides, tracks, sectors);
        file[HeaderSize..].CopyTo(image._sectors);
        return image;
    }

    public string Describe() => $"{Sides} side(s), {Tracks} tracks, {SectorsPerTrack} sectors/track";

    private int Offset(int track, int sector, int side)
    {
        if (side < 0 || side >= Sides)
        {
            throw new ArgumentOutOfRangeException(nameof(side));
        }

        if (track < 0 || track >= Tracks)
        {
            throw new ArgumentOutOfRangeException(nameof(track), $"Track {track} is outside 0..{Tracks - 1}.");
        }

        if (sector < 1 || sector > SectorsPerTrack)
        {
            throw new ArgumentOutOfRangeException(nameof(sector), $"Sector {sector} is outside 1..{SectorsPerTrack}.");
        }

        return (((side * Tracks) + track) * SectorsPerTrack + (sector - 1)) * SectorSize;
    }
}

public sealed class DskFormatException(string message) : Exception(message);
