namespace Oric.Emulator;

/// <summary>A 16 bit address bus the CPU can read and write.</summary>
public interface IBus
{
    byte Read(ushort address);

    void Write(ushort address, byte value);
}

/// <summary>
/// A complete NMOS 6502 interpreter (all official opcodes, including decimal mode
/// ADC/SBC). It executes one instruction at a time so a machine can pace it and
/// inspect the bus between instructions.
/// </summary>
public sealed class Cpu6502
{
    private readonly IBus _bus;

    public Cpu6502(IBus bus)
    {
        _bus = bus;
        SP = 0xFD;
    }

    public byte A;
    public byte X;
    public byte Y;
    public ushort PC;
    public byte SP;
    public bool C;
    public bool Z;
    public bool I;
    public bool D;
    public bool V;
    public bool N;

    public long Instructions { get; private set; }

    /// <summary>Set when the CPU executes an illegal opcode; the machine stops.</summary>
    public string? Fault { get; private set; }

    public void Reset(ushort pc)
    {
        PC = pc;
        I = true;
        SP = 0xFD;
        Fault = null;
    }

    public void Push(byte value) => _bus.Write((ushort)(0x0100 + SP--), value);

    public byte Pop() => _bus.Read((ushort)(0x0100 + ++SP));

    public byte Peek(ushort address) => _bus.Read(address);

    public void Step()
    {
        if (Fault is not null)
        {
            return;
        }

        Instructions++;
        var opcode = Fetch();

        switch (opcode)
        {
            // Loads and stores
            case 0xA9: Lda(Fetch()); break;
            case 0xA5: Lda(_bus.Read(Fetch())); break;
            case 0xB5: Lda(_bus.Read((byte)(Fetch() + X))); break;
            case 0xAD: Lda(_bus.Read(FetchWord())); break;
            case 0xBD: Lda(_bus.Read((ushort)(FetchWord() + X))); break;
            case 0xB9: Lda(_bus.Read((ushort)(FetchWord() + Y))); break;
            case 0xA1: Lda(_bus.Read(IndirectX())); break;
            case 0xB1: Lda(_bus.Read(IndirectY())); break;

            case 0xA2: Ldx(Fetch()); break;
            case 0xA6: Ldx(_bus.Read(Fetch())); break;
            case 0xB6: Ldx(_bus.Read((byte)(Fetch() + Y))); break;
            case 0xAE: Ldx(_bus.Read(FetchWord())); break;
            case 0xBE: Ldx(_bus.Read((ushort)(FetchWord() + Y))); break;

            case 0xA0: Ldy(Fetch()); break;
            case 0xA4: Ldy(_bus.Read(Fetch())); break;
            case 0xB4: Ldy(_bus.Read((byte)(Fetch() + X))); break;
            case 0xAC: Ldy(_bus.Read(FetchWord())); break;
            case 0xBC: Ldy(_bus.Read((ushort)(FetchWord() + X))); break;

            case 0x85: _bus.Write(Fetch(), A); break;
            case 0x95: _bus.Write((byte)(Fetch() + X), A); break;
            case 0x8D: _bus.Write(FetchWord(), A); break;
            case 0x9D: _bus.Write((ushort)(FetchWord() + X), A); break;
            case 0x99: _bus.Write((ushort)(FetchWord() + Y), A); break;
            case 0x81: _bus.Write(IndirectX(), A); break;
            case 0x91: _bus.Write(IndirectY(), A); break;

            case 0x86: _bus.Write(Fetch(), X); break;
            case 0x96: _bus.Write((byte)(Fetch() + Y), X); break;
            case 0x8E: _bus.Write(FetchWord(), X); break;

            case 0x84: _bus.Write(Fetch(), Y); break;
            case 0x94: _bus.Write((byte)(Fetch() + X), Y); break;
            case 0x8C: _bus.Write(FetchWord(), Y); break;

            // Transfers
            case 0xAA: X = Nz(A); break;
            case 0xA8: Y = Nz(A); break;
            case 0x8A: A = Nz(X); break;
            case 0x98: A = Nz(Y); break;
            case 0xBA: X = Nz(SP); break;
            case 0x9A: SP = X; break;

            // Stack
            case 0x48: Push(A); break;
            case 0x68: A = Nz(Pop()); break;
            case 0x08: Push(PackFlags(true)); break;
            case 0x28: UnpackFlags(Pop()); break;

            // Logic
            case 0x29: A = Nz((byte)(A & Fetch())); break;
            case 0x25: A = Nz((byte)(A & _bus.Read(Fetch()))); break;
            case 0x35: A = Nz((byte)(A & _bus.Read((byte)(Fetch() + X)))); break;
            case 0x2D: A = Nz((byte)(A & _bus.Read(FetchWord()))); break;
            case 0x3D: A = Nz((byte)(A & _bus.Read((ushort)(FetchWord() + X)))); break;
            case 0x39: A = Nz((byte)(A & _bus.Read((ushort)(FetchWord() + Y)))); break;
            case 0x21: A = Nz((byte)(A & _bus.Read(IndirectX()))); break;
            case 0x31: A = Nz((byte)(A & _bus.Read(IndirectY()))); break;

            case 0x09: A = Nz((byte)(A | Fetch())); break;
            case 0x05: A = Nz((byte)(A | _bus.Read(Fetch()))); break;
            case 0x15: A = Nz((byte)(A | _bus.Read((byte)(Fetch() + X)))); break;
            case 0x0D: A = Nz((byte)(A | _bus.Read(FetchWord()))); break;
            case 0x1D: A = Nz((byte)(A | _bus.Read((ushort)(FetchWord() + X)))); break;
            case 0x19: A = Nz((byte)(A | _bus.Read((ushort)(FetchWord() + Y)))); break;
            case 0x01: A = Nz((byte)(A | _bus.Read(IndirectX()))); break;
            case 0x11: A = Nz((byte)(A | _bus.Read(IndirectY()))); break;

            case 0x49: A = Nz((byte)(A ^ Fetch())); break;
            case 0x45: A = Nz((byte)(A ^ _bus.Read(Fetch()))); break;
            case 0x55: A = Nz((byte)(A ^ _bus.Read((byte)(Fetch() + X)))); break;
            case 0x4D: A = Nz((byte)(A ^ _bus.Read(FetchWord()))); break;
            case 0x5D: A = Nz((byte)(A ^ _bus.Read((ushort)(FetchWord() + X)))); break;
            case 0x59: A = Nz((byte)(A ^ _bus.Read((ushort)(FetchWord() + Y)))); break;
            case 0x41: A = Nz((byte)(A ^ _bus.Read(IndirectX()))); break;
            case 0x51: A = Nz((byte)(A ^ _bus.Read(IndirectY()))); break;

            // Arithmetic
            case 0x69: Adc(Fetch()); break;
            case 0x65: Adc(_bus.Read(Fetch())); break;
            case 0x75: Adc(_bus.Read((byte)(Fetch() + X))); break;
            case 0x6D: Adc(_bus.Read(FetchWord())); break;
            case 0x7D: Adc(_bus.Read((ushort)(FetchWord() + X))); break;
            case 0x79: Adc(_bus.Read((ushort)(FetchWord() + Y))); break;
            case 0x61: Adc(_bus.Read(IndirectX())); break;
            case 0x71: Adc(_bus.Read(IndirectY())); break;

            case 0xE9: Sbc(Fetch()); break;
            case 0xE5: Sbc(_bus.Read(Fetch())); break;
            case 0xF5: Sbc(_bus.Read((byte)(Fetch() + X))); break;
            case 0xED: Sbc(_bus.Read(FetchWord())); break;
            case 0xFD: Sbc(_bus.Read((ushort)(FetchWord() + X))); break;
            case 0xF9: Sbc(_bus.Read((ushort)(FetchWord() + Y))); break;
            case 0xE1: Sbc(_bus.Read(IndirectX())); break;
            case 0xF1: Sbc(_bus.Read(IndirectY())); break;

            // Compare
            case 0xC9: Compare(A, Fetch()); break;
            case 0xC5: Compare(A, _bus.Read(Fetch())); break;
            case 0xD5: Compare(A, _bus.Read((byte)(Fetch() + X))); break;
            case 0xCD: Compare(A, _bus.Read(FetchWord())); break;
            case 0xDD: Compare(A, _bus.Read((ushort)(FetchWord() + X))); break;
            case 0xD9: Compare(A, _bus.Read((ushort)(FetchWord() + Y))); break;
            case 0xC1: Compare(A, _bus.Read(IndirectX())); break;
            case 0xD1: Compare(A, _bus.Read(IndirectY())); break;

            case 0xE0: Compare(X, Fetch()); break;
            case 0xE4: Compare(X, _bus.Read(Fetch())); break;
            case 0xEC: Compare(X, _bus.Read(FetchWord())); break;

            case 0xC0: Compare(Y, Fetch()); break;
            case 0xC4: Compare(Y, _bus.Read(Fetch())); break;
            case 0xCC: Compare(Y, _bus.Read(FetchWord())); break;

            // Bit test
            case 0x24: Bit(_bus.Read(Fetch())); break;
            case 0x2C: Bit(_bus.Read(FetchWord())); break;

            // Increment and decrement
            case 0xE6: Increment(Fetch()); break;
            case 0xF6: Increment((byte)(Fetch() + X)); break;
            case 0xEE: Increment(FetchWord()); break;
            case 0xFE: Increment((ushort)(FetchWord() + X)); break;

            case 0xC6: Decrement(Fetch()); break;
            case 0xD6: Decrement((byte)(Fetch() + X)); break;
            case 0xCE: Decrement(FetchWord()); break;
            case 0xDE: Decrement((ushort)(FetchWord() + X)); break;

            case 0xE8: X = Nz((byte)(X + 1)); break;
            case 0xC8: Y = Nz((byte)(Y + 1)); break;
            case 0xCA: X = Nz((byte)(X - 1)); break;
            case 0x88: Y = Nz((byte)(Y - 1)); break;

            // Shifts and rotates
            case 0x0A: A = Nz(Asl(A)); break;
            case 0x06: Shift(Fetch(), Asl); break;
            case 0x16: Shift((byte)(Fetch() + X), Asl); break;
            case 0x0E: Shift(FetchWord(), Asl); break;
            case 0x1E: Shift((ushort)(FetchWord() + X), Asl); break;

            case 0x4A: A = Nz(Lsr(A)); break;
            case 0x46: Shift(Fetch(), Lsr); break;
            case 0x56: Shift((byte)(Fetch() + X), Lsr); break;
            case 0x4E: Shift(FetchWord(), Lsr); break;
            case 0x5E: Shift((ushort)(FetchWord() + X), Lsr); break;

            case 0x2A: A = Nz(Rol(A)); break;
            case 0x26: Shift(Fetch(), Rol); break;
            case 0x36: Shift((byte)(Fetch() + X), Rol); break;
            case 0x2E: Shift(FetchWord(), Rol); break;
            case 0x3E: Shift((ushort)(FetchWord() + X), Rol); break;

            case 0x6A: A = Nz(Ror(A)); break;
            case 0x66: Shift(Fetch(), Ror); break;
            case 0x76: Shift((byte)(Fetch() + X), Ror); break;
            case 0x6E: Shift(FetchWord(), Ror); break;
            case 0x7E: Shift((ushort)(FetchWord() + X), Ror); break;

            // Jumps and subroutines
            case 0x4C: PC = FetchWord(); break;
            case 0x6C:
                {
                    var pointer = FetchWord();
                    var low = _bus.Read(pointer);
                    // The NMOS 6502 does not carry into the high byte of the pointer.
                    var high = _bus.Read((ushort)((pointer & 0xFF00) | (byte)(pointer + 1)));
                    PC = (ushort)((high << 8) | low);
                    break;
                }

            case 0x20:
                {
                    var target = FetchWord();
                    var ret = (ushort)(PC - 1);
                    Push((byte)(ret >> 8));
                    Push((byte)ret);
                    PC = target;
                    break;
                }

            case 0x60:
                {
                    var low = Pop();
                    var high = Pop();
                    PC = (ushort)(((high << 8) | low) + 1);
                    break;
                }

            case 0x40:
                {
                    UnpackFlags(Pop());
                    var low = Pop();
                    var high = Pop();
                    PC = (ushort)((high << 8) | low);
                    break;
                }

            // Branches
            case 0x10: Branch(!N); break;
            case 0x30: Branch(N); break;
            case 0x50: Branch(!V); break;
            case 0x70: Branch(V); break;
            case 0x90: Branch(!C); break;
            case 0xB0: Branch(C); break;
            case 0xD0: Branch(!Z); break;
            case 0xF0: Branch(Z); break;

            // Flags
            case 0x18: C = false; break;
            case 0x38: C = true; break;
            case 0x58: I = false; break;
            case 0x78: I = true; break;
            case 0xB8: V = false; break;
            case 0xD8: D = false; break;
            case 0xF8: D = true; break;

            case 0xEA: break;

            case 0x00:
                // BRK: behave like a stop; the machine treats the vector as a fault.
                Fault = "BRK executed";
                break;

            default:
                Fault = $"Illegal opcode ${opcode:X2} at ${(ushort)(PC - 1):X4}";
                break;
        }
    }

    private delegate byte ShiftOperation(byte value);

    private void Shift(ushort address, ShiftOperation operation) =>
        _bus.Write(address, operation(_bus.Read(address)));

    private void Increment(ushort address) =>
        _bus.Write(address, Nz((byte)(_bus.Read(address) + 1)));

    private void Decrement(ushort address) =>
        _bus.Write(address, Nz((byte)(_bus.Read(address) - 1)));

    private byte Fetch() => _bus.Read(PC++);

    private ushort FetchWord()
    {
        var low = Fetch();
        var high = Fetch();
        return (ushort)((high << 8) | low);
    }

    private ushort Word(byte zeroPage) =>
        (ushort)(_bus.Read(zeroPage) | (_bus.Read((byte)(zeroPage + 1)) << 8));

    private ushort IndirectX() => Word((byte)(Fetch() + X));

    private ushort IndirectY() => (ushort)(Word(Fetch()) + Y);

    private byte Nz(byte value)
    {
        Z = value == 0;
        N = (value & 0x80) != 0;
        return value;
    }

    private void Lda(byte value) => A = Nz(value);

    private void Ldx(byte value) => X = Nz(value);

    private void Ldy(byte value) => Y = Nz(value);

    private void Branch(bool take)
    {
        var offset = (sbyte)Fetch();
        if (take)
        {
            PC = (ushort)(PC + offset);
        }
    }

    private void Compare(byte register, byte value)
    {
        C = register >= value;
        Nz((byte)(register - value));
    }

    private void Bit(byte value)
    {
        Z = (A & value) == 0;
        N = (value & 0x80) != 0;
        V = (value & 0x40) != 0;
    }

    private void Adc(byte value)
    {
        if (D)
        {
            var low = (A & 0x0F) + (value & 0x0F) + (C ? 1 : 0);
            if (low > 9)
            {
                low += 6;
            }

            var high = (A >> 4) + (value >> 4) + (low > 0x0F ? 1 : 0);
            Z = ((A + value + (C ? 1 : 0)) & 0xFF) == 0;
            N = (high & 0x08) != 0;
            if (high > 9)
            {
                high += 6;
            }

            C = high > 0x0F;
            V = ((~(A ^ value) & (A ^ (high << 4)) & 0x80) != 0);
            A = (byte)(((high & 0x0F) << 4) | (low & 0x0F));
            return;
        }

        var sum = A + value + (C ? 1 : 0);
        C = sum > 0xFF;
        V = ((~(A ^ value) & (A ^ sum) & 0x80) != 0);
        A = Nz((byte)sum);
    }

    private void Sbc(byte value)
    {
        var borrow = C ? 0 : 1;

        if (D)
        {
            var low = (A & 0x0F) - (value & 0x0F) - borrow;
            if (low < 0)
            {
                low -= 6;
            }

            var high = (A >> 4) - (value >> 4) - (low < 0 ? 1 : 0);
            if (high < 0)
            {
                high -= 6;
            }

            var diff = A - value - borrow;
            C = diff >= 0;
            V = (((A ^ value) & (A ^ diff) & 0x80) != 0);
            A = (byte)(((high & 0x0F) << 4) | (low & 0x0F));
            Z = (A == 0);
            N = (A & 0x80) != 0;
            return;
        }

        var result = A - value - borrow;
        C = result >= 0;
        V = (((A ^ value) & (A ^ result) & 0x80) != 0);
        A = Nz((byte)result);
    }

    private byte Asl(byte value)
    {
        C = (value & 0x80) != 0;
        return Nz((byte)(value << 1));
    }

    private byte Lsr(byte value)
    {
        C = (value & 0x01) != 0;
        return Nz((byte)(value >> 1));
    }

    private byte Rol(byte value)
    {
        var carry = C ? 1 : 0;
        C = (value & 0x80) != 0;
        return Nz((byte)((value << 1) | carry));
    }

    private byte Ror(byte value)
    {
        var carry = C ? 0x80 : 0;
        C = (value & 0x01) != 0;
        return Nz((byte)((value >> 1) | carry));
    }

    private byte PackFlags(bool breakFlag)
    {
        var flags = 0x20 | (breakFlag ? 0x10 : 0);
        flags |= C ? 0x01 : 0;
        flags |= Z ? 0x02 : 0;
        flags |= I ? 0x04 : 0;
        flags |= D ? 0x08 : 0;
        flags |= V ? 0x40 : 0;
        flags |= N ? 0x80 : 0;
        return (byte)flags;
    }

    private void UnpackFlags(byte flags)
    {
        C = (flags & 0x01) != 0;
        Z = (flags & 0x02) != 0;
        I = (flags & 0x04) != 0;
        D = (flags & 0x08) != 0;
        V = (flags & 0x40) != 0;
        N = (flags & 0x80) != 0;
    }
}
