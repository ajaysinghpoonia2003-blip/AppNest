param([switch]$Test)
$ErrorActionPreference = 'Stop'
Set-Location -LiteralPath $PSScriptRoot
$fx = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
$compiler = Join-Path $fx 'csc.exe'
if (!(Test-Path -LiteralPath $compiler)) { throw 'Windows .NET Framework 4.8 is needed to build AppNest.' }
$out = Join-Path $PSScriptRoot 'build'
New-Item -ItemType Directory -Path $out -Force | Out-Null
function Invoke-AppNestCompiler([string[]]$Options) {
    & $compiler /nologo /optimize+ /platform:x64 /codepage:65001 @Options
    if ($LASTEXITCODE -ne 0) { throw "Compiler returned $LASTEXITCODE" }
}
Invoke-AppNestCompiler @('/t:exe', '/out:build\Brand.exe', '/r:System.Drawing.dll', 'Brand.cs')
& "$out\Brand.exe"
if ($LASTEXITCODE -ne 0) { throw 'Icon generation failed.' }
$common = @('/r:System.dll','/r:System.Core.dll','/r:System.Xml.dll','/r:Microsoft.CSharp.dll','/r:System.Drawing.dll','/r:System.Windows.Forms.dll',
    '/r:System.Web.Extensions.dll',"/r:$fx\WPF\PresentationCore.dll","/r:$fx\WPF\PresentationFramework.dll",
    "/r:$fx\WPF\WindowsBase.dll","/r:$fx\System.Xaml.dll",'/win32icon:build\AppNest.ico','/win32manifest:App.manifest',
    'Program.cs','Shell.cs','Glass.cs','Launcher.cs','Rendering.cs','Liquid.cs','Personalize.cs','Picker.cs','Resize.cs')
Invoke-AppNestCompiler (@('/target:winexe','/out:build\AppNest.exe') + $common)
if ($Test) {
    Invoke-AppNestCompiler @('/target:winexe','/out:build\Probe.exe','Probe.cs')
    Invoke-AppNestCompiler (@('/target:exe','/main:AppNest.Checks','/out:build\Checks.exe') + $common + @('Checks.cs'))
    & "$out\Checks.exe"
    if ($LASTEXITCODE -ne 0) { throw 'Checks failed.' }
}
Write-Host "Built $out\AppNest.exe"
