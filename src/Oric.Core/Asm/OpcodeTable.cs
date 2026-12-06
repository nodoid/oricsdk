namespace Oric.Asm;

/// <summary>
/// The official NMOS 6502 instruction matrix (all documented opcodes, no illegal opcodes).
/// </summary>
internal static class OpcodeTable
{
    private const byte None = 0xFF;
    private const int ModeCount = 13;

    private static readonly Dictionary<string, byte[]> Table = Build();

    public static bool TryGet(string mnemonic, AddressingMode mode, out byte opcode)
    {
        opcode = None;
        if (!Table.TryGetValue(mnemonic, out var modes))
        {
            return false;
        }

        opcode = modes[(int)mode];
        return opcode != None;
    }

    public static bool IsKnownMnemonic(string mnemonic) => Table.ContainsKey(mnemonic);

    private static Dictionary<string, byte[]> Build() => new(StringComparer.OrdinalIgnoreCase)
    {
        ["ADC"] = Ops(Imm: 0x69, Zp: 0x65, ZpX: 0x75, Abs: 0x6D, AbsX: 0x7D, AbsY: 0x79, IndX: 0x61, IndY: 0x71),
        ["AND"] = Ops(Imm: 0x29, Zp: 0x25, ZpX: 0x35, Abs: 0x2D, AbsX: 0x3D, AbsY: 0x39, IndX: 0x21, IndY: 0x31),
        ["ASL"] = Ops(Acc: 0x0A, Zp: 0x06, ZpX: 0x16, Abs: 0x0E, AbsX: 0x1E),
        ["BCC"] = Ops(Rel: 0x90),
        ["BCS"] = Ops(Rel: 0xB0),
        ["BEQ"] = Ops(Rel: 0xF0),
        ["BIT"] = Ops(Zp: 0x24, Abs: 0x2C),
        ["BMI"] = Ops(Rel: 0x30),
        ["BNE"] = Ops(Rel: 0xD0),
        ["BPL"] = Ops(Rel: 0x10),
        ["BRK"] = Ops(Imp: 0x00),
        ["BVC"] = Ops(Rel: 0x50),
        ["BVS"] = Ops(Rel: 0x70),
        ["CLC"] = Ops(Imp: 0x18),
        ["CLD"] = Ops(Imp: 0xD8),
        ["CLI"] = Ops(Imp: 0x58),
        ["CLV"] = Ops(Imp: 0xB8),
        ["CMP"] = Ops(Imm: 0xC9, Zp: 0xC5, ZpX: 0xD5, Abs: 0xCD, AbsX: 0xDD, AbsY: 0xD9, IndX: 0xC1, IndY: 0xD1),
        ["CPX"] = Ops(Imm: 0xE0, Zp: 0xE4, Abs: 0xEC),
        ["CPY"] = Ops(Imm: 0xC0, Zp: 0xC4, Abs: 0xCC),
        ["DEC"] = Ops(Zp: 0xC6, ZpX: 0xD6, Abs: 0xCE, AbsX: 0xDE),
        ["DEX"] = Ops(Imp: 0xCA),
        ["DEY"] = Ops(Imp: 0x88),
        ["EOR"] = Ops(Imm: 0x49, Zp: 0x45, ZpX: 0x55, Abs: 0x4D, AbsX: 0x5D, AbsY: 0x59, IndX: 0x41, IndY: 0x51),
        ["INC"] = Ops(Zp: 0xE6, ZpX: 0xF6, Abs: 0xEE, AbsX: 0xFE),
        ["INX"] = Ops(Imp: 0xE8),
        ["INY"] = Ops(Imp: 0xC8),
        ["JMP"] = Ops(Abs: 0x4C, Ind: 0x6C),
        ["JSR"] = Ops(Abs: 0x20),
        ["LDA"] = Ops(Imm: 0xA9, Zp: 0xA5, ZpX: 0xB5, Abs: 0xAD, AbsX: 0xBD, AbsY: 0xB9, IndX: 0xA1, IndY: 0xB1),
        ["LDX"] = Ops(Imm: 0xA2, Zp: 0xA6, ZpY: 0xB6, Abs: 0xAE, AbsY: 0xBE),
        ["LDY"] = Ops(Imm: 0xA0, Zp: 0xA4, ZpX: 0xB4, Abs: 0xAC, AbsX: 0xBC),
        ["LSR"] = Ops(Acc: 0x4A, Zp: 0x46, ZpX: 0x56, Abs: 0x4E, AbsX: 0x5E),
        ["NOP"] = Ops(Imp: 0xEA),
        ["ORA"] = Ops(Imm: 0x09, Zp: 0x05, ZpX: 0x15, Abs: 0x0D, AbsX: 0x1D, AbsY: 0x19, IndX: 0x01, IndY: 0x11),
        ["PHA"] = Ops(Imp: 0x48),
        ["PHP"] = Ops(Imp: 0x08),
        ["PLA"] = Ops(Imp: 0x68),
        ["PLP"] = Ops(Imp: 0x28),
        ["ROL"] = Ops(Acc: 0x2A, Zp: 0x26, ZpX: 0x36, Abs: 0x2E, AbsX: 0x3E),
        ["ROR"] = Ops(Acc: 0x6A, Zp: 0x66, ZpX: 0x76, Abs: 0x6E, AbsX: 0x7E),
        ["RTI"] = Ops(Imp: 0x40),
        ["RTS"] = Ops(Imp: 0x60),
        ["SBC"] = Ops(Imm: 0xE9, Zp: 0xE5, ZpX: 0xF5, Abs: 0xED, AbsX: 0xFD, AbsY: 0xF9, IndX: 0xE1, IndY: 0xF1),
        ["SEC"] = Ops(Imp: 0x38),
        ["SED"] = Ops(Imp: 0xF8),
        ["SEI"] = Ops(Imp: 0x78),
        ["STA"] = Ops(Zp: 0x85, ZpX: 0x95, Abs: 0x8D, AbsX: 0x9D, AbsY: 0x99, IndX: 0x81, IndY: 0x91),
        ["STX"] = Ops(Zp: 0x86, ZpY: 0x96, Abs: 0x8E),
        ["STY"] = Ops(Zp: 0x84, ZpX: 0x94, Abs: 0x8C),
        ["TAX"] = Ops(Imp: 0xAA),
        ["TAY"] = Ops(Imp: 0xA8),
        ["TSX"] = Ops(Imp: 0xBA),
        ["TXA"] = Ops(Imp: 0x8A),
        ["TXS"] = Ops(Imp: 0x9A),
        ["TYA"] = Ops(Imp: 0x98),
    };

    private static byte[] Ops(
        byte Imp = None,
        byte Acc = None,
        byte Imm = None,
        byte Zp = None,
        byte ZpX = None,
        byte ZpY = None,
        byte Abs = None,
        byte AbsX = None,
        byte AbsY = None,
        byte Ind = None,
        byte IndX = None,
        byte IndY = None,
        byte Rel = None)
    {
        var modes = new byte[ModeCount];
        Array.Fill(modes, None);
        modes[(int)AddressingMode.Implied] = Imp;
        modes[(int)AddressingMode.Accumulator] = Acc;
        modes[(int)AddressingMode.Immediate] = Imm;
        modes[(int)AddressingMode.ZeroPage] = Zp;
        modes[(int)AddressingMode.ZeroPageX] = ZpX;
        modes[(int)AddressingMode.ZeroPageY] = ZpY;
        modes[(int)AddressingMode.Absolute] = Abs;
        modes[(int)AddressingMode.AbsoluteX] = AbsX;
        modes[(int)AddressingMode.AbsoluteY] = AbsY;
        modes[(int)AddressingMode.Indirect] = Ind;
        modes[(int)AddressingMode.IndexedIndirect] = IndX;
        modes[(int)AddressingMode.IndirectIndexed] = IndY;
        modes[(int)AddressingMode.Relative] = Rel;
        return modes;
    }
}
