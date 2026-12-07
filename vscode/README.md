# Oric SDK for .NET

Oric-1 and Oric Atmos development in Visual Studio Code. The compiling, linking
and tape building is done by the `Oric.Sdk` MSBuild project SDK, so the same
project builds from `dotnet`, Rider and this extension.

## What you get

- **Oric assembly language support** for `.s` and `.inc`: mnemonics, directives,
  `#define`/`#include`, labels, hex/binary numbers and `;` comments.
- **Snippets** — `oricmain`, `oricattr`, `oricputs`, `orictable` for assembly and
  `oricmain`, `oricputs`, `orickey` for C.
- **Commands** (press `Ctrl+Shift+P` and type *Oric*):
  - `Oric: Build tape` — `dotnet build` on the project that references `Oric.Sdk`.
  - `Oric: Build and run in emulator` — `dotnet build -t:Execute`.
  - `Oric: New project` — runs `dotnet new` with the assembly or C template, asking for the target machine.

## Getting started

1. Install the templates once:

   ```bash
   dotnet new install Oric.Templates
   ```

   (On this machine they may already be installed by the SDK's `install` script.)

2. `Oric: New project`, pick a template, then the target machine (Oric-1, Atmos,
   Stratos or Telestrat), name it and choose a folder.
3. Open the new folder and run `Oric: Build tape`. The tape appears in
   `bin/Debug/NAME.tap`.
4. `Oric: Build and run in emulator` needs Oricutron on `PATH`, or set
   `oric.emulator` in Settings to the emulator executable.

Projects reference `Oric.Sdk` from NuGet, so a NuGet source carrying that package
has to be configured before the first build. See
<https://github.com/nodoid/oricsdk>.

## Settings

| Setting | Meaning |
| --- | --- |
| `oric.emulator` | Emulator executable, exported as `ORIC_EMULATOR` for the run command. |
| `oric.projectFile` | Project to build when the folder contains more than one. |

There is no 6502 debugger: step through code in your emulator.

## Building this extension

```bash
./vscode/package-vsix.sh     # writes artifacts/Oric.VsCode.vsix
code --install-extension artifacts/Oric.VsCode.vsix
```
