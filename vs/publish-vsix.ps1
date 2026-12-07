<#
.SYNOPSIS
    Publishes the Oric SDK extensions to the Visual Studio Marketplace.

.DESCRIPTION
    Uploads the VSIX files built by build-vsix.sh / build.ps1 using
    VsixPublisher.exe, which ships with the Visual Studio SDK. The first upload
    creates the Marketplace entry; later payloads (the Visual Studio 2026
    package) are attached to it, so both Visual Studio versions resolve to one
    listing.

    The publisher and Marketplace identity come from vs-publish.json. Create
    that publisher at https://marketplace.visualstudio.com/manage first, and
    make sure the ID matches "publisher" in vs-publish.json and the Publisher
    attribute in source.extension.vsixmanifest.

    A payload is published by publisher + internal name + installation target +
    version. Re-uploading the same version for the same target is rejected:
    bump <Identity Version="..."/> in source.extension.vsixmanifest and rebuild
    before publishing a fix.

.PARAMETER PersonalAccessToken
    Marketplace PAT from Azure DevOps. Defaults to $env:VS_MARKETPLACE_TOKEN.

.EXAMPLE
    $env:VS_MARKETPLACE_TOKEN = '<pat>'
    ./vs/publish-vsix.ps1

.EXAMPLE
    ./vs/publish-vsix.ps1 -Payload artifacts/Oric.VisualStudio.vsix -DryRun
#>
[CmdletBinding()]
param(
    [string[]] $Payload = @(
        'artifacts/Oric.VisualStudio.vsix',
        'artifacts/Oric.VisualStudio-2026.vsix'
    ),
    [string] $PublishManifest = 'vs/vs-publish.json',
    [string] $PersonalAccessToken = $env:VS_MARKETPLACE_TOKEN,
    [string] $VsixPublisher,
    [switch] $DryRun
)

$ErrorActionPreference = 'Stop'

$root = Split-Path -Parent $PSScriptRoot
$manifestPath = Join-Path $root $PublishManifest

if (-not (Test-Path $manifestPath)) {
    throw "Publish manifest not found: $manifestPath"
}

$publish = Get-Content $manifestPath -Raw | ConvertFrom-Json
$publisher = $publish.publisher
if (-not $publisher) {
    throw "vs-publish.json does not set a publisher."
}

if (-not $DryRun -and -not $PersonalAccessToken) {
    throw "No personal access token. Set VS_MARKETPLACE_TOKEN or pass -PersonalAccessToken."
}

function Find-VsixPublisher {
    $candidates = @()

    $vswhere = Join-Path ${env:ProgramFiles(x86)} 'Microsoft Visual Studio\Installer\vswhere.exe'
    if (Test-Path $vswhere) {
        $found = & $vswhere -latest -products * -prerelease -property installationPath
        foreach ($installation in $found) {
            $candidates += Join-Path $installation 'VSSDK\VisualStudioIntegration\Tools\Bin\VsixPublisher.exe'
        }
    }

    foreach ($edition in @('Enterprise', 'Professional', 'Community', 'BuildTools')) {
        $candidates += Join-Path ${env:ProgramFiles} "Microsoft Visual Studio\2022\$edition\VSSDK\VisualStudioIntegration\Tools\Bin\VsixPublisher.exe"
        $candidates += Join-Path ${env:ProgramFiles} "Microsoft Visual Studio\18\$edition\VSSDK\VisualStudioIntegration\Tools\Bin\VsixPublisher.exe"
    }

    foreach ($candidate in $candidates) {
        if (Test-Path $candidate) { return $candidate }
    }

    throw "VsixPublisher.exe not found. Install the Visual Studio SDK or pass -VsixPublisher."
}

if ($VsixPublisher) {
    if (-not (Test-Path $VsixPublisher)) { throw "VsixPublisher.exe not found at $VsixPublisher" }
} else {
    $VsixPublisher = Find-VsixPublisher
}

Write-Host "Publisher : $publisher"
Write-Host "Tool      : $VsixPublisher"

foreach ($item in $Payload) {
    $vsix = if ([System.IO.Path]::IsPathRooted($item)) { $item } else { Join-Path $root $item }
    if (-not (Test-Path $vsix)) {
        throw "Payload not found: $vsix (run ./build.sh or .\build.ps1 first)"
    }

    $arguments = @(
        'publish',
        '-payload', (Resolve-Path $vsix).Path,
        '-publishManifest', (Resolve-Path $manifestPath).Path
    )

    Write-Host "==> Publishing $(Split-Path -Leaf $vsix)"

    if ($DryRun) {
        Write-Host "    $VsixPublisher $($arguments -join ' ') -personalAccessToken <token>"
        continue
    }

    & $VsixPublisher @arguments -personalAccessToken $PersonalAccessToken
    if ($LASTEXITCODE -ne 0) {
        throw "VsixPublisher failed for $(Split-Path -Leaf $vsix) with exit code $LASTEXITCODE"
    }
}

Write-Host "Done. Check the listing at https://marketplace.visualstudio.com/manage/publishers/$publisher"
