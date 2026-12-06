namespace Oric.C;

/// <summary>
/// The assembly side of the C ABI. <c>oric_c.inc</c> is an assembly header whose
/// macros fill the <c>__arg*</c> registers, so hand-written 6502 can call C
/// functions without hand-coding the 16 bit loads.
/// </summary>
public static class CAssemblyInterop
{
    public const string IncludeFileName = "oric_c.inc";

    /// <summary>
    /// A directory that holds <see cref="IncludeFileName"/>, added to the assembler's
    /// include path by the compiler and CLI so <c>#include "oric_c.inc"</c> works
    /// without copying the header into every project.
    /// </summary>
    public static string IncludeDirectory { get; } = CreateIncludeDirectory();

    public const string Header = """
        ; oric_c.inc - call C from assembly with the Oric SDK C ABI.
        ;
        ;     #include "oric_c.inc"
        ;
        ; Argument i is a 16 bit value, little endian, at __arg{2i}; a function
        ; result comes back in A (low byte) and X (high byte). Up to 8 arguments.
        ;
        ;     C_ARG0 20            ; argument 0: constant, symbol or expression
        ;     C_ARG1 count         ; argument 1
        ;     C_ARG0_AX            ; value already in A (low) and X (high)
        ;     jsr c_function
        ;
        ; C_ARG0..C_ARG7 load a constant; C_ARG0_AX..C_ARG7_AX store a value
        ; already in A/X. Write the arguments before the jsr; the C function
        ; copies them into its parameters on entry.

        .macro C_ARG0 value
            lda #<value
            sta __arg0
            lda #>value
            sta __arg1
        .endm

        .macro C_ARG1 value
            lda #<value
            sta __arg2
            lda #>value
            sta __arg3
        .endm

        .macro C_ARG2 value
            lda #<value
            sta __arg4
            lda #>value
            sta __arg5
        .endm

        .macro C_ARG3 value
            lda #<value
            sta __arg6
            lda #>value
            sta __arg7
        .endm

        .macro C_ARG4 value
            lda #<value
            sta __arg8
            lda #>value
            sta __arg9
        .endm

        .macro C_ARG5 value
            lda #<value
            sta __arg10
            lda #>value
            sta __arg11
        .endm

        .macro C_ARG6 value
            lda #<value
            sta __arg12
            lda #>value
            sta __arg13
        .endm

        .macro C_ARG7 value
            lda #<value
            sta __arg14
            lda #>value
            sta __arg15
        .endm

        .macro C_ARG0_AX
            sta __arg0
            stx __arg1
        .endm

        .macro C_ARG1_AX
            sta __arg2
            stx __arg3
        .endm

        .macro C_ARG2_AX
            sta __arg4
            stx __arg5
        .endm

        .macro C_ARG3_AX
            sta __arg6
            stx __arg7
        .endm

        .macro C_ARG4_AX
            sta __arg8
            stx __arg9
        .endm

        .macro C_ARG5_AX
            sta __arg10
            stx __arg11
        .endm

        .macro C_ARG6_AX
            sta __arg12
            stx __arg13
        .endm

        .macro C_ARG7_AX
            sta __arg14
            stx __arg15
        .endm
        """;

    private static string CreateIncludeDirectory()
    {
        var directory = Path.Combine(Path.GetTempPath(), "oric-sdk-include");
        var path = Path.Combine(directory, IncludeFileName);

        try
        {
            Directory.CreateDirectory(directory);
            if (!File.Exists(path) || File.ReadAllText(path) != Header)
            {
                File.WriteAllText(path, Header);
            }
        }
        catch (IOException)
        {
            // The compiler still works; the include just falls back to a user copy.
        }
        catch (UnauthorizedAccessException)
        {
        }

        return directory;
    }
}
