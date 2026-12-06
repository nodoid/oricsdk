using Oric.Dsk;

namespace Oric.Core.Tests;

/// <summary>
/// A deliberately tiny 6502 interpreter covering exactly the instructions the boot
/// loader uses, plus a WD1793 model. It lets the loader be executed in a test instead
/// of merely inspected, and it fails loudly on any opcode it does not understand.
/// </summary>
internal sealed class Mini6502
{
    private readonly DskImage? _disk;
    private byte[] _sector = new byte[DskImage.SectorSize];
    private int _sectorIndex = DskImage.SectorSize;

    public Mini6502(DskImage? disk = null)
    {
        _disk = disk;
    }

    public byte[] Memory { get; } = new byte[0x10000];

    public ushort PC { get; set; }

    public byte A { get; private set; }

    public byte X { get; private set; }

    public byte Y { get; private set; }

    public byte SP { get; private set; } = 0xFF;

    public bool Zero { get; private set; }

    public bool Negative { get; private set; }

    public void RunUntil(ushort address, int limit = 1_000_000)
    {
        for (var step = 0; step < limit; step++)
        {
            if (PC == address)
            {
                return;
            }

            Step();
        }

        throw new InvalidOperationException($"PC never reached ${address:X4}; it stopped at ${PC:X4}.");
    }

    public void Step()
    {
        var opcodeAddress = PC;
        var opcode = Fetch();

        switch (opcode)
        {
            case 0x78: // SEI
            case 0xEA: // NOP
            case 0x18: // CLC
            case 0x38: // SEC
                break;

            case 0xA9: SetA(Fetch()); break;
            case 0xA5: SetA(Read(Next())); break;
            case 0xAD: SetA(Read(NextWord())); break;
            case 0xB1: SetA(Read((ushort)(Word(Fetch()) + Y))); break;

            case 0x8A: SetA(X); break;
            case 0xAA: SetX(A); break;
            case 0x98: SetA(Y); break;
            case 0xA8: SetY(A); break;

            case 0x85: Write(Next(), A); break;
            case 0x8D: Write(NextWord(), A); break;
            case 0x91: Write((ushort)(Word(Fetch()) + Y), A); break;

            case 0xA2: SetX(Fetch()); break;
            case 0xA0: SetY(Fetch()); break;

            case 0xC8: SetY((byte)(Y + 1)); break;
            case 0x88: SetY((byte)(Y - 1)); break;
            case 0xE8: SetX((byte)(X + 1)); break;
            case 0xCA: SetX((byte)(X - 1)); break;

            case 0xD0: Branch(take: !Zero); break;
            case 0xF0: Branch(take: Zero); break;
            case 0x30: Branch(take: Negative); break;
            case 0x10: Branch(take: !Negative); break;

            case 0x29: SetA((byte)(A & Fetch())); break;
            case 0x09: SetA((byte)(A | Fetch())); break;
            case 0x49: SetA((byte)(A ^ Fetch())); break;

            case 0xC9: Compare(A, Fetch()); break;
            case 0xE0: Compare(X, Fetch()); break;
            case 0xC0: Compare(Y, Fetch()); break;

            case 0xE6:
                {
                    var address = Next();
                    var value = (byte)(Read(address) + 1);
                    Write(address, value);
                    SetFlags(value);
                    break;
                }

            case 0xC6:
                {
                    var address = Next();
                    var value = (byte)(Read(address) - 1);
                    Write(address, value);
                    SetFlags(value);
                    break;
                }

            case 0x4C: PC = NextWord(); break;

            case 0x20:
                {
                    var target = NextWord();
                    Push((byte)(PC >> 8));
                    Push((byte)PC);
                    PC = target;
                    break;
                }

            case 0x60:
                {
                    var low = Pop();
                    var high = Pop();
                    PC = (ushort)((((high << 8) | low) + 1) & 0xFFFF);
                    break;
                }

            case 0x48: Push(A); break;
            case 0x68: SetA(Pop()); break;

            default:
                throw new InvalidOperationException($"Unsupported opcode ${opcode:X2} at ${opcodeAddress:X4}.");
        }
    }

    public byte Read(ushort address) => address switch
    {
        0x0310 => 0x00,
        0x0313 => ReadData(),
        0x0318 => (byte)(_sectorIndex < DskImage.SectorSize ? 0x00 : 0x80),
        _ => Memory[address],
    };

    public void Write(ushort address, byte value)
    {
        switch (address)
        {
            case 0x0310 when value == 0x80:
                LoadSector(Memory[0x0311], Memory[0x0312]);
                return;

            case 0x0310:
            case 0x0313:
            case 0x0318:
                return;

            default:
                Memory[address] = value;
                return;
        }
    }

    private void LoadSector(byte track, byte sector)
    {
        if (_disk is null)
        {
            throw new InvalidOperationException("The emulated machine has no disk.");
        }

        _sector = _disk.ReadSector(track, sector);
        _sectorIndex = 0;
    }

    private byte ReadData()
    {
        var value = _sectorIndex < _sector.Length ? _sector[_sectorIndex] : (byte)0xFF;
        _sectorIndex++;
        return value;
    }

    private byte Fetch() => Memory[PC++];

    private ushort NextWord()
    {
        var low = Fetch();
        var high = Fetch();
        return (ushort)((high << 8) | low);
    }

    private byte Next() => Fetch();

    private ushort Word(byte zeroPage) =>
        (ushort)(Memory[zeroPage] | (Memory[(byte)(zeroPage + 1)] << 8));

    private void Branch(bool take)
    {
        var offset = (sbyte)Fetch();
        if (take)
        {
            PC = (ushort)((PC + offset) & 0xFFFF);
        }
    }

    private void Compare(byte register, byte value)
    {
        SetFlags((byte)(register - value));
        Zero = register == value;
        Negative = ((register - value) & 0x80) != 0;
    }

    private void SetA(byte value) => SetFlags(A = value);

    private void SetX(byte value) => SetFlags(X = value);

    private void SetY(byte value) => SetFlags(Y = value);

    private void SetFlags(byte value)
    {
        Zero = value == 0;
        Negative = (value & 0x80) != 0;
    }

    private void Push(byte value) => Memory[0x0100 + SP--] = value;

    private byte Pop() => Memory[0x0100 + ++SP];
}
