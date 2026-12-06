/* Oric C module */

#include <oric.h>

/* Call this from main: the compiler emits only functions that are reachable. */
void module_entry(void)
{
    oric_puts(2, 0, "MODULE");
}
