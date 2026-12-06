/* HELLO FROM C - built with the Oric.Sdk MSBuild targets:
 *     dotnet build samples/hello-c
 * or directly:
 *     oric cc samples/hello-c/main.c samples/hello-c/message.c -o HELLO.tap
 *
 * The program is split over two .c files to show that the project SDK compiles
 * and links every source file in the project into one tape.
 */

#include <oric.h>

void show_message(int row, char *text);

int main(void)
{
    oric_cls();
    show_message(0, "HELLO FROM C");
    show_message(2, "ORIC SDK");
    oric_locate(4, 0);
    puts("BUILT BY MSBUILD");

    for (;;) { }
}
