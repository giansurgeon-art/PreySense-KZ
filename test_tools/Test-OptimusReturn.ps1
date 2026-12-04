<#
.SYNOPSIS
    Checks that NVIDIA Advanced Optimus (Automatic) moves the panel to the dGPU when a game starts and back to
    the iGPU after it exits, while PreySense is running (upstream issue #95).

.DESCRIPTION
    By default it builds and runs test_tools\FakeGame: a fullscreen Direct3D 11 window on the NVIDIA GPU. It is
    named PioneerGame.exe because NVIDIA's Automatic mode only switches for apps its profiles treat as games
    (an unknown exe name does not trigger it). It runs for -PlaySeconds and exits by itself.
    With -SteamAppId it launches a real Steam game instead and closes it afterwards.

    Prints PASS or FAIL and exits 0 or 1.

    Before running: NVIDIA display mode Automatic, the panel on the iGPU, no display on the dGPU's HDMI, and no
    apps known to block the switch (for example ONLYOFFICE). The test window covers the screen while it runs.

.EXAMPLE
    .\test_tools\Test-OptimusReturn.ps1
    .\test_tools\Test-OptimusReturn.ps1 -SteamAppId 1808500 -ProcessName 'PioneerGame*'   # ARC Raiders
#>
param(
    [int]$PlaySeconds = 20,                  # time the "game" runs
    [int]$SwitchTimeoutSeconds = 30,         # launch until the panel is on NVIDIA (use ~240 with Steam)
    [int]$ReturnTimeoutSeconds = 60,         # exit until the panel is back on the iGPU
    [string]$SteamAppId,                     # optional: real Steam game instead of the fake one
    [string]$ProcessName = 'PioneerGame*'    # process to close when -SteamAppId is used
)

$ErrorActionPreference = 'Stop'

Add-Type -TypeDefinition @'
using System; using System.Runtime.InteropServices;
public static class OptimusProbe {
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct DisplayDevice {
        public int cb;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string Name;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Adapter;
        public int Flags;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Id;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Key;
    }
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    static extern bool EnumDisplayDevices(string device, uint index, ref DisplayDevice dd, uint flags);
    // Adapter driving the primary desktop (attached + primary).
    public static string PrimaryAdapter() {
        for (uint i = 0; i < 32; i++) {
            var d = new DisplayDevice(); d.cb = Marshal.SizeOf(d);
            if (!EnumDisplayDevices(null, i, ref d, 0)) break;
            if ((d.Flags & 5) == 5) return d.Adapter;
        }
        return "";
    }
}
'@

function Get-OnNvidia { [OptimusProbe]::PrimaryAdapter() -match 'NVIDIA' }
function Write-Step([string]$text) { Write-Host ("[{0:HH:mm:ss}] {1}" -f (Get-Date), $text) }
function Wait-Until([scriptblock]$condition, [int]$seconds) {
    $deadline = (Get-Date).AddSeconds($seconds)
    while ((Get-Date) -lt $deadline) { if (& $condition) { return $true }; Start-Sleep -Milliseconds 500 }
    return [bool](& $condition)
}

Write-Step ("PreySense running: {0}" -f [bool](Get-Process PreySense -ErrorAction SilentlyContinue))
if (Get-OnNvidia) {
    Write-Step "FAIL: the panel is already on NVIDIA. Switch to Optimus and back to Automatic first."
    exit 1
}
Write-Step ("Panel on: {0}" -f [OptimusProbe]::PrimaryAdapter())

if ($SteamAppId) {
    Write-Step "Launching steam://rungameid/$SteamAppId"
    Start-Process "steam://rungameid/$SteamAppId"
    $isRunning = { [bool](Get-Process $ProcessName -ErrorAction SilentlyContinue) }
} else {
    $project = Join-Path $PSScriptRoot 'FakeGame'
    $exe = Join-Path $project 'bin\PioneerGame.exe'
    if (-not (Test-Path $exe)) {
        Write-Step "Building FakeGame"
        dotnet build $project -c Release -o (Join-Path $project 'bin') -p:UseSharedCompilation=false -nodeReuse:false | Out-Null
        dotnet build-server shutdown | Out-Null
        if (-not (Test-Path $exe)) { Write-Step "FAIL: FakeGame did not build."; exit 1 }
    }
    Write-Step "Starting FakeGame for $PlaySeconds s"
    $fake = Start-Process $exe -ArgumentList $PlaySeconds -PassThru
    $isRunning = { -not $fake.HasExited }
}

if (-not (Wait-Until { Get-OnNvidia } $SwitchTimeoutSeconds)) {
    Write-Step "FAIL: the panel did not move to NVIDIA (NVIDIA in Automatic? HDMI unplugged? something blocking?)."
    if ($SteamAppId) { Get-Process $ProcessName -ErrorAction SilentlyContinue | Stop-Process -Force } else { $fake | Stop-Process -Force -ErrorAction SilentlyContinue }
    exit 1
}
Write-Step "Panel moved to NVIDIA."

if ($SteamAppId) {
    Start-Sleep -Seconds $PlaySeconds
    Write-Step "Closing the game."
    Get-Process $ProcessName -ErrorAction SilentlyContinue | ForEach-Object { [void]$_.CloseMainWindow() }
    if (-not (Wait-Until { -not (& $isRunning) } 20)) {
        Write-Step "Game did not close; killing it."
        Get-Process $ProcessName -ErrorAction SilentlyContinue | Stop-Process -Force
    }
} else {
    [void](Wait-Until { -not (& $isRunning) } ($PlaySeconds + 10))
    if (& $isRunning) { $fake | Stop-Process -Force }
}
$closedAt = Get-Date
Write-Step "Game closed."

if (Wait-Until { -not (Get-OnNvidia) } $ReturnTimeoutSeconds) {
    Write-Step ("PASS: panel back on {0} {1:0} s after the game closed." -f [OptimusProbe]::PrimaryAdapter(), ((Get-Date) - $closedAt).TotalSeconds)
    exit 0
}
Write-Step "FAIL: panel still on NVIDIA $ReturnTimeoutSeconds s after the game closed."
exit 1
