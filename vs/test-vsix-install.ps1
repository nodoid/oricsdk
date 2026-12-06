# Smoke test for a per-user install of the Oric Visual Studio extension.
# Run this from a fresh Windows user profile to verify that the VSIX installs
# without elevation and registers its project templates, item templates and
# snippet pkgdef in that profile.
param(
    [string]$VsixPath = (Join-Path $PSScriptRoot '..\artifacts\Oric.VisualStudio.vsix'),
    [string]$LogPath
)

$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue'

function Write-Step([string]$text) {
    Write-Output "==> $text"
}

$vsix = (Resolve-Path $VsixPath).Path
$ide = 'C:\Program Files\Microsoft Visual Studio\2022\Community\Common7\IDE'
$installer = Join-Path $ide 'VSIXInstaller.exe'
if (-not (Test-Path $installer)) { throw "VSIXInstaller not found at $installer" }

Write-Step "Installing $vsix for $env:USERNAME"

# Remove any previous per-user copy. A missing extension returns a non-zero
# code, which is expected and ignored.
$uninstall = Start-Process -FilePath $installer `
    -ArgumentList @('/quiet', '/uninstall:OricSdk.VisualStudio') `
    -Wait -PassThru
if ($uninstall.ExitCode -ne 0) {
            Write-Output "    (no previous per-user installation: exit $($uninstall.ExitCode))"
}

$install = Start-Process -FilePath $installer `
    -ArgumentList @('/quiet', $vsix) `
    -Wait -PassThru
if ($install.ExitCode -ne 0) {
    throw "VSIXInstaller failed with exit code $($install.ExitCode)"
}

$extRoot = Join-Path $env:LOCALAPPDATA 'Microsoft\VisualStudio'
$manifests = @(Get-ChildItem $extRoot -Recurse -Filter 'extension.vsixmanifest' -ErrorAction SilentlyContinue |
    Where-Object { (Get-Content $_.FullName -Raw) -match 'OricSdk' })
if ($manifests.Count -eq 0) { throw 'Installed extension manifest not found in the user profile' }

$extensionDir = $manifests[0].Directory.FullName
Write-Step "Extension installed at $extensionDir"

$required = @(
    'ProjectTemplates\OricC.zip',
    'ProjectTemplates\OricAssembly.zip',
    'ItemTemplates\OricCFile.zip',
    'ItemTemplates\OricAssemblyFile.zip',
    'ItemTemplates\OricCHeader.zip',
    'ItemTemplates\OricIncludeFile.zip',
    'Snippets\OricC\OricC.pkgdef',
    'Snippets\OricC\oric_main.snippet',
    'Snippets\OricC\oric_puts.snippet',
    'Snippets\OricC\oric_key.snippet'
)

$missing = @()
foreach ($relative in $required) {
    if (-not (Test-Path (Join-Path $extensionDir $relative))) { $missing += $relative }
}
if ($missing.Count -gt 0) {
    throw "Extension is missing assets: $($missing -join ', ')"
}

$result = "PASS: $vsix installed per-user for $env:USERNAME at $extensionDir"
Write-Output $result
if ($LogPath) { $result | Out-File $LogPath -Encoding utf8 }
