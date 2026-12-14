#Requires -Version 7.4
# Plan 5 C2: keys change in the Keyboard Shortcuts dialog (a key taken from another command, Esc keeps the old one,
# Backspace removes), the new key works and shows in the menus, it is kept after a restart, and Settings ›
# Reset all shortcuts brings the defaults back.
param([string]$Exe = (Join-Path $PSScriptRoot '..\..\windows\src\VlcAlHulm\bin\x64\Debug\net10.0-windows10.0.19041.0\VlcAlHulm.exe'),
      [string]$Out = $PSScriptRoot)
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName UIAutomationClient, UIAutomationTypes, System.Drawing
Add-Type @'
using System; using System.Runtime.InteropServices;
public static class W { [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr h);
  [DllImport("user32.dll")] public static extern bool SetCursorPos(int x, int y);
  [DllImport("user32.dll")] public static extern void keybd_event(byte k, byte s, uint f, UIntPtr e);
  [DllImport("user32.dll")] public static extern void mouse_event(uint f, int dx, int dy, int d, UIntPtr e);
  [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
  [StructLayout(LayoutKind.Sequential)] public struct P { public int X, Y; }
  [DllImport("user32.dll")] public static extern IntPtr WindowFromPoint(P p);
  [DllImport("user32.dll")] public static extern IntPtr GetAncestor(IntPtr h, uint f); }
'@
$UIA = [System.Windows.Automation.AutomationElement]
$Desc = [System.Windows.Automation.TreeScope]::Descendants
$Data = Join-Path $env:LOCALAPPDATA 'VlcAlHulm'
$Aside = "$Data.c1-aside"
$Marker = 'c1-check'
$Clip = Join-Path $PSScriptRoot 'n3-90s.mp4'

function Find-Named($win, [string]$name, [int]$wait = 5) {
    $cond = [System.Windows.Automation.PropertyCondition]::new($UIA::NameProperty, $name)
    $sw = [Diagnostics.Stopwatch]::StartNew()
    while ($sw.Elapsed.TotalSeconds -lt $wait) {
        $all = @($win.FindAll($Desc, $cond))
        if ($all.Count) { return $all }
        Start-Sleep -Milliseconds 200
    }
    return @()
}
function Save-Shot($rect, [string]$file) {
    $bmp = [System.Drawing.Bitmap]::new([int]$rect.Width, [int]$rect.Height)
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.CopyFromScreen([int]$rect.X, [int]$rect.Y, 0, 0, $bmp.Size)
    $bmp.Save($file, [System.Drawing.Imaging.ImageFormat]::Png)
    $g.Dispose(); $bmp.Dispose()
}
function Launch([string]$arg) {
    $p = if ($arg) { Start-Process $Exe -ArgumentList "`"$arg`"" -PassThru } else { Start-Process $Exe -PassThru }
    $sw = [Diagnostics.Stopwatch]::StartNew()
    while ($p.MainWindowHandle -eq 0 -and $sw.Elapsed.TotalSeconds -lt 30) { Start-Sleep -Milliseconds 200; $p.Refresh() }
    Start-Sleep -Seconds 3
    [W]::keybd_event(0x12, 0, 0, [UIntPtr]::Zero); [W]::keybd_event(0x12, 0, 2, [UIntPtr]::Zero); [W]::SetForegroundWindow($p.MainWindowHandle) | Out-Null; Start-Sleep -Milliseconds 500
    $p
}
function Quit($p) { if (-not $p.HasExited) { $p.CloseMainWindow() | Out-Null; if (-not $p.WaitForExit(8000)) { $p.Kill() } }; Start-Sleep 2 }
function Fresh([hashtable]$extra) {
    if (Test-Path $Data) { if (-not (Test-Path (Join-Path $Data $Marker))) { throw "Refusing to delete ${Data}: not this check's folder." }; Remove-Item $Data -Recurse -Force }
    New-Item -ItemType Directory $Data | Out-Null
    New-Item -ItemType File (Join-Path $Data $Marker) | Out-Null
    $settings = [ordered]@{ 'onboarding/done' = $true }
    foreach ($k in $extra.Keys) { $settings[$k] = $extra[$k] }
    $settings | ConvertTo-Json | Set-Content (Join-Path $Data 'settings.json') -Encoding utf8
}
function Saved([string]$id) { $j = Get-Content (Join-Path $Data 'settings.json') -Raw | ConvertFrom-Json -AsHashtable; if ($j.ContainsKey($id)) { "'$($j[$id])'" } else { '(unset)' } }

# Guards: only type when the player is the front window, only click where it is on top.
$script:Hwnd = [IntPtr]::Zero
function Ours { $script:Hwnd -ne [IntPtr]::Zero -and [W]::GetForegroundWindow() -eq $script:Hwnd }
function OursAt([int]$x, [int]$y) { $pt = [W+P]::new(); $pt.X = $x; $pt.Y = $y; [W]::GetAncestor([W]::WindowFromPoint($pt), 2) -eq $script:Hwnd }
function Press([int[]]$keys) {
    if (-not (Ours)) { Write-Host "  (keys skipped: the player is not the front window)"; return }
    foreach ($k in $keys) { [W]::keybd_event([byte]$k, 0, 0, [UIntPtr]::Zero) }; [array]::Reverse($keys); foreach ($k in $keys) { [W]::keybd_event([byte]$k, 0, 2, [UIntPtr]::Zero) }; Start-Sleep -Milliseconds 900
}
function RightClick([int]$x, [int]$y) {
    if (-not (OursAt $x $y)) { Write-Host "  (click skipped at ${x},${y} - another window is on top)"; return }
    [W]::SetCursorPos($x, $y) | Out-Null; Start-Sleep -Milliseconds 100; [W]::mouse_event(8, 0, 0, 0, [UIntPtr]::Zero); [W]::mouse_event(16, 0, 0, 0, [UIntPtr]::Zero); Start-Sleep -Milliseconds 900
}
function ById($win, [string]$id) { $win.FindFirst($Desc, [System.Windows.Automation.PropertyCondition]::new($UIA::AutomationIdProperty, $id)) }
function InvokeEl($el) { if ($el) { $el.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke(); Start-Sleep -Milliseconds 900; $true } else { $false } }
function Key($win, [string]$id) { $e = ById $win "key:$id"; if ($e) { "'$($e.Current.Name)'" } else { '(no box)' } }
function StatusLine($win) { $e = ById $win 'ShortcutStatus'; if ($e) { $e.Current.Name } else { '(none)' } }
function Has($win, [string]$name) { @(Find-Named $win $name 2).Count -gt 0 }
function Act($win, [string]$name) {
    $last = @(Find-Named $win $name 5 | Where-Object { $x = $null; -not $_.Current.IsOffscreen -and $_.TryGetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern, [ref]$x) }) | Select-Object -Last 1
    if (-not $last) { return "(nothing named '$name')" }
    try { $last.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke(); Start-Sleep -Milliseconds 1200; $true } catch { 'invoked (it went away)' }
}
# Mute's mark in the video's right-click menu › Audio.
function MuteMark($win) {
    $r = $win.Current.BoundingRectangle
    RightClick ([int]($r.X + $r.Width * 0.4)) ([int]($r.Y + $r.Height * 0.4))
    $audio = Act $win 'Audio'
    $rows = @(Find-Named $win 'Mute' 3 | Where-Object { -not $_.Current.IsOffscreen })
    $mark = "audio menu $audio; Mute rows: " + (($rows | ForEach-Object { "$($_.Current.ControlType.ProgrammaticName -replace 'ControlType.')='$($_.Current.ItemStatus)'" }) -join ', ')
    Press @(0x1B); Press @(0x1B)
    $mark
}
function Shortcuts($win) { Press @(0x10, 0xBF); Start-Sleep 1; "  dialog open: $(Has $win 'Keyboard Shortcuts')" }

if (Get-Process VlcAlHulm -ErrorAction SilentlyContinue) { throw 'Close VLC الحلم first.' }
if (Test-Path $Aside) { throw "$Aside exists from an interrupted check: restore it first." }
$had = Test-Path $Data
if ($had) { Rename-Item $Data (Split-Path $Aside -Leaf) }
try {
    Fresh @{}
    $p = Launch $Clip
    $win = $UIA::FromHandle($p.MainWindowHandle); $script:Hwnd = $p.MainWindowHandle
    try {
        Start-Sleep 2
        "1. Shift + / opens the list"; Shortcuts $win
        "  mute: $(Key $win 'mute')  stop: $(Key $win 'stop')  forward 15: $(Key $win 'forward15')  0…9 changeable: $([bool](ById $win 'key:seek.percent'))"
        "  status: '$(StatusLine $win)'"
        "2. Mute's box, then G: $(InvokeEl (ById $win 'key:mute'))"
        "  while recording: '$(StatusLine $win)'"
        Press @(0x47)
        "  mute now: $(Key $win 'mute')  status: '$(StatusLine $win)'"
        "3. Forward 15 (no key) takes S from Stop: $(InvokeEl (ById $win 'key:forward15'))"
        Press @(0x53)
        "  forward 15: $(Key $win 'forward15')  stop: $(Key $win 'stop')  status: '$(StatusLine $win)'"
        "4. Volume up, then Esc keeps its key: $(InvokeEl (ById $win 'key:volume.up'))"
        Press @(0x1B)
        "  volume up: $(Key $win 'volume.up')  dialog still open: $(Has $win 'Keyboard Shortcuts')  status: '$(StatusLine $win)'"
        "5. Replay, then Ctrl + Shift + R: $(InvokeEl (ById $win 'key:replay'))"
        Press @(0x11, 0x10, 0x52)
        "  replay: $(Key $win 'replay')"
        "6. Replay again, Backspace removes it: $(InvokeEl (ById $win 'key:replay'))"
        Press @(0x08)
        "  replay: $(Key $win 'replay')  status: '$(StatusLine $win)'"
        Save-Shot $win.Current.BoundingRectangle (Join-Path $Out 'c2-dialog.png')
        Press @(0x1B)
        "  Esc closes the dialog: $(-not (Has $win 'Keyboard Shortcuts'))"
        "  saved: $(Saved 'shortcuts/custom-youtube')"

        "7. Mute before: $(MuteMark $win)"
        Press @(0x4D); "  M (old key) -> $(MuteMark $win)"
        Press @(0x47); "  G (new key) -> $(MuteMark $win)"
        Press @(0x47); "  G again -> $(MuteMark $win)"
    }
    finally { $script:Hwnd = [IntPtr]::Zero; Quit $p }

    "8. After a restart"
    $p = Launch $Clip
    $win = $UIA::FromHandle($p.MainWindowHandle); $script:Hwnd = $p.MainWindowHandle
    try {
        Start-Sleep 2
        Shortcuts $win
        "  mute: $(Key $win 'mute')  forward 15: $(Key $win 'forward15')  stop: $(Key $win 'stop')"
        Press @(0x1B)
        "9. Settings › Reset all shortcuts"
        Press @(0x11, 0x50); Start-Sleep 1
        "  Controls page: $(Act $win 'Controls')"
        "  Reset: $(Act $win 'Reset: Reset all shortcuts')"
        "  asks: $(Has $win 'Reset all shortcuts?')"
        Save-Shot $win.Current.BoundingRectangle (Join-Path $Out 'c2-reset.png')
        "  confirm: $(Act $win 'Reset')"
        "  saved: $(Saved 'shortcuts/custom-youtube')"
        "  Reset again: $(Act $win 'Reset: Reset all shortcuts')  says nothing to reset: $(Has $win 'The shortcuts are the defaults; there is nothing to reset yet.')"
        Press @(0x1B); Press @(0x1B)
        Shortcuts $win
        "  mute: $(Key $win 'mute')  forward 15: $(Key $win 'forward15')  stop: $(Key $win 'stop')  replay: $(Key $win 'replay')"
        Press @(0x1B)
    }
    finally { $script:Hwnd = [IntPtr]::Zero; Quit $p }
}
finally {
    if (Test-Path $Data) {
        if (-not (Test-Path (Join-Path $Data $Marker))) { throw "Refusing to delete ${Data}: not this check's folder." }
        Remove-Item $Data -Recurse -Force
    }
    if ($had) { Rename-Item $Aside (Split-Path $Data -Leaf) }
}
