<#
.SYNOPSIS
    Helper script to prepare MuMu Player 12 for Atelier Online JP v3.15.3 Private Server PoC.
.DESCRIPTION
    1. Connects to MuMu Player 12 via bundled adb.exe
    2. Verifies Root (su) and CPU ABI
    3. Installs ｱﾄﾘｴｵﾝﾗｲﾝ2_3.15.3.apk (if not installed)
    4. Optionally pushes local jp.nhnpa.SJAO\files\Caches (3,947 files) so the game has cached assets ready
#>
param(
    [string]$AdbPort = "16416",
    [switch]$PushCaches
)

$ErrorActionPreference = "Stop"
$adb = "E:\Program Files\Netease\MuMuPlayer\nx_main\adb.exe"
$serial = "127.0.0.1:$AdbPort"
$apk = "E:\ProjectAO\ProjectAOJP\APK\ｱﾄﾘｴｵﾝﾗｲﾝ2_3.15.3.apk"
$localCaches = "E:\PostGitHub\LastestAtelierOnlineDataJP\jp.nhnpa.SJAO\files\Caches"
$pkg = "jp.nhnpa.SJAO"

if (-not (Test-Path $adb)) {
    throw "MuMu adb.exe not found at $adb"
}

Write-Host "=== 1. Connecting to MuMu Player 12 ($serial) ===" -ForegroundColor Cyan
& $adb connect $serial
$devices = & $adb devices
Write-Host $devices
if ($devices -notmatch "device$") {
    Write-Warning "Chua thay MuMu Player 12 dang chay! Hay mo MuMu Player 12 (va bat Root trong Settings -> Other) roi chay lai script nay."
    exit 1
}

Write-Host "`n=== 2. Checking MuMu ABI, Root & Port Forwarding ===" -ForegroundColor Cyan
$abi = (& $adb -s $serial shell getprop ro.product.cpu.abilist).Trim()
$androidVer = (& $adb -s $serial shell getprop ro.build.version.release).Trim()
$suCheck = (& $adb -s $serial shell "su -c id" 2>&1)
Write-Host "Android: $androidVer | ABI: $abi"
Write-Host "Root check: $suCheck"
& $adb -s $serial reverse tcp:18180 tcp:18180
& $adb -s $serial forward tcp:27042 tcp:27042

Write-Host "`n=== 3. Checking / Installing $pkg ===" -ForegroundColor Cyan
$installed = & $adb -s $serial shell "pm list packages $pkg"
if ($installed -notmatch $pkg) {
    Write-Host "Installing APK: $apk ..."
    & $adb -s $serial install -r $apk
} else {
    Write-Host "$pkg is already installed." -ForegroundColor Green
}

if ($PushCaches) {
    Write-Host "`n=== 4. Pushing local Caches (3,947 files) to MuMu ===" -ForegroundColor Cyan
    & $adb -s $serial shell "mkdir -p /sdcard/Android/data/$pkg/files/Caches"
    & $adb -s $serial push "$localCaches/." "/sdcard/Android/data/$pkg/files/Caches/"
    Write-Host "Caches pushed successfully!" -ForegroundColor Green
} else {
    Write-Host "`n(Tip: Run with -PushCaches to copy all 3,879 cached UnityFS AssetBundles to MuMu)" -ForegroundColor Yellow
}

Write-Host "`n=== Ready for Frida PoC! ===" -ForegroundColor Green
Write-Host "1) Start Local Server:  dotnet run --project E:\PostGitHub\AOPrivateServer\src\AOPrivateServer"
Write-Host "2) Start Frida hook:    python E:\PostGitHub\AOPrivateServer\scripts\run_frida_poc.py --seconds 0"
