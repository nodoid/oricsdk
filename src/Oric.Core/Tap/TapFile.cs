namespace Oric.Tap;

/// <summary>
/// File kinds encoded in header byte 2 of an Oric tape header.
/// </summary>
public enum OricFileKind
{
    /// <summary>Tokenised BASIC program ($00).</summary>
    Basic = 0x00,

    /// <summary>Machine code or any other memory block ($80).</summary>
    MachineCode = 0x80,
}

/// <summary>
/// One file inside an Oric TAP tape image.
/// </summary>
/// <remarks>
/// The on-tape layout, which <see cref="TapCodec"/> implements, is:
/// <list type="number">
///   <item>one or more $16 leader bytes (OSDK writes 3),</item>
///   <item>a $24 sync byte,</item>
///   <item>a nine byte header,</item>
///   <item>a NUL terminated file name of at most 17 characters,</item>
///   <item>the data, whose length is <c>end - start + 1</c>.</item>
/// </list>
/// Header layout: byte 0 reserved, byte 1 reserved (or an array marker on the Atmos),
/// byte 2 the file kind, byte 3 $C7 when the file auto-runs and $00 otherwise,
/// bytes 4-5 the inclusive end address and bytes 6-7 the start address, both big endian.
/// </remarks>
public sealed class TapFile
{
    public const int MaxNameLength = 17;
    public const int HeaderLength = 9;
    public const byte LeaderByte = 0x16;
    public const byte SyncByte = 0x24;
    public const int DefaultLeaderLength = 3;

    public TapFile(string name, OricFileKind kind, bool autoRun, ushort startAddress, byte[] data, int leaderLength = DefaultLeaderLength)
    {
        ArgumentNullException.ThrowIfNull(name);
        ArgumentNullException.ThrowIfNull(data);
        Initialize(name, kind, autoRun, startAddress, data, leaderLength, 0);
    }

    private TapFile(string name, OricFileKind kind, bool autoRun, ushort startAddress, byte[] data, int leaderLength, byte reservedArrayMarker)
    {
        Initialize(name, kind, autoRun, startAddress, data, leaderLength, reservedArrayMarker);
    }

    private void Initialize(string name, OricFileKind kind, bool autoRun, ushort startAddress, byte[] data, int leaderLength, byte arrayMarker)
    {
        if (name.Length > MaxNameLength)
        {
            throw new ArgumentException($"Tape names are limited to {MaxNameLength} characters, got '{name}'.", nameof(name));
        }

        if (name.Contains('\0'))
        {
            throw new ArgumentException("Tape names cannot contain NUL characters.", nameof(name));
        }

        if (data.Length == 0)
        {
            throw new ArgumentException("A tape file must contain at least one byte.", nameof(data));
        }

        if (data.Length > 0x10000 - startAddress)
        {
            throw new ArgumentException(
                $"The file does not fit in memory: {data.Length} bytes from ${startAddress:X4} would overrun $FFFF.",
                nameof(data));
        }

        if (leaderLength < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(leaderLength));
        }

        Name = name;
        Kind = kind;
        AutoRun = autoRun;
        StartAddress = startAddress;
        Data = data;
        LeaderLength = leaderLength;
        ArrayMarker = arrayMarker;
    }

    public string Name { get; private set; } = string.Empty;

    public OricFileKind Kind { get; private set; }

    public bool AutoRun { get; private set; }

    public ushort StartAddress { get; private set; }

    /// <summary>Inclusive last address, as stored in the header.</summary>
    public ushort EndAddress => (ushort)(StartAddress + Data.Length - 1);

    public byte[] Data { get; private set; } = [];

    public int LeaderLength { get; private set; }

    /// <summary>Header byte 1. Non-zero marks an Atmos STORE array record.</summary>
    public byte ArrayMarker { get; private set; }

    public bool IsArray => ArrayMarker != 0;

    public string KindName => Kind == OricFileKind.Basic ? "BASIC" : "CODE";

    /// <summary>Creates a machine code file that auto-runs after loading.</summary>
    public static TapFile CreateExecutable(string name, ushort startAddress, byte[] data, bool autoRun = true) =>
        new(name, OricFileKind.MachineCode, autoRun, startAddress, data);

    internal static TapFile FromHeader(byte[] header, string name, byte[] data, int leaderLength) =>
        new(name, (OricFileKind)header[2], header[3] != 0, (ushort)((header[6] << 8) | header[7]), data, leaderLength, header[1]);

    /// <summary>Renders a <c>tapeinfo</c> style one-line summary.</summary>
    public string Describe() =>
        $"{Name,-17} {KindName,-5} ${StartAddress:X4}-${EndAddress:X4} {(AutoRun ? "AUTORUN" : "       ")} {Data.Length,6} bytes";

    public override string ToString() => Describe();
}
