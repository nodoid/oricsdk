using Oric.Tap;

namespace Oric.Asm;

/// <summary>Options controlling assembly and linking of an Oric program.</summary>
public sealed class BuildOptions
{
    public static BuildOptions Default { get; } = new();

    /// <summary>Address the program is linked at. The classic OSDK default is $0600.</summary>
    public ushort LoadAddress { get; init; } = 0x0600;

    /// <summary>First address handed out by the <c>.zero</c> section, as OSDK does with $50.</summary>
    public ushort ZeroPageStart { get; init; } = 0x0050;

    /// <summary>Symbol called by the generated start-up stub.</summary>
    public string EntrySymbol { get; init; } = "main";

    /// <summary>
    /// When true (the default) a two instruction stub is emitted at the load address that
    /// calls <see cref="EntrySymbol"/> and returns to the ROM, matching OSDK's header.s.
    /// </summary>
    public bool LinkRuntime { get; init; } = true;

    public IReadOnlyList<string> IncludePaths { get; init; } = [];

    public IReadOnlyDictionary<string, string> Defines { get; init; } =
        new Dictionary<string, string>(StringComparer.Ordinal);

    /// <summary>The machine the program is built for; drives predefined symbols and the RAM check.</summary>
    public OricTarget Target { get; init; } = OricTarget.Default;

    public int MaxPasses { get; init; } = 8;
}

/// <summary>The outcome of a build: the linked image plus diagnostics and a symbol map.</summary>
public sealed class BuildResult
{
    public required bool Success { get; init; }

    public required IReadOnlyList<Diagnostic> Diagnostics { get; init; }

    public byte[] Image { get; init; } = [];

    public ushort LoadAddress { get; init; }

    public ushort EndAddress { get; init; }

    public ushort? EntryAddress { get; init; }

    /// <summary>Global symbols resolved in the final pass.</summary>
    public IReadOnlyDictionary<string, ushort> Symbols { get; init; } =
        new Dictionary<string, ushort>(StringComparer.Ordinal);

    public string Map { get; init; } = string.Empty;

    public int ByteCount => Image.Length;

    /// <summary>Builds a TAP file with this image, ready for an emulator or real hardware.</summary>
    public TapFile ToTapeFile(string name, bool autoRun = true)
    {
        if (!Success)
        {
            throw new InvalidOperationException("Cannot create a tape file from a failed build.");
        }

        return TapFile.CreateExecutable(SanitizeTapeName(name), LoadAddress, Image, autoRun);
    }

    /// <summary>Oric tape names are short ASCII identifiers; anything else is folded.</summary>
    public static string SanitizeTapeName(string name)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);

        var builder = new System.Text.StringBuilder(TapFile.MaxNameLength);
        foreach (var c in name)
        {
            var upper = char.ToUpperInvariant(c);
            if (char.IsAsciiLetterOrDigit(upper) || upper is '-' or '_' or '.')
            {
                builder.Append(upper);
            }
            else if (builder.Length > 0 && builder[^1] != '_')
            {
                builder.Append('_');
            }

            if (builder.Length == TapFile.MaxNameLength)
            {
                break;
            }
        }

        return builder.Length == 0 ? "PROGRAM" : builder.ToString();
    }
}
