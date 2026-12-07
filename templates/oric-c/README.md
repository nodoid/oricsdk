# Oric C application

A starter project for the Oric SDK for .NET, written in C.

```
dotnet build
dotnet build -t:Execute     # needs Oricutron or ORIC_EMULATOR
```

The build produces `bin/Debug/OricC.tap`, an auto-running machine code tape file
that loads at `$0600`.

`OricTarget` in `OricC.csproj` selects the machine (`oric1`, `atmos`, `stratos`
or `telestrat`; the default is `atmos`). Every `.c` file in the project is
compiled and linked into the tape, so add sources by creating them next to
`main.c`. `#include <oric.h>` provides the
ROM-backed helpers (`oric_cls`, `oric_locate`, `puts`, `oric_key`, ...).
