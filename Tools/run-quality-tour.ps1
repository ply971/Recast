<#
.SYNOPSIS
  Runs the quality tour (S7-T07): every mode played on the simulated desk with screenshots, a UI audit at phone and
  tablet size, and gameplay numbers. Writes Docs/TestResults/Quality/report.md and the screenshots next to it.

.EXAMPLE
  ./Tools/run-quality-tour.ps1

Needs a graphics device, so Unity runs without -nographics. The editor must be closed. Editor numbers are not phone
numbers; the tour judges layout and balance, the device tests judge the phone.
#>
param(
  [string] $UnityPath = "D:\Unity\Editors\6000.3.24f1\Editor\Unity.exe"
)

$ErrorActionPreference = "Stop"
$env:RF_QUALITY = "1"
try {
  & (Join-Path $PSScriptRoot "run-unity.ps1") -Tests PlayMode -WithGraphics -TestFilter QualityTourTests -UnityPath $UnityPath
}
finally {
  Remove-Item Env:RF_QUALITY -ErrorAction SilentlyContinue
}
$report = Join-Path (Resolve-Path (Join-Path $PSScriptRoot "..")).Path "Docs\TestResults\Quality\report.md"
if (Test-Path $report) { Write-Output "report: $report" } else { Write-Output "no report written"; exit 1 }
