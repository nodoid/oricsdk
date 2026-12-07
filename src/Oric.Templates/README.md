# Oric.Templates

`dotnet new` templates for the Oric SDK for .NET. They also show up in Rider's
**New Solution** dialog and in the C# Dev Kit project list in Visual Studio Code.

```bash
dotnet new install Oric.Templates
dotnet new oric-app -n MyGame      # 6502 assembly
dotnet new oric-c   -n MyGameC     # C
dotnet new oric-app -n MyGame --target telestrat   # Oric-1, atmos, stratos or telestrat
cd MyGame && dotnet build          # writes bin/Debug/MyGame.tap
```

Both templates reference `Oric.Sdk` as an MSBuild project SDK, so add a NuGet
source that carries it before the first build. See
<https://github.com/nodoid/oricsdk> for the feed and for the `oric` tool.
