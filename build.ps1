# Builds the download: a zipped folder that needs nothing else installed.
# Do not switch to a single-file exe: WPF then crashes at launch.
$ErrorActionPreference = 'Stop'
Set-Location $PSScriptRoot
$out = 'out/release/CalendarWidget'
if (Test-Path $out) { Remove-Item $out -Recurse -Force }
dotnet publish src -c Release -r win-x64 --self-contained -o $out
if ($LASTEXITCODE) { exit $LASTEXITCODE }
Get-ChildItem $out -Filter *.xml | Remove-Item
Compress-Archive $out CalendarWidget-win-x64.zip -Force
