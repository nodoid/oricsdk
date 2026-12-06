# $safeprojectname$

An Oric-1 / Oric Atmos program written in C and built with the Oric SDK for
.NET.

- **Build** (Ctrl+Shift+B) compiles the `.c` files with `oric cc` and writes
  `bin\<Configuration>\$safeprojectname$.tap`.
- **Run** with `dotnet build -t:Execute`, which launches Oricutron with the tape
  (set `ORIC_EMULATOR` or the `OricEmulator` property to use another emulator).
- The generated 6502 assembly is kept in
  `obj\<Configuration>\$safeprojectname$.s` for inspection.

`<oric.h>` is a runtime (strings, memory, 40x28 text screen and the keyboard
matrix). Only the functions and globals the program reaches are compiled into
the output, so an unused helper costs nothing.

Add `.s` files to the project to call hand-written assembly from C (and C from
assembly). Arguments are passed in `__arg0`..`__arg15` (argument *i* in
`__arg{2i}`, little endian) and results come back in A (low) and X (high).

The subset supports `char` (unsigned 8 bit), `int` (signed 16 bit), pointers,
arrays, functions, `if`/`else`, `while`, `do`/`while`, `for`, `break`,
`continue`, `return`, the usual operators and string literals. Not supported:
structs, unions, enums, `switch`, `goto`, function pointers, `long`, and
recursion (locals and parameters are static per function).

Useful project properties:

| Property | Default | Meaning |
| --- | --- | --- |
| `OricLinkAddress` | `$0600` | Link address |
| `OricEntrySymbol` | `main` | C function called by the start-up stub |
| `OricLinkRuntime` | `true` | Emit the `JSR entry / RTS` stub (`false` for full control) |
| `OricAutoRun` | `true` | Set the tape auto-run flag |
| `OricTapeName` | project name | Tape header name, max 17 characters |
| `OricDefines` | | `NAME` or `NAME=VALUE` defines, separated by `;` |
| `OricIncludePaths` | | Extra include directories, separated by `;` |
| `OricEmulator` | | Emulator executable used by the `Execute` target |
