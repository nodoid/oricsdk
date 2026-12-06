# Installs the Oric project templates, item templates and C/C++ snippets into
# the current user's Visual Studio folders.
#
# Visual Studio resolves "Documents" through the shell known folder, which can
# be redirected (for example to C:\Mac\Home\Documents in a Parallels VM). Using
# GetFolderPath('MyDocuments') here keeps the templates visible in New Project
# even when %USERPROFILE%\Documents is not the real Documents folder.
param(
    [string]$VsixPath = (Join-Path $PSScriptRoot '..\artifacts\Oric.VisualStudio.vsix'),
    [string]$Documents = [Environment]::GetFolderPath('MyDocuments'),
    [string]$VsVersion = '2022'
)

$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue'

$vsix = (Resolve-Path $VsixPath).Path
$documents = $Documents
$vsRoot = Join-Path $documents "Visual Studio $VsVersion"
$projectTemplates = Join-Path $vsRoot 'Templates\ProjectTemplates'
$itemTemplates = Join-Path $vsRoot 'Templates\ItemTemplates'
$snippets = Join-Path $vsRoot 'Code Snippets\Visual C++\My Code Snippets'

New-Item -ItemType Directory -Force -Path $projectTemplates, $itemTemplates, $snippets | Out-Null

$work = Join-Path ([IO.Path]::GetTempPath()) ('oric-templates-' + [guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Force -Path $work | Out-Null

try {
    # Expand-Archive needs a .zip extension; a VSIX is an OPC zip package.
    $package = Join-Path $work 'package.zip'
    Copy-Item $vsix $package
    Expand-Archive -Path $package -DestinationPath $work -Force

    $projects = @(Get-ChildItem (Join-Path $work 'ProjectTemplates') -Filter '*.zip' -ErrorAction SilentlyContinue)
    if ($projects.Count -eq 0) { throw "No project templates found in $vsix" }

    Copy-Item $projects.FullName $projectTemplates -Force
    Copy-Item (Join-Path $work 'ItemTemplates\*.zip') $itemTemplates -Force
    Copy-Item (Join-Path $work 'Snippets\OricC\*.snippet') $snippets -Force

    Write-Output "Installed Oric templates to $projectTemplates and $itemTemplates"
    Write-Output "Installed Oric snippets to $snippets"
}
finally {
    Remove-Item $work -Recurse -Force -ErrorAction SilentlyContinue
}
