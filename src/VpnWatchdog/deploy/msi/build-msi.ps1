param(
  [string]$ServiceDir = "C:\Users\SWJ\.openclaw\workspace\src\VpnWatchdog\publish\service-win-x64",
  [string]$UiDir = "C:\Users\SWJ\.openclaw\workspace\src\VpnWatchdog\publish\ui-win-x64",
  [string]$OutMsi = "C:\Users\SWJ\.openclaw\workspace\src\VpnWatchdog\deploy\msi\VpnWatchdog.msi",
  [string]$Wxs = "C:\Users\SWJ\.openclaw\workspace\src\VpnWatchdog\deploy\msi\VpnWatchdog.Service.wxs",
  [string]$VersionFile = "C:\Users\SWJ\.openclaw\workspace\src\VpnWatchdog\deploy\msi\VERSION.txt"
)

$ErrorActionPreference = 'Stop'

if (!(Test-Path $VersionFile)) {
  throw "VERSION file not found: $VersionFile"
}

$ver = (Get-Content $VersionFile -Raw).Trim()
if ([string]::IsNullOrWhiteSpace($ver)) {
  throw "VERSION is empty in: $VersionFile"
}

$wix = "C:\Program Files\WiX Toolset v6.0\bin\wix.exe"
if (!(Test-Path $wix)) {
  throw "wix.exe not found at: $wix"
}

Write-Host "Building MSI version: $ver"

& $wix build $Wxs -arch x64 -ext WixToolset.UI.wixext -d ServiceDir=$ServiceDir -d UiDir=$UiDir -d ProductVersion=$ver -o $OutMsi

Write-Host "MSI built: $OutMsi"
