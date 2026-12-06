using System.Text;
using Oric.Tap;

namespace Oric.Dsk;

/// <summary>One file to place on a Sedoric disk.</summary>
public sealed record SedoricFile
{
    public required string Name { get; init; }

    public OricFileKind Kind { get; init; } = OricFileKind.MachineCode;

    public bool AutoRun { get; init; }

    public ushort StartAddress { get; init; }

    public required byte[] Data { get; init; }

    public static SedoricFile FromTap(TapFile file) => new()
    {
        Name = file.Name,
        Kind = file.Kind,
        AutoRun = file.AutoRun,
        StartAddress = file.StartAddress,
        Data = file.Data,
    };
}

public sealed class SedoricOptions
{
    public string Label { get; init; } = "ORIC DISK";

    /// <summary>Sedoric INIST string, ASCII commands run at boot (max 60 bytes).</summary>
    public string InitString { get; init; } = string.Empty;

    /// <summary>Minimum track count; 21 is the smallest Sedoric disk.</summary>
    public int Tracks { get; init; } = 21;

    public int SectorsPerTrack { get; init; } = SedoricDisk.DefaultSectorsPerTrack;
}

/// <summary>A catalogue entry read back from a Sedoric directory.</summary>
public sealed record SedoricEntry(
    string Name,
    string Extension,
    int Track,
    int Sector,
    int SectorCount,
    bool Deleted)
{
    public int SizeInBytes => SectorCount * DskImage.SectorSize;
}

/// <summary>
/// Writes Sedoric (Stratsed) formatted disks. The layout follows the OSDK
/// <c>tap2dsk</c> tool: system sector and VTOC bitmap on track 20, directory
/// entries starting at track 20 sector 4, and a descriptor sector per file.
/// </summary>
/// <remarks>
/// The disk contains no DOS: it is a Sedoric slave disk, so boot it from a Master
/// disk in drive A (or write the file with a BASIC loader for tape use). The
/// INIST string is executed by Sedoric at boot, which is how auto-run works.
/// </remarks>
public static class SedoricDisk
{
    public const int DirectoryTrack = 20;
    public const int DefaultSectorsPerTrack = 17;
    public const int MinTracks = 21;
    public const int MaxTracks = 80;
    public const int EntriesPerDirectorySector = 15;
    public const int DirectoryEntriesOffset = 0x10;
    public const int MaxLabelLength = 21;
    public const int MaxInitLength = 60;

    private const byte StatusValid = 0x40;

    public static DskImage Create(IReadOnlyList<SedoricFile> files, SedoricOptions options)
    {
        ArgumentNullException.ThrowIfNull(files);
        ArgumentNullException.ThrowIfNull(options);

        var sectorsPerTrack = options.SectorsPerTrack;
        if (sectorsPerTrack is < 16 or > 19)
        {
            throw new SedoricException("Sedoric disks use between 16 and 19 sectors per track.");
        }

        if (Encoding.ASCII.GetByteCount(options.Label) > MaxLabelLength)
        {
            throw new SedoricException($"The disk label is limited to {MaxLabelLength} characters.");
        }

        if (Encoding.ASCII.GetByteCount(options.InitString) > MaxInitLength)
        {
            throw new SedoricException($"The init string is limited to {MaxInitLength} characters.");
        }

        if (files.Count > 255)
        {
            throw new SedoricException("Sedoric cannot store more than 255 files.");
        }

        var plans = files.Select(static file => new FilePlan(file)).ToList();
        var directorySectors = 1 + ((files.Count - 1) / EntriesPerDirectorySector);
        var requiredSectors = 3 + directorySectors + plans.Sum(static p => p.DescriptorSectors + p.DataSectors);
        var tracks = Math.Max(options.Tracks, MinTracks);
        tracks = Math.Max(tracks, CeilDiv(requiredSectors, sectorsPerTrack));

        if (tracks > MaxTracks)
        {
            throw new SedoricException(
                $"The files need {requiredSectors} sectors, which does not fit in {MaxTracks} tracks ({MaxTracks * sectorsPerTrack} sectors).");
        }

        var image = new DskImage(1, tracks, sectorsPerTrack);
        var allocator = new SectorAllocator(tracks, sectorsPerTrack);

        // Track 20 holds the system sector, the VTOC and the first directory sector.
        allocator.Reserve(DirectoryTrack, 1);
        allocator.Reserve(DirectoryTrack, 2);
        allocator.Reserve(DirectoryTrack, 4);

        WriteSystemSector(image, options);

        var directory = new byte[DskImage.SectorSize];
        var directoryTrack = DirectoryTrack;
        var directorySector = 4;
        var directoryOffset = DirectoryEntriesOffset;
        var directorySectorCount = 1;

        foreach (var plan in plans)
        {
            var file = plan.File;
            var dataSectors = plan.DataSectors;

            var (descriptorTrack, descriptorSector) = allocator.Take();

            var descriptor = new byte[DskImage.SectorSize];
            descriptor[2] = 0xFF;
            descriptor[3] = (byte)((file.Kind == OricFileKind.MachineCode ? 0x40 : 0x80) + (file.AutoRun ? 1 : 0));

            var start = file.StartAddress;
            var end = (ushort)(start + file.Data.Length - 1);
            descriptor[4] = (byte)(start & 0xFF);
            descriptor[5] = (byte)(start >> 8);
            descriptor[6] = (byte)(end & 0xFF);
            descriptor[7] = (byte)(end >> 8);

            if (file.AutoRun)
            {
                descriptor[8] = descriptor[4];
                descriptor[9] = descriptor[5];
            }

            descriptor[10] = (byte)(dataSectors & 0xFF);
            descriptor[11] = (byte)(dataSectors >> 8);

            var descriptorOffset = 0x0C;

            for (var index = 0; index < dataSectors; index++)
            {
                var (track, sector) = allocator.Take();
                var chunk = file.Data.AsSpan(index * DskImage.SectorSize, Math.Min(DskImage.SectorSize, file.Data.Length - (index * DskImage.SectorSize)));
                image.WriteSector(track, sector, chunk);

                if (descriptorOffset >= DskImage.SectorSize)
                {
                    var (nextTrack, nextSector) = allocator.Take();
                    descriptor[0] = (byte)nextTrack;
                    descriptor[1] = (byte)nextSector;
                    image.WriteSector(descriptorTrack, descriptorSector, descriptor);

                    descriptorTrack = nextTrack;
                    descriptorSector = nextSector;
                    descriptor = new byte[DskImage.SectorSize];
                    descriptorOffset = 0x02;
                }

                descriptor[descriptorOffset++] = (byte)track;
                descriptor[descriptorOffset++] = (byte)sector;
            }

            image.WriteSector(descriptorTrack, descriptorSector, descriptor);

            if (directoryOffset >= DskImage.SectorSize)
            {
                var (nextTrack, nextSector) = allocator.Take();
                directory[0] = (byte)nextTrack;
                directory[1] = (byte)nextSector;
                image.WriteSector(directoryTrack, directorySector, directory);

                directoryTrack = nextTrack;
                directorySector = nextSector;
                directory = new byte[DskImage.SectorSize];
                directoryOffset = DirectoryEntriesOffset;
                directorySectorCount++;
            }

            WriteDirectoryEntry(
                directory.AsSpan(directoryOffset, 16),
                file,
                descriptorTrack,
                descriptorSector,
                dataSectors + plan.DescriptorSectors);

            directoryOffset += 16;
        }

        directory[2] = (byte)directoryOffset;
        image.WriteSector(directoryTrack, directorySector, directory);

        WriteBitmap(image, allocator, tracks, sectorsPerTrack, directorySectorCount, files.Count);
        return image;
    }

    public static DskImage Create(IEnumerable<TapFile> tapes, SedoricOptions options) =>
        Create(tapes.Select(SedoricFile.FromTap).ToList(), options);

    /// <summary>Reads the Sedoric catalogue, following the directory chain.</summary>
    public static List<SedoricEntry> ReadDirectory(DskImage image)
    {
        ArgumentNullException.ThrowIfNull(image);
        if (image.Tracks <= DirectoryTrack)
        {
            throw new SedoricException($"The image has {image.Tracks} tracks; a Sedoric disk needs at least {MinTracks}.");
        }

        var entries = new List<SedoricEntry>();
        var sector = image.ReadSector(DirectoryTrack, 4);
        var visited = 0;

        while (true)
        {
            entries.AddRange(ReadSectorEntries(sector));

            var nextTrack = sector[0];
            var nextSector = sector[1];
            if (nextTrack == 0 && nextSector == 0)
            {
                break;
            }

            if (++visited > 32)
            {
                throw new SedoricException("The directory chain is too long; the image looks corrupt.");
            }

            sector = image.ReadSector(nextTrack, nextSector);
        }

        return entries;
    }

    private static IEnumerable<SedoricEntry> ReadSectorEntries(byte[] sector)
    {
        for (var offset = DirectoryEntriesOffset; offset + 16 <= DskImage.SectorSize; offset += 16)
        {
            var status = sector[offset + 15];
            var name = Encoding.ASCII.GetString(sector, offset, 9).TrimEnd('\0', ' ');
            var extension = Encoding.ASCII.GetString(sector, offset + 9, 3).TrimEnd('\0', ' ');

            // Unused slots are zero filled, so an empty name ends the catalogue.
            if (name.Length == 0)
            {
                yield break;
            }

            yield return new SedoricEntry(
                name,
                extension,
                sector[offset + 12],
                sector[offset + 13],
                sector[offset + 14],
                (status & 0xC0) != StatusValid);
        }
    }

    private static void WriteSystemSector(DskImage image, SedoricOptions options)
    {
        var sector = new byte[DskImage.SectorSize];
        sector[0] = 0xD0;
        sector[1] = 0xD0;
        sector[2] = 0xD0;
        sector[3] = 0xD0;
        sector[4] = 0;
        sector[5] = 100;
        sector[6] = 0;
        sector[7] = 10;
        sector[8] = 0;

        WriteAscii(sector.AsSpan(9, MaxLabelLength), options.Label);
        WriteAscii(sector.AsSpan(0x1E, MaxInitLength), options.InitString);

        image.WriteSector(DirectoryTrack, 1, sector);
    }

    private static void WriteBitmap(
        DskImage image,
        SectorAllocator allocator,
        int tracks,
        int sectorsPerTrack,
        int directorySectors,
        int fileCount)
    {
        var bitmap = new byte[DskImage.SectorSize];
        bitmap[0] = 0xFF;

        var free = (tracks * sectorsPerTrack) - allocator.UsedCount;
        bitmap[2] = (byte)(free & 0xFF);
        bitmap[3] = (byte)(free >> 8);
        bitmap[4] = (byte)(fileCount & 0xFF);
        bitmap[5] = (byte)(fileCount >> 8);
        bitmap[6] = (byte)tracks;
        bitmap[7] = (byte)sectorsPerTrack;
        bitmap[8] = (byte)directorySectors;
        bitmap[9] = (byte)tracks;
        bitmap[10] = 0;

        allocator.CopyBitmap(bitmap.AsSpan(0x10));
        image.WriteSector(DirectoryTrack, 2, bitmap);
    }

    private static void WriteDirectoryEntry(
        Span<byte> entry,
        SedoricFile file,
        int track,
        int sector,
        int sectorCount)
    {
        entry.Clear();

        var name = SanitiseName(file.Name);
        Encoding.ASCII.GetBytes(name).CopyTo(entry);
        for (var i = name.Length; i < 9; i++)
        {
            entry[i] = (byte)' ';
        }

        var extension = file.AutoRun ? "COM" : file.Kind == OricFileKind.MachineCode ? "BIN" : "BAS";
        Encoding.ASCII.GetBytes(extension).CopyTo(entry[9..]);

        entry[12] = (byte)track;
        entry[13] = (byte)sector;
        entry[14] = (byte)Math.Min(sectorCount, 0xFF);
        entry[15] = StatusValid;
    }

    private static string SanitiseName(string name)
    {
        var builder = new StringBuilder(9);
        foreach (var c in name.ToUpperInvariant())
        {
            if (char.IsAsciiLetterOrDigit(c))
            {
                builder.Append(c);
            }

            if (builder.Length == 9)
            {
                break;
            }
        }

        return builder.Length == 0 ? "NONAME" : builder.ToString();
    }

    private static void WriteAscii(Span<byte> destination, string value)
    {
        foreach (var c in value)
        {
            destination[0] = (byte)c;
            destination = destination[1..];
            if (destination.Length == 0)
            {
                return;
            }
        }
    }

    private static int CeilDiv(int value, int divisor) => (value + divisor - 1) / divisor;

    private sealed class FilePlan
    {
        public FilePlan(SedoricFile file)
        {
            File = file;
            DataSectors = Math.Max(1, CeilDiv(file.Data.Length, DskImage.SectorSize));
            DescriptorSectors = 1 + (DataSectors >= (DskImage.SectorSize - 0x0C) / 2 ? 1 : 0);
        }

        public SedoricFile File { get; }

        public int DataSectors { get; }

        public int DescriptorSectors { get; }
    }

    private sealed class SectorAllocator
    {
        private readonly int _sectorsPerTrack;
        private readonly bool[] _free;

        public SectorAllocator(int tracks, int sectorsPerTrack)
        {
            _sectorsPerTrack = sectorsPerTrack;
            _free = new bool[tracks * sectorsPerTrack];
            Array.Fill(_free, true);
        }

        public int UsedCount { get; private set; }

        public void Reserve(int track, int sector)
        {
            var linear = (track * _sectorsPerTrack) + (sector - 1);
            if (linear < 0 || linear >= _free.Length)
            {
                throw new SedoricException($"Sector {track}/{sector} is outside the disk.");
            }

            if (_free[linear])
            {
                _free[linear] = false;
                UsedCount++;
            }
        }

        public (int Track, int Sector) Take()
        {
            for (var linear = 0; linear < _free.Length; linear++)
            {
                if (!_free[linear])
                {
                    continue;
                }

                _free[linear] = false;
                UsedCount++;
                return (linear / _sectorsPerTrack, (linear % _sectorsPerTrack) + 1);
            }

            throw new SedoricException("The disk is full.");
        }

        public void CopyBitmap(Span<byte> destination)
        {
            destination.Fill(0xFF);

            // Bit set = free, matching the VTOC in the OSDK tap2dsk tool.
            for (var linear = 0; linear < _free.Length && (linear / 8) < destination.Length; linear++)
            {
                if (!_free[linear])
                {
                    destination[linear / 8] &= (byte)~(1 << (linear % 8));
                }
            }
        }
    }
}

public sealed class SedoricException(string message) : Exception(message);
