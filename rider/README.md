# Oric SDK for Rider

JetBrains Rider support for Oric-1 and Oric Atmos projects. Like the Visual
Studio extension this is template-and-editor only: building is done by the
`Oric.Sdk` MSBuild project SDK, which Rider drives through its normal .NET build.

## What the plugin adds

| Asset | Description |
| --- | --- |
| TextMate grammar | Syntax highlighting for 6502 assembly in `.s` and `.inc`: mnemonics, directives, `#define`/`#include`, labels, hex and binary numbers, `;` comments |
| Live templates | `oricmain`, `oricputs`, `orickey` for Oric C, in every file type |

## What Rider provides on its own

- **New Solution → Oric 6502 application / Oric C application**, once the
  `Oric.Templates` package is installed (`dotnet new install Oric.Templates`).
- Build, rebuild, clean and the Errors tool window for the generated project,
  because it is a normal `Microsoft.NET.Sdk`-derived project.
- Run the tape with a terminal command (there is no 6502 debugger):

  ```
  dotnet build -t:Execute      # needs Oricutron, or set ORIC_EMULATOR
  ```

## Build the plugin

The plugin is two classes and a few resources, so it compiles with `javac`
against a Rider installation rather than pulling the IntelliJ Platform through
Gradle:

```bash
RIDER_HOME="/c/Users/me/AppData/Local/JetBrains/Toolbox/apps/rider/..." ./rider/build-plugin.sh
```

This writes `artifacts/Oric.Rider.zip`. Install it with **Settings → Plugins →
⚙ → Install Plugin from Disk**, or from the command line:

```powershell
& "$env:LOCALAPPDATA\JetBrains\Toolbox\apps\rider\...\bin\rider64.exe" installPlugins .\artifacts\Oric.Rider.zip
```

`RIDER_HOME` must contain `lib/` and `plugins/textmate/lib/` — the two jars the
build compiles against. Use the JDK 17+ that ships with Rider (`jbr/bin/javac`)
if no other JDK is on `PATH`.

## Limitations

- No 6502 debugger: Rider's debugger targets .NET, not the Oric.
- The plugin does not add a run configuration type; start the emulator from a
  terminal or add an External Tool for `dotnet build -t:Execute`.
