#Requires -Version 7.4
# Plan 1 note 17: the app's own file browser - add a folder to the library, open a file, export a playlist in save mode (and its Replace warning) - and Windows' dialog once "Choose files with" says so.
param([string]$Exe = (Join-Path $PSScriptRoot '..\..\windows\src\VlcAlHulm\bin\x64\Debug\net10.0-windows10.0.19041.0\VlcAlHulm.exe'),
      [string]$Out = $PSScriptRoot)
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName UIAutomationClient, UIAutomationTypes, System.Drawing, System.Windows.Forms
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
$Names = 'Menu', 'Audio tracks', 'Subtitles', 'Playback settings', 'Queue'
$ar = Get-Content (Join-Path $PSScriptRoot '..\..\windows\src\VlcAlHulm\Assets\strings.ar.json') -Raw | ConvertFrom-Json -AsHashtable

function Find-Named($win, [string]$name, [int]$wait = 15) {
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

function Press([int[]]$keys) { foreach ($k in $keys) { [W]::keybd_event([byte]$k, 0, 0, [UIntPtr]::Zero) }; [array]::Reverse($keys); foreach ($k in $keys) { [W]::keybd_event([byte]$k, 0, 2, [UIntPtr]::Zero) }; Start-Sleep -Milliseconds 700 }
function Seconds($win) {
    $t = @($win.FindAll($Desc, [System.Windows.Automation.Condition]::TrueCondition) | ForEach-Object { $_.Current.Name } | Where-Object { $_ -match '^\d\d:\d\d:\d\d$' })
    if (-not $t) { return -1 }
    $p = $t[0].Split(':'); [int]$p[0] * 3600 + [int]$p[1] * 60 + [int]$p[2]
}
function Visible($win, $name) { @(Find-Named $win $name 1 | Where-Object { -not $_.Current.IsOffscreen }).Count }

function Launch([string]$arg) {
    $p = if ($arg) { Start-Process $Exe -ArgumentList "`"$arg`"" -PassThru } else { Start-Process $Exe -PassThru }
    $sw = [Diagnostics.Stopwatch]::StartNew()
    while ($p.MainWindowHandle -eq 0 -and $sw.Elapsed.TotalSeconds -lt 30) { Start-Sleep -Milliseconds 200; $p.Refresh() }
    Start-Sleep -Seconds 3
    [W]::keybd_event(0x12, 0, 0, [UIntPtr]::Zero); [W]::keybd_event(0x12, 0, 2, [UIntPtr]::Zero); [W]::SetForegroundWindow($p.MainWindowHandle) | Out-Null; Start-Sleep -Milliseconds 500
    $p
}
function Quit($p) { if (-not $p.HasExited) { $p.CloseMainWindow() | Out-Null; if (-not $p.WaitForExit(8000)) { $p.Kill() } }; Start-Sleep 2 }
function Crop($rect, [string]$name, [int]$pad = 6) {
    $r = [System.Windows.Rect]::new($rect.X - $pad, $rect.Y - $pad, $rect.Width + 2 * $pad, $rect.Height + 2 * $pad)
    Save-Shot $r (Join-Path $Out "m1-$name.png")
}
function ButtonLike($win, [string]$text) {
    @($win.FindAll($Desc, [System.Windows.Automation.Condition]::TrueCondition) | Where-Object { $_.Current.ControlType.ProgrammaticName -eq 'ControlType.Button' -and ($_.Current.Name -like "$text*" -or $_.Current.HelpText -like "$text*") -and -not $_.Current.IsOffscreen }) | Select-Object -First 1
}
function Bubble($win) { @($win.FindAll($Desc, [System.Windows.Automation.Condition]::TrueCondition) | ForEach-Object { $_.Current.Name } | Where-Object { $_ -match '^\d+ %$' }) -join ',' }

function Launch([string]$arg) {
    $p = if ($arg) { Start-Process $Exe -ArgumentList "`"$arg`"" -PassThru } else { Start-Process $Exe -PassThru }
    $sw = [Diagnostics.Stopwatch]::StartNew()
    while ($p.MainWindowHandle -eq 0 -and $sw.Elapsed.TotalSeconds -lt 30) { Start-Sleep -Milliseconds 200; $p.Refresh() }
    Start-Sleep -Seconds 3
    [W]::keybd_event(0x12, 0, 0, [UIntPtr]::Zero); [W]::keybd_event(0x12, 0, 2, [UIntPtr]::Zero); [W]::SetForegroundWindow($p.MainWindowHandle) | Out-Null; Start-Sleep -Milliseconds 500
    $p
}
function Quit($p) { if (-not $p.HasExited) { $p.CloseMainWindow() | Out-Null; if (-not $p.WaitForExit(8000)) { $p.Kill() } }; Start-Sleep 2 }
function Crop($rect, [string]$name, [int]$pad = 6) {
    $r = [System.Windows.Rect]::new($rect.X - $pad, $rect.Y - $pad, $rect.Width + 2 * $pad, $rect.Height + 2 * $pad)
    Save-Shot $r (Join-Path $Out "m1-$name.png")
}
function ButtonLike($win, [string]$text) {
    @($win.FindAll($Desc, [System.Windows.Automation.Condition]::TrueCondition) | Where-Object { $_.Current.ControlType.ProgrammaticName -eq 'ControlType.Button' -and ($_.Current.Name -like "$text*" -or $_.Current.HelpText -like "$text*") -and -not $_.Current.IsOffscreen }) | Select-Object -First 1
}
function Bubble($win) { @($win.FindAll($Desc, [System.Windows.Automation.Condition]::TrueCondition) | ForEach-Object { $_.Current.Name } | Where-Object { $_ -match '^\d+ %$' }) -join ',' }

function Click([int]$x, [int]$y) { [W]::SetCursorPos($x - 3, $y) | Out-Null; [W]::mouse_event(1, 3, 0, 0, [UIntPtr]::Zero); Start-Sleep -Milliseconds 80; [W]::mouse_event(2, 0, 0, 0, [UIntPtr]::Zero); [W]::mouse_event(4, 0, 0, 0, [UIntPtr]::Zero); Start-Sleep -Milliseconds 900 }
function Away([int]$x, [int]$y) { [W]::SetCursorPos($x - 10, $y) | Out-Null; 1..10 | ForEach-Object { [W]::mouse_event(1, 1, 0, 0, [UIntPtr]::Zero); Start-Sleep -Milliseconds 10 }; Start-Sleep -Milliseconds 900 }
function Lit($rect) {
    $bmp = [System.Drawing.Bitmap]::new([int]$rect.Width, [int]$rect.Height)
    $g = [System.Drawing.Graphics]::FromImage($bmp); $g.CopyFromScreen([int]$rect.X, [int]$rect.Y, 0, 0, $bmp.Size)
    $sum = 0; for ($x = 0; $x -lt $bmp.Width; $x++) { for ($y = 0; $y -lt $bmp.Height; $y++) { $c = $bmp.GetPixel($x, $y); $sum += $c.R + $c.G + $c.B } }
    $g.Dispose(); $bmp.Dispose(); [math]::Round($sum / ($rect.Width * $rect.Height * 3), 1)
}

function Invoke-Named($win, [string]$name) {
    $all = @(Find-Named $win $name 5 | Where-Object { -not $_.Current.IsOffscreen })
    foreach ($x in $all) { $pat = $null; if ($x.TryGetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern, [ref]$pat)) { $pat.Invoke(); return $true } }
    foreach ($x in $all) { $pat = $null; if ($x.TryGetCurrentPattern([System.Windows.Automation.SelectionItemPattern]::Pattern, [ref]$pat)) { $pat.Select(); return $true } }
    "  (nothing invokable named '$name': $(($all | ForEach-Object { $_.Current.ControlType.ProgrammaticName }) -join ', '))"; return $false
}
function Frame($win, [string]$name) {
    $wr = $win.Current.BoundingRectangle
    # The video's left part (the panel covers the right).
    $r = [System.Windows.Rect]::new($wr.X + 80, $wr.Y + 140, 900, 500)
    Save-Shot $r (Join-Path $Out "m1-flip-$name.png")
    Save-Shot $wr (Join-Path $Out "m1-flipwin-$name.png")
}



function Down-Up { [W]::mouse_event(2, 0, 0, 0, [UIntPtr]::Zero); [W]::mouse_event(4, 0, 0, 0, [UIntPtr]::Zero) }
function At([int]$x, [int]$y) { [W]::SetCursorPos($x - 3, $y) | Out-Null; [W]::mouse_event(1, 3, 0, 0, [UIntPtr]::Zero); Start-Sleep -Milliseconds 80 }
function Double([int]$x, [int]$y) { At $x $y; Down-Up; Start-Sleep -Milliseconds 90; Down-Up; Start-Sleep -Milliseconds 900 }
function Shown($win, [string]$name) { @(Find-Named $win $name 1 | Where-Object { -not $_.Current.IsOffscreen }).Count -gt 0 }
function Speed($win) {
    foreach ($e in @(Find-Named $win 'Speed' 2)) { $pat = $null; if ($e.TryGetCurrentPattern([System.Windows.Automation.ValuePattern]::Pattern, [ref]$pat)) { return $pat.Current.Value } }
    '(no Speed box)'
}
function Rect($win, [string]$name) { (@(Find-Named $win $name 5 | Where-Object { -not $_.Current.IsOffscreen -and $_.Current.ControlType.ProgrammaticName -ne 'ControlType.Text' }) | Select-Object -First 1).Current.BoundingRectangle }
function Fresh([hashtable]$extra) {
    if (Test-Path $Data) { if (-not (Test-Path (Join-Path $Data $Marker))) { throw "Refusing to delete ${Data}: not this check's folder." }; Remove-Item $Data -Recurse -Force }
    New-Item -ItemType Directory $Data | Out-Null
    New-Item -ItemType File (Join-Path $Data $Marker) | Out-Null
    $settings = [ordered]@{ 'onboarding/done' = $true }
    foreach ($k in $extra.Keys) { $settings[$k] = $extra[$k] }
    $settings | ConvertTo-Json | Set-Content (Join-Path $Data 'settings.json') -Encoding utf8
}
function Saved([string]$id) { $j = Get-Content (Join-Path $Data 'settings.json') -Raw | ConvertFrom-Json -AsHashtable; if ($j.ContainsKey($id)) { $j[$id] } else { '(unset)' } }



# Guards: only type when the player is the front window, only click where the player is on top, so nothing
# reaches another app that happens to be in front.
$script:Hwnd = [IntPtr]::Zero
function Ours { $script:Hwnd -ne [IntPtr]::Zero -and [W]::GetForegroundWindow() -eq $script:Hwnd }
function OursAt([int]$x, [int]$y) { $pt = [W+P]::new(); $pt.X = $x; $pt.Y = $y; [W]::GetAncestor([W]::WindowFromPoint($pt), 2) -eq $script:Hwnd }
function Press([int[]]$keys) {
    if (-not (Ours)) { Write-Host "  (keys skipped: the player is not the front window)"; return }
    foreach ($k in $keys) { [W]::keybd_event([byte]$k, 0, 0, [UIntPtr]::Zero) }; [array]::Reverse($keys); foreach ($k in $keys) { [W]::keybd_event([byte]$k, 0, 2, [UIntPtr]::Zero) }; Start-Sleep -Milliseconds 700
}
function Click([int]$x, [int]$y) {
    if (-not (OursAt $x $y)) { Write-Host "  (click skipped at ${x},${y} - another window is on top)"; return }
    [W]::SetCursorPos($x - 3, $y) | Out-Null; [W]::mouse_event(1, 3, 0, 0, [UIntPtr]::Zero); Start-Sleep -Milliseconds 80; [W]::mouse_event(2, 0, 0, 0, [UIntPtr]::Zero); [W]::mouse_event(4, 0, 0, 0, [UIntPtr]::Zero); Start-Sleep -Milliseconds 900
}

function Centre($win, [string]$name, [string]$type = '') {
    $e = @(Find-Named $win $name 3 | Where-Object { -not $_.Current.IsOffscreen -and (-not $type -or $_.Current.ControlType.ProgrammaticName -eq $type) }) | Select-Object -First 1
    if (-not $e) { return $null }
    $r = $e.Current.BoundingRectangle; [System.Drawing.Point]::new([int]($r.X + $r.Width / 2), [int]($r.Y + $r.Height / 2))
}
function MoveTo([int]$x, [int]$y) {
    # A real pointer move, as a mouse sends it: absolute over the whole desktop, 0..65535.
    $v = [System.Windows.Forms.SystemInformation]::VirtualScreen
    $nx = [int][Math]::Round(($x - $v.X) * 65535.0 / ($v.Width - 1)); $ny = [int][Math]::Round(($y - $v.Y) * 65535.0 / ($v.Height - 1))
    [W]::mouse_event(0x8001 -bor 0x4000, $nx, $ny, 0, [UIntPtr]::Zero)
}
function Drag([System.Drawing.Point]$from, [System.Drawing.Point]$to) {
    if (-not (OursAt $from.X $from.Y) -or -not (OursAt $to.X $to.Y)) { Write-Host '  (drag skipped: another window is on top)'; return }
    MoveTo $from.X $from.Y; Start-Sleep -Milliseconds 300
    [W]::mouse_event(2, 0, 0, 0, [UIntPtr]::Zero); Start-Sleep -Milliseconds 300
    for ($i = 1; $i -le 6; $i++) { MoveTo ($from.X + 2 * $i) ($from.Y + 2 * $i); Start-Sleep -Milliseconds 40 }  # past the drag threshold
    $steps = 40
    for ($i = 1; $i -le $steps; $i++) {
        MoveTo ([int]($from.X + 12 + ($to.X - $from.X - 12) * $i / $steps)) ([int]($from.Y + 12 + ($to.Y - $from.Y - 12) * $i / $steps)); Start-Sleep -Milliseconds 30
    }
    Start-Sleep -Milliseconds 500
    if ($script:MidShot) { Save-Shot $script:MidRect $script:MidShot; $script:MidShot = $null }
    [W]::mouse_event(4, 0, 0, 0, [UIntPtr]::Zero); Start-Sleep -Milliseconds 1000
}
function All($win) {
    for ($try = 0; $try -lt 5; $try++) {
        try { return @($win.FindAll($Desc, [System.Windows.Automation.Condition]::TrueCondition)) } catch { Start-Sleep -Milliseconds 400 }
    }
    throw 'UI Automation kept failing: is the player still running?'
}
function SetText($win, [string]$name, [string]$text) {
    $e = @(Find-Named $win $name 3 | Where-Object { $_.Current.ControlType.ProgrammaticName -eq 'ControlType.Edit' }) | Select-Object -First 1
    $pat = $null; if ($e -and $e.TryGetCurrentPattern([System.Windows.Automation.ValuePattern]::Pattern, [ref]$pat)) { $pat.SetValue($text); Start-Sleep -Milliseconds 600; return $true }
    $false
}
function Tiles($win) { @((All $win) | Where-Object { $_.Current.ControlType.ProgrammaticName -eq 'ControlType.Button' -and $_.Current.Name -in 'Stop', 'Repeat', 'Zoom', 'Spacer' -and -not $_.Current.IsOffscreen } | ForEach-Object { $_.Current.Name }) -join ',' }
function OnBar($win, [string]$label) { @((All $win) | Where-Object { $_.Current.Name -like "$label, Controls Bar *" } | ForEach-Object { $_.Current.Name }) -join ',' }
function Enabled($win, [string]$name) { $e = @(Find-Named $win $name 2 | Where-Object { $_.Current.ControlType.ProgrammaticName -eq 'ControlType.Button' }) | Select-Object -First 1; if ($e) { $e.Current.IsEnabled } else { 'none' } }
function OpenCustomize($win) { [void](Invoke-Named $win 'Menu'); Start-Sleep 1; [void](Invoke-Named $win 'Customize Player'); Start-Sleep 2 }
function DragStopBetweenPlayAndNext($win) {
    $stop = Centre $win 'Stop' 'ControlType.Button'
    $play = Centre $win 'Play / Pause, Controls Bar 2'
    $next = Centre $win 'Next, Controls Bar 3'
    if ($stop -and $play -and $next) { Drag $stop ([System.Drawing.Point]::new([int](($play.X + $next.X) / 2), $play.Y)) } else { '  (drag points missing)' }
}
function Times($win) { @((All $win) | ForEach-Object { $_.Current.Name } | Where-Object { $_ -match '^-?\d\d:\d\d:\d\d$' }) -join ' ' }


$root = Join-Path $PSScriptRoot 'n17'
$src = Join-Path $root 'src'; $lib = Join-Path $root 'lib'
if (Test-Path $root) { Remove-Item $root -Recurse -Force }
New-Item -ItemType Directory $src, $lib, (Join-Path $src 'Inner') | Out-Null
foreach ($n in 'Clip one', 'Clip two') { Copy-Item (Join-Path $PSScriptRoot 'n3-90s.mp4') (Join-Path $src "$n.mp4") }
Set-Content (Join-Path $src 'notes.txt') 'not media'

function ById($win, [string]$id) { $win.FindFirst($Desc, [System.Windows.Automation.PropertyCondition]::new([System.Windows.Automation.AutomationElement]::AutomationIdProperty, $id)) }
function InvokeEl($el) { if ($el) { $el.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke(); Start-Sleep -Milliseconds 900; $true } else { $false } }
function Status($win, [string]$name) { $e = @(Find-Named $win $name 2 | Where-Object { $_.Current.ControlType -eq [System.Windows.Automation.ControlType]::Button }) | Select-Object -Last 1; if ($e) { "$($e.Current.ItemStatus)" } else { 'none' } }
function Has($win, [string]$name) { @(Find-Named $win $name 2).Count -gt 0 }
# The drive this check's folder is on, by the place's name: "Label (V:)" or "V:".
function Drive($win) {
    $letter = (Split-Path $root -Qualifier)
    $place = @(All $win | Where-Object { $_.Current.ControlType -eq [System.Windows.Automation.ControlType]::Button -and ($_.Current.Name -ceq $letter -or $_.Current.Name -like "*($letter)") }) | Select-Object -First 1
    "drive place '$($place.Current.Name)': $(InvokeEl $place)"
}
# The dialog comes after the library in the tree: of two rows with one name, the last is the dialog's.
function Act($el, [string]$name) {
    $last = @(Find-Named $el $name 5 | Where-Object {
        $x = $null; -not $_.Current.IsOffscreen -and ($_.TryGetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern, [ref]$x) -or $_.TryGetCurrentPattern([System.Windows.Automation.SelectionItemPattern]::Pattern, [ref]$x)) }) | Select-Object -Last 1
    if (-not $last) { return "(nothing named '$name')" }
    $pat = $null
    $r = if ($last.TryGetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern, [ref]$pat)) { try { $pat.Invoke(); $true } catch { 'invoked (it went away)' } }
         elseif ($last.TryGetCurrentPattern([System.Windows.Automation.SelectionItemPattern]::Pattern, [ref]$pat)) { try { $pat.Select(); $true } catch { 'selected (it went away)' } }
         else { "(not invokable: '$name' $($last.Current.ControlType.ProgrammaticName))" }
    Start-Sleep -Milliseconds 1200; $r
}
function Dlg($win) { $win }
function Walk($win, [string[]]$names) { foreach ($n in $names) { "  open '$n': $(Act $win $n)"; Start-Sleep -Milliseconds 600 } }
function Title($p) { $p.Refresh(); $p.MainWindowTitle }

if (Get-Process VlcAlHulm -ErrorAction SilentlyContinue) { throw 'Close VLC الحلم first.' }
if (Test-Path $Aside) { throw "$Aside exists from an interrupted check: restore it first." }
$had = Test-Path $Data
if ($had) { Rename-Item $Data (Split-Path $Aside -Leaf) }
try {
    Fresh @{ 'library/video-folder' = $lib; 'library/view' = 'List View' }
    ConvertTo-Json -InputObject @(@{ Name = 'Trip'; Thumbnail = $null; Items = @((Join-Path $src 'Clip one.mp4')); Created = '2026-12-14T10:00:00Z' }) |
        Set-Content (Join-Path $Data 'playlists.json') -Encoding utf8
    $p = Launch ''
    $win = $UIA::FromHandle($p.MainWindowHandle); $script:Hwnd = $p.MainWindowHandle
    try {
        Start-Sleep 2
        # 1. Add Folder through the browser copies the folder into the library.
        "more: $(InvokeEl (ById $win 'LibraryMoreButton'))"
        "add folder: $(Act $win 'Add Folder')"; Start-Sleep 1
        "title 'Add Folder' shown: $(Has $win 'Add Folder')  places Videos: $(Has $win 'Videos')  Downloads: $(Has $win 'Downloads')"
        Drive $win
        Walk (Dlg $win) @((Split-Path $root -NoQualifier).Trim('\').Split('\') + 'src')
        "folder mode hides files: $(-not (Has $win 'Clip one.mp4'))  shows Inner: $(Has (Dlg $win) 'Inner')"
        Save-Shot $win.Current.BoundingRectangle (Join-Path $Out 'n17-folder.png')
        "choose: $(Act (Dlg $win) 'Choose this folder')"; Start-Sleep 3
        "copied: $((Get-ChildItem (Join-Path $lib 'src') -ErrorAction SilentlyContinue | ForEach-Object Name) -join ', ')"

        # 2. Ctrl+O opens a file through the browser and plays it.
        Press @(0x11, 0x4F); Start-Sleep 1
        "open file shown: $(Has $win 'Open File')"
        Walk (Dlg $win) @('src')
        "media filter: Clip one $(Has (Dlg $win) 'Clip one.mp4'), notes.txt $(Has (Dlg $win) 'notes.txt')"
        "all files: $(Act (Dlg $win) 'Show: All files')"; "  notes.txt now: $(Has (Dlg $win) 'notes.txt')"
        "media again: $(Act (Dlg $win) 'Show: Media')"
        "pick Clip two: $(Act (Dlg $win) 'Clip two.mp4')  status '$(Status (Dlg $win) 'Clip two.mp4')'"
        Save-Shot $win.Current.BoundingRectangle (Join-Path $Out 'n17-open.png')
        "open: $(Act (Dlg $win) 'Open')"; Start-Sleep 3
        "playing: '$(Title $p)'"

        # 3. Export a playlist in save mode writes the file; the same name again says Replace.
        "playing (title bar text): $(@(All $win | Where-Object { $_.Current.Name -ceq 'Clip two.mp4' -and $_.Current.ControlType -eq [System.Windows.Automation.ControlType]::Text }).Count -gt 0)"
        "back to the library: $(InvokeEl (ById $win 'LocationButton'))"; Start-Sleep 1
        "playlists: $(Act $win 'Playlists')"; Start-Sleep 1
        "open Trip: $(Act $win 'Trip')"; Start-Sleep 1
        "more: $(InvokeEl (ById $win 'LibraryMoreButton'))"
        "export: $(Act $win 'Export Playlist')"; Start-Sleep 1
        Drive $win
        Walk (Dlg $win) @((Split-Path $root -NoQualifier).Trim('\').Split('\'))
        $name = @(Find-Named (Dlg $win) 'File name' 2) | Select-Object -First 1
        "file name field: '$(if ($name) { $name.GetCurrentPattern([System.Windows.Automation.ValuePattern]::Pattern).Current.Value })'"
        Save-Shot $win.Current.BoundingRectangle (Join-Path $Out 'n17-save.png')
        "save: $(Act (Dlg $win) 'Save')"; Start-Sleep 2
        $written = Join-Path $root 'Trip.m3u8'
        "written: $(Test-Path $written)  lines: $(if (Test-Path $written) { (Get-Content $written) -join ' / ' })"
        "more: $(InvokeEl (ById $win 'LibraryMoreButton'))"
        "export again: $(Act $win 'Export Playlist')"; Start-Sleep 1
        "starts where it saved: $(Has (Dlg $win) 'Trip.m3u8')  action reads Replace: $(Has (Dlg $win) 'Replace')  warning: $(Has $win 'A file with this name is already here. Saving replaces it.')"
        Save-Shot $win.Current.BoundingRectangle (Join-Path $Out 'n17-replace.png')
        Press @(0x1B)
    }
    finally { $script:Hwnd = [IntPtr]::Zero; Quit $p }

    # 4. With "System dialog" chosen, Ctrl+O opens Windows' own dialog.
    Fresh @{ 'library/video-folder' = $lib; 'interface/choose-files-with' = 'System dialog' }
    $p = Launch ''
    $win = $UIA::FromHandle($p.MainWindowHandle); $script:Hwnd = $p.MainWindowHandle
    try {
        Start-Sleep 2
        Press @(0x11, 0x4F); Start-Sleep 5
        $mine = [System.Windows.Automation.PropertyCondition]::new([System.Windows.Automation.AutomationElement]::ProcessIdProperty, $p.Id)
        $tops = @($UIA::RootElement.FindAll([System.Windows.Automation.TreeScope]::Children, $mine))
        "windows of the app: $(($tops | ForEach-Object { "'$($_.Current.Name)' [$($_.Current.ClassName)]" }) -join ', ')"
        $sys = @($tops | ForEach-Object { $_; @($_.FindAll([System.Windows.Automation.TreeScope]::Children, [System.Windows.Automation.Condition]::TrueCondition)) } |
            Where-Object { $_.Current.ClassName -eq '#32770' }) | Select-Object -First 1
        "windows dialog: $(if ($sys) { "'$($sys.Current.Name)'" } else { 'none' })  app browser: $(Has $win 'Open File')"
        if ($sys) { $sys.GetCurrentPattern([System.Windows.Automation.WindowPattern]::Pattern).Close(); Start-Sleep 1 }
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
