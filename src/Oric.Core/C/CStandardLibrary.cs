namespace Oric.C;

/// <summary>
/// The C runtime that ships with the compiler. <c>&lt;oric.h&gt;</c> declares the API and
/// its implementation is compiled once, then pruned to the functions a program uses.
/// </summary>
public static class CStandardLibrary
{
    public const string OricHeaderName = "oric.h";

    public static IReadOnlyDictionary<string, string> Files { get; } =
        new Dictionary<string, string>(StringComparer.Ordinal)
        {
            [OricHeaderName] = OricHeader,
        };

    public const string OricHeader = """
        /* oric.h - screen, keyboard and string helpers for the Oric C subset.
         *
         * Include it with:
         *     #include <oric.h>
         *
         * putchar/puts keep a console cursor at row 0, column 0 and scroll the
         * 40x28 text screen when they reach the bottom. Only the functions a
         * program actually calls are compiled into the output.
         */

        #ifndef ORIC_H
        #define ORIC_H

        #define ORIC_SCREEN 0xBB80
        #define ORIC_ROWS   28
        #define ORIC_COLS   40
        #define ORIC_SPACE  32

        #define ORIC_KEY_LEFT  0xDF
        #define ORIC_KEY_RIGHT 0x7F
        #define ORIC_KEY_UP    0xEF
        #define ORIC_KEY_DOWN  0xBF
        #define ORIC_KEY_SPACE 0xFE

        int strlen(char *s);
        void *memset(void *dest, int value, int count);
        void *memcpy(void *dest, void *src, int count);
        char *strcpy(char *dest, char *src);
        int strcmp(char *a, char *b);

        void oric_putc(int row, int col, char ch);
        char oric_getc(int row, int col);
        void oric_puts(int row, int col, char *text);
        void oric_scroll(void);
        void oric_cls(void);
        void oric_locate(int row, int col);

        void putchar(char c);
        void puts(char *text);

        char oric_scan(char column);
        int oric_key_left(void);
        int oric_key_right(void);
        int oric_key_up(void);
        int oric_key_down(void);
        int oric_key_space(void);

        #endif
        """;

    /// <summary>The implementation, compiled once when a program includes the header.</summary>
    public const string OricImplementation = """
        /* Implementation of <oric.h>; the compiler emits only what is called. */

        #define ORIC_SCREEN 0xBB80
        #define ORIC_ROWS   28
        #define ORIC_COLS   40
        #define ORIC_SPACE  32

        int __con_row;
        int __con_col;

        int strlen(char *s)
        {
            int n;
            n = 0;
            while (*s) {
                n++;
                s++;
            }
            return n;
        }

        void *memset(void *dest, int value, int count)
        {
            char *p;
            int i;
            p = (char *)dest;
            for (i = 0; i < count; i++) {
                p[i] = (char)value;
            }
            return dest;
        }

        void *memcpy(void *dest, void *src, int count)
        {
            char *d;
            char *s;
            int i;
            d = (char *)dest;
            s = (char *)src;
            for (i = 0; i < count; i++) {
                d[i] = s[i];
            }
            return dest;
        }

        char *strcpy(char *dest, char *src)
        {
            char *d;
            d = dest;
            while (*src) {
                *d = *src;
                d++;
                src++;
            }
            *d = 0;
            return dest;
        }

        int strcmp(char *a, char *b)
        {
            while (*a && *a == *b) {
                a++;
                b++;
            }
            return *a - *b;
        }

        /* Writes one character at a screen position, row 0..27, column 0..39. */
        void oric_putc(int row, int col, char ch)
        {
            char *screen;
            screen = (char *)ORIC_SCREEN;
            screen[row * ORIC_COLS + col] = ch;
        }

        char oric_getc(int row, int col)
        {
            char *screen;
            screen = (char *)ORIC_SCREEN;
            return screen[row * ORIC_COLS + col];
        }

        /* Writes a zero terminated string without touching the console cursor. */
        void oric_puts(int row, int col, char *text)
        {
            while (*text) {
                oric_putc(row, col, *text);
                text++;
                col++;
            }
        }

        void oric_scroll(void)
        {
            char *screen;
            screen = (char *)ORIC_SCREEN;
            memcpy(screen, screen + ORIC_COLS, ORIC_COLS * (ORIC_ROWS - 1));
            memset(screen + ORIC_COLS * (ORIC_ROWS - 1), ORIC_SPACE, ORIC_COLS);
        }

        void oric_cls(void)
        {
            memset((void *)ORIC_SCREEN, ORIC_SPACE, ORIC_ROWS * ORIC_COLS);
            __con_row = 0;
            __con_col = 0;
        }

        void oric_locate(int row, int col)
        {
            __con_row = row;
            __con_col = col;
        }

        void putchar(char c)
        {
            if (c == 10) {
                __con_col = 0;
                __con_row++;
            } else {
                oric_putc(__con_row, __con_col, c);
                __con_col++;
                if (__con_col >= ORIC_COLS) {
                    __con_col = 0;
                    __con_row++;
                }
            }

            if (__con_row >= ORIC_ROWS) {
                oric_scroll();
                __con_row = ORIC_ROWS - 1;
            }
        }

        void puts(char *text)
        {
            while (*text) {
                putchar(*text);
                text++;
            }
            putchar(10);
        }

        /* Scans one keyboard matrix column; returns non-zero when a key is down. */
        char oric_scan(char column)
        {
            char value;
            *(char *)0x0302 = 0xF7;
            *(char *)0x030F = 0x0E;
            *(char *)0x030C = 0xFF;
            *(char *)0x030C = 0xDD;
            *(char *)0x030F = column;
            *(char *)0x030C = 0xFD;
            *(char *)0x030C = 0xDD;
            *(char *)0x0300 = 0xFC;
            value = *(char *)0x0300;
            return value & 8;
        }

        int oric_key_left(void)  { return oric_scan(0xDF) != 0; }
        int oric_key_right(void) { return oric_scan(0x7F) != 0; }
        int oric_key_up(void)    { return oric_scan(0xEF) != 0; }
        int oric_key_down(void)  { return oric_scan(0xBF) != 0; }
        int oric_key_space(void) { return oric_scan(0xFE) != 0; }
        """;
}
