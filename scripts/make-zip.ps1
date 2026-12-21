<#
Makes the ZIP files of a release from the last commit:

  Landas-<version>.zip         the whole solution with every NuGet package, so it builds without internet,
                               and the map data when -MapData is given
  Landas-<version>-source.zip  the same without the packages; the first build downloads them

  ./scripts/make-zip.ps1 -Version 1.0.0 [-Out dist] [-Reports <folder with the test report>] [-MapData <folder>]

scripts/cut-map-data.mjs makes the folder for -MapData.

Needs git and the .NET SDK. Works in Windows PowerShell and in PowerShell 7 on any system.
#>
param(
    [Parameter(Mandatory)][ValidatePattern('^\d+\.\d+\.\d+$')][string]$Version,
    [string]$Out = 'dist',
    [string]$Reports,
    [string]$MapData
)
$ErrorActionPreference = 'Stop'

function Invoke-Checked([scriptblock]$Command) {
    & $Command
    if ($LASTEXITCODE -ne 0) { throw "This step failed: $Command" }
}

$root = Split-Path $PSScriptRoot
$Out = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($Out)
if ($MapData) {
    $MapData = (Resolve-Path $MapData).ProviderPath
    if (-not (Test-Path (Join-Path $MapData 'latest.json'))) { throw "There is no latest.json in $MapData" }
}
$work = Join-Path ([IO.Path]::GetTempPath()) "landas-zip-$PID"
$folder = Join-Path $work "Landas-$Version"
New-Item -ItemType Directory -Force $Out, $folder | Out-Null
Add-Type -AssemblyName System.IO.Compression.FileSystem

function New-Zip([string]$Name) {
    $file = Join-Path $Out $Name
    if (Test-Path $file) { Remove-Item $file }
    [IO.Compression.ZipFile]::CreateFromDirectory($folder, $file, 'Optimal', $true)
    '{0}  {1:N1} MB' -f $file, ((Get-Item $file).Length / 1MB)
}

Push-Location $root
try {
    # Only committed files go in, so no build output, local settings or passwords can slip in.
    $plain = Join-Path $work 'source.zip'
    Invoke-Checked { git archive --format=zip -o $plain HEAD }
    [IO.Compression.ZipFile]::ExtractToDirectory($plain, $folder)
    if ($Reports) { Copy-Item $Reports (Join-Path $folder 'test-report') -Recurse }
    New-Zip "Landas-$Version-source.zip"

    # A fresh package folder holds exactly what this version needs, for the app, the tests and the dotnet-ef tool.
    $cache = Join-Path $work 'cache'
    $env:NUGET_PACKAGES = $cache
    Push-Location $folder
    try {
        Invoke-Checked { dotnet restore Landas.sln }
        Invoke-Checked { dotnet tool restore }
    }
    finally { Pop-Location }
    Get-ChildItem $folder -Recurse -Directory -Filter obj | Remove-Item -Recurse -Force
    $packages = New-Item -ItemType Directory (Join-Path $folder 'packages')
    Get-ChildItem $cache -Recurse -Filter *.nupkg | Copy-Item -Destination $packages
    @'
<?xml version="1.0" encoding="utf-8"?>
<!-- Every package is in the packages folder, so the solution builds without internet.
     To add or update a package, delete this file: NuGet then uses nuget.org again. -->
<configuration>
  <packageSources>
    <clear />
    <add key="packages in this folder" value="packages" />
  </packageSources>
</configuration>
'@ | Set-Content (Join-Path $folder 'nuget.config') -Encoding utf8
    if ($MapData) { Copy-Item $MapData (Join-Path $folder 'map-data') -Recurse }
    New-Zip "Landas-$Version.zip"
}
finally {
    Pop-Location
    Remove-Item Env:NUGET_PACKAGES -ErrorAction SilentlyContinue
    Remove-Item $work -Recurse -Force -ErrorAction SilentlyContinue
}
