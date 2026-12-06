# Installs the Oric SDK packages and the Visual Studio extension from artifacts/.
param(
    [string]$Packages = (Join-Path $PSScriptRoot 'artifacts\packages'),
    [switch]$SkipVsix,
    [switch]$SkipUserTemplates
)

$ErrorActionPreference = 'Stop'

$target = Join-Path $env:USERPROFILE '.oricsdk\packages'
New-Item -ItemType Directory -Force -Path $target | Out-Null
Copy-Item (Join-Path $Packages '*.nupkg') $target -Force
Write-Host "Copied packages to $target"

# Register the folder as a NuGet source so 'Oric.Sdk/1.0.0' resolves in any project.
dotnet nuget remove source oricsdk 2>$null | Out-Null
dotnet nuget add source $target --name oricsdk
if ($LASTEXITCODE -ne 0) { throw 'Could not register the oricsdk NuGet source.' }

$vsix = Join-Path $PSScriptRoot 'artifacts\Oric.VisualStudio.vsix'

# Visual Studio reads user templates from the redirected Documents folder,
# not necessarily %USERPROFILE%\Documents, so install them explicitly.
if (-not $SkipUserTemplates -and (Test-Path $vsix)) {
    $templateInstaller = Join-Path $PSScriptRoot 'vs\install-user-templates.ps1'
    if (Test-Path $templateInstaller) {
        & $templateInstaller
    }
}

if (-not $SkipVsix) {
    if (Test-Path $vsix) {
        Write-Host 'Launching the VSIX installer...'
        Start-Process $vsix
    }
    else {
        Write-Host "No VSIX found at $vsix; build it with ./build.ps1 first."
    }
}
