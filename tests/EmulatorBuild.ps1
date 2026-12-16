# Build a separate test APK in build/, retaining the real UI, audio reader and framing.
# Substitute only the bonded-device picker and the physical socket for an ADB reverse link.
param([string]$Sdk,[string]$Jdk)
$ErrorActionPreference='Stop'
$root=Split-Path $PSScriptRoot -Parent
$testDir=Join-Path $root 'build\emulator'
New-Item -Path $testDir -ItemType Directory -Force | Out-Null
Copy-Item -LiteralPath "$root\build.ps1" -Destination $testDir -Force
Copy-Item -LiteralPath "$root\android" -Destination $testDir -Recurse -Force
$manifest=Join-Path $testDir 'android\AndroidManifest.xml'
$xml=Get-Content -LiteralPath $manifest -Raw -Encoding UTF8
$xml=$xml.Replace('app.saykey.ptt','app.saykey.emutest').Replace('<application android:label=', '<uses-permission android:name="android.permission.INTERNET"/><application android:label=')
Set-Content -LiteralPath $manifest -Value $xml -Encoding utf8NoBOM
$source=Join-Path $testDir 'android\src\app\saykey\ptt'
foreach ($file in (Get-ChildItem -LiteralPath $source -File -Filter '*.java')) {
    $code=(Get-Content -LiteralPath $file.FullName -Raw -Encoding UTF8).Replace('package app.saykey.ptt;', 'package app.saykey.emutest;')
    if ($file.Name -eq 'Link.java') {
        $code=$code.Replace('final BluetoothSocket socket;', 'final java.net.Socket socket;')
        $code=$code.Replace('socket=device.createRfcommSocketToServiceRecord(SERVICE);','socket=new java.net.Socket();')
        $code=$code.Replace('socket.connect();','socket.connect(new java.net.InetSocketAddress("127.0.0.1",28461));')
    }
    if ($file.Name -eq 'Home.java') {
        $code=$code.Replace('private void choose() {','private void choose(){connect(null);} private void realChooser() {')
        $code=$code.Replace('if(d==null)return "还未连接电脑";','if(d==null)return current==null?"还未连接电脑":"测试电脑";')
    }
    Set-Content -LiteralPath $file.FullName -Value $code -Encoding utf8NoBOM
}
& "$testDir\build.ps1" -Sdk $Sdk -Jdk $Jdk -AndroidOnly
