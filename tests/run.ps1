# Builds Keycap into build-test\ - bin\ is locked by the running copy -
# then compiles every tests\*Tests.cs against it, each into its own exe,
# and runs them all. Every suite runs even when an earlier one fails; the
# script throws at the end if any of them did not compile or did not pass.
$ErrorActionPreference = "Stop"

$root   = Split-Path -Parent $PSScriptRoot
$build  = Join-Path $root "build-test"
$keycap = Join-Path $build "keycap.exe"
$csc    = "C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe"

& (Join-Path $root "build.ps1") -OutputDirectory build-test

$failed = @()
foreach ($source in Get-ChildItem $PSScriptRoot -Filter *Tests.cs | Sort-Object Name) {
  $name  = $source.BaseName
  $tests = Join-Path $build "$name.exe"
  Write-Host ""
  Write-Host "== $name"

  & $csc /nologo /target:exe /codepage:65001 "/out:$tests" "/reference:$keycap" $source.FullName
  if ($LASTEXITCODE -ne 0) { $failed += "$name (csc exit $LASTEXITCODE)"; continue }

  # From build-test, so keycap.exe resolves next to the tests.
  Push-Location $build
  try { & $tests } finally { Pop-Location }
  if ($LASTEXITCODE -ne 0) { $failed += "$name (exit $LASTEXITCODE)" }
}

Write-Host ""
if ($failed.Count -gt 0) { throw "TESTS FAILED: " + ($failed -join ", ") }
Write-Host "ALL TESTS PASSED"
