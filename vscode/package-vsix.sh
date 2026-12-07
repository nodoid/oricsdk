#!/usr/bin/env bash
# Packages the VS Code extension into artifacts/Oric.VsCode.vsix.
set -euo pipefail

here=$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)
root=$(cd "$here/.." && pwd)

# The license lives at the repository root; vsce packages from this folder.
cp "$root/LICENSE" "$here/LICENSE.txt"
cd "$here"

npx --yes @vscode/vsce package \
    --out "$root/artifacts/Oric.VsCode.vsix" \
    --no-dependencies

echo "Packaged $root/artifacts/Oric.VsCode.vsix"
