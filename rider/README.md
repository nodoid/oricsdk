# Oric SDK for Rider

JetBrains Rider support for Oric-1, Atmos, Stratos and Telestrat projects. Like
the Visual Studio extension this is template-and-editor only: building is done by the
`Oric.Sdk` MSBuild project SDK, which Rider drives through its normal .NET build.

## What the plugin adds

| Asset | Description |
| --- | --- |
| New Oric Project action | **File → New Oric Project...** (also under **Tools**) asks for the template, the target machine, a name and a folder, then runs `dotnet new ... --target <machine>`; the project opens with `OricTarget` already set |
| TextMate grammar | Syntax highlighting for 6502 assembly in `.s` and `.inc`: mnemonics, directives, `#define`/`#include`, labels, hex and binary numbers, `;` comments |
| Live templates | `oricmain`, `oricputs`, `orickey` for Oric C, in every file type |

## What Rider provides on its own

- **New Solution → Oric 6502 application / Oric C application**, once the
  `Oric.Templates` package is installed *for the user account Rider runs as*
  (`dotnet new install Oric.Templates`). Where Rider surfaces `dotnet new`
  templates, the dialog also asks for the target machine (Oric-1, Atmos, Stratos
  or Telestrat) and writes it to the project as `OricTarget`. Rider builds that
  read templates from their bundled folders only will not list them; use the
  plugin's **New Oric Project...** action instead, which runs the same command.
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
⚙ → Install Plugin from Disk**, or copy the archive's `OricSDK` folder into the
IDE configuration directory (`%APPDATA%\JetBrains\Rider<version>\plugins\`).

`rider64.exe installPlugins <path>` does *not* install a local zip: the command
takes plugin ids, so it answers `unknown plugins: [...]` and does nothing.

`RIDER_HOME` must contain `lib/` and `plugins/textmate-plugin/lib/` — the jars
the build compiles against. Rider 2026.3 ships no bundled JBR and its classes are
Java 25, so build with a JDK 25 and set `JAVAC` and `JAR` if it is not on `PATH`:

```powershell
.\rider\build-plugin.ps1 -Javac C:\JDK\bin\javac.exe -Jar C:\JDK\bin\jar.exe
```

## Limitations

- No 6502 debugger: Rider's debugger targets .NET, not the Oric.
- The plugin does not add a run configuration type; start the emulator from a
  terminal or add an External Tool for `dotnet build -t:Execute`.
