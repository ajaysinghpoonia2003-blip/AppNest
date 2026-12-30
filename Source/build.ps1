param(
    [switch]$Test,
    [switch]$Msix,
    [switch]$TestSign,
    [string]$IdentityName,
    [string]$Publisher,
    [string]$PublisherDisplayName,
    [string]$DisplayName,
    [string]$PackageVersion
)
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

function Resolve-SdkTools([string]$BuildDir) {
    $candidates = @()
    foreach ($root in @("${env:ProgramFiles(x86)}\Windows Kits\10\bin", "${env:ProgramFiles}\Windows Kits\10\bin")) {
        if (Test-Path -LiteralPath $root) {
            $candidates += Get-ChildItem -LiteralPath $root -Directory -ErrorAction SilentlyContinue |
                Where-Object { $_.Name -match '^\d+\.\d+\.\d+\.\d+$' } |
                Sort-Object { [version]$_.Name } -Descending |
                ForEach-Object { Join-Path $_.FullName 'x64' }
        }
    }
    $sdkCache = Join-Path $BuildDir 'sdk-tools'
    $cacheBin = Join-Path $sdkCache 'pkg\bin'
    if (Test-Path -LiteralPath $cacheBin) {
        $candidates += Get-ChildItem -LiteralPath $cacheBin -Directory -ErrorAction SilentlyContinue |
            Sort-Object Name -Descending |
            ForEach-Object { Join-Path $_.FullName 'x64' }
    }
    $findSet = {
        foreach ($dir in $args[0]) {
            if (!(Test-Path -LiteralPath $dir)) { continue }
            $ma = Join-Path $dir 'makeappx.exe'
            $mp = Join-Path $dir 'makepri.exe'
            $st = Join-Path $dir 'signtool.exe'
            if ((Test-Path -LiteralPath $ma) -and (Test-Path -LiteralPath $mp) -and (Test-Path -LiteralPath $st)) {
                return @{ MakeAppx = $ma; MakePri = $mp; SignTool = $st }
            }
        }
        return $null
    }
    $tools = & $findSet $candidates
    if ($tools) { return $tools }

    Write-Host 'Windows SDK packaging tools not found locally; fetching Microsoft.Windows.SDK.BuildTools from NuGet...'
    $prevProgress = $ProgressPreference
    $ProgressPreference = 'SilentlyContinue'
    New-Item -ItemType Directory -Path $sdkCache -Force | Out-Null
    $ver = '10.0.22621.3233'
    $zip = Join-Path $sdkCache "buildtools-$ver.zip"
    Invoke-WebRequest "https://api.nuget.org/v3-flatcontainer/microsoft.windows.sdk.buildtools/$ver/microsoft.windows.sdk.buildtools.$ver.nupkg" -OutFile $zip
    $ProgressPreference = $prevProgress
    $pkgDir = Join-Path $sdkCache 'pkg'
    if (Test-Path -LiteralPath $pkgDir) { Remove-Item -LiteralPath $pkgDir -Recurse -Force }
    Expand-Archive -Path $zip -DestinationPath $pkgDir -Force
    $fresh = Get-ChildItem -LiteralPath $cacheBin -Directory | Sort-Object Name -Descending | ForEach-Object { Join-Path $_.FullName 'x64' }
    $tools = & $findSet $fresh
    if (!$tools) { throw 'Failed to locate makeappx/makepri/signtool inside Microsoft.Windows.SDK.BuildTools.' }
    foreach ($exe in @($tools.MakeAppx, $tools.MakePri, $tools.SignTool)) {
        $sig = Get-AuthenticodeSignature -LiteralPath $exe
        if ($sig.Status -ne 'Valid' -or $sig.SignerCertificate.Subject -notmatch 'O=Microsoft Corporation') {
            throw "Untrusted signature on downloaded SDK tool: $exe ($($sig.Status))"
        }
    }
    return $tools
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

if ($Msix) {
    $manifestSrc = Join-Path $PSScriptRoot 'Store\Package.appxmanifest'
    if (!(Test-Path -LiteralPath $manifestSrc)) { throw "Missing manifest template: $manifestSrc" }
    $tools = Resolve-SdkTools $out
    $msixRoot = Join-Path $out 'msix'
    $staging = Join-Path $msixRoot 'staging'
    if (Test-Path -LiteralPath $staging) { Remove-Item -LiteralPath $staging -Recurse -Force }
    New-Item -ItemType Directory -Path (Join-Path $staging 'Assets') -Force | Out-Null

    Copy-Item -LiteralPath (Join-Path $out 'AppNest.exe') -Destination (Join-Path $staging 'AppNest.exe') -Force
    & "$out\Brand.exe" store (Join-Path $staging 'Assets')
    if ($LASTEXITCODE -ne 0) { throw 'Store asset generation failed.' }

    [xml]$doc = Get-Content -LiteralPath $manifestSrc -Encoding UTF8
    $ns = New-Object System.Xml.XmlNamespaceManager($doc.NameTable)
    $ns.AddNamespace('m', 'http://schemas.microsoft.com/appx/manifest/foundation/windows10')
    $ns.AddNamespace('uap', 'http://schemas.microsoft.com/appx/manifest/uap/windows10')
    $identity = $doc.SelectSingleNode('/m:Package/m:Identity', $ns)
    $props = $doc.SelectSingleNode('/m:Package/m:Properties', $ns)
    $visuals = $doc.SelectSingleNode('/m:Package/m:Applications/m:Application/uap:VisualElements', $ns)

    if ($IdentityName) { $identity.SetAttribute('Name', $IdentityName) }
    if ($Publisher) { $identity.SetAttribute('Publisher', $Publisher) }
    if ($PackageVersion) { $identity.SetAttribute('Version', $PackageVersion) }
    if ($PublisherDisplayName) { $props.SelectSingleNode('m:PublisherDisplayName', $ns).InnerText = $PublisherDisplayName }
    if ($DisplayName) {
        $props.SelectSingleNode('m:DisplayName', $ns).InnerText = $DisplayName
        $visuals.SetAttribute('DisplayName', $DisplayName)
    }

    $ver = $identity.GetAttribute('Version')
    $pub = $identity.GetAttribute('Publisher')
    $manifestDest = Join-Path $staging 'AppxManifest.xml'
    $settings = New-Object System.Xml.XmlWriterSettings
    $settings.Encoding = New-Object System.Text.UTF8Encoding($false)
    $settings.Indent = $true
    $writer = [System.Xml.XmlWriter]::Create($manifestDest, $settings)
    try { $doc.Save($writer) } finally { $writer.Dispose() }

    $priConfig = Join-Path $msixRoot 'priconfig.xml'
    & $tools.MakePri createconfig /cf $priConfig /dq en-US /o | Out-Null
    if ($LASTEXITCODE -ne 0) { throw 'MakePri createconfig failed.' }
    [xml]$priXml = Get-Content -LiteralPath $priConfig -Encoding UTF8
    $packaging = $priXml.SelectSingleNode('/resources/packaging')
    if ($packaging) { [void]$packaging.ParentNode.RemoveChild($packaging) }
    $priXml.Save($priConfig)
    & $tools.MakePri new /pr $staging /cf $priConfig /mn $manifestDest /of (Join-Path $staging 'resources.pri') /o
    if ($LASTEXITCODE -ne 0) { throw 'MakePri new failed.' }

    $msixPath = Join-Path $out "AppNest-$ver-x64.msix"
    & $tools.MakeAppx pack /d $staging /p $msixPath /o
    if ($LASTEXITCODE -ne 0) { throw 'MakeAppx pack failed.' }
    Write-Host "Built Store-ready unsigned MSIX: $msixPath"
    if ($pub -eq 'CN=AppNest Dev') {
        Write-Host 'Note: Identity Publisher is still CN=AppNest Dev; set your Partner Center IdentityName/Publisher/PublisherDisplayName before uploading to Microsoft Partner Center.'
    }

    if ($TestSign) {
        $testMsixPath = Join-Path $out "AppNest-$ver-x64-test.msix"
        Copy-Item -LiteralPath $msixPath -Destination $testMsixPath -Force
        $cert = Get-ChildItem Cert:\CurrentUser\My -CodeSigningCert | Where-Object { $_.Subject -eq $pub } | Select-Object -First 1
        if (!$cert) {
            $cert = New-SelfSignedCertificate -Type Custom -Subject $pub -KeyUsage DigitalSignature -FriendlyName 'AppNest Dev MSIX Test' -CertStoreLocation 'Cert:\CurrentUser\My' -TextExtension @('2.5.29.37={text}1.3.6.1.5.5.7.3.3', '2.5.29.19={text}')
        }
        & $tools.SignTool sign /fd SHA256 /sha1 $cert.Thumbprint $testMsixPath
        if ($LASTEXITCODE -ne 0) { throw 'SignTool failed on test MSIX.' }
        Write-Host "Built self-signed test MSIX: $testMsixPath (Thumbprint: $($cert.Thumbprint))"
    }
}
