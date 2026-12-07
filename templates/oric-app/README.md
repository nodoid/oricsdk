# Oric 6502 application

A starter project for the Oric SDK for .NET.

```
dotnet build
dotnet build -t:Execute     # needs Oricutron or ORIC_EMULATOR
```

The build produces `bin/Debug/OricApp.tap`, an auto-running machine code tape
file that loads at `$0600`.

Project properties (see `OricApp.csproj`):

| Property | Default | Meaning |
| --- | --- | --- |
| `OricTarget` | `atmos` | Machine to build for: `oric1`, `atmos`, `stratos` or `telestrat` |
| `OricLinkAddress` | `$0600` | Address the program is linked at |
| `OricEntrySymbol` | `main` | Symbol called by the generated start-up stub |
| `OricLinkRuntime` | `true` | Emit the `JSR entry / RTS` stub, like OSDK's `header.s` |
| `OricAutoRun` | `true` | Set the tape auto-run flag |
| `OricTapeName` | `$(AssemblyName)` | Name written into the tape header (max 17 characters) |
| `OricDefines` | | Semicolon separated `NAME` or `NAME=VALUE` preprocessor defines |
| `OricIncludePaths` | | Semicolon separated extra include directories |
