param([switch]$IncludeRecycleIntegration, [switch]$Stress)
$ErrorActionPreference = 'Stop'
$compilerPath = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (-not (Test-Path -LiteralPath $compilerPath)) { $compilerPath = Join-Path $env:WINDIR 'Microsoft.NET\Framework\v4.0.30319\csc.exe' }
$outputDir = Join-Path $PSScriptRoot 'Tests\bin'
New-Item -ItemType Directory -Force -Path $outputDir | Out-Null
foreach ($suite in @('Scanner', 'WindowsServices')) {
    $sourceName = if ($suite -eq 'Scanner') { 'ScanEngine.cs' } else { 'WindowsServices.cs' }
    $sourcePath = Join-Path $PSScriptRoot ('src\' + $sourceName)
    $testPath = Join-Path $PSScriptRoot ('Tests\' + $suite + 'Tests.cs')
    $testExe = Join-Path $outputDir ($suite + 'Tests.exe')
    & $compilerPath /nologo /target:exe /langversion:5 /codepage:65001 /optimize+ /r:System.Core.dll /r:System.Management.dll "/out:$testExe" $sourcePath $testPath
    if ($LASTEXITCODE -ne 0) { throw "Compile failed: $suite" }
    & $testExe
    if ($LASTEXITCODE -ne 0) { throw "Tests failed: $suite" }
}
$guardExe = Join-Path $outputDir 'CleanupGuardTests.exe'
$guardSources = @('src\ScanEngine.cs', 'src\CleanupGuard.cs', 'Tests\CleanupGuardTests.cs') | ForEach-Object { Join-Path $PSScriptRoot $_ }
& $compilerPath /nologo /target:exe /langversion:5 /codepage:65001 /optimize+ /r:System.Core.dll "/out:$guardExe" @guardSources
if ($LASTEXITCODE -ne 0) { throw 'Compile failed: CleanupGuard' }
& $guardExe
if ($LASTEXITCODE -ne 0) { throw 'Tests failed: CleanupGuard' }
$uiTestPath = Join-Path $PSScriptRoot 'Tests\MainFormTests.cs'
if (Test-Path -LiteralPath $uiTestPath) {
    $uiExe = Join-Path $outputDir 'MainFormTests.exe'
    $uiSources = @(Get-ChildItem -LiteralPath (Join-Path $PSScriptRoot 'src') -Filter '*.cs' | ForEach-Object FullName) + @($uiTestPath)
    & $compilerPath /nologo /target:exe /main:MainFormTests /langversion:5 /codepage:65001 /optimize+ /r:System.Core.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll /r:System.Management.dll "/out:$uiExe" @uiSources
    if ($LASTEXITCODE -ne 0) { throw 'Compile failed: MainForm' }
    & $uiExe
    if ($LASTEXITCODE -ne 0) { throw 'Tests failed: MainForm' }
}
if ($IncludeRecycleIntegration) {
    $integrationExe = Join-Path $outputDir 'RecycleIntegrationTest.exe'
    $integrationSources = @('src\ScanEngine.cs', 'src\CleanupGuard.cs', 'src\WindowsServices.cs', 'Tests\RecycleIntegrationTest.cs') | ForEach-Object { Join-Path $PSScriptRoot $_ }
    & $compilerPath /nologo /target:exe /langversion:5 /codepage:65001 /optimize+ /r:System.Core.dll /r:System.Management.dll "/out:$integrationExe" @integrationSources
    if ($LASTEXITCODE -ne 0) { throw 'Compile failed: RecycleIntegration' }
    & $integrationExe
    if ($LASTEXITCODE -ne 0) { throw 'Integration test failed. No permanent-delete fallback was attempted.' }
}
$extraSuites = @('ScanDatabaseTests','NativeFileSystemTests','WorkerScanTests')
if ($Stress) { $extraSuites += 'ScaleStressTests' }
& (Join-Path $PSScriptRoot 'build.ps1') -OutputDirectory 'test-output\worker-build'
foreach ($suite in $extraSuites) {
    $testExe = Join-Path $outputDir ($suite + '.exe')
    $suiteSources = @(Get-ChildItem -LiteralPath (Join-Path $PSScriptRoot 'src') -Filter '*.cs' | ForEach-Object FullName) + @(Join-Path $PSScriptRoot ('Tests\' + $suite + '.cs'))
    & $compilerPath /nologo /target:exe "/main:$suite" /langversion:5 /codepage:65001 /optimize+ /r:System.Core.dll /r:System.Management.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll "/out:$testExe" @suiteSources
    if ($LASTEXITCODE -ne 0) { throw "Compile failed: $suite" }
    if ($suite -eq 'WorkerScanTests') { & $testExe (Join-Path $PSScriptRoot 'test-output\worker-build\MeriClean.exe') } else { & $testExe }
    if ($LASTEXITCODE -ne 0) { throw "Tests failed: $suite" }
}
