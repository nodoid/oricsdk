#!/usr/bin/env bash
# Installs the Oric SDK packages into ~/.oricsdk/packages and registers the feed.
set -euo pipefail

root=$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)
packages=${1:-"$root/artifacts/packages"}
target="$HOME/.oricsdk/packages"
dotnet=${DOTNET:-dotnet}

mkdir -p "$target"
cp "$packages"/*.nupkg "$target/"
echo "Copied packages to $target"

"$dotnet" nuget remove source oricsdk >/dev/null 2>&1 || true
"$dotnet" nuget add source "$target" --name oricsdk
echo "Registered NuGet source 'oricsdk'."
echo
echo "Create a project with: dotnet new install $root/templates/oric-app && dotnet new oric-app"
