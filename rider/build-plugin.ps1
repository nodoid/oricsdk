# Builds the Rider plugin into artifacts\Oric.Rider.zip on Windows.
#
#   $env:RIDER_HOME = 'C:\Rider'
#   .\rider\build-plugin.ps1
#
# Needs a JDK 17 or later; set JAVAC/JAR to the JDK bin folder if it is not on
# PATH.
param(
    [string]$RiderHome = $env:RIDER_HOME,
    [string]$Javac = 'javac',
    [string]$Jar = 'jar',
    [int]$JavaRelease = 25
)

# javac writes notes to stderr, which 'Stop' would turn into a terminating error.
$ErrorActionPreference = 'Continue'

if (-not $RiderHome -or -not (Test-Path (Join-Path $RiderHome 'lib'))) {
    throw 'Set RIDER_HOME to a Rider installation (lib\ missing).'
}

$here = Split-Path -Parent $MyInvocation.MyCommand.Path
$root = Split-Path -Parent $here
$plugin = Join-Path $here 'plugin'

$work = Join-Path ([System.IO.Path]::GetTempPath()) ("oric-rider-" + [guid]::NewGuid().ToString('N'))
$classes = Join-Path $work 'classes'
$dist = Join-Path $work 'dist\OricSDK'
New-Item -ItemType Directory -Force -Path $classes, (Join-Path $dist 'lib'), (Join-Path $dist 'textmate') | Out-Null

try {
    $classpath = @(
        (Join-Path $RiderHome 'lib\*')
        (Join-Path $RiderHome 'plugins\textmate-plugin\lib\modules\*')
        (Join-Path $RiderHome 'plugins\textmate-plugin\lib\*')
    ) -join ';'

    Write-Host '==> Compiling'
    # Array, not a single string: @sources splatting needs one argument per file.
    $sources = @(Get-ChildItem (Join-Path $plugin 'src') -Recurse -Filter *.java | ForEach-Object { $_.FullName })
    & $Javac --release $JavaRelease -encoding UTF-8 -classpath $classpath -d $classes @sources
    if ($LASTEXITCODE -ne 0) { throw "javac failed with exit code $LASTEXITCODE" }

    Write-Host '==> Packing the platform jar'
    Copy-Item (Join-Path $plugin 'resources\META-INF') $classes -Recurse
    Copy-Item (Join-Path $plugin 'resources\liveTemplates') $classes -Recurse
    & $Jar --create --file (Join-Path $dist 'lib\oric-rider.jar') -C $classes .
    if ($LASTEXITCODE -ne 0) { throw "jar failed with exit code $LASTEXITCODE" }

    Write-Host '==> Copying the TextMate bundle'
    Copy-Item (Join-Path $plugin 'resources\textmate\Oric.tmbundle') (Join-Path $dist 'textmate') -Recurse

    Write-Host '==> Building the plugin zip'
    $artifacts = Join-Path $root 'artifacts'
    New-Item -ItemType Directory -Force -Path $artifacts | Out-Null
    $zip = Join-Path $artifacts 'Oric.Rider.zip'
    Remove-Item $zip -Force -ErrorAction SilentlyContinue
    # Compress-Archive and CreateFromDirectory write entry names with
    # backslashes on Windows PowerShell; the zip format and the IDE's installer
    # want forward slashes, so the entries are added by hand.
    Add-Type -AssemblyName System.IO.Compression
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    $distRoot = (Resolve-Path (Join-Path $work 'dist')).Path
    $archive = [System.IO.Compression.ZipFile]::Open($zip, 'Create')
    try {
        Get-ChildItem $distRoot -Recurse -File | ForEach-Object {
            $relative = $_.FullName.Substring($distRoot.Length + 1).Replace('\', '/')
            $null = [System.IO.Compression.ZipFileExtensions]::CreateEntryFromFile($archive, $_.FullName, $relative)
        }
    }
    finally {
        $archive.Dispose()
    }

    Write-Host "Built $zip"
}
finally {
    Remove-Item $work -Recurse -Force -ErrorAction SilentlyContinue
}
