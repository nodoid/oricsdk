# Oric SDK for Visual Studio

The extension is deliberately template-only: no VSPackage assembly is needed, so
the VSIX builds on any OS and installs into any Visual Studio 2022 edition. A
separate package targets Visual Studio 2026. The actual build work is done by the
`Oric.Sdk` MSBuild project SDK, which gives you Build / Rebuild / Clean and Error
List integration inside Visual Studio.

## Contents

| Asset | Description |
| --- | --- |
| Project template | **Oric 6502 Application** (C# project group) |
| Project template | **Oric C Application** (C# project group) |
| Item template | **Oric assembly file** (`.s`) |
| Item template | **Oric C file** (`.c`) |
| Item template | **Oric C header** (`.h`) |
| Item template | **Oric include file** (`.inc`) |
| Code snippets | **Oric C** (`oricmain`, `oricputs`, `orickey`) |
| Launch profile | `Properties/launchSettings.json` — F5 builds the tape and opens it in the emulator |

## Build

```bash
./build.sh                 # or .\build.ps1 on Windows
```

This produces `artifacts/Oric.VisualStudio.vsix` (Visual Studio 2022) and
`artifacts/Oric.VisualStudio-2026.vsix` (Visual Studio 2026) together with the
NuGet packages. The VSIX embeds the templates; the packages must be reachable as
a NuGet source because the generated project declares `Sdk="Oric.Sdk/1.0.0"`.

## Publishing to the Marketplace

The listing metadata lives in `vs-publish.json`; the icon (`icon.png`) and the
overview page (`overview.md`) are embedded in both VSIX packages as the
`Icons.Default` and `Content.Details` assets. Publishing itself needs Windows,
because `VsixPublisher.exe` ships with the Visual Studio SDK:

```powershell
$env:VS_MARKETPLACE_TOKEN = '<marketplace PAT>'
.\vs\publish-vsix.ps1            # uploads both payloads
.\vs\publish-vsix.ps1 -DryRun    # prints the commands without uploading
```

- Create the publisher at <https://marketplace.visualstudio.com/manage> first.
  Its ID must equal `publisher` in `vs-publish.json` and `Publisher` in
  `source.extension.vsixmanifest` (currently `OricSDK.NET`). The author shown on
  the listing is that publisher's display name, so set it to `Paul F. Johnson`.
- Both packages embed the repository `LICENSE` as `LICENSE.txt` (the DILLIGAF
  license, Copyright 2026 Paul F. Johnson), declared through the `License`
  element and the `Content.License` asset, so the installer shows it as the
  license terms.
- `release-notes.txt` ships as the manifest's `ReleaseNotes`, which the Visual
  Studio installer and Extension Manager show. Keep its top heading in step with
  `Identity Version` before publishing a new version.
- The first upload creates the entry and the second attaches the 2026 package to
  it as an extra payload, so the listing stays a single entry for both Visual
  Studio versions. The script uploads the 2022 package first for that reason.
- Marketplace keys a payload on publisher, internal name, installation target
  and version, so raise `Identity Version` in `source.extension.vsixmanifest`
  before re-publishing a target; an existing version cannot be replaced.

## Visual Studio 2026

Use `Oric.VisualStudio-2026.vsix`. Its manifest targets
`Microsoft.VisualStudio.Community` **18.0 to 18.x** for both `amd64` and `arm64`;
the default package targets 17.0 to 17.x. The payload is otherwise identical, so
the templates and snippets behave the same way.

The 2026 package was tested on Visual Studio Community 2026 **18.12.1** (amd64):
the VSIX installs, and **Visual C++ → Oric C** appears in Code Snippets Manager.
The two project templates did not appear in **Create a new project**, even after
copying them to `Documents\Visual Studio 2026` and running
`devenv.exe /installvstemplates`; template discovery on 2026 is therefore still
unverified.

An end-to-end check with `samples/invaders` on the same installation:

- `VSIXInstaller.exe /admin /quiet` installed `Oric.VisualStudio-2026.vsix`
  with exit code 0.
- The sample built with both `dotnet build` and Visual Studio's own
  `MSBuild.exe`, writing `INVADERS.tap` (924 bytes, autorun on).
- The tape loaded and ran in Oricutron 1.2 for Windows (`CLOAD`, `RUN`),
  showing the game screen with `SCORE 00 ALIENS 40`.
- The project loads in Solution Explorer (**1 of 1 project**, no fault banner)
  and builds from the IDE: Ctrl+Shift+B writes `bin\Debug\INVADERS.tap`, with an
  empty Error List.

Earlier builds of the SDK could not be loaded by Visual Studio at all: opening
`OricApp.csproj` reported *"The project file cannot be opened by the project
system, because it is missing some critical imports or the referenced SDK cannot
be found."* MSBuild resolved `Oric.Sdk` fine, so the project system was rejecting
a bare custom SDK that has no standard .NET evaluation. `Oric.Sdk` now derives
from `Microsoft.NET.Sdk`:

- `Sdk.props` imports `Microsoft.NET.Sdk`'s props and sets a placeholder
  `TargetFramework` (`netstandard2.1`), which the project system requires. The
  framework is never compiled or referenced; `netstandard2.1` is chosen because
  its targeting pack ships with every .NET SDK, so an Oric project restores with
  no NuGet sources of its own.
- `Sdk.targets` imports `Microsoft.NET.Sdk`'s targets first, then replaces `Build`,
  `Rebuild` and `Clean` with the Oric toolchain and turns `CoreCompile` into an
  empty target. `TargetPath` is published as the absolute path of the `.tap`, and
  the `.s`/`.c` files are also `None` items so Solution Explorer lists them.

Output paths are unchanged (`bin\<Configuration>\NAME.tap`). Samples of every kind
(assembly, C, mixed, disk) still build against the changed SDK.

If the project templates do not appear, use the same user-template fallback
with the 2026 version:

```powershell
.\install-user-templates.ps1 -VsixPath ..\release\Oric.VisualStudio-2026.vsix -VsVersion 2026
```

## Install

1. Pack (`.\build.ps1`), then run `..\install.ps1` from this folder (or
   `.\install.ps1` from the repository root). It copies the `.nupkg` files to
   `%USERPROFILE%\.oricsdk\packages`, registers that folder as a NuGet source,
   installs the templates and snippets into the user's Visual Studio folders,
   and launches the VSIX installer. Use `-SkipUserTemplates` to skip the copy.
2. Restart Visual Studio (the VSIX installer asks you to close it first).
3. **File > New > Project**, search for *Oric*, pick **Oric 6502 Application**
   or **Oric C Application**.

Build with Ctrl+Shift+B; the tape file is written to `bin\Debug\`.

### Template fallback on redirected profiles

Visual Studio reads user templates from the *Documents* known folder, which is
not always `%USERPROFILE%\Documents`. On a Parallels VM, for example, it can be
`C:\Mac\Home\Documents`. `install.ps1` handles this through
`install-user-templates.ps1`, which resolves `GetFolderPath('MyDocuments')` and
copies the templates and snippets there. Run it directly after installing only
the VSIX:

```powershell
.\vs\install-user-templates.ps1
```

Some Visual Studio installations do not surface project-template assets from a
template-only VSIX at all (a minimal single-template VSIX reproduced this). The
user-template copy above is the reliable path there. The VSIX still provides
the item templates and snippet registration on installations that load
extension assets normally.

To copy manually, take the zips from the installed extension (or from the
VSIX) into the real template folders:

```powershell
$docs = [Environment]::GetFolderPath('MyDocuments')
$vs = Join-Path $docs 'Visual Studio 2022\Templates'
Copy-Item .\ProjectTemplates\*.zip (Join-Path $vs 'ProjectTemplates')
Copy-Item .\ItemTemplates\*.zip (Join-Path $vs 'ItemTemplates')
```

The same applies to snippets: the VSIX registers them under C/C++, so the
**C/C++** language is only listed by Code Snippets Manager when the C++ workload
is installed. Without it, copy the `.snippet` files to
`%USERPROFILE%\Documents\Visual Studio 2022\Code Snippets\Visual C++\My Code Snippets`
(using the redirected Documents path).

### Install smoke test

`test-vsix-install.ps1` uninstalls any per-user copy, installs the VSIX without
elevation and checks that the project templates, item templates and snippet
pkgdef landed in `%LOCALAPPDATA%\Microsoft\VisualStudio\17.0_*\Extensions`:

```powershell
.\vs\test-vsix-install.ps1 -VsixPath .\artifacts\Oric.VisualStudio.vsix
```

## Notes and limits

- The extension registers no custom language service. Assembly and C files open
  in the text editor with the default plain-text colouring; compiler and
  assembler diagnostics come from the build and appear in the Error List as
  `file(line,col): error ORICxxx`.
- The C project compiles with `oric cc`. Every `.c` file in the project is
  merged into one program, and `.s` files in the same project are linked with
  it. Both languages share one ABI (`__arg0`..`__arg15`, result in A/X); see
  the main README.
- The snippets are installed by the VSIX's `OricC.pkgdef`, which registers the
  `Oric C` folder under the C/C++ CodeExpansions path. After installing, open
  **Edit > IntelliSense > Insert Snippet** (Ctrl+K, X) in a C file, or find
  them in the Code Snippets Manager. The C/C++ language only appears in that
  manager when the C++ workload is installed, so snippet visibility was not
  verified on a VS install without that workload.
- `Sdk="Oric.Sdk/1.0.0"` relies on the NuGet feed being configured. If Visual
  Studio reports the project as unsupported, confirm the feed with
  `dotnet nuget list source` and reload the solution.
- F5 and Ctrl+F5 run the tape in an emulator. The project ships a
  `Properties/launchSettings.json` profile that runs
  `dotnet build -t:Execute`, and `Oric.Sdk` declares the `LaunchProfiles`
  capability so Visual Studio offers it in the debug target dropdown. The
  emulator is a separate process and `ORIC_EMULATOR` selects it; it is started
  from its own directory (so Oricutron finds its ROMs) with the absolute tape
  path. There is no source-level debugging: the output is a tape image, not a
  .NET process.
