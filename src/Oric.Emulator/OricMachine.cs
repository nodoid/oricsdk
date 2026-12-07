using Oric.Tap;

namespace Oric.Emulator;

/// <summary>
/// A ROM-free Oric machine: the 6502, the 6522 VIA with the AY-3-8912 column latch
/// (the documented keyboard scan) and the 40x28 text screen at $BB80. Programs are
/// loaded straight into RAM, so no copyrighted ROM is needed to run them.
/// </summary>
/// <remarks>
/// <see cref="Target"/> decides how much RAM accepts writes and what sits in the paged
/// window at $C000-$FFFF. ROMs are not present, so the window reads as zero (which the
/// CPU treats as BRK), and the Stratos/Telestrat banks are modelled only as bank 0
/// (internal RAM) or an absent cartridge. Their extra chips answer just enough for
/// polling code not to hang.
/// </remarks>
public sealed class OricMachine : IBus
{
    public const ushort TextScreen = 0xBB80;
    public const int ScreenWidth = 40;
    public const int ScreenHeight = 28;
    public const int ScreenSize = ScreenWidth * ScreenHeight;

    private readonly byte[] _ram = new byte[0x10000];
    private readonly byte[] _psg = new byte[16];
    private readonly bool[,] _keys = new bool[8, 8];

    private byte _bank = 7;
    private byte _orb;
    private byte _ora;
    private byte _ddra = 0x00;
    private byte _ddrb = 0x00;
    private byte _pcr;
    private int _psgRegister;

    public OricMachine(OricTarget? target = null)
    {
        Target = target ?? OricTarget.Default;
        _psg[14] = 0xFF;
        Cpu = new Cpu6502(this);
    }

    public Cpu6502 Cpu { get; }

    /// <summary>The machine this instance models.</summary>
    public OricTarget Target { get; }

    /// <summary>AY-3-8912 register 14, the active-low keyboard column latch.</summary>
    public byte KeyboardColumn => _psg[14];

    public byte Read(ushort address)
    {
        switch (address)
        {
            case 0x0300:
                {
                    var pressed = ColumnSelected() && AnyKeyInRow(_orb & 0x07);
                    return (byte)((_orb & 0xF7) | (pressed ? 0x08 : 0x00));
                }

            case 0x0301:
            case 0x030F:
                return _ora;

            case 0x0302:
                return _ddrb;

            case 0x0303:
                return _ddra;

            case 0x030C:
                return _pcr;

            case 0x030D:
            case 0x030E:
                return 0x00;

            case 0x031C when Target.Acia is not null:
                return 0x00;

            case 0x031D when Target.Acia is not null:
                // Transmit register empty; nothing has been received.
                return 0x10;

            case 0x031E or 0x031F when Target.Acia is not null:
                return 0x00;

            case 0x0320 or 0x0322 or 0x0323 when Target.SecondVia is not null:
                return 0x00;

            case 0x0321 when Target.SecondVia is not null:
                // VIA 2 port A: PA0-PA2 select the 16K bank at $C000.
                return _bank;

            default:
                if (Target.HasBankedMemory && address >= Target.RomStart)
                {
                    // Bank 0 is the top of internal RAM; no cartridge ROM is loaded.
                    return _bank == 0 ? _ram[address] : (byte)0x00;
                }

                return _ram[address];
        }
    }

    public void Write(ushort address, byte value)
    {
        switch (address)
        {
            case 0x0300:
                _orb = value;
                return;

            case 0x0301:
            case 0x030F:
                // Port A without handshake ($030F) is what the ROM's keyboard code uses.
                // The AY latches this byte when BDIR is pulsed, which is a PCR write.
                _ora = value;
                return;

            case 0x0302:
                _ddrb = value;
                return;

            case 0x0303:
                _ddra = value;
                return;

            case 0x030B:
                return;

            case 0x030C:
                _pcr = value;
                if (PsgAddress())
                {
                    _psgRegister = _ora & 0x0F;
                }
                else if (PsgWrite())
                {
                    _psg[_psgRegister & 0x0F] = _ora;
                }

                return;

            case 0x030D:
            case 0x030E:
                return;

            case 0x031C when Target.Acia is not null:
                return;

            case 0x0320 or 0x0322 or 0x0323 when Target.SecondVia is not null:
                return;

            case 0x0321 when Target.SecondVia is not null:
                _bank = (byte)(value & 0x07);
                return;

            default:
                if (Target.HasBankedMemory && address >= Target.RomStart)
                {
                    if (_bank == 0)
                    {
                        _ram[address] = value;
                    }

                    return;
                }

                if (address <= Target.RamEnd)
                {
                    _ram[address] = value;
                }

                return;
        }
    }

    public void PressKey(int row, int column, bool down = true)
    {
        if (row is >= 0 and < 8 && column is >= 0 and < 8)
        {
            _keys[row, column] = down;
        }
    }

    public void ReleaseAllKeys()
    {
        Array.Clear(_keys);
    }

    public void Load(ushort address, ReadOnlySpan<byte> data) =>
        data.CopyTo(_ram.AsSpan(address));

    /// <summary>Fills the text screen with spaces.</summary>
    public void ClearScreen() => _ram.AsSpan(TextScreen, ScreenSize).Fill(0x20);

    public void ClearScreen(byte character) => _ram.AsSpan(TextScreen, ScreenSize).Fill(character);

    public char[] GetScreen()
    {
        var screen = new char[ScreenSize];
        for (var i = 0; i < ScreenSize; i++)
        {
            var value = _ram[TextScreen + i];
            screen[i] = value is >= 32 and < 127 ? (char)value : ' ';
        }

        return screen;
    }

    public string GetScreenText()
    {
        var screen = GetScreen();
        var builder = new System.Text.StringBuilder(ScreenSize + ScreenHeight);
        for (var row = 0; row < ScreenHeight; row++)
        {
            builder.Append(screen, row * ScreenWidth, ScreenWidth).Append('\n');
        }

        return builder.ToString();
    }

    /// <summary>Runs a fixed number of instructions, or until the CPU faults.</summary>
    public void Run(int instructions)
    {
        for (var i = 0; i < instructions && Cpu.Fault is null; i++)
        {
            Cpu.Step();
        }
    }

    public static OricMachine FromTape(TapFile file, OricTarget? target = null)
    {
        var machine = new OricMachine(target);
        machine.Load(file.StartAddress, file.Data);

        // The SDK's four byte runtime stub is JSR entry / RTS. Put a halt address on
        // the stack so a returning main() stops instead of wandering through RAM.
        machine.Cpu.Reset(file.StartAddress);
        machine.Cpu.Push(0xFF);
        machine.Cpu.Push(0xFD); // RTS pops $FFFD and jumps to $FFFE, which is BRK.
        return machine;
    }

    private bool ColumnSelected() => _psg[14] != 0xFF;

    private bool AnyKeyInRow(int row)
    {
        for (var column = 0; column < 8; column++)
        {
            if (((_psg[14] >> column) & 1) == 0 && _keys[row, column])
            {
                return true;
            }
        }

        return false;
    }

    private bool PsgAddress() => ManualLevel((_pcr >> 4) & 0x0F) == true && ManualLevel(_pcr & 0x0F) == true;

    private bool PsgWrite() => ManualLevel((_pcr >> 4) & 0x0F) == true && ManualLevel(_pcr & 0x0F) == false;

    private static bool? ManualLevel(int field) => ((field >> 1) & 0x07) switch
    {
        6 => false,
        7 => true,
        _ => null,
    };
}
