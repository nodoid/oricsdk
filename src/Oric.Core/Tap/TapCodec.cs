using System.Text;

namespace Oric.Tap;

/// <summary>
/// Reads and writes Oric TAP tape images.
/// </summary>
public static class TapCodec
{
    /// <summary>Serialises one or more files into a TAP image.</summary>
    public static byte[] Encode(IEnumerable<TapFile> files)
    {
        ArgumentNullException.ThrowIfNull(files);

        var list = files.ToList();
        if (list.Count == 0)
        {
            throw new ArgumentException("At least one tape file is required.", nameof(files));
        }

        var total = list.Sum(static f => f.LeaderLength + 1 + TapFile.HeaderLength + Encoding.ASCII.GetByteCount(f.Name) + 1 + f.Data.Length);
        var image = new byte[total];
        var offset = 0;

        foreach (var file in list)
        {
            for (var i = 0; i < file.LeaderLength; i++)
            {
                image[offset++] = TapFile.LeaderByte;
            }

            image[offset++] = TapFile.SyncByte;
            offset += WriteHeader(image.AsSpan(offset), file);

            foreach (var c in file.Name)
            {
                image[offset++] = c > 0x7F ? (byte)'?' : (byte)c;
            }

            image[offset++] = 0;
            file.Data.CopyTo(image, offset);
            offset += file.Data.Length;
        }

        return image;
    }

    public static byte[] Encode(TapFile file) => Encode([file]);

    /// <summary>Parses every concatenated file in a TAP image.</summary>
    /// <exception cref="TapFormatException">The image is malformed.</exception>
    public static List<TapFile> Decode(ReadOnlySpan<byte> image)
    {
        var files = new List<TapFile>();
        var position = 0;

        while (position < image.Length)
        {
            var fileStart = position;
            while (position < image.Length && image[position] == TapFile.LeaderByte)
            {
                position++;
            }

            var leaderLength = position - fileStart;
            if (leaderLength == 0)
            {
                throw new TapFormatException($"Expected a ${TapFile.LeaderByte:X2} leader at offset {position}.", position);
            }

            if (position >= image.Length || image[position] != TapFile.SyncByte)
            {
                throw new TapFormatException($"Expected the ${TapFile.SyncByte:X2} sync byte at offset {position}.", position);
            }

            position++;

            if (image.Length - position < TapFile.HeaderLength)
            {
                throw new TapFormatException($"Truncated tape header at offset {position}.", position);
            }

            var header = image.Slice(position, TapFile.HeaderLength).ToArray();
            position += TapFile.HeaderLength;

            var nameStart = position;
            var nameEnd = -1;
            var limit = Math.Min(image.Length, position + TapFile.MaxNameLength + 1);
            for (var i = position; i < limit; i++)
            {
                if (image[i] == 0)
                {
                    nameEnd = i;
                    break;
                }
            }

            if (nameEnd < 0)
            {
                throw new TapFormatException($"Unterminated file name at offset {nameStart}.", nameStart);
            }

            var name = Encoding.ASCII.GetString(image[nameStart..nameEnd]);
            position = nameEnd + 1;

            var start = (ushort)((header[6] << 8) | header[7]);
            var end = (ushort)((header[4] << 8) | header[5]);

            if (end < start)
            {
                throw new TapFormatException(
                    $"File '{name}' has a reversed address range (${start:X4}-${end:X4}).",
                    fileStart);
            }

            var length = end - start + 1;
            if (image.Length - position < length)
            {
                throw new TapFormatException(
                    $"File '{name}' declares {length} bytes but only {image.Length - position} remain.",
                    position);
            }

            var data = image.Slice(position, length).ToArray();
            position += length;
            files.Add(TapFile.FromHeader(header, name, data, leaderLength));
        }

        if (files.Count == 0)
        {
            throw new TapFormatException("The tape image contains no files.", 0);
        }

        return files;
    }

    /// <summary>Formats a tape catalogue the way the classic OSDK tools do.</summary>
    public static string Catalogue(IEnumerable<TapFile> files)
    {
        var builder = new StringBuilder();
        builder.AppendLine("Name              Type  Range           Flags        Size");
        builder.AppendLine("------------------------------------------------------------------");
        foreach (var file in files)
        {
            builder.AppendLine(file.Describe());
        }

        return builder.ToString().TrimEnd('\r', '\n');
    }

    private static int WriteHeader(Span<byte> destination, TapFile file)
    {
        destination[0] = 0;
        destination[1] = file.ArrayMarker;
        destination[2] = (byte)file.Kind;
        destination[3] = file.AutoRun ? (byte)0xC7 : (byte)0x00;
        var end = file.EndAddress;
        destination[4] = (byte)(end >> 8);
        destination[5] = (byte)(end & 0xFF);
        destination[6] = (byte)(file.StartAddress >> 8);
        destination[7] = (byte)(file.StartAddress & 0xFF);
        destination[8] = 0;
        return TapFile.HeaderLength;
    }
}

public sealed class TapFormatException(string message, int offset) : Exception($"{message} (tape offset ${offset:X4})")
{
    public int Offset { get; } = offset;
}
