#Requires -Version 7.4
# Plan 5 C3: the parts split out of MainWindow still work. The resume pill (Player/ResumePill.cs):
# "Continue where you left off" Ask shows it and its button jumps; Always jumps by itself; Never does neither;
# the pill leaves by itself after 10 s.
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
function Text($win, [string]$id) { $e = ById $win $id; if ($e) { $e.Current.Name } else { '(none)' } }
function Text($win, [string]$id) { $e = ById $win $id; if ($e) { $e.Current.Name } else { '(none)' } }
function Seconds([string]$clock) { if ($clock -match '^(\d+):(\d+):(\d+)$') { [int]$Matches[1] * 3600 + [int]$Matches[2] * 60 + [int]$Matches[3] } else { -1 } }
# Paused, the bars show and the time can be read.
function PausedAt($win) { Press @(0x20); Start-Sleep 1; $t = Text $win 'CurrentTime'; Press @(0x20); "$t ($(Seconds $t) s)" }
function Pill($win) { Has $win 'Continue Watching prompt' }
function WithProgress([string]$mode, [double]$fraction) {
    Fresh @{ 'playback/continue-where-you-left-off' = $mode }
    @{ $Clip = $fraction } | ConvertTo-Json | Set-Content (Join-Path $Data 'progress.json') -Encoding utf8
}

if (Get-Process VlcAlHulm -ErrorAction SilentlyContinue) { throw 'Close VLC الحلم first.' }
if (Test-Path $Aside) { throw "$Aside exists from an interrupted check: restore it first." }
$had = Test-Path $Data
if ($had) { Rename-Item $Data (Split-Path $Aside -Leaf) }
try {
    "1. Ask, stopped at 30 % of a 90 s clip"
    WithProgress 'Ask' 0.3
    $p = Launch $Clip; $win = $UIA::FromHandle($p.MainWindowHandle); $script:Hwnd = $p.MainWindowHandle
    try {
        Start-Sleep 1
        "  pill: $(Pill $win)  says: $(@(Find-Named $win 'Continue Watching prompt' 1 | ForEach-Object { $_.FindAll($Desc, [System.Windows.Automation.Condition]::TrueCondition) | ForEach-Object { $_.Current.Name } | Where-Object { $_ -like '*watched*' } }) -join ' ')"
        Save-Shot $win.Current.BoundingRectangle (Join-Path $Out 'c3-resume.png')
        "  Continue Watching: $(Act $win 'Continue Watching')  pill gone: $(-not (Pill $win))"
        "  now at: $(PausedAt $win)  (27 s saved)"
    }
    finally { $script:Hwnd = [IntPtr]::Zero; Quit $p }

    "2. Ask, left alone: the pill goes after 10 s"
    WithProgress 'Ask' 0.3
    $p = Launch $Clip; $win = $UIA::FromHandle($p.MainWindowHandle); $script:Hwnd = $p.MainWindowHandle
    try {
        "  pill: $(Pill $win)"; Start-Sleep 11; "  after 11 s: $(Pill $win)  played from: $(PausedAt $win)"
    }
    finally { $script:Hwnd = [IntPtr]::Zero; Quit $p }

    "3. Always, stopped at 50 %"
    WithProgress 'Always' 0.5
    $p = Launch $Clip; $win = $UIA::FromHandle($p.MainWindowHandle); $script:Hwnd = $p.MainWindowHandle
    try { "  pill: $(Pill $win)  at: $(PausedAt $win)  (45 s saved)" }
    finally { $script:Hwnd = [IntPtr]::Zero; Quit $p }

    "4. Never, stopped at 50 %"
    WithProgress 'Never' 0.5
    $p = Launch $Clip; $win = $UIA::FromHandle($p.MainWindowHandle); $script:Hwnd = $p.MainWindowHandle
    try { "  pill: $(Pill $win)  at: $(PausedAt $win)" }
    finally { $script:Hwnd = [IntPtr]::Zero; Quit $p }
}
finally {
    if (Test-Path $Data) {
        if (-not (Test-Path (Join-Path $Data $Marker))) { throw "Refusing to delete ${Data}: not this check's folder." }
        Remove-Item $Data -Recurse -Force
    }
    if ($had) { Rename-Item $Aside (Split-Path $Data -Leaf) }
}
