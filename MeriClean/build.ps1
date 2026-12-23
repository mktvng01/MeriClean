param([string]$OutputDirectory = 'release-1.3.1')
$ErrorActionPreference = 'Stop'
$projectDir = $PSScriptRoot
$compilerPath = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (-not (Test-Path -LiteralPath $compilerPath)) {
    $compilerPath = Join-Path $env:WINDIR 'Microsoft.NET\Framework\v4.0.30319\csc.exe'
}
if (-not (Test-Path -LiteralPath $compilerPath)) { throw 'Can .NET Framework 4.x de build MeriClean.' }
$outputDir = Join-Path $projectDir $OutputDirectory
New-Item -ItemType Directory -Force -Path $outputDir | Out-Null
$sourceFiles = @(Get-ChildItem -LiteralPath (Join-Path $projectDir 'src') -Filter '*.cs' | ForEach-Object FullName)
$compilerArgs = @('/nologo', '/target:winexe', '/platform:anycpu', '/langversion:5', '/codepage:65001', '/optimize+',
    '/r:System.dll', '/r:System.Core.dll', '/r:System.Drawing.dll', '/r:System.Windows.Forms.dll', '/r:System.Management.dll',
    ('/win32manifest:' + (Join-Path $projectDir 'src\app.manifest')), ('/out:' + (Join-Path $outputDir 'MeriClean.exe')))
$iconPath = Join-Path $projectDir 'assets\app.ico'
if (Test-Path -LiteralPath $iconPath) { $compilerArgs += '/win32icon:' + $iconPath }
& $compilerPath @compilerArgs @sourceFiles
if ($LASTEXITCODE -ne 0) { throw 'Build failed.' }
Write-Output (Join-Path $outputDir 'MeriClean.exe')
