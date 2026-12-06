using Oric.C;
using Oric.Emulator;

namespace Oric.Core.Tests;

public class CCompilerTests
{
    private static OricMachine Compile(string source, string path = "test.c")
    {
        var result = CCompiler.Compile(source, path);
        Assert.True(
            result.Success,
            string.Join("; ", result.Diagnostics.Select(static d => d.ToString())));

        var machine = new OricMachine();
        machine.Load(result.LoadAddress, result.Image);
        machine.Cpu.Reset(result.LoadAddress);
        machine.Run(20000);
        return machine;
    }

    [Fact]
    public void IncludesHeadersFromTheSourceDirectory()
    {
        var directory = Directory.CreateTempSubdirectory("oric-cc-");
        try
        {
            File.WriteAllText(Path.Combine(directory.FullName, "defs.h"), "#define VALUE 21\n");

            var machine = Compile("""
                #include "defs.h"
                int main(void)
                {
                    *(char *)0xA000 = (char)(VALUE * 2);
                    for (;;) { }
                }
                """, Path.Combine(directory.FullName, "main.c"));

            Assert.Equal((byte)42, machine.Read(0xA000));
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    [Fact]
    public void MultipliesAndAddsWithSixteenBitValues()
    {
        var machine = Compile("""
            int result;
            int main(void)
            {
                int a;
                int b;
                a = 7;
                b = 5;
                result = a * b + 2;
                *(char *)0xA000 = (char)result;
                *(char *)0xA001 = (char)(result / 5);
                for (;;) { }
            }
            """);

        Assert.Equal((byte)37, machine.Read(0xA000));
        Assert.Equal((byte)7, machine.Read(0xA001));
    }

    [Fact]
    public void SupportsSignedDivisionModuloAndShifts()
    {
        var machine = Compile("""
            int main(void)
            {
                int a;
                a = 0 - 7;
                *(char *)0xA000 = (char)(a / 2);
                *(char *)0xA001 = (char)(a % 2);
                *(char *)0xA002 = (char)(a >> 1);
                *(char *)0xA003 = (char)((1 << 4) | 3);
                *(char *)0xA004 = (char)(a < 0);
                *(char *)0xA005 = (char)(a == 0);
                for (;;) { }
            }
            """);

        Assert.Equal(unchecked((byte)-3), machine.Read(0xA000));
        Assert.Equal(unchecked((byte)-1), machine.Read(0xA001));
        Assert.Equal(unchecked((byte)-4), machine.Read(0xA002));
        Assert.Equal((byte)19, machine.Read(0xA003));
        Assert.Equal((byte)1, machine.Read(0xA004));
        Assert.Equal((byte)0, machine.Read(0xA005));
    }

    [Fact]
    public void IteratesOverArraysThroughPointers()
    {
        var machine = Compile("""
            char buffer[8];
            int total;
            int main(void)
            {
                int i;
                char *p;
                total = 0;
                for (i = 0; i < 8; i++) { buffer[i] = i + 1; }
                p = buffer;
                for (i = 0; i < 8; i++) { total = total + *p; p++; }
                *(char *)0xA000 = (char)total;
                *(char *)0xA001 = (char)buffer[2];
                for (;;) { }
            }
            """);

        Assert.Equal((byte)36, machine.Read(0xA000));
        Assert.Equal((byte)3, machine.Read(0xA001));
    }

    [Fact]
    public void CallsFunctionsWithParameters()
    {
        var machine = Compile("""
            int add(int a, int b) { return a + b; }
            int twice(int x) { return add(x, x); }
            int main(void)
            {
                *(char *)0xA000 = (char)twice(21);
                *(char *)0xA001 = (char)add(100, 20);
                for (;;) { }
            }
            """);

        Assert.Equal((byte)42, machine.Read(0xA000));
        Assert.Equal((byte)120, machine.Read(0xA001));
    }

    [Fact]
    public void HandlesCompoundAssignmentsAndNestedCalls()
    {
        var machine = Compile("""
            int doubleIt(int x) { return x * 2; }
            int add(int a, int b) { return a + b; }
            int main(void)
            {
                int x;
                char c;
                char buf[4];
                char *p;
                x = 10;
                x += 5;
                x *= 2;
                x -= 4;
                x /= 2;
                x %= 5;
                x <<= 4;
                x >>= 2;
                x |= 1;
                x &= 15;
                x ^= 5;
                *(char *)0xA000 = (char)x;
                c = 250;
                c += 10;
                *(char *)0xA001 = c;
                buf[0] = 1; buf[1] = 2; buf[2] = 3;
                p = buf;
                p += 2;
                *(char *)0xA002 = *p;
                *(char *)0xA003 = (char)doubleIt(doubleIt(10));
                *(char *)0xA004 = (char)add(add(1, 2), add(3, 4));
                for (;;) { }
            }
            """);

        Assert.Equal((byte)8, machine.Read(0xA000));
        Assert.Equal((byte)4, machine.Read(0xA001));
        Assert.Equal((byte)3, machine.Read(0xA002));
        Assert.Equal((byte)40, machine.Read(0xA003));
        Assert.Equal((byte)10, machine.Read(0xA004));
    }

    [Fact]
    public void ExpandsObjectMacrosAndConditionals()
    {
        var machine = Compile("""
            #define N 4
            #define BASE 10
            int main(void)
            {
                int i;
                int sum;
                sum = 0;
                for (i = 0; i < N; i++) { sum = sum + BASE; }
            #ifdef TOO_MUCH
                sum = 1000;
            #else
                sum = sum + 2;
            #endif
                *(char *)0xA000 = (char)sum;
                *(char *)0xA001 = (char)(sizeof(int) + sizeof(char) * 3);
                for (;;) { }
            }
            """);

        Assert.Equal((byte)42, machine.Read(0xA000));
        Assert.Equal((byte)5, machine.Read(0xA001));
    }
}
