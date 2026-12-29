$ErrorActionPreference = 'Stop'
Set-Location -LiteralPath (Split-Path -Parent $PSScriptRoot)
$exe = (Resolve-Path -LiteralPath '.\CharkGestures.exe').Path
$version = [Reflection.AssemblyName]::GetAssemblyName($exe).Version.ToString(3)
$tests = @('--signature-test','--stroke-test','--drag-test','--test','--browser-test','--update-test','--update-source-test','--input-health-test','--isolated-config-test','--xaml-test','--reset-test','--circle-test','--translation-test','--custom-translation-test','--translation-interaction-test','--gesture-menu-test','--translation-layout-test')
function Invoke-Check([string[]]$Arguments) {
    $p = Start-Process -FilePath $exe -ArgumentList $Arguments -WindowStyle Hidden -PassThru
    if (!$p.WaitForExit(60000)) { Stop-Process -Id $p.Id; throw "Timed out: $($Arguments[0])" }
    if ($p.ExitCode -ne 0) { throw "$($Arguments[0]) failed: $($p.ExitCode)" }
    Write-Host "PASS $($Arguments[0])"
}
foreach ($test in $tests) { Invoke-Check @($test) }
$names = @("CharkGestures-$version.exe","CharkGestures-Windows-$version.zip")
foreach ($name in $names) {
    $path = Join-Path 'dist' $name
    Invoke-Check @('--package-test', $path, $version)
}
$hashes = foreach ($name in $names) {
    $hash = (Get-FileHash -LiteralPath (Join-Path 'dist' $name) -Algorithm SHA256).Hash.ToLowerInvariant()
    "$hash  $name"
}
$hashes | Set-Content -LiteralPath 'dist\SHA256SUMS.txt' -Encoding ascii
