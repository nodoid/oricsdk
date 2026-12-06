namespace Oric.Asm;

public enum AddressingMode
{
    Implied = 0,
    Accumulator,
    Immediate,
    ZeroPage,
    ZeroPageX,
    ZeroPageY,
    Absolute,
    AbsoluteX,
    AbsoluteY,
    Indirect,
    IndexedIndirect,
    IndirectIndexed,
    Relative,
}

internal static class AddressingModeExtensions
{
    /// <summary>Number of operand bytes that follow the opcode.</summary>
    public static int OperandSize(this AddressingMode mode) => mode switch
    {
        AddressingMode.Implied or AddressingMode.Accumulator => 0,
        AddressingMode.Immediate or AddressingMode.ZeroPage or AddressingMode.ZeroPageX
            or AddressingMode.ZeroPageY or AddressingMode.IndexedIndirect
            or AddressingMode.IndirectIndexed or AddressingMode.Relative => 1,
        _ => 2,
    };
}
