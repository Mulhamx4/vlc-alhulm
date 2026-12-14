#Requires -Version 7.4
# Plan 1 Y3 (rebuilt 2026-12-14, the first copy was lost): a file with chapters (0 / 30 / 60 s: Opening, Middle part,
# The end) cuts the seek bar into one piece per chapter, and the hover bubble names the chapter above the picture and
# time; a file without chapters has one piece and no chapter name. The MKV is made from n3-90s.mp4 with ffmpeg.
# The bubble's time is read through UI Automation; the chapter name and the bar's pieces are in the saved pictures.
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
$Plain = Join-Path $PSScriptRoot 'n3-90s.mp4'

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

$Boards = Join-Path $Data 'storyboards'
function MoveTo([int]$x, [int]$y) {
    $v = [System.Windows.Forms.SystemInformation]::VirtualScreen
    $nx = [int][Math]::Round(($x - $v.Left) * 65535.0 / ($v.Width - 1)); $ny = [int][Math]::Round(($y - $v.Top) * 65535.0 / ($v.Height - 1))
    [W]::mouse_event(0x0001 -bor 0x8000 -bor 0x4000, $nx, $ny, 0, [UIntPtr]::Zero)   # move, absolute, whole desktop
}
function Hover($win, [double]$fraction, [string]$shot) {
    # The seek bar (a panel, not listed to UI Automation) sits between the two times, 8 px from each.
    # A move over the video brings hidden bars back.
    $wr = $win.Current.BoundingRectangle; MoveTo ([int]($wr.X + $wr.Width / 2)) ([int]($wr.Y + $wr.Height / 2)); Start-Sleep -Milliseconds 700
    $from = ById $win 'CurrentTime'; $to = ById $win 'Duration'
    if (-not $from -or -not $to) { return '(no times: the bars are hidden)' }
    $a = $from.Current.BoundingRectangle; $b = $to.Current.BoundingRectangle
    $left = $a.Right + 8; $width = $b.Left - 8 - $left
    $x = [int]($left + 2 + $fraction * ($width - 4)); $y = [int]($a.Y + $a.Height / 2)
    if (-not (OursAt $x $y)) { return '(the seek bar is not on top)' }
    # A real move (mouse_event), not SetCursorPos: WinUI gets no pointer events from SetCursorPos alone.
    MoveTo ($x - 30) $y; Start-Sleep -Milliseconds 150
    MoveTo ($x - 10) $y; Start-Sleep -Milliseconds 150
    MoveTo $x $y; Start-Sleep -Milliseconds 800
    Save-Shot ([System.Windows.Rect]::new($x - 160, $y - 190, 320, 200)) (Join-Path $Out $shot)
    # The bubble is a popup: UI Automation lists it beside the window, so look in every window of the app. Its
    # chapter line is not listed (the pictures show it); its time is, a moment after it opens.
    $mine = [System.Windows.Automation.PropertyCondition]::new($UIA::ProcessIdProperty, $script:AppPid)
    $want = [TimeSpan]::FromSeconds([Math]::Floor($fraction * 90)).ToString('hh\:mm\:ss')
    for ($try = 0; $try -lt 6; $try++) {
        $texts = @($UIA::RootElement.FindAll([System.Windows.Automation.TreeScope]::Children, $mine) | ForEach-Object {
            @($_.FindAll($Desc, [System.Windows.Automation.Condition]::TrueCondition)) } |
            Where-Object { -not $_.Current.IsOffscreen } | ForEach-Object { $_.Current.Name } | Select-Object -Unique)
        if ($texts -contains $want) { break }
        Start-Sleep -Milliseconds 400
    }
    $times = @($texts | Where-Object { $_ -match '^\d\d:\d\d:\d\d$' }) -join ' '
    "hovered at $([Math]::Round($fraction * 100)) %: bubble reads $want $($texts -contains $want)  (times on screen: $times; $shot)"
}

$Root = Join-Path $PSScriptRoot 'y3'
if (Test-Path $Root) { Remove-Item $Root -Recurse -Force }
New-Item -ItemType Directory $Root | Out-Null
$Chapters = Join-Path $Root 'chapters.mkv'
$meta = Join-Path $Root 'chapters.txt'
@(';FFMETADATA1',
  '[CHAPTER]', 'TIMEBASE=1/1000', 'START=0', 'END=30000', 'title=Opening',
  '[CHAPTER]', 'TIMEBASE=1/1000', 'START=30000', 'END=60000', 'title=Middle part',
  '[CHAPTER]', 'TIMEBASE=1/1000', 'START=60000', 'END=90000', 'title=The end') | Set-Content $meta -Encoding ascii
$ffmpeg = (Get-Command ffmpeg -ErrorAction SilentlyContinue).Source
if (-not $ffmpeg) { $ffmpeg = 'C:\Program Files (x86)\Nickvision Parabolic\Release\ffmpeg.exe' }
& $ffmpeg -v error -y -i $Plain -i $meta -map 0 -map_metadata 1 -map_chapters 1 -c copy $Chapters
"made chapters.mkv: $(Test-Path $Chapters)"

function Bar($win, [string]$shot) {
    $from = ById $win 'CurrentTime'; $to = ById $win 'Duration'
    if (-not $from -or -not $to) { return '(no times)' }
    $a = $from.Current.BoundingRectangle; $b = $to.Current.BoundingRectangle
    Save-Shot ([System.Windows.Rect]::new($a.Right + 8, $a.Y - 6, $b.Left - 16 - $a.Right, $a.Height + 12)) (Join-Path $Out $shot)
    "bar ($shot)"
}

if (Get-Process VlcAlHulm -ErrorAction SilentlyContinue) { throw 'Close VLC الحلم first.' }
if (Test-Path $Aside) { throw "$Aside exists from an interrupted check: restore it first." }
$had = Test-Path $Data
if ($had) { Rename-Item $Data (Split-Path $Aside -Leaf) }
try {
    Fresh @{}
    foreach ($case in @(@{ Name = 'chapters'; File = $Chapters }, @{ Name = 'plain'; File = $Plain })) {
        "$($case.Name):"
        $p = Launch $case.File; $win = $UIA::FromHandle($p.MainWindowHandle); $script:Hwnd = $p.MainWindowHandle; $script:AppPid = $p.Id
        try {
            Start-Sleep 7   # chapters may be listed a little after the file opens
            [W]::SetForegroundWindow($p.MainWindowHandle) | Out-Null; Start-Sleep 1
            Press @(0x20); Start-Sleep 1   # paused: the bars stay
            MoveTo 5 5; Start-Sleep 1      # pointer off the bar: at rest
            "  $(Bar $win "y3-bar-$($case.Name).png")"
            "  $(Hover $win 0.5 "y3-hover-50-$($case.Name).png")"
            "  $(Hover $win 0.8 "y3-hover-80-$($case.Name).png")"
        }
        finally { $script:Hwnd = [IntPtr]::Zero; Quit $p }
    }
}
finally {
    if (Test-Path $Data) {
        if (-not (Test-Path (Join-Path $Data $Marker))) { throw "Refusing to delete ${Data}: not this check's folder." }
        Remove-Item $Data -Recurse -Force
    }
    if ($had) { Rename-Item $Aside (Split-Path $Data -Leaf) }
}
