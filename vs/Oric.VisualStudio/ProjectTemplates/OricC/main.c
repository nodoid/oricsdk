/* $safeprojectname$ - Oric SDK for .NET
 *
 * Build with Build > Build Solution (Ctrl+Shift+B). The TAP file lands in
 * bin\Debug\ and can be run with: dotnet build -t:Execute
 *
 * The C subset has no separate link step: every .c file in the project is
 * compiled into the program, and <oric.h> provides screen, keyboard and
 * string helpers. Only the functions this file calls are emitted.
 */

#include <oric.h>

int main(void)
{
    oric_cls();
    oric_puts(0, 0, "$safeprojectname$");
    oric_puts(2, 0, "HELLO FROM C");

    for (;;) { }
}
