param(
    [string]$Sdk = $env:ANDROID_HOME,
    [string]$Jdk = $env:JAVA_HOME,
    [string]$Platform = "36",
    [string]$BuildTools = "36.1.0",
    [switch]$DesktopOnly,
    [switch]$AndroidOnly
)
$ErrorActionPreference = 'Stop'
Set-Location -LiteralPath $PSScriptRoot
function Invoke-SayKeyTool {
    param([string]$Program, [string[]]$Arguments)
    & $Program @Arguments
    if ($LASTEXITCODE -ne 0) { throw "Build failed ($LASTEXITCODE): $Program" }
}
$work = Join-Path $PSScriptRoot 'build'
$dist = Join-Path $PSScriptRoot 'out'
New-Item -ItemType Directory -Path $work,$dist -Force | Out-Null
if (-not $AndroidOnly) {
    $csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
    $compile = @('/nologo','/codepage:65001','/optimize+')
    Invoke-SayKeyTool $csc ($compile + @('/out:build\IconGen.exe','tools\IconGen.cs'))
    Invoke-SayKeyTool "$work\IconGen.exe" @("$work\SayKey.ico")
    if ($DesktopOnly) {
        Invoke-SayKeyTool $csc ($compile + @('/target:winexe','/win32icon:build\SayKey.ico','/out:out\SayKey.exe','windows\*.cs'))
    }
    Invoke-SayKeyTool $csc ($compile + @('/out:build\ProtocolCheck.exe','windows\Protocol.cs','windows\Audio.cs','windows\PasteGuard.cs','tests\ProtocolCheck.cs'))
    Invoke-SayKeyTool "$work\ProtocolCheck.exe" @()
    Invoke-SayKeyTool $csc ($compile + @('/out:build\RadioCheck.exe','windows\Bluetooth.cs','windows\Protocol.cs','tests\RadioCheck.cs'))
    Invoke-SayKeyTool $csc ($compile + @('/out:build\Tone.exe','windows\Audio.cs','windows\Protocol.cs','tests\Tone.cs'))
}
if ($DesktopOnly) { return }
if (-not $Jdk -or -not $Sdk) { throw 'Specify -Sdk and -Jdk, or set ANDROID_HOME and JAVA_HOME.' }
$env:JAVA_HOME = $Jdk
$bt = Join-Path $Sdk "build-tools\$BuildTools"
$androidJar = Join-Path $Sdk "platforms\android-$Platform\android.jar"
$compileDir = Join-Path $work ('apk-' + [Guid]::NewGuid().ToString('N').Substring(0,8))
New-Item -ItemType Directory -Path "$compileDir\gen","$compileDir\classes","$compileDir\dex" | Out-Null
Invoke-SayKeyTool "$bt\aapt2.exe" @('compile','--dir','android\res','-o',"$compileDir\res.zip")
Invoke-SayKeyTool "$bt\aapt2.exe" @('link','-I',$androidJar,'--manifest','android\AndroidManifest.xml','--java',"$compileDir\gen",'-o',"$compileDir\base.apk","$compileDir\res.zip")
$src = @(Get-ChildItem -Recurse -Path 'android\src',"$compileDir\gen" -Filter '*.java' -File | ForEach-Object FullName)
Invoke-SayKeyTool "$Jdk\bin\javac.exe" (@('-encoding','UTF-8','-g:none','-source','8','-target','8','-bootclasspath',"$androidJar;$bt\core-lambda-stubs.jar",'-d',"$compileDir\classes") + $src)
Invoke-SayKeyTool "$Jdk\bin\jar.exe" @('cf',"$compileDir\classes.jar",'-C',"$compileDir\classes",'.')
Invoke-SayKeyTool "$Jdk\bin\java.exe" @('-cp',"$bt\lib\d8.jar",'com.android.tools.r8.D8','--release','--lib',$androidJar,'--min-api','26','--output',"$compileDir\dex","$compileDir\classes.jar")
Invoke-SayKeyTool "$Jdk\bin\jar.exe" @('uf',"$compileDir\base.apk",'-C',"$compileDir\dex",'classes.dex')
Invoke-SayKeyTool "$bt\zipalign.exe" @('-f','4',"$compileDir\base.apk","$compileDir\aligned.apk")
$keys = Join-Path $env:LOCALAPPDATA 'SayKey\signing'
New-Item -ItemType Directory -Path $keys -Force | Out-Null
$passFile = Join-Path $keys 'password.dpapi'
$keyStore = Join-Path $keys 'android.p12'
if (-not (Test-Path -LiteralPath $passFile)) {
    if (Test-Path -LiteralPath $keyStore) { throw 'Signing key exists but its DPAPI file is missing.' }
    $rng = [Security.Cryptography.RandomNumberGenerator]::Create()
    $entropy = New-Object byte[] 32
    $rng.GetBytes($entropy)
    $rng.Dispose()
    ConvertTo-SecureString ([Convert]::ToBase64String($entropy)) -AsPlainText -Force | ConvertFrom-SecureString | Set-Content -LiteralPath $passFile -Encoding ASCII
}
$secureKey = Get-Content -LiteralPath $passFile | ConvertTo-SecureString
try {
    $env:SAYKEY_SIGNING_PASS = [Net.NetworkCredential]::new('', $secureKey).Password
    if (-not (Test-Path -LiteralPath $keyStore)) {
        Invoke-SayKeyTool "$Jdk\bin\keytool.exe" @('-genkeypair','-alias','saykey','-keyalg','RSA','-keysize','3072','-validity','10000','-keystore',$keyStore,'-storetype','PKCS12','-storepass:env','SAYKEY_SIGNING_PASS','-dname','CN=SayKey Local')
    }
    Invoke-SayKeyTool "$Jdk\bin\java.exe" @('-jar',"$bt\lib\apksigner.jar",'sign','--ks',$keyStore,'--ks-pass','env:SAYKEY_SIGNING_PASS','--v4-signing-enabled','false','--out',"$dist\SayKey.apk","$compileDir\aligned.apk")
} finally { Remove-Item Env:SAYKEY_SIGNING_PASS -ErrorAction SilentlyContinue }
Invoke-SayKeyTool "$Jdk\bin\java.exe" @('-jar',"$bt\lib\apksigner.jar",'verify','--verbose',"$dist\SayKey.apk")
Invoke-SayKeyTool "$bt\aapt2.exe" @('dump','permissions',"$dist\SayKey.apk")
if (-not $AndroidOnly) {
    # Embed only the matching, verified phone app. Keep driver installers external.
    Invoke-SayKeyTool $csc ($compile + @('/target:winexe','/win32icon:build\SayKey.ico','/resource:out\SayKey.apk,SayKey.apk','/out:out\SayKey.exe','windows\*.cs'))
    Invoke-SayKeyTool $csc ($compile + @('/main:SayKey.SetupCheck','/out:build\SetupCheck.exe','windows\*.cs','tests\SetupCheck.cs'))
    Invoke-SayKeyTool "$work\SetupCheck.exe" @()
}
Get-ChildItem -Path "$dist\SayKey.*" -File | Select-Object Name,Length
