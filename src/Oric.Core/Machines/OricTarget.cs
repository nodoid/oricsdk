namespace Oric;

/// <summary>
/// One of the machines the toolchain can build for: the size and map of its RAM, what
/// it runs from ROM, the I/O it adds over the Oric-1, and the preprocessor symbols
/// that name it.
/// </summary>
/// <remarks>
/// All four machines share the 6502A, the HCS10017 ULA, the AY-3-8912 and the 40x28
/// text screen at $BB80, so those facts are defaults here rather than per-machine
/// values. What differs is how much RAM a program can reach, where the ROM lives and
/// which extra chips sit in page 3.
/// </remarks>
public sealed record OricTarget
{
    public required string Id { get; init; }

    /// <summary>Name used in messages and by <c>oric targets</c>.</summary>
    public required string Name { get; init; }

    /// <summary>One line describing the machine.</summary>
    public required string Description { get; init; }

    /// <summary>Release year; for prototypes, the year it was announced.</summary>
    public required int Year { get; init; }

    /// <summary>Total RAM fitted, in bytes.</summary>
    public required int RamSize { get; init; }

    /// <summary>Highest address that can hold program data without bank switching.</summary>
    public required ushort RamEnd { get; init; }

    public ushort ScreenAddress { get; init; } = 0xBB80;

    public ushort CharacterSetAddress { get; init; } = 0xB400;

    /// <summary>First address of the ROM window.</summary>
    public ushort RomStart { get; init; } = 0xC000;

    /// <summary>What the machine runs from ROM, in one line.</summary>
    public required string Rom { get; init; }

    /// <summary>Second 6522 VIA (Stratos and Telestrat) at $0320.</summary>
    public ushort? SecondVia { get; init; }

    /// <summary>6551 ACIA (Telestrat) at $031C.</summary>
    public ushort? Acia { get; init; }

    public bool HasDiskController { get; init; }

    /// <summary>True when $C000-$FFFF is an eight bank window rather than plain RAM.</summary>
    public bool HasBankedMemory { get; init; }

    /// <summary>How the machine differs from the others, including what is not modelled.</summary>
    public required string Notes { get; init; }

    /// <summary>Other spellings accepted by <see cref="TryParse"/>.</summary>
    public IReadOnlyList<string> Aliases { get; init; } = [];

    public int ScreenColumns => 40;

    public int ScreenRows => 28;

    public int ScreenSize => ScreenColumns * ScreenRows;

    /// <summary>
    /// The symbols injected into a source file: <c>ORIC_TARGET_ATMOS</c> and the short
    /// form <c>ATMOS</c>, so code can be chosen per machine with <c>#ifdef</c>.
    /// </summary>
    public IReadOnlyDictionary<string, string> PreprocessorDefines =>
        new Dictionary<string, string>(StringComparer.Ordinal)
        {
            [$"ORIC_TARGET_{Symbol}"] = "1",
            [Symbol] = "1",
        };

    private string Symbol => Normalize(Id).ToUpperInvariant();

    public static OricTarget Oric1 { get; } = new()
    {
        Id = "oric1",
        Name = "Oric-1",
        Description = "The original Oric, in its 48K form.",
        Year = 1983,
        RamSize = 48 * 1024,
        RamEnd = 0xBFFF,
        Rom = "16K BASIC 1.0 and the Oric operating system",
        Aliases = ["oric-1", "o1"],
        Notes =
            "$0000-$BFFF is RAM and $C000-$FFFF is ROM. The 16K board has no RAM " +
            "between $4000 and $BFFF and cannot take a disk interface, so the SDK " +
            "targets the 48K machine.",
    };

    public static OricTarget Atmos { get; } = new()
    {
        Id = "atmos",
        Name = "Oric Atmos",
        Description = "The Oric-1 with a real keyboard, BASIC 1.1 and the ROM overlay.",
        Year = 1984,
        RamSize = 48 * 1024,
        RamEnd = 0xBFFF,
        Rom = "16K BASIC 1.1 and the Oric operating system",
        Aliases = ["oric-atmos"],
        Notes =
            "Same map as the 48K Oric-1. A further 16K of RAM sits behind the ROM at " +
            "$C000-$FFFF and is only visible when ROMDIS is asserted, normally by a " +
            "disk interface.",
    };

    public static OricTarget Stratos { get; } = new()
    {
        Id = "stratos",
        Name = "Oric Stratos",
        Description = "The Atmos successor announced as the IQ164; prototypes only.",
        Year = 1985,
        RamSize = 64 * 1024,
        RamEnd = 0xFFFF,
        HasBankedMemory = true,
        SecondVia = 0x0320,
        HasDiskController = true,
        Rom = "cartridge ROM paged into $C000-$FFFF in eight 16K banks",
        Aliases = ["iq164", "stratos-iq164"],
        Notes =
            "64K of RAM, the top 16K being bank 0 of the paged window. It was shown at " +
            "the 1985 Frankfurt show but never sold; the Telestrat is its production " +
            "form. The built-in emulator models bank 0 and absent cartridge banks only.",
    };

    public static OricTarget Telestrat { get; } = new()
    {
        Id = "telestrat",
        Name = "Oric Telestrat",
        Description = "The French disk-based, telecommunications-oriented Oric.",
        Year = 1986,
        RamSize = 64 * 1024,
        RamEnd = 0xFFFF,
        HasBankedMemory = true,
        SecondVia = 0x0320,
        Acia = 0x031C,
        HasDiskController = true,
        Rom = "16K banks in cartridges: Telemon in bank 7, HyperBASIC in bank 6",
        Aliases = ["tele-strat"],
        Notes =
            "64K RAM; $C000-$FFFF is one of eight 16K banks, bank 0 being RAM and bank 7 " +
            "the Telemon ROM it boots from. It needs a cartridge to start, and Oric-1 / " +
            "Atmos software needs the Stratoric cartridge. Adds a second 6522 VIA at " +
            "$0320 and a 6551 ACIA at $031C.",
    };

    public static IReadOnlyList<OricTarget> All { get; } = [Oric1, Atmos, Stratos, Telestrat];

    public static OricTarget Default => Atmos;

    public static OricTarget Parse(string text)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(text);

        return TryParse(text, out var target)
            ? target
            : throw new ArgumentException(
                $"Unknown target '{text}'. Known targets: {string.Join(", ", All.Select(static target => target.Id))}.",
                nameof(text));
    }

    public static bool TryParse(string? text, out OricTarget target)
    {
        if (!string.IsNullOrWhiteSpace(text))
        {
            var wanted = Normalize(text);
            foreach (var candidate in All)
            {
                if (Normalize(candidate.Id) == wanted ||
                    candidate.Aliases.Any(alias => Normalize(alias) == wanted))
                {
                    target = candidate;
                    return true;
                }
            }
        }

        target = Default;
        return false;
    }

    private static string Normalize(string text) =>
        new(text.Where(char.IsAsciiLetterOrDigit).Select(char.ToLowerInvariant).ToArray());
}
