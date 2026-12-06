# $safeprojectname$

An Oric-1 / Oric Atmos program built with the Oric SDK for .NET.

- **Build** (Ctrl+Shift+B) assembles and links the `.s` files and writes
  `bin\<Configuration>\$safeprojectname$.tap`.
- **Run** with `dotnet build -t:Execute`, which launches Oricutron with the tape
  (set `ORIC_EMULATOR` or the `OricEmulator` property to use another emulator).

Useful project properties:

| Property | Default | Meaning |
| --- | --- | --- |
| `OricLinkAddress` | `$0600` | Link address |
| `OricEntrySymbol` | `main` | Symbol called by the start-up stub |
| `OricLinkRuntime` | `true` | Emit the `JSR entry / RTS` stub (`false` for full control) |
| `OricAutoRun` | `true` | Set the tape auto-run flag |
| `OricTapeName` | project name | Tape header name, max 17 characters |
| `OricDefines` | | `NAME` or `NAME=VALUE` defines, separated by `;` |
| `OricIncludePaths` | | Extra include directories, separated by `;` |
| `OricEmulator` | | Emulator executable used by the `Execute` target |
