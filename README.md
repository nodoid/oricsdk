# Oric SDK for .NET

**Author:** Paul F. Johnson  
**Licence:** DILLIGAF (see [LICENSE](LICENSE))

A C# port of the Oric SDK toolchain for the Oric-1 and Oric Atmos, with target
profiles for the later Oric Stratos and Telestrat, plus a Visual Studio extension
that creates Oric projects. Targets **.NET 10+**; no Windows or
Wine is required.

It assembles and links 6502 sources and writes a real Oric `.tap` tape image with
a ROM-compatible header, plus Sedoric `.dsk` floppy images, so the result loads
and auto-runs in Oricutron, Euphoric or on real hardware.

```
oric build src/main.s -o HELLO.tap --name HELLO --addr '$0600'
oric info HELLO.tap
oric bas src/HELLO.bas -o HELLO.tap
oric dsk HELLO.tap -o HELLO.dsk --init "CLS:HELLO"
oric boot HELLO.tap -o HELLO.dsk
oric build samples/invaders/main.s -o INVADERS.tap
oric cc samples/invaders-c/main.c samples/invaders-c/fast.s -o INVADERS.tap
oric play INVADERS.tap
```

## What is ported

| OSDK tool | Status in this repo |
| --- | --- |
| `XA` assembler | Ported (`Oric.Core/Asm`): full documented 6502 opcode set, XA/OSDK syntax, macros, conditionals, includes, `.zero`/`.text`/`.bss` sections, local labels, iterative forward reference resolution |
| `link65` linker | Ported into the same pass: files link in order at `$0600` (configurable), symbols shared across modules, `.bss` placed after the image, symbol map |
| `header.s` / `tail.s` | Replaced by a generated 4-byte stub (`JSR entry` / `RTS`); disable with `--no-runtime` |
| `Header` / TAP writer | Ported (`Oric.Core/Tap`): encode, decode, catalogue |
| C compiler (`RCC16`) | Ported as a C89 **subset** (`Oric.Core/C`): preprocessor, parser and 6502 code generator written in C#. `char`, `int`, pointers, arrays, functions, loops and the usual operators; a header-only `<oric.h>` adds string, memory, screen and keyboard helpers. Prints assembly for the existing assembler, so C shares the TAP/DSK pipeline, can be mixed with hand-written assembly through one ABI, and is pruned to reachable code |
| `bas2tap` | Ported (`Oric.Core/Bas`): ROM keyword table, 2-byte line links, labels, auto-numbering, `DATA`/`REM`/string handling, `#define`, BASIC tape header |
| Microdisc boot sector | Ported (`Oric.Core/Dsk/BootableDisk.cs`): position independent loader at track 0 sector 2 that reads the program from sequential sectors and jumps to it, no DOS needed |
| Emulator | Added (`Oric.Emulator`): a small ROM-free Oric (6502, VIA + AY keyboard matrix, 40x28 text ULA) used by `oric play` to run programs without copyrighted ROMs |
| `tap2dsk` | Ported (`Oric.Core/Dsk`): Sedoric slave disks with system sector, VTOC bitmap, directory chain and per-file descriptor sectors. The DOS itself is not bundled |
| `FloppyBuilder`, `PictConv`, `Tap2Wav` | Not ported |

The scope is the "source in, executable out" path: assembler → linker → TAP.

## Repository layout

```
src/Oric.Core/          6502 assembler, linker image builder, TAP codec
src/Oric.Core/Dsk/      ORICDISK container, Sedoric builder and Microdisc boot loader
src/Oric.Core/Bas/      BASIC tokeniser and tape writer (bas2tap port)
src/Oric.Core/C/        C subset compiler: preprocessor, parser and 6502 code generator
src/Oric.Emulator/      ROM-free Oric emulator (CPU, VIA/PSG keyboard, text ULA)
src/Oric.Cli/           'oric' command line tool (build / asm / bas / info / dsk / boot / play / run)
src/Oric.Sdk/           MSBuild project SDK: Sdk.props, Sdk.targets, packed tool
tests/Oric.Core.Tests/  xunit suite (assembler, TAP, expressions, end to end)
templates/oric-app/     'dotnet new oric-app' template
vs/Oric.VisualStudio/   VSIX sources (project + item templates)
samples/hello/          Hello world project built with the MSBuild SDK
samples/hello-c/        hello world in C over two source files, built by the MSBuild SDK
samples/mixed/          C and assembly in one project, sharing the C ABI
samples/disk/           Sedoric disk image with an auto-exec INIST
samples/invaders/       Oric Invaders, a playable text-mode game in assembly
samples/invaders-c/     the same game in C, with its hot loops in fast.s
samples/targets/        one source built for both an Oric-1 and a Telestrat
```

## Requirements

- .NET SDK **10.0 or newer** (the projects target `net10.0`).
- Optionally Oricutron for `oric run` / the `Execute` target.

## Build and test

```bash
./build.sh             # Windows: .\build.ps1
```

This builds everything, runs the tests, publishes the tool, packs `Oric.Core`,
`Oric.Cli`, `Oric.Sdk` and `Oric.Templates` into `artifacts/packages`, builds the
VSIX and builds the sample against the packed SDK. The VS Code extension and the
Rider plugin are built separately (see below): they need Node and a Rider
installation, which the SDK build does not.

```bash
dotnet test tests/Oric.Core.Tests        # 244 tests
```

## Using the CLI

```
oric build <sources...> [-o out.tap] [options]
oric asm   <sources...> [-o out.bin] [options]
oric info  <file.tap>
oric bas   <file.bas> [-o file.tap] [--first n] [--step n] [--no-autorun]
oric cc    <file.c> [-o file.tap] [--emit-asm path] [--addr a] [--entry sym]
oric dsk   <file.tap...> [-o disk.dsk] [options]
oric boot  <file.tap> [-o disk.dsk] [--tracks n] [--name name]
oric dsk-info <file.dsk>
oric run   <file.tap> [--emulator path]
oric play  <file.tap> [--instructions n] [--headless] [--frames n] [--script "f=key,..."]
```

Build options:

| Option | Default | Meaning |
| --- | --- | --- |
| `-o`, `--output` | first source with `.tap` | Output file |
| `--name` | output file name | Tape name (17 characters max) |
| `--addr` | `$0600` | Link address (quote it in a POSIX shell: `'$0600'`) |
| `--entry` | `main` | Symbol called by the start-up stub |
| `--no-runtime` | off | Do not emit the stub; the image starts at `--addr` |
| `--no-autorun` | off | Clear the tape auto-run flag |
| `-I`, `--include` | | Extra include directory (repeatable) |
| `-D`, `--define` | | Preprocessor symbol, `NAME` or `NAME=VALUE` |
| `--map`, `--map-file` | | Print or write the symbol map |
| `--format` | `tap` | `tap`, `bin` or `dsk` |
| `--label` | tape name | Sedoric disk label (21 characters max) |
| `--init` | `CLS:<name>` | Sedoric INIST commands, run at boot |
| `--tracks` | `21` | Minimum track count for disk output (21–80) |

`ORIC_EMULATOR` names the emulator used by `oric run`. The emulator is started
from its own directory, so it finds the ROMs and menus it loads relative to its
executable, and it is given the absolute tape path (Oricutron autodetects it).

### Machine targets

`oric build`, `oric cc` and `oric play` take `--target`, which selects the machine
the program is for; `oric targets` prints the list. The default is `atmos`.

| Target | Machine | Year | RAM | ROM | Notes |
| --- | --- | --- | --- | --- | --- |
| `oric1` | Oric-1 | 1983 | 48K | BASIC 1.0 at `$C000` | 16K board not targeted: no RAM above `$3FFF`, no disk interface |
| `atmos` | Oric Atmos | 1984 | 48K | BASIC 1.1 at `$C000` | Same map as the 48K Oric-1; 16K overlay RAM behind the ROM, shown by ROMDIS |
| `stratos` | Oric Stratos (IQ164) | 1985 | 64K | cartridges paged into `$C000` | Prototype only; second 6522 VIA at `$0320` |
| `telestrat` | Oric Telestrat | 1986 | 64K | Telemon in bank 7, HyperBASIC in bank 6 | Second VIA at `$0320`, 6551 ACIA at `$031C`, disk standard |

All four keep the 40x28 text screen at `$BB80` and the character set at `$B400`;
the Stratos and Telestrat page `$C000-$FFFF` in eight 16K banks, bank 0 being the
top 16K of internal RAM. The target injects `ORIC_TARGET_<ID>` and the short form
`<ID>` as preprocessor symbols, so one source tree can hold per-machine code:

```asm
#ifdef TELESTRAT
        lda #$00                ; bank 0: internal RAM in the top window
        sta $0321               ; VIA 2 port A selects the bank
#endif
```

The build also checks the linked image, and the `.bss` after it, against the
target's RAM. A program reaching past `$BFFF` on an Oric-1 or Atmos fails with
`ORIC016`; on the Stratos and Telestrat it is accepted with `ORIC017`, because
there the top 16K is a banked window. `samples/targets` builds one source for both
an Oric-1 and a Telestrat. `oric play --target` applies the same RAM size and bank
window. The emulator does not implement cartridge ROMs, the
Telestrat's ACIA/Minitel or the extra VIA beyond bank selection.

## Using the MSBuild project SDK

`Oric.Sdk` turns a project file into an Oric build:

```xml
<Project Sdk="Oric.Sdk/1.0.0">
  <PropertyGroup>
    <AssemblyName>HELLO</AssemblyName>
    <OricLinkAddress>$0600</OricLinkAddress>
    <OricEntrySymbol>main</OricEntrySymbol>
  </PropertyGroup>
</Project>
```

`dotnet build` writes `bin/<Configuration>/HELLO.tap` and a `.map` file. Every
`*.s` in the project directory is compiled by default; override with
`<OricSource Include="..." />`.

Other properties: `OricTarget` (machine, default `atmos`), `OricLinkRuntime`,
`OricAutoRun`, `OricTapeName`, `OricDefines`, `OricIncludePaths`, `OricEmulator`,
`OricExtraArguments`.

Targets: `Build`, `Rebuild`, `Clean`, `Execute` (launch the emulator). In Visual
Studio, F5 and Ctrl+F5 run `Execute` through the project's
`Properties/launchSettings.json` profile.

Diagnostics use the canonical MSBuild form `file(line,col): error ORICxxx: text`,
so they appear in the Visual Studio Error List.

## Visual Studio

`vs/Oric.VisualStudio` builds `artifacts/Oric.VisualStudio.vsix` for Visual Studio
2022, providing **Oric 6502 Application** and **Oric C Application** project
templates plus assembly, C, C header and include item templates, and Oric C
snippets. A Visual Studio 2026 package is produced as
`artifacts/Oric.VisualStudio-2026.vsix` and stored in `release/`. See
[vs/README.md](vs/README.md) for install steps and limitations.

The extension is template-only (no VSPackage), so it builds on any OS; the build
itself runs through the MSBuild SDK. Publishing to the Visual Studio Marketplace
is a Windows step (`vs/publish-vsix.ps1`, listing metadata in
`vs/vs-publish.json`); the details are in [vs/README.md](vs/README.md).

## Rider and Visual Studio Code

Both IDEs work with the same `Oric.Sdk` projects, so the integration is thin:
project templates come from a `dotnet new` pack, and each IDE gets editor support
for the assembly language.

**Templates (all IDEs).** `Oric.Templates` is packed with the other packages:

```bash
dotnet new install artifacts/packages/Oric.Templates.1.0.0.nupkg
dotnet new oric-app -n MyGame      # 6502 assembly
dotnet new oric-c   -n MyGameC     # C
```

Both take `--target oric1|atmos|stratos|telestrat` (default `atmos`), which is
written into the project as `OricTarget`.

Installed templates appear in Rider's **New Solution** dialog and in the C# Dev
Kit project list in VS Code. `install.sh` installs them automatically.

**VS Code.** `vscode/` builds `artifacts/Oric.VsCode.vsix`:

```bash
./vscode/package-vsix.sh
code --install-extension artifacts/Oric.VsCode.vsix
```

It adds a 6502 assembly language for `.s` and `.inc` (mnemonics, directives,
`#define`/`#include`, labels, hex/binary numbers), assembly and C snippets, and
the commands **Oric: Build tape**, **Oric: Build and run in emulator** and
**Oric: New project**. `oric.emulator` sets the emulator path. See
[vscode/README.md](vscode/README.md).

**Rider.** `rider/` builds `artifacts/Oric.Rider.zip`, a plugin with a bundled
TextMate grammar for the same files and the `oricmain`, `oricputs` and `orickey`
live templates. It is compiled with `javac` against a Rider installation rather
than Gradle:

```bash
RIDER_HOME=/path/to/rider ./rider/build-plugin.sh     # Windows: .\rider\build-plugin.ps1
```

Install it from **Settings → Plugins → ⚙ → Install Plugin from Disk**, or copy
the archive's `OricSDK` folder into the IDE's `plugins` directory. The build was
verified with JetBrains' Plugin Verifier against Rider 2026.3 (compatible). See
[rider/README.md](rider/README.md).

Neither IDE integration includes a 6502 debugger: build in the IDE and run the
tape with `dotnet build -t:Execute` (or the VS Code run command).

## Disk images

`oric dsk` converts tape files into a Sedoric (Stratsed) floppy image, following
the same layout as OSDK's `tap2dsk`: system sector and VTOC on track 20, a
directory chain starting at track 20 sector 4, and one descriptor sector per
file listing its data sectors.

```bash
oric dsk build/GAME.tap -o GAME.dsk --label "MY GAME" --init "CLS:GAME"
dotnet build samples/disk -t:OricDsk      # sample project, writes GAME.dsk
oric dsk-info GAME.dsk
```

The image is a **slave** disk: it carries no DOS, so boot a Sedoric Master in
drive A with this image in drive B. Sedoric then runs the `INIST` string, which
is how the program auto-starts. Geometry grows automatically (17 sectors per
track, 21 to 80 tracks) to fit the files.

## BASIC programs

`oric bas` is a port of OSDK's `bas2tap`. It tokenises Oric BASIC into the exact
in-memory form the ROM expects and wraps it in a BASIC tape header starting at
`$0501`, so `CLOAD` followed by `RUN` works, and the auto-run flag makes the
program start on its own.

```bash
oric bas HELLO.bas -o HELLO.tap
oric info HELLO.tap          # HELLO  BASIC  $0501-$0519  AUTORUN
```

Line handling matches the ROM: line numbers are required unless you use labels,
keywords are matched in ROM table order (`PRINT` is `$BA`), keywords inside
strings and `REM` text are left alone, `DATA` items are copied verbatim until
the next `:`, and `'` starts a comment. Labels (`loop:`) may be referenced
anywhere a line number is expected, including forward references:

```basic
start: PRINT "HELLO"
GOTO start
```

Unnumbered lines are numbered automatically from `--first` (default 10) in
steps of `--step` (default 10); `#define NAME value` substitutes text.

## C programs

`oric cc` compiles C straight to 6502 and packages the result exactly like
`oric build` does:

```bash
oric cc HELLO.c -o HELLO.tap --emit-asm HELLO.s
oric play HELLO.tap
```

The compiler is written in C# (`src/Oric.Core/C`): a preprocessor (`#include`,
object-like `#define`, `#ifdef`/`#if`/`#else`/`#endif`), a recursive descent
parser and a code generator that emits assembly for the existing assembler, so
C and assembly share the same linker, TAP and DSK code.

Supported: `char` (unsigned 8 bit), `int` (signed 16 bit), pointers and arrays,
functions with parameters, global and local variables, `if`/`else`, `while`,
`do`/`while`, `for`, `break`, `continue` and `return`; arithmetic, bitwise,
shift, comparison, logical and assignment operators including compound
assignment, `++`/`--`, `?:`, casts, `sizeof`, string literals and constant
global initialisers. Values are 16 bit and `char` is promoted to `int` in
arithmetic.

Not supported: 32 bit `long`, `unsigned int` semantics, structs, unions, enums,
`switch`, `goto`, function pointers, variadic functions, and recursion. Because
the 6502 has no cheap stack frames, locals and parameters are static storage per
function, so a function cannot be re-entered: recursion is not supported.
Sequential nested calls such as `f(f(1))` and `add(add(1, 2), add(3, 4))` do
work, because each call finishes before the next one starts.

### Runtime library

`#include <oric.h>` pulls in a runtime written in the same subset and embedded
in the compiler; there is no separate link step. The implementation is compiled
once even when several files include the header. Code generation prunes to what
the program can reach: unused functions, unused global variables and unused
runtime helpers (multiply, divide, shifts, truth tests) are not emitted:

| Function | Purpose |
| --- | --- |
| `strlen`, `strcmp`, `strcpy`, `memset`, `memcpy` | String and memory helpers |
| `putchar`, `puts` | Console output at a tracked cursor, with wrap and scroll |
| `oric_cls`, `oric_locate`, `oric_putc`, `oric_getc`, `oric_puts` | Direct 40x28 text screen access |
| `oric_scan`, `oric_key_left/right/up/down/space` | Keyboard matrix helpers |

`ORIC_SCREEN`, `ORIC_ROWS`, `ORIC_COLS`, `ORIC_SPACE` and the `ORIC_KEY_*`
column bytes are macros.

### Building C with MSBuild

A project that contains `.c` files is compiled with `oric cc` instead of the
assembler; `.s`/`.asm` files in the same project are linked in:

```bash
dotnet build samples/hello-c     # two C files
dotnet build samples/mixed       # C calling assembly
```

Every `.c` file is compiled and merged into one program, with a single runtime
implementation and duplicate-definition checks. That writes `HELLOC.tap` and
leaves the generated assembly in `obj/Release/HELLOC.s` for inspection. From
the command line, pass C and assembly files together:

```bash
oric cc main.c math.c message.c -o GAME.tap
oric cc main.c helpers.s -o GAME.tap
```

### Mixing C and assembly

`oric cc` accepts `.s` and `.asm` files next to the C sources; the generated C
assembly and the hand-written modules are assembled and linked as one program.
In a mixed project the compiler keeps every C function, because assembly may
call any of them. Both languages share this ABI:

| Item | Convention |
| --- | --- |
| Arguments | 16 bit little endian in `__arg0`..`__arg15`; argument *i* at `__arg{2i}` |
| Limit | 8 arguments |
| Result | A = low byte, X = high byte |
| `char` parameters | low byte of the argument word |

`samples/mixed` exercises both directions: `main.c` calls `asm_multiply`, and
the assembly routine calls the C function `c_bias` back:

```c
int asm_multiply(int a, int b);
int c_bias(int value) { return value + 1; }

value = asm_multiply(6, 7);      /* 6*7 then c_bias adds 1 -> 43 */
```

`helpers.s` reads `__arg0`/`__arg1` and `__arg2`/`__arg3`, computes the product,
then loads the result into A/X, fills `__arg0` and calls `c_bias`. The C
function copies `__arg*` into its parameters on entry.
`samples/invaders-c/fast.s` uses the same ABI for the game's screen loops.

`oric_c.inc` ships with the toolchain (the compiler and `oric build` put it on
the include path) and provides macros for the calling side:

```asm
#include "oric_c.inc"

main
    C_ARG0 20            ; argument 0 = 20
    C_ARG1 22            ; argument 1 = 22
    jsr c_add
    sta $A000            ; result low byte
```

`C_ARG0`..`C_ARG7` load constants or expressions; `C_ARG0_AX`..`C_ARG7_AX`
store a value already in A (low) and X (high).

`samples/invaders-c` is the Invaders game rewritten in C, with `fast.s` providing
the screen clear and alien-row loops through the same ABI:

```bash
oric cc samples/invaders-c/main.c samples/invaders-c/fast.s -o INVADERS.tap
oric play INVADERS.tap --headless --frames 26 --instructions 60000 --script "1=space"
```

The second command prints `SCORE 01  ALIENS 39` with the bottom-row alien
removed, the same check used for the assembly version.

## Self-booting disks

`oric boot` writes a **Microdisc** disk that starts on its own, with no DOS and
no Sedoric master:

```bash
oric boot HELLO.tap -o BOOT.dsk
```

The first tape file is stored from track 0 sector 3; sector 2 holds the boot
loader, which the Microdisc ROM executes. The loader is position independent
(the ROM loads sector 2 at a machine dependent address), talks to the WD1793 at
`$0310`–`$0318`, reads the program into RAM one page per sector, follows track
boundaries, and jumps to the tape's load address. The load address must be page
aligned (`$0600` and up), which the assembler's default already is.

The loader is exercised by the test suite: a small 6502 interpreter plus WD1793
model runs the real boot sector from two different base addresses and checks the
program arrives in memory. It has not been run on physical hardware or in an
emulator with a real Microdisc ROM, so treat first boot on real equipment as
unverified.

## Invaders and the built-in emulator

`samples/invaders` is a playable text-mode Invaders: rows of aliens march down,
the `^` ship moves with the arrow keys, SPACE fires, and Q quits.

```bash
dotnet build samples/invaders        # INVADERS.tap
dotnet build samples/invaders -t:OricDsk
oric boot samples/invaders/bin/Release/INVADERS.tap -o INVADERS.dsk
oric play samples/invaders/bin/Release/INVADERS.tap
```

`oric play` runs the tape in the built-in emulator, so no copyrighted Oric ROM
is needed. It implements the 6502, the documented keyboard scan (AY-3-8912
register 14 selects the column, VIA PB0-PB2 the row, PB3 the pressed bit) and
the 40x28 text screen at `$BB80`. The game scans the same matrix, so it also
works on real hardware and on ROM-based emulators.

For scripted checks, `--headless --frames N --script "10=space,20=left"` runs
without a terminal, presses keys at the given frames and prints the final
screen. `--instructions` sets the CPU budget per frame (default 3000).

The game is 6502 assembly; `samples/invaders-c/main.c` is the same game in C,
built by the C compiler described below. Either way the toolchain itself is
written in C#: assembler, linker, TAP/DSK writers, C compiler and emulator.

## Assembly language

The dialect follows OSDK/XA:

```asm
#define SCREEN $BB80
#include "constants.inc"

        .zero
zp_counter .dsb 1

        .text
main
        lda #$07
        ldx #0
.loop                          ; local label, scoped to 'main'
        sta SCREEN,x
        inx
        cpx #40
        bne .loop
        rts
```

Supported: `*=`/`.org`, `.byte`/`.byt`/`.db`, `.word`/`.dw`, `.text "..."`,
`.asciz`, `.dsb`, `.align`, `.incbin`, `.zero`/`.text`/`.bss` sections,
`.equ`/`=`/`.set`, `.macro name [params]`/`.endm`, `#define`, `#undef`,
`#include`/`.include`, `#ifdef`, `#ifndef`, `#if`, `#else`, `#elif`, `#endif`,
`#error`, `#warning`.

Macros are textual and take comma separated arguments, substituted as whole
words in the body:

```asm
.macro LOAD16 value
    lda #<value
    ldx #>value
.endm

    LOAD16 $BB80
```

The body may use `#if`, includes and other macros; a definition can live in an
included file and stays visible afterwards.

Expressions: `$FF`, `0xFF`, `%1010`, `0b1010`, decimal, `'c'`, `+ - * / % & | ^ << >>`,
`<expr` (low byte), `>expr` (high byte), `*` (current address), parentheses.

Sections: `.text` bytes are stored in the tape image; `.zero` reserves zero page
addresses (default from `$50`, like OSDK) and `.bss` reserves RAM above the image.
Neither is written to tape.

## How it works

1. **Preprocess** each file: includes, object-like macros and conditionals.
2. **Assemble** every file into one shared address space, repeated until symbol
   values stop changing. Repeating passes is what makes forward references and
   zero-page/absolute mode selection converge; unresolved symbols are only
   reported on the final pass.
3. **Link**: text is placed from the link address, `.bss` after the last emitted
   byte, zero page from `$50`. The runtime stub is the first module.
4. **Package**: header byte 2 = `$80` (machine code), byte 3 = `$C7` when
   auto-running, bytes 4–5 end address and 6–7 start address (big endian), three
   `$16` leader bytes and a `$24` sync byte, then `$16`-free name and data.

## Licence

This project is released under the **DILLIGAF Licence**; see [LICENSE](LICENSE).

Copyright (c) 2026 Paul F. Johnson.

The original OSDK is a composite of several licences. This port is an independent
clean-room implementation of the documented formats and the XA syntax; it
contains no OSDK code.
