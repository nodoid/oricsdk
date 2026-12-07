# Builds the Oric SDK for .NET on Windows: libraries, tests, CLI, NuGet packages and VSIX.
param(
    [string]$Configuration = 'Release'
)

$ErrorActionPreference = 'Stop'
Set-Location $PSScriptRoot

$tool = Join-Path $PSScriptRoot 'artifacts\tool'
$packages = Join-Path $PSScriptRoot 'artifacts\packages'

Write-Host "==> Restoring and building ($Configuration)"
dotnet build OricSdk.slnx -c $Configuration --nologo
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }

Write-Host "==> Running tests"
dotnet test tests\Oric.Core.Tests -c $Configuration --no-build --nologo
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }

Write-Host "==> Publishing the oric tool"
Remove-Item $tool -Recurse -Force -ErrorAction SilentlyContinue
dotnet publish src\Oric.Cli -c $Configuration -o $tool --nologo
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }

Write-Host "==> Packing NuGet packages"
Remove-Item $packages -Recurse -Force -ErrorAction SilentlyContinue
New-Item -ItemType Directory -Force -Path $packages | Out-Null
dotnet pack src\Oric.Core -c $Configuration -o $packages --nologo
dotnet pack src\Oric.Sdk -c $Configuration -o $packages "-p:OricToolDir=$tool\" --nologo
dotnet pack src\Oric.Cli -c $Configuration -o $packages --nologo
dotnet pack src\Oric.Templates -c $Configuration -o $packages --nologo

Write-Host "==> Building the Visual Studio extension"
$vsix = Join-Path $PSScriptRoot 'artifacts\Oric.VisualStudio.vsix'
$work = Join-Path ([System.IO.Path]::GetTempPath()) ("oricsdk-vsix-" + [guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Force -Path "$work\ProjectTemplates", "$work\ItemTemplates" | Out-Null

Compress-Archive -Path 'vs\Oric.VisualStudio\ProjectTemplates\OricAssembly\*' -DestinationPath "$work\ProjectTemplates\OricAssembly.zip"
Compress-Archive -Path 'vs\Oric.VisualStudio\ItemTemplates\OricAssemblyFile\*' -DestinationPath "$work\ItemTemplates\OricAssemblyFile.zip"
Compress-Archive -Path 'vs\Oric.VisualStudio\ItemTemplates\OricIncludeFile\*' -DestinationPath "$work\ItemTemplates\OricIncludeFile.zip"
Copy-Item 'vs\Oric.VisualStudio\source.extension.vsixmanifest' "$work\extension.vsixmanifest"
Copy-Item 'vs\Oric.VisualStudio\[Content_Types].xml' "$work\[Content_Types].xml"

Remove-Item $vsix -Force -ErrorAction SilentlyContinue
Compress-Archive -Path "$work\*" -DestinationPath $vsix
Remove-Item $work -Recurse -Force

Write-Host "==> Building the samples against the packed SDK"

# The package version stays 1.0.0 while developing, so drop the extracted copy to make
# NuGet pick up the freshly packed SDK.
Remove-Item (Join-Path $env:USERPROFILE '.nuget\packages\oric.sdk') -Recurse -Force -ErrorAction SilentlyContinue
dotnet build samples\hello -c $Configuration --nologo
dotnet build samples\disk -c $Configuration -t:OricDsk --nologo

# The same source built for a 48K and a 64K machine.
Write-Host "==> Building the target samples"
dotnet build samples\targets\oric1 -c $Configuration --nologo
dotnet build samples\targets\telestrat -c $Configuration --nologo

Write-Host ''
Write-Host 'Artifacts:'
Get-ChildItem $packages, $vsix, "samples\hello\bin\$Configuration\*.tap", "samples\disk\bin\$Configuration\*.dsk" -ErrorAction SilentlyContinue | ForEach-Object { Write-Host $_.FullName }
