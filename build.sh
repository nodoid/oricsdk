#!/usr/bin/env bash
# Builds the Oric SDK for .NET: libraries, tests, CLI, NuGet packages and VSIX.
set -euo pipefail

root=$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)
cd "$root"

dotnet=${DOTNET:-dotnet}
configuration=${1:-Release}
tool="$root/artifacts/tool"
packages="$root/artifacts/packages"

echo "==> Restoring and building ($configuration)"
"$dotnet" build OricSdk.slnx -c "$configuration" --nologo

echo "==> Building the Visual Studio extension"
bash vs/build-vsix.sh

echo "==> Running tests"
"$dotnet" test tests/Oric.Core.Tests -c "$configuration" --no-build --nologo

echo "==> Publishing the oric tool"
rm -rf "$tool"
"$dotnet" publish src/Oric.Cli -c "$configuration" -o "$tool" --nologo

echo "==> Packing NuGet packages"
rm -rf "$packages"
mkdir -p "$packages"
"$dotnet" pack src/Oric.Core -c "$configuration" -o "$packages" --nologo
"$dotnet" pack src/Oric.Sdk -c "$configuration" -o "$packages" -p:OricToolDir="$tool/" --nologo
"$dotnet" pack src/Oric.Cli -c "$configuration" -o "$packages" --nologo
"$dotnet" pack src/Oric.Templates -c "$configuration" -o "$packages" --nologo

echo "==> Building the samples against the packed SDK"

# The package version stays 1.0.0 while developing, so drop the extracted copy to make
# NuGet pick up the freshly packed SDK.
rm -rf "$HOME/.nuget/packages/oric.sdk"
"$dotnet" build samples/hello -c "$configuration" --nologo
"$dotnet" build samples/hello-c -c "$configuration" --nologo
"$dotnet" build samples/mixed -c "$configuration" --nologo
"$dotnet" build samples/disk -c "$configuration" -t:OricDsk --nologo
"$dotnet" build samples/invaders -c "$configuration" --nologo

# The same source built for a 48K and a 64K machine.
echo "==> Building the target samples"
"$dotnet" build samples/targets/oric1 -c "$configuration" --nologo
"$dotnet" build samples/targets/telestrat -c "$configuration" --nologo

# The C sample is compiled by the 'oric cc' front end rather than the MSBuild SDK.
echo "==> Building the C sample"
mkdir -p "$root/samples/invaders-c/bin/$configuration"
"$tool/oric" cc "$root/samples/hello-c/main.c" "$root/samples/hello-c/message.c" -o "$root/samples/hello-c/bin/$configuration/HELLOC.tap"
"$tool/oric" cc "$root/samples/invaders-c/main.c" "$root/samples/invaders-c/fast.s" -o "$root/samples/invaders-c/bin/$configuration/INVADERS.tap"

echo "==> Building self-booting disks"
"$tool/oric" boot "$root/samples/hello/bin/$configuration/HELLO.tap" -o "$root/artifacts/BOOT.dsk" --tracks 21
"$tool/oric" boot "$root/samples/invaders/bin/$configuration/INVADERS.tap" -o "$root/artifacts/INVADERS.dsk" --tracks 21

echo
echo "Artifacts:"
ls -1 "$packages" "$root/artifacts"/*.vsix "$root/artifacts"/*.dsk "$root"/samples/hello/bin/"$configuration"/*.tap "$root"/samples/hello-c/bin/"$configuration"/*.tap "$root"/samples/mixed/bin/"$configuration"/*.tap "$root"/samples/disk/bin/"$configuration"/*.dsk "$root"/samples/invaders/bin/"$configuration"/*.tap 2>/dev/null || true
