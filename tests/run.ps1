# Builds Keycap into build-test\ - bin\ is locked by the running copy -
# then compiles the hook tests against it and runs them.
$ErrorActionPreference = "Stop"

$root   = Split-Path -Parent $PSScriptRoot
$build  = Join-Path $root "build-test"
$keycap = Join-Path $build "keycap.exe"
$tests  = Join-Path $build "hook-tests.exe"
$csc    = "C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe"

& (Join-Path $root "build.ps1") -OutputDirectory build-test

& $csc /nologo /target:exe "/out:$tests" "/reference:$keycap" (Join-Path $PSScriptRoot "HookTests.cs")
if ($LASTEXITCODE -ne 0) { throw "TEST BUILD FAILED (csc exit $LASTEXITCODE)" }

# From build-test, so keycap.exe resolves next to the tests.
Push-Location $build
try { & $tests } finally { Pop-Location }
if ($LASTEXITCODE -ne 0) { throw "TESTS FAILED (exit $LASTEXITCODE)" }
