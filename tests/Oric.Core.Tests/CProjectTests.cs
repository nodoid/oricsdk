using Oric.Asm;
using Oric.C;
using Oric.Emulator;

namespace Oric.Core.Tests;

public class CProjectTests
{
    private static OricMachine Run(BuildResult result)
    {
        Assert.True(
            result.Success,
            string.Join("; ", result.Diagnostics.Select(static d => d.ToString())));

        var machine = new OricMachine();
        machine.Load(result.LoadAddress, result.Image);
        machine.Cpu.Reset(result.LoadAddress);
        machine.Run(40000);
        return machine;
    }

    [Fact]
    public void LinksMultipleSourceFilesIntoOneProgram()
    {
        var directory = Directory.CreateTempSubdirectory("oric-multi-");
        try
        {
            var main = Path.Combine(directory.FullName, "main.c");
            var math = Path.Combine(directory.FullName, "math.c");
            File.WriteAllText(main, """
                int add(int a, int b);
                int main(void)
                {
                    *(char *)0xA000 = (char)add(20, 22);
                    for (;;) { }
                }
                """);
            File.WriteAllText(math, """
                int add(int a, int b) { return a + b; }
                """);

            var machine = Run(CCompiler.CompileFiles([main, math]));

            Assert.Equal((byte)42, machine.Read(0xA000));
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    [Fact]
    public void ReportsDuplicateDefinitionsAcrossFiles()
    {
        var directory = Directory.CreateTempSubdirectory("oric-dup-");
        try
        {
            var first = Path.Combine(directory.FullName, "first.c");
            var second = Path.Combine(directory.FullName, "second.c");
            File.WriteAllText(first, "int answer(void) { return 1; }\n");
            File.WriteAllText(second, "int answer(void) { return 2; }\n");

            var error = Assert.Throws<CCompileException>(() => CCompiler.CompileFiles([first, second]));

            Assert.Contains("defined more than once", error.Message);
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    [Fact]
    public void CallsAssemblyFunctionsWithTheSharedAbi()
    {
        var directory = Directory.CreateTempSubdirectory("oric-c-asm-");
        try
        {
            var main = Path.Combine(directory.FullName, "main.c");
            var helper = Path.Combine(directory.FullName, "helper.s");
            File.WriteAllText(main, """
                int asm_add(int a, int b);
                int main(void)
                {
                    *(char *)0xA000 = (char)asm_add(20, 22);
                    for (;;) { }
                }
                """);
            File.WriteAllText(helper, """
                    .text
                asm_add
                    lda __arg0
                    clc
                    adc __arg2
                    pha
                    lda __arg1
                    adc __arg3
                    tax
                    pla
                    rts
                """);

            var machine = Run(CCompiler.CompileProject([main, helper]));

            Assert.Equal((byte)42, machine.Read(0xA000));
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    [Fact]
    public void LetsAssemblyCallCFunctionsWithTheSharedAbi()
    {
        var directory = Directory.CreateTempSubdirectory("oric-asm-c-");
        try
        {
            var cSource = Path.Combine(directory.FullName, "math.c");
            var mainSource = Path.Combine(directory.FullName, "main.s");
            File.WriteAllText(cSource, "int c_add(int a, int b) { return a + b; }\n");
            File.WriteAllText(mainSource, """
                    #include "oric_c.inc"
                    .text
                main
                    C_ARG0 20
                    C_ARG1 22
                    jsr c_add
                    sta $A000
                hang
                    jmp hang
                """);

            var machine = Run(CCompiler.CompileProject([cSource, mainSource]));

            Assert.Equal((byte)42, machine.Read(0xA000));
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    [Fact]
    public void InvadersFastPathClearsTheScreenAndDrawsAlienRows()
    {
        var directory = Directory.CreateTempSubdirectory("oric-fast-");
        try
        {
            var harness = Path.Combine(directory.FullName, "harness.c");
            File.WriteAllText(harness, """
                #define SCREEN 0xBB80
                char *screen;
                char aliens[40];

                void fast_clear(void);
                void asm_row(int baseY, int baseX, int row, char *alive, char ch);

                int main(void)
                {
                    int i;
                    screen = (char *)SCREEN;
                    for (i = 0; i < 40; i++) {
                        aliens[i] = 0;
                    }
                    aliens[0] = 1;
                    aliens[9] = 1;

                    fast_clear();
                    asm_row(4, 4, 0, aliens, 'A');
                    asm_row(4, 4, 1, aliens, 'A');

                    *(char *)0xA000 = screen[4 * 40 + 4];
                    *(char *)0xA001 = screen[6 * 40 + 8];
                    *(char *)0xA002 = screen[4 * 40 + 8];
                    *(char *)0xA003 = screen[0];
                    *(char *)0xA004 = screen[1119];
                    for (;;) { }
                }
                """);
            var fast = Path.Combine(AppContext.BaseDirectory, "fast.s");

            var machine = Run(CCompiler.CompileProject([harness, fast]));

            Assert.Equal((byte)'A', machine.Read(0xA000));
            Assert.Equal((byte)'A', machine.Read(0xA001));
            Assert.Equal((byte)32, machine.Read(0xA002));
            Assert.Equal((byte)32, machine.Read(0xA003));
            Assert.Equal((byte)32, machine.Read(0xA004));
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    [Fact]
    public void PrunesUnusedGlobalsAndRuntimeHelpers()
    {
        var minimal = CCompiler.GenerateAssembly("""
            int unused_global;
            int used_global;
            int main(void)
            {
                used_global = 7;
                *(char *)0xA000 = (char)used_global;
                for (;;) { }
            }
            """);

        Assert.Contains("__g_used_global", minimal);
        Assert.DoesNotContain("__g_unused_global", minimal);
        Assert.DoesNotContain("__mul16", minimal);
        Assert.DoesNotContain("__divu16", minimal);

        var multiply = CCompiler.GenerateAssembly("""
            int main(void)
            {
                int a;
                a = 6 * 7;
                *(char *)0xA000 = (char)a;
                for (;;) { }
            }
            """);

        Assert.Contains("__mul16", multiply);
    }

    [Fact]
    public void EmitsOnlyReachableFunctions()
    {
        var assembly = CCompiler.GenerateAssembly("""
            #include <oric.h>
            int main(void)
            {
                puts("HI");
                for (;;) { }
            }
            """);

        // The generator uses AppendLine, which is CRLF on Windows.
        var normalized = assembly.ReplaceLineEndings("\n");
        Assert.Contains("\nputs\n", normalized);
        Assert.Contains("\nputchar\n", normalized);
        Assert.Contains("\noric_putc\n", normalized);
        Assert.DoesNotContain("strlen", assembly);
        Assert.DoesNotContain("strcmp", assembly);
    }

    [Fact]
    public void InjectsTheRuntimeImplementationOnceWhenSeveralFilesIncludeIt()
    {
        var directory = Directory.CreateTempSubdirectory("oric-runtime-");
        try
        {
            var helper = Path.Combine(directory.FullName, "helper.c");
            var main = Path.Combine(directory.FullName, "main.c");
            File.WriteAllText(helper, """
                #include <oric.h>
                int unused_helper(void) { return strlen("ORIC"); }
                """);
            File.WriteAllText(main, """
                #include <oric.h>
                int main(void)
                {
                    puts("HI");
                    for (;;) { }
                }
                """);

            var result = CCompiler.CompileFiles([helper, main]);
            var machine = Run(result);

            Assert.Equal('H', machine.GetScreenText()[0]);
            Assert.DoesNotContain("strlen", CCompiler.GenerateAssembly([helper, main]));
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }
}
