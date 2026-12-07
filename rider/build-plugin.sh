#!/usr/bin/env bash
# Builds the Rider plugin into artifacts/Oric.Rider.zip.
#
# The plugin is two small classes plus resources, so it is compiled with javac
# against a Rider installation instead of pulling the whole IntelliJ Platform
# through Gradle. Point RIDER_HOME at a Rider install (the folder containing
# build.txt and lib/):
#
#   RIDER_HOME=/path/to/rider ./rider/build-plugin.sh
#
# The TextMate support reads a bundle from disk, so the bundle ships next to the
# jar: OricSDK/lib/oric-rider.jar plus OricSDK/textmate/Oric.tmbundle.
set -euo pipefail

here=$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)
root=$(cd "$here/.." && pwd)
plugin="$here/plugin"

runtime=${RIDER_HOME:-}
if [ -z "$runtime" ] || [ ! -d "$runtime/lib" ]; then
    echo "Set RIDER_HOME to a Rider installation (lib/ missing)." >&2
    exit 1
fi

javac=${JAVAC:-javac}
jar=${JAR:-jar}

work=$(mktemp -d)
trap 'rm -rf "$work"' EXIT

classpath="$runtime/lib/*"
for extra in "$runtime"/plugins/textmate-plugin/lib/modules/*.jar "$runtime"/plugins/textmate-plugin/lib/*.jar; do
    [ -e "$extra" ] && classpath="$classpath:$extra"
done

mkdir -p "$work/classes" "$work/dist/OricSDK/lib" "$work/dist/OricSDK/textmate"

echo "==> Compiling"
find "$plugin/src" -name '*.java' > "$work/sources.txt"
"$javac" --release "${JAVA_RELEASE:-25}" -encoding UTF-8 -cp "$classpath" -d "$work/classes" @"$work/sources.txt"

echo "==> Packing the platform jar"
cp -R "$plugin/resources/META-INF" "$plugin/resources/liveTemplates" "$work/classes/"
"$jar" --create --file "$work/dist/OricSDK/lib/oric-rider.jar" -C "$work/classes" .

echo "==> Copying the TextMate bundle"
cp -R "$plugin/resources/textmate/Oric.tmbundle" "$work/dist/OricSDK/textmate/"

echo "==> Building the plugin zip"
mkdir -p "$root/artifacts"
rm -f "$root/artifacts/Oric.Rider.zip"
(cd "$work/dist" && zip -q -r "$root/artifacts/Oric.Rider.zip" OricSDK)

echo "Built $root/artifacts/Oric.Rider.zip"
unzip -l "$root/artifacts/Oric.Rider.zip"
