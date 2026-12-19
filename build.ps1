$ErrorActionPreference = 'Stop'
Push-Location $PSScriptRoot
try {
    $cc = "$env:windir\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
    if (!(Test-Path -LiteralPath $cc)) { throw 'Requires the Windows .NET Framework 4.x compiler.' }
    $source = @('src\QuotaTray.cs', 'src\Resume.cs', 'src\Material.cs', 'src\MaterialControls.cs', 'src\AssemblyInfo.cs')
    $options = @('/nologo','/codepage:65001','/r:System.Web.Extensions.dll')
    New-Item -ItemType Directory -Force -Path bin | Out-Null
    & $cc @options /out:bin\Probe.exe /main:Runner @source tests\Test.cs
    if ($LASTEXITCODE) { throw 'Test compilation failed' }
    Push-Location bin
    try {
        .\Probe.exe
        if ($LASTEXITCODE) { throw 'Tests failed' }
    } finally { Pop-Location }
    & $cc @options /target:winexe /out:bin\CodexQuotaTray.exe @source
    if ($LASTEXITCODE) { throw 'Build failed. Exit the tray before rebuilding.' }
} finally { Pop-Location }
