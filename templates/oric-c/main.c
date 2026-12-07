/* Oric SDK for .NET - starter program in C
 *
 * Build:  dotnet build
 * Run:    dotnet build -t:Execute      (needs Oricutron, or set ORIC_EMULATOR)
 *
 * <oric.h> gives you oric_cls(), oric_locate(), oric_putc() and friends on top
 * of the ROM routines, so a text-mode program needs no other setup.
 */

#include <oric.h>

int main(void)
{
    oric_cls();
    oric_locate(0, 0);
    puts("ORIC SDK .NET");

    for (;;) { }
}
