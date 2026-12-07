# Target sample

The same `main.s` built for two machines. Each project selects the target, which
the SDK turns into `ORIC_TARGET_<ID>` and the short `<ID>` preprocessor symbol,
and checks the linked image against that machine's RAM.

```bash
dotnet build samples/targets/oric1       # ORIC1.tap, 48K map
dotnet build samples/targets/telestrat   # TELESTRAT.tap, 64K map
```

`main.s` prints the target it was built for, so `oric play
samples/targets/telestrat/bin/Debug/TELESTRAT.tap` shows `TELESTRAT 64K`.
