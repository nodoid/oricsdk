/* Called from main.c; the runtime implementation of <oric.h> is still emitted
 * only once, and only the functions the program reaches are compiled.
 */

#include <oric.h>

void show_message(int row, char *text)
{
    oric_puts(row, 0, text);
}
