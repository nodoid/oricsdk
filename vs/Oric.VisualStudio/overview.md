# Oric SDK for .NET

*by Paul F. Johnson*

Write Oric-1 and Oric Atmos software in Visual Studio and get a bootable tape out
of Ctrl+Shift+B.

This extension adds the project and item templates, snippets and launch profile;
the actual compiling, assembling and tape building is done by the `Oric.Sdk`
MSBuild project SDK, so build errors and warnings flow into the Error List like
any other C# project.

## What you get

| Asset | Description |
| --- | --- |
| Project template | **Oric 6502 Application** — an assembly-language program |
| Project template | **Oric C Application** — C plus a hand-written startup |
| Item template | **Oric assembly file** (`.s`) |
| Item template | **Oric C file** (`.c`) |
| Item template | **Oric C header** (`.h`) |
| Item template | **Oric include file** (`.inc`) |
| Code snippets | `oricmain`, `oricputs`, `orickey` |
| Launch profile | F5 in the emulator with the freshly built tape loaded |

Output lands in `bin\<Configuration>\NAME.tap`, with the autostart flag set so
the tape runs on a real machine or in an emulator.

## Requirements

- Windows with Visual Studio 2022 (17.0 or later) or Visual Studio 2026 — amd64
  and arm64 are both listed in the manifest.
- The .NET SDK, for MSBuild and the project SDK mechanism.
- The `Oric.Sdk` NuGet package, which generated projects reference as
  `Sdk="Oric.Sdk/1.0.0"`. Add a NuGet source that carries it before the first
  build; see the project's README for the current feed.
- Optional: Oricutron or another Oric emulator, for F5. Set `ORIC_EMULATOR` to
  the emulator executable if it is not on `PATH`.

## Getting started

1. **File → New → Project**, pick **Oric 6502 Application** or
   **Oric C Application**.
2. Press Ctrl+Shift+B. The tape is written to `bin\Debug\`.
3. Press F5 to build and hand the tape to the emulator.

## Notes

- No VSPackage is loaded: everything is templates, snippets and MSBuild, so the
  extension is small and starts no background code.
- The extension does not include a 6502 debugger; breakpoints and stepping
  happen in your emulator, not in Visual Studio.

## Links

- Source, samples and documentation: <https://github.com/nodoid/oricsdk>
- Issues: <https://github.com/nodoid/oricsdk/issues>

Released under the **DILLIGAF** license — *Do I Look Like I Give A F\*\*\** —
Copyright (c) 2026 Paul F. Johnson. The full text ships with the extension as
`LICENSE.txt` and is in the repository's `LICENSE` file.
