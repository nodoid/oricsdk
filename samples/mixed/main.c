/* MIXED - C calling an assembly routine, which calls back into C.
 *
 *     dotnet build samples/mixed
 *
 * Both languages share one ABI: 16 bit arguments in __arg0..__arg15 (argument i
 * at __arg{2i}), result in A (low) and X (high). See helpers.s.
 */

#include <oric.h>

/* Implemented in helpers.s. */
int asm_multiply(int a, int b);

/* Called from helpers.s through the same ABI. */
int c_bias(int value)
{
    return value + 1;
}

int main(void)
{
    int value;

    value = asm_multiply(6, 7);

    oric_cls();
    oric_locate(0, 0);
    putchar('0' + value / 10);
    putchar('0' + value % 10);
    putchar(10);
    oric_puts(2, 0, "ASM CALLS C");

    for (;;) { }
}
