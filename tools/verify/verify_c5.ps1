#Requires -Version 7.4
# Plan 5 C5 + C6: errors nobody caught (an event handler, an async void after its await) are logged and shown in the
# app's dialog and the app goes on; libvlc's errors and a damaged store join the log; no full path reaches it; it rolls
# over at 1 MB into app.1.log / app.2.log; "Save a log" off writes nothing. Debug build only (VLCALHULM_TEST_ERROR).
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

function All($win) {
    for ($try = 0; $try -lt 5; $try++) {
        try { return @($win.FindAll($Desc, [System.Windows.Automation.Condition]::TrueCondition)) } catch { Start-Sleep -Milliseconds 400 }
    }
    throw 'UI Automation kept failing: is the player still running?'
}
function Times($win) { @((All $win) | ForEach-Object { $_.Current.Name } | Where-Object { $_ -match '^-?\d\d:\d\d:\d\d$' }) -join ' ' }

$Logs = Join-Path $Data 'logs'
$LogFile = Join-Path $Logs 'app.log'
function LogText { if (Test-Path $LogFile) { Get-Content $LogFile -Raw } else { '' } }
function Contains([string]$text) { (LogText).Contains($text) }

if (Get-Process VlcAlHulm -ErrorAction SilentlyContinue) { throw 'Close VLC الحلم first.' }
if (Test-Path $Aside) { throw "$Aside exists from an interrupted check: restore it first." }
$had = Test-Path $Data
if ($had) { Rename-Item $Data (Split-Path $Aside -Leaf) }
$secret = Join-Path $PSScriptRoot 'c5\Secret place'
try {
    if (Test-Path (Join-Path $PSScriptRoot 'c5')) { Remove-Item (Join-Path $PSScriptRoot 'c5') -Recurse -Force }
    New-Item -ItemType Directory $secret | Out-Null
    $broken = Join-Path $secret 'broken clip.mp4'
    Set-Content $broken ('not a video ' * 200)

    "1. Errors nobody caught"
    Fresh @{ 'global/log-details' = 'Errors and warnings' }
    Set-Content (Join-Path $Data 'playlists.json') '{ this is not json'
    New-Item -ItemType Directory $Logs | Out-Null
    # A full log and an older one: the first line written rolls them over.
    Set-Content (Join-Path $Logs 'app.1.log') 'OLDER LOG'
    $fill = ('x' * 1023) + "`n"
    [IO.File]::WriteAllText($LogFile, $fill * 1030)
    $env:VLCALHULM_TEST_ERROR = '1'
    try { $p = Launch $Clip } finally { Remove-Item Env:VLCALHULM_TEST_ERROR }
    $win = $UIA::FromHandle($p.MainWindowHandle); $script:Hwnd = $p.MainWindowHandle
    try {
        Start-Sleep 6
        "  still running: $(-not $p.HasExited)"
        "  dialog: $(Has $win 'Something went wrong')  open-logs button: $(Has $win 'Open logs folder')"
        "  says the message: $(@(All $win | Where-Object { $_.Current.Name -like '*Test error in an event handler*' }).Count -gt 0)"
        Save-Shot $win.Current.BoundingRectangle (Join-Path $Out 'c5-dialog.png')
        "  close: $(Act $win 'Close')"
        Start-Sleep 1
        "  dialog gone: $(-not (Has $win 'Something went wrong'))  still running: $(-not $p.HasExited)"
        $p.Refresh(); "  window responding: $($p.Responding)  title: '$($p.MainWindowTitle)'"
    }
    finally { $script:Hwnd = [IntPtr]::Zero; Quit $p }
    Copy-Item $LogFile (Join-Path $Out 'c5-app.log') -Force
    "  log: handler error $(Contains 'Test error in an event handler')  async void $(Contains 'Test error in an async void')"
    "  file name kept: $(Contains 'test clip.mp4')  folder left out: $(-not (Contains 'Private folder'))"
    "  damaged playlists warned: $(Contains 'The playlists could not be read')"
    "  rolled over: app.log $([math]::Round((Get-Item $LogFile).Length / 1KB)) KB, app.1.log $([math]::Round((Get-Item (Join-Path $Logs 'app.1.log')).Length / 1KB)) KB, app.2.log reads '$((Get-Content (Join-Path $Logs 'app.2.log') -First 1))'"

    "2. A broken file passed to the app"
    $before = (LogText).Length
    $p = Launch $broken
    $win = $UIA::FromHandle($p.MainWindowHandle); $script:Hwnd = $p.MainWindowHandle
    try { Start-Sleep 5 } finally { $script:Hwnd = [IntPtr]::Zero; Quit $p }
    $new = (LogText).Substring($before)
    "  new lines: $(($new -split "`n" | Where-Object { $_ }).Count)"
    ($new -split "`n" | Where-Object { $_ } | Select-Object -First 8 | ForEach-Object { "    $($_.Trim())" })
    "  could-not-play line: $($new.Contains('Could not play broken clip.mp4'))  vlc lines: $($new.Contains('[vlc '))  'Secret place' anywhere in the log: $((LogText).Contains('Secret place'))  user folder anywhere: $((LogText).Contains($env:USERPROFILE))"

    "3. Save a log off"
    $size = (Get-Item $LogFile).Length
    $j = Get-Content (Join-Path $Data 'settings.json') -Raw | ConvertFrom-Json -AsHashtable
    $j['global/save-a-log'] = $false
    $j | ConvertTo-Json | Set-Content (Join-Path $Data 'settings.json') -Encoding utf8
    $env:VLCALHULM_TEST_ERROR = '1'
    try { $p = Launch $broken } finally { Remove-Item Env:VLCALHULM_TEST_ERROR }
    $win = $UIA::FromHandle($p.MainWindowHandle); $script:Hwnd = $p.MainWindowHandle
    try {
        Start-Sleep 7
        "  dialog still shown: $(Has $win 'Something went wrong')  still running: $(-not $p.HasExited)"
        Press @(0x1B)
        "4. Settings › Diagnostics has the button"
        Press @(0x11, 0x50); Start-Sleep 1
        "  General page: $(Act $win 'General')  row: $(Has $win 'Open: Open logs folder')"
    }
    finally { $script:Hwnd = [IntPtr]::Zero; Quit $p }
    "  log size unchanged: $((Get-Item $LogFile).Length -eq $size)"
}
finally {
    if (Test-Path $Data) {
        if (-not (Test-Path (Join-Path $Data $Marker))) { throw "Refusing to delete ${Data}: not this check's folder." }
        Remove-Item $Data -Recurse -Force
    }
    if ($had) { Rename-Item $Aside (Split-Path $Data -Leaf) }
}

