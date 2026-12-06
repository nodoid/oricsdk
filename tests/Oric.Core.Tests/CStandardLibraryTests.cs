using Oric.C;
using Oric.Emulator;

namespace Oric.Core.Tests;

public class CStandardLibraryTests
{
    private static OricMachine Compile(string source)
    {
        var result = CCompiler.Compile(source, "library-test.c");
        Assert.True(
            result.Success,
            string.Join("; ", result.Diagnostics.Select(static d => d.ToString())));

        var machine = new OricMachine();
        machine.Load(result.LoadAddress, result.Image);
        machine.Cpu.Reset(result.LoadAddress);
        machine.Run(200000);
        return machine;
    }

    [Fact]
    public void StringAndMemoryHelpersWork()
    {
        var machine = Compile("""
            #include <oric.h>
            char a[16];
            char b[16];
            int main(void)
            {
                strcpy(a, "ORIC");
                *(char *)0xA000 = (char)strlen(a);
                memset(b, 42, 3);
                b[3] = 0;
                *(char *)0xA001 = (char)strcmp(a, b);
                memcpy(b, a, 5);
                *(char *)0xA002 = (char)strlen(b);
                *(char *)0xA003 = (char)strcmp(a, "ORIC");
                for (;;) { }
            }
            """);

        Assert.Equal((byte)4, machine.Read(0xA000));
        Assert.Equal((byte)37, machine.Read(0xA001));
        Assert.Equal((byte)4, machine.Read(0xA002));
        Assert.Equal((byte)0, machine.Read(0xA003));
    }

    [Fact]
    public void ConsoleHelpersWriteToTheTextScreen()
    {
        var machine = Compile("""
            #include <oric.h>
            int main(void)
            {
                oric_cls();
                oric_locate(2, 5);
                puts("HI");
                putchar('X');
                oric_puts(4, 0, "SCREEN");
                *(char *)0xA000 = (char)oric_getc(2, 5);
                for (;;) { }
            }
            """);

        var lines = machine.GetScreenText().Replace("\r", string.Empty).Split('\n');

        Assert.Equal("HI", lines[2].Substring(5, 2));
        Assert.Equal('X', lines[3][0]);
        Assert.StartsWith("SCREEN", lines[4]);
        Assert.Equal((byte)'H', machine.Read(0xA000));
    }

    [Fact]
    public void KeyboardHelpersSeePressedKeys()
    {
        var source = """
            #include <oric.h>
            int main(void)
            {
                *(char *)0xA000 = (char)oric_key_left();
                *(char *)0xA001 = (char)oric_key_space();
                for (;;) { }
            }
            """;

        var result = CCompiler.Compile(source, "key-test.c");
        Assert.True(result.Success, string.Join("; ", result.Diagnostics.Select(static d => d.ToString())));

        var machine = new OricMachine();
        machine.Load(result.LoadAddress, result.Image);
        machine.Cpu.Reset(result.LoadAddress);
        machine.PressKey(4, 5, down: true);
        machine.Run(30000);

        Assert.Equal((byte)1, machine.Read(0xA000));
        Assert.Equal((byte)0, machine.Read(0xA001));
    }
}
