# Builds Nightworks.exe (self-contained, single file) into .\dist
# The Android template (.\template) is embedded in the exe as template.zip and extracted next to it on first run.
# Requires the .NET SDK 10. Usage:  powershell -File Publicar.ps1
$ErrorActionPreference = "Stop"
Set-Location $PSScriptRoot
$tpl = Join-Path $PSScriptRoot "template"
if (-not (Test-Path (Join-Path $tpl "app"))) { throw "template\ not found next to this script." }
$dist = Join-Path $PSScriptRoot "dist"
New-Item -ItemType Directory -Force $dist | Out-Null

New-Item -ItemType Directory -Force (Join-Path $PSScriptRoot "Resources") | Out-Null
$tz = Join-Path $PSScriptRoot "Resources\template.zip"
if (Test-Path $tz) { Remove-Item $tz -Force }
Add-Type -AssemblyName System.IO.Compression.FileSystem
[System.IO.Compression.ZipFile]::CreateFromDirectory($tpl, $tz, [System.IO.Compression.CompressionLevel]::Optimal, $false)

$tmp = Join-Path $env:TEMP "nightworks_publish"
if (Test-Path $tmp) { Remove-Item $tmp -Recurse -Force }
try {
    dotnet publish ModMenuTool.csproj -c Release -r win-x64 --self-contained true `
        -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true `
        -p:DebugType=None -p:DebugSymbols=false -o $tmp
    if ($LASTEXITCODE -ne 0) { throw "dotnet publish failed (exit $LASTEXITCODE)" }
    Copy-Item (Join-Path $tmp "Nightworks.exe") $dist -Force
}
finally {
    Remove-Item $tmp -Recurse -Force -ErrorAction SilentlyContinue
    Remove-Item (Join-Path $PSScriptRoot "Resources") -Recurse -Force -ErrorAction SilentlyContinue
}
$exe = Join-Path $dist "Nightworks.exe"
"exe -> {0} ({1:N1} MB)" -f $exe, ((Get-Item $exe).Length / 1MB)
