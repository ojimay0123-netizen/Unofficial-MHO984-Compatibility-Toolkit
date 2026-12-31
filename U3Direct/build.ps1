param([string]$OutDir="package",[switch]$WithTests)
$ErrorActionPreference = 'Stop'
$csc = Join-Path $env:SystemRoot "Microsoft.NET\Framework64\v4.0.30319\csc.exe"
New-Item -Force -ItemType Directory "$OutDir" | Out-Null
$args1 = @("/nologo","/optimize+","/platform:x64","/codepage:65001","/r:System.Windows.Forms.dll","/r:System.Drawing.dll","$PSScriptRoot\Device.cs","$PSScriptRoot\Export.cs","$PSScriptRoot\Main.cs")
& $csc @args1 /target:winexe "/out:$OutDir\U3Direct.exe"
if ($LASTEXITCODE) { throw "WinForms build failed" }
if ($WithTests) {
    & $csc @args1 /target:exe /main:Direct.Tests /r:System.Web.Extensions.dll "$PSScriptRoot\Tests.cs" "/out:$OutDir\Tests.exe"
    if ($LASTEXITCODE) { throw "Test build failed" }
}
