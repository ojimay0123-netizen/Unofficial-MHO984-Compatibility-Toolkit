param([string]$OutDir="package",[switch]$WithTests)
$ErrorActionPreference = 'Stop'
$csc = Join-Path $env:SystemRoot "Microsoft.NET\Framework64\v4.0.30319\csc.exe"
New-Item -Force -ItemType Directory "$OutDir" | Out-Null
$args1 = @("/nologo","/optimize+","/platform:x64","/codepage:65001","/r:System.Windows.Forms.dll","/r:System.Drawing.dll","/r:System.Web.Extensions.dll","$PSScriptRoot\WaveData.cs","$PSScriptRoot\Viewer.cs","$PSScriptRoot\Device.cs","$PSScriptRoot\Export.cs","$PSScriptRoot\Main.cs")
& $csc /target:winexe "/win32manifest:$PSScriptRoot\app.manifest" "/out:$OutDir\U3Direct.exe" @args1
if ($LASTEXITCODE) { throw "WinForms build failed" }
if ($WithTests) {
    & $csc /target:exe /main:Direct.Tests "/out:$OutDir\Tests.exe" @args1 "$PSScriptRoot\Tests.cs"
    if ($LASTEXITCODE) { throw "Test build failed" }
}
