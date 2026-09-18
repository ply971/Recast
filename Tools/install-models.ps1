<#
.SYNOPSIS
  Downloads the candidate detection models, checks their hashes and copies them into the Unity project.

.DESCRIPTION
  Model weights are not committed to git. This script makes a clean checkout reproducible:
    1. python -m rf_ml.models --download   (size check, sha256 recorded on first use and enforced afterwards)
    2. copy the .onnx files into Assets/RealityForge/Perception/Resources/Models/  (gitignored)
  Unity imports each .onnx as a model asset. Rebuild the app afterwards so the models are inside the APK.

.EXAMPLE
  ./Tools/install-models.ps1
  ./Tools/install-models.ps1 -Models yolox_nano
#>
param(
  [string[]] $Models = @("yolox_nano", "yolox_tiny")
)

$ErrorActionPreference = "Stop"
$repo = (Resolve-Path (Join-Path $PSScriptRoot "..")).Path
$tools = Join-Path $repo "MLTools"
$target = Join-Path $repo "Assets\RealityForge\Perception\Resources\Models"

Push-Location $tools
try {
  python -m pip install -q -r requirements.txt
  python -m rf_ml.models --download @Models
  if ($LASTEXITCODE -ne 0) { throw "model download failed" }
} finally {
  Pop-Location
}

New-Item -ItemType Directory -Force $target | Out-Null
foreach ($m in $Models) {
  $src = Join-Path $tools "models\$m.onnx"
  if (-not (Test-Path $src)) { throw "$src is missing after download" }
  Copy-Item $src (Join-Path $target "$m.onnx") -Force
  Write-Output "installed $m -> $target"
}
Write-Output "Done. Open or rebuild the Unity project so the models are imported and bundled."
