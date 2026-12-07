#!/usr/bin/env bash
# Builds the Visual Studio extensions from the template sources.
#
# Two packages are produced:
#   artifacts/Oric.VisualStudio.vsix       targets Visual Studio 2022 (17.x)
#   artifacts/Oric.VisualStudio-2026.vsix  targets Visual Studio 2026 (18.x)
#
# A VSIX is an OPC (zip) package: the manifest plus the payload files.
set -euo pipefail

here=$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)
root=$(cd "$here/.." && pwd)
source="$here/Oric.VisualStudio"

build_vsix() (
    set -euo pipefail

    manifest=$1
    out=$2
    target=$3

    work=$(mktemp -d)
    trap 'rm -rf "$work"' EXIT

    mkdir -p "$work/ProjectTemplates" "$work/ItemTemplates" "$work/Snippets/OricC"
    mkdir -p "$(dirname "$out")"

    (cd "$source/ProjectTemplates/OricAssembly" && zip -q -r "$work/ProjectTemplates/OricAssembly.zip" .)
    (cd "$source/ProjectTemplates/OricC" && zip -q -r "$work/ProjectTemplates/OricC.zip" .)
    (cd "$source/ItemTemplates/OricAssemblyFile" && zip -q -r "$work/ItemTemplates/OricAssemblyFile.zip" .)
    (cd "$source/ItemTemplates/OricCFile" && zip -q -r "$work/ItemTemplates/OricCFile.zip" .)
    (cd "$source/ItemTemplates/OricCHeader" && zip -q -r "$work/ItemTemplates/OricCHeader.zip" .)
    (cd "$source/ItemTemplates/OricIncludeFile" && zip -q -r "$work/ItemTemplates/OricIncludeFile.zip" .)

    # Code snippets are installed through a pkgdef that registers the folder with
    # the C/C++ CodeExpansions path.
    cp "$source/Snippets/OricC/"* "$work/Snippets/OricC/"

    # Marketplace listing assets: the 128x128 icon, the overview page, the
    # license text and the release notes the installer displays.
    cp "$source/icon.png" "$source/overview.md" "$source/release-notes.txt" "$work/"
    cp "$root/LICENSE" "$work/LICENSE.txt"

    cp "$manifest" "$work/extension.vsixmanifest"
    cp "$source/[Content_Types].xml" "$work/[Content_Types].xml"

    if ! grep -qF "Version=\"$target\"" "$work/extension.vsixmanifest"; then
        echo "VSIX validation failed: manifest does not target $target" >&2
        exit 1
    fi

    rm -f "$out"
    (cd "$work" && zip -q -X -r "$out" .)

    echo "==> Validating $(basename "$out")"
    entries=$(unzip -Z1 "$out")
    for entry in \
        "extension.vsixmanifest" \
        "[Content_Types].xml" \
        "ProjectTemplates/OricAssembly.zip" \
        "ProjectTemplates/OricC.zip" \
        "ItemTemplates/OricAssemblyFile.zip" \
        "ItemTemplates/OricCFile.zip" \
        "ItemTemplates/OricCHeader.zip" \
        "ItemTemplates/OricIncludeFile.zip" \
        "Snippets/OricC/OricC.pkgdef" \
        "Snippets/OricC/oric_main.snippet" \
        "Snippets/OricC/oric_puts.snippet" \
        "Snippets/OricC/oric_key.snippet" \
        "icon.png" \
        "overview.md" \
        "LICENSE.txt" \
        "release-notes.txt"; do
        if ! grep -qxF "$entry" <<<"$entries"; then
            echo "VSIX validation failed: missing $entry" >&2
            exit 1
        fi
    done

    for template in "$work"/ProjectTemplates/*.zip "$work"/ItemTemplates/*.zip; do
        listing=$(unzip -Z1 "$template")
        if ! grep -q '\.vstemplate$' <<<"$listing"; then
            echo "VSIX validation failed: $(basename "$template") has no .vstemplate" >&2
            exit 1
        fi
        files=$(grep -v '/$' <<<"$listing" | wc -l | tr -d ' ')
        if [ "$files" -lt 2 ]; then
            echo "VSIX validation failed: $(basename "$template") has no template payload" >&2
            exit 1
        fi
    done

    if ! grep -qF '[$RootKey$\Languages\CodeExpansions\C/C++\Paths]' "$work/Snippets/OricC/OricC.pkgdef" ||
       ! grep -qF '"Oric C"="$PackageFolder$\Snippets\OricC"' "$work/Snippets/OricC/OricC.pkgdef"; then
        echo "VSIX validation failed: OricC.pkgdef does not register the snippet folder" >&2
        exit 1
    fi

    echo "Built and validated $out"
    unzip -l "$out"
)

build_vsix \
    "$source/source.extension.vsixmanifest" \
    "$root/artifacts/Oric.VisualStudio.vsix" \
    '[17.0,18.0)'

manifest_2026=$(mktemp)
trap 'rm -f "$manifest_2026"' EXIT
sed 's/Version="\[17\.0,18\.0)"/Version="[18.0,19.0)"/g' \
    "$source/source.extension.vsixmanifest" > "$manifest_2026"

build_vsix \
    "$manifest_2026" \
    "$root/artifacts/Oric.VisualStudio-2026.vsix" \
    '[18.0,19.0)'
