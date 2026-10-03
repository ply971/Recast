<#
.SYNOPSIS
  Runs Unity in batch mode for this project and reports the result.

.EXAMPLE
  ./Tools/run-unity.ps1 -Tests EditMode
  ./Tools/run-unity.ps1 -Tests PlayMode
  ./Tools/run-unity.ps1 -Tests EditMode -WithGraphics   (real-model tests need a GPU)
  ./Tools/run-unity.ps1 -Tests PlayMode -WithGraphics -TestFilter SimLab   (only tests whose name matches)
  ./Tools/run-unity.ps1 -Method RealityForge.Editor.SceneGenerator.GenerateScenesBatch
  ./Tools/run-unity.ps1 -Method RealityForge.Editor.BuildScript.BuildDevelopmentApkBatch -BuildTarget Android

Unity.exe is a GUI program, so this starts it and waits on that one process. It does not use
Start-Process -Wait because that waits for every child process and can hang.
#>
param(
  [ValidateSet("EditMode", "PlayMode")] [string] $Tests,
  [string] $Method,
  [string] $BuildTarget = "",
  [string] $UnityPath = "D:\Unity\Editors\6000.3.24f1\Editor\Unity.exe",
  [string] $LogDir = "D:\Unity\work",
  [int] $TimeoutSeconds = 1500,
  [switch] $WithGraphics,
  [string] $TestFilter = ""
)

$ErrorActionPreference = "Stop"
$repo = (Resolve-Path (Join-Path $PSScriptRoot "..")).Path
New-Item -ItemType Directory -Force $LogDir | Out-Null
$label = if ($Tests) { $Tests.ToLower() } else { "method" }
$log = Join-Path $LogDir "run-$label.log"
$results = Join-Path $repo "Docs\TestResults\$label.xml"

# Tests that convert textures for the ML model need a real graphics device, so -WithGraphics leaves -nographics out.
$argsList = @("-batchmode", "-projectPath", "`"$repo`"", "-logFile", "`"$log`"")
if (-not $WithGraphics) { $argsList += "-nographics" }
if ($BuildTarget) { $argsList += @("-buildTarget", $BuildTarget) }
if ($Tests) {
  New-Item -ItemType Directory -Force (Split-Path $results) | Out-Null
  $argsList += @("-runTests", "-testPlatform", $Tests, "-testResults", "`"$results`"")
  if ($TestFilter) { $argsList += @("-testFilter", $TestFilter) }
} elseif ($Method) {
  $argsList += @("-executeMethod", $Method)
} else {
  $argsList += "-quit"
}

$runStarted = [DateTime]::UtcNow
$p = Start-Process -FilePath $UnityPath -ArgumentList $argsList -PassThru -WindowStyle Hidden
if (-not $p.WaitForExit($TimeoutSeconds * 1000)) {
  Stop-Process -Id $p.Id -Force
  Write-Output "TIMEOUT after $TimeoutSeconds s. Log: $log"
  exit 3
}

Write-Output "unity exit code: $($p.ExitCode)"
$errors = Select-String -Path $log -Pattern "error CS\d+|Scripts have compiler errors|could not be resolved|Failed to|Exception:" -ErrorAction SilentlyContinue | Where-Object { $_.Line -notmatch "Licensing::" }
Write-Output "compile/error lines: $(@($errors).Count)"
$errors | Select-Object -First 15 | ForEach-Object { "  " + $_.Line.Trim() }

if ($Tests -and (Test-Path $results) -and (Get-Item -LiteralPath $results).LastWriteTimeUtc -ge $runStarted) {
  [xml]$x = Get-Content $results
  $r = $x.'test-run'
  Write-Output "tests: total=$($r.total) passed=$($r.passed) failed=$($r.failed) skipped=$($r.skipped)"
  foreach ($t in $x.SelectNodes("//test-case[@result='Failed']")) {
    $msg = $t.failure.message.InnerText
    if ($msg.Length -gt 300) { $msg = $msg.Substring(0, 300) }
    Write-Output "FAILED $($t.fullname)`n    $msg"
  }
} elseif ($Tests) {
  Write-Output "No fresh test results were produced by this run. Historical XML results are not reported."
  if ($p.ExitCode -eq 0) { exit 4 }
}
exit $p.ExitCode
