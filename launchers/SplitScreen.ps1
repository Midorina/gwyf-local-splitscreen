<#
  Local Split Screen for Gamble With Your Friends - Windows launcher.
  Starts one game window per player, tiled on the main monitor, each with its own controller.
  Run it through Start-SplitScreen.bat, or:
    powershell -ExecutionPolicy Bypass -File SplitScreen.ps1 [-Players 2] [-Pads dualsense,xbox] ...

  -Players N      2-4 players (default 2).
  -Pads LIST      Controller per player, in order: dualsense | xbox | any text in the
                  controller name | a number | none. "xbox:1" = second Xbox pad.
                  Default: Player 1 keyboard+mouse, players 2..N controllers 0..N-2.
  -P1Pad          Player 1 also gets controller 0 (others shift to 1..N-1).
  -PadSens N      Controller look speed in every window (game slider 1-400, game default 9).
                  Default 150; 0 = use the in-game setting.
  -Layout X       auto | rows | columns | grid | none
  -SoundAll       Don't mute the extra windows.
  -GameDir DIR    Override game folder detection.
#>
[CmdletBinding()]
param(
    [ValidateRange(1, 4)][int]$Players = 2,
    [string[]]$Pads = @(),
    [switch]$P1Pad,
    [double]$PadSens = 150,
    [ValidateSet("auto", "rows", "columns", "grid", "none")][string]$Layout = "auto",
    [switch]$SoundAll,
    [int]$Port = 7777,
    [string]$GameDir = ""
)
$ErrorActionPreference = "Stop"
$AppId = "3892270"
$ExeName = "Gamble With Your Friends.exe"

function Fail($msg) { Write-Host "ERROR: $msg" -ForegroundColor Red; exit 1 }

# ---------- find the game ----------
if (-not $GameDir) {
    $steam = $null
    foreach ($k in "HKCU:\Software\Valve\Steam", "HKLM:\SOFTWARE\WOW6432Node\Valve\Steam") {
        $p = Get-ItemProperty -Path $k -ErrorAction SilentlyContinue
        if ($p -and $p.SteamPath) { $steam = $p.SteamPath; break }
        if ($p -and $p.InstallPath) { $steam = $p.InstallPath; break }
    }
    if (-not $steam) { Fail "Steam not found. Use -GameDir." }
    $libs = @($steam)
    $vdf = Join-Path $steam "steamapps\libraryfolders.vdf"
    if (Test-Path $vdf) {
        foreach ($m in [regex]::Matches((Get-Content $vdf -Raw), '"path"\s+"([^"]+)"')) {
            $libs += $m.Groups[1].Value -replace '\\\\', '\'
        }
    }
    foreach ($lib in $libs) {
        $acf = Join-Path $lib "steamapps\appmanifest_$AppId.acf"
        if (Test-Path $acf) {
            $dir = "Gamble With Your Friends"
            $m = [regex]::Match((Get-Content $acf -Raw), '"installdir"\s+"([^"]+)"')
            if ($m.Success) { $dir = $m.Groups[1].Value }
            $GameDir = Join-Path $lib "steamapps\common\$dir"
            break
        }
    }
}
if ($GameDir) { $GameDir = [System.IO.Path]::GetFullPath($GameDir).TrimEnd('\') }
$exe = Join-Path $GameDir $ExeName
if (-not (Test-Path $exe)) { Fail "Game not found. Use -GameDir." }
if (-not (Get-Process -Name steam -ErrorAction SilentlyContinue)) { Fail "Steam must be running." }

# ---------- find BepInEx + this mod ----------
# Mod manager (r2modman, Gale): this script lives in <profile>\BepInEx\plugins\<mod>\ and
# BepInEx is loaded from that profile via Doorstop arguments. Manual install: <game>\BepInEx.
$bep = $null
$d = Get-Item $PSScriptRoot
while ($d) {
    if ($d.Name -eq "BepInEx" -and (Test-Path (Join-Path $d.FullName "core\BepInEx.Preloader.dll"))) { $bep = $d.FullName; break }
    $d = $d.Parent
}
if (-not $bep -and (Test-Path (Join-Path $GameDir "BepInEx\core\BepInEx.Preloader.dll"))) { $bep = Join-Path $GameDir "BepInEx" }
if (-not $bep) { Fail "BepInEx not found. Install BepInExPack (mod manager or game folder)." }
if (-not (Get-ChildItem -Path (Join-Path $bep "plugins") -Filter LocalSplitScreen.dll -Recurse -ErrorAction SilentlyContinue)) {
    Fail "LocalSplitScreen.dll not found under $bep\plugins."
}
$doorstop = @()
$bep = [System.IO.Path]::GetFullPath($bep).TrimEnd('\')
if ($bep -ne (Join-Path $GameDir "BepInEx")) {
    $doorstop = @("--doorstop-enabled", "true", "--doorstop-target-assembly", "`"$(Join-Path $bep 'core\BepInEx.Preloader.dll')`"")
}
if (-not (Test-Path (Join-Path $GameDir "winhttp.dll"))) {
    Fail "winhttp.dll (BepInEx loader) missing in the game folder. With a mod manager, start the game modded once first."
}

Write-Host "Game:    $GameDir"
Write-Host "BepInEx: $bep"

# The windows share one set of Unity preferences on Windows. Remember the window
# size/mode values so the tiled layout doesn't stick after the session.
$prefsKey = "HKCU:\Software\TENSTACK\Gamble With Your Friends"
$savedPrefs = @{}
if (Test-Path $prefsKey) {
    $key = Get-Item $prefsKey
    foreach ($name in $key.GetValueNames()) {
        if ($name -like "Screenmanager*") { $savedPrefs[$name] = @($key.GetValue($name), $key.GetValueKind($name)) }
    }
}

$logDir = Join-Path $env:TEMP "LocalSplitScreen"
New-Item -ItemType Directory -Force -Path $logDir | Out-Null
$env:SteamAppId = $AppId
$env:SteamGameId = $AppId
# "-Pads dualsense,xbox" may arrive as one string or as an array, depending on how it's called.
$padList = @($Pads | ForEach-Object { $_ -split "," } | ForEach-Object { $_.Trim() } | Where-Object { $_ })
$procs = @()

try {
    for ($slot = 0; $slot -lt $Players; $slot++) {
        if ($slot -eq 0) {
            $role = "host"; $kbm = 1; $mute = 0
            $pad = if ($P1Pad) { "0" } else { "none" }
        } else {
            $role = "guest"; $kbm = 0; $mute = if ($SoundAll) { 0 } else { 1 }
            $pad = [string]($slot - 1 + [int][bool]$P1Pad)
        }
        if ($padList.Count -gt 0) { $pad = if ($slot -lt $padList.Count) { $padList[$slot] } else { "none" } }
        $log = Join-Path $logDir "p$($slot + 1).log"
        $argList = $doorstop + @(
            "-logFile", "`"$log`"",
            "--gwyf-role=$role", "--gwyf-slot=$slot", "--gwyf-players=$Players", "--gwyf-layout=$Layout",
            "--gwyf-pad=$pad", "--gwyf-kbm=$kbm", "--gwyf-mute=$mute", "--gwyf-port=$Port",
            "--gwyf-padsens=$($PadSens.ToString([System.Globalization.CultureInfo]::InvariantCulture))")
        Write-Host "Player $($slot + 1): $role, controller=$pad, keyboard/mouse=$kbm"
        $procs += Start-Process -FilePath $exe -WorkingDirectory $GameDir -ArgumentList ($argList -join " ") -PassThru
        Start-Sleep -Seconds 4
    }
    Write-Host "Logs: $logDir"
    Write-Host "Close Player 1's window (or press Ctrl+C here) to close every window."
    $procs[0].WaitForExit()
}
finally {
    foreach ($p in $procs) {
        if ($p -and -not $p.HasExited) { try { $p.CloseMainWindow() | Out-Null } catch {} }
    }
    Start-Sleep -Seconds 3
    foreach ($p in $procs) {
        if ($p -and -not $p.HasExited) { try { Stop-Process -Id $p.Id -Force } catch {} }
    }
    if ($savedPrefs.Count -gt 0 -and (Test-Path $prefsKey)) {
        foreach ($name in $savedPrefs.Keys) {
            Set-ItemProperty -Path $prefsKey -Name $name -Value $savedPrefs[$name][0] -Type $savedPrefs[$name][1]
        }
    }
}
