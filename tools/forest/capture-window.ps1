[CmdletBinding()]
param(
    [Parameter(Mandatory)] [string] $ScreenshotPath,
    [ValidateSet('None', 'Start', 'Map', 'Pack', 'Close', 'Rifle', 'Flashlight', 'Scope', 'Reload', 'Aim')]
    [string] $Action = 'None'
)

$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing
if (-not ('ForestWindowCapture' -as [type])) {
    Add-Type @'
using System;
using System.Runtime.InteropServices;
public static class ForestWindowCapture {
    [StructLayout(LayoutKind.Sequential)] public struct Point { public int X, Y; }
    [StructLayout(LayoutKind.Sequential)] public struct Rect { public int Left, Top, Right, Bottom; }
    [DllImport("user32.dll")] public static extern bool GetClientRect(IntPtr window, out Rect rect);
    [DllImport("user32.dll")] public static extern bool ClientToScreen(IntPtr window, ref Point point);
    [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr window);
    [DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr window, int command);
    [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr window, IntPtr process);
    [DllImport("kernel32.dll")] public static extern uint GetCurrentThreadId();
    [DllImport("user32.dll")] public static extern bool AttachThreadInput(uint first, uint second, bool attach);
    [DllImport("user32.dll")] public static extern void mouse_event(uint flags, uint x, uint y, uint data, UIntPtr extra);
    [DllImport("user32.dll")] public static extern void keybd_event(byte key, byte scan, uint flags, UIntPtr extra);
    [DllImport("user32.dll")] public static extern uint MapVirtualKey(uint code, uint kind);
}
'@
}
$players = @(Get-Process -Name ForestExpedition -ErrorAction Stop)
if ($players.Count -ne 1) { throw 'Exactly one Forest Expedition window is required.' }
$window = $players[0].MainWindowHandle
if ($window -eq [IntPtr]::Zero) { throw 'The game has no visible window yet.' }
$activation = New-Object -ComObject WScript.Shell
$null = $activation.AppActivate($players[0].Id)
$null = [ForestWindowCapture]::ShowWindow($window, 9)
$null = [ForestWindowCapture]::SetForegroundWindow($window)
if ([ForestWindowCapture]::GetForegroundWindow() -ne $window) {
    $captureThread = [ForestWindowCapture]::GetCurrentThreadId()
    $foregroundThread = [ForestWindowCapture]::GetWindowThreadProcessId([ForestWindowCapture]::GetForegroundWindow(), [IntPtr]::Zero)
    $attached = $foregroundThread -ne 0 -and $foregroundThread -ne $captureThread -and
        [ForestWindowCapture]::AttachThreadInput($captureThread, $foregroundThread, $true)
    try { $null = [ForestWindowCapture]::SetForegroundWindow($window) }
    finally { if ($attached) { $null = [ForestWindowCapture]::AttachThreadInput($captureThread, $foregroundThread, $false) } }
}
Start-Sleep -Milliseconds 350
if ([ForestWindowCapture]::GetForegroundWindow() -ne $window) {
    throw "Game focus could not be verified; no input was sent. Target=$($window.ToInt64()), foreground=$([ForestWindowCapture]::GetForegroundWindow().ToInt64())."
}
$bounds = New-Object ForestWindowCapture+Rect
$origin = New-Object ForestWindowCapture+Point
if (-not [ForestWindowCapture]::GetClientRect($window, [ref] $bounds) -or
    -not [ForestWindowCapture]::ClientToScreen($window, [ref] $origin)) { throw 'Could not resolve the game client rectangle.' }
$width = $bounds.Right - $bounds.Left
$height = $bounds.Bottom - $bounds.Top
if ($width -lt 400 -or $height -lt 300) { throw 'The game client is minimized or too small to inspect.' }
if ($Action -eq 'Aim') {
    [ForestWindowCapture]::mouse_event(8, 0, 0, 0, [UIntPtr]::Zero)
} elseif ($Action -ne 'None') {
    $key = switch ($Action) { 'Start' { 13 } 'Map' { 9 } 'Pack' { 73 } 'Close' { 27 } 'Rifle' { 50 } 'Flashlight' { 70 } 'Scope' { 86 } 'Reload' { 82 } }
    $scan = [byte][ForestWindowCapture]::MapVirtualKey([uint32]$key, 0)
    [ForestWindowCapture]::keybd_event(0, $scan, 8, [UIntPtr]::Zero)
    Start-Sleep -Milliseconds 90
    [ForestWindowCapture]::keybd_event(0, $scan, 10, [UIntPtr]::Zero)
}
try {
    Start-Sleep -Milliseconds 800
    if ([ForestWindowCapture]::GetForegroundWindow() -ne $window) { throw 'Game lost focus; screenshot skipped to avoid capturing another application.' }
    $destination = [System.IO.Path]::GetFullPath($ScreenshotPath)
    $null = New-Item -ItemType Directory -Path (Split-Path -Parent $destination) -Force
    $bitmap = New-Object System.Drawing.Bitmap($width, $height)
    $graphics = [System.Drawing.Graphics]::FromImage($bitmap)
    try {
        $graphics.CopyFromScreen($origin.X, $origin.Y, 0, 0, $bitmap.Size)
        $bitmap.Save($destination, [System.Drawing.Imaging.ImageFormat]::Png)
    } finally { $graphics.Dispose(); $bitmap.Dispose() }
    Write-Output "Captured foreground game client: $destination ($width x $height)"
} finally {
    if ($Action -eq 'Aim') { [ForestWindowCapture]::mouse_event(16, 0, 0, 0, [UIntPtr]::Zero) }
}
