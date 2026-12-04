#Requires -Version 7.4
<#
.SYNOPSIS
    W0 performance baseline for VLC الحلم (docs/plans/06-windows-optimization.md, section 3).

.DESCRIPTION
    Measures a published Release build (out\x64\VlcAlHulm.exe by default):
      - start-up: process start -> first frame, with an empty library (median of -Runs launches)
        and with a 1000-file folder (the app opens on Videos, so it lists the folder at start-up)
      - "Open with" a file: process start -> first video output; libvlc start-up time
      - a click on a library row -> first video output, split at libvlc start and media open
      - memory (working set / private bytes): empty library, a 1000-file folder, 1080p H.264, 4K HEVC
      - CPU and the GPU "VideoDecode" engine while 1080p and 4K play
      - thumbnails of the rows on screen for 500 videos Windows has never made thumbnails for,
        then the same folder in a new launch (waits up to 30 s each)
      - the worst UI frame after each of 20 scroll-bar jumps through the 1000-file folder
        (frame intervals measured in the app: UI Automation cannot scroll continuously, and
        PresentMon is not installed)
      - published folder size
    The app writes timing marks (Perf.cs) to the file named by VLCALHULM_PERF_LOG.

    The app's data folder %LocalAppData%\VlcAlHulm is moved aside for the run and put back at the
    end, so every launch starts from the same clean state and your library, settings and history are
    not touched. If a run is interrupted, the next run puts the folder back first.

    Needs: the app closed, and ffmpeg on PATH the first time (it makes the test media in -WorkDir).
    Cold start (first launch after a reboot) is only measured if you run this right after a restart:
    "first launch" in the output is then the cold number.

.EXAMPLE
    dotnet publish windows\src\VlcAlHulm\VlcAlHulm.csproj -c Release -p:Platform=x64 -o out\x64
    pwsh tools\perf.ps1 -Json out\perf.json
#>
param(
    [string]$Exe = (Join-Path $PSScriptRoot '..\out\x64\VlcAlHulm.exe'),
    # Not under AppData: Windows makes no thumbnails for files there (WTS_E_FAILEDEXTRACTION).
    [string]$WorkDir = (Join-Path $env:USERPROFILE 'VlcAlHulm-perf'),
    [int]$Runs = 5,
    [string]$Json
)

$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName UIAutomationClient, UIAutomationTypes
$UIA = [System.Windows.Automation.AutomationElement]
$Descendants = [System.Windows.Automation.TreeScope]::Descendants
$Data = Join-Path $env:LOCALAPPDATA 'VlcAlHulm'
$Aside = "$Data.perf-aside"
$Marker = 'perf-run' # marks a data folder this script made, so it is the only kind it ever deletes

$Exe = (Resolve-Path $Exe -ErrorAction SilentlyContinue)?.Path
if (-not $Exe) { throw 'No build at out\x64\VlcAlHulm.exe. Publish first (see this script''s help).' }
if (Get-Process VlcAlHulm -ErrorAction SilentlyContinue) { throw 'Close VLC الحلم first: each measurement starts it fresh.' }
New-Item -ItemType Directory -Force $WorkDir | Out-Null

# ───────────────────────────── test media ─────────────────────────────

$Media = Join-Path $WorkDir 'media'
New-Item -ItemType Directory -Force $Media | Out-Null
$ffmpeg = (Get-Command ffmpeg -ErrorAction SilentlyContinue)?.Source

function New-Clip([string]$Name, [string[]]$Arguments) {
    $path = Join-Path $Media $Name
    if (-not (Test-Path $path)) {
        if (-not $ffmpeg) { throw 'ffmpeg is needed once, to make the test media: put it on PATH.' }
        Write-Host "making $Name"
        & $ffmpeg -hide_banner -loglevel error -y @Arguments $path
        if ($LASTEXITCODE) { throw "ffmpeg could not make $Name" }
    }
    $path
}

$tone = @('-f', 'lavfi', '-i', 'sine=frequency=440:sample_rate=48000', '-c:a', 'aac', '-shortest')
$clip1080 = New-Clip 'h264-1080p30.mp4' (@('-f', 'lavfi', '-i', 'testsrc2=size=1920x1080:rate=30') + $tone +
    @('-t', '30', '-c:v', 'libx264', '-preset', 'veryfast', '-b:v', '8M', '-pix_fmt', 'yuv420p'))
$clip4k = New-Clip 'hevc-2160p30.mp4' (@('-f', 'lavfi', '-i', 'testsrc2=size=3840x2160:rate=30') + $tone +
    @('-t', '30', '-c:v', 'libx265', '-preset', 'ultrafast', '-x265-params', 'log-level=error', '-b:v', '20M',
      '-pix_fmt', 'yuv420p', '-tag:v', 'hvc1'))
$tiny = New-Clip 'tiny-180p.mp4' @('-f', 'lavfi', '-i', 'testsrc2=size=320x180:rate=30', '-t', '2',
    '-c:v', 'libx264', '-preset', 'veryfast', '-pix_fmt', 'yuv420p')

function New-Folder([string]$Path, [int]$Count) {
    if (@(Get-ChildItem $Path -Filter *.mp4 -ErrorAction SilentlyContinue).Count -eq $Count) { return }
    if (Test-Path $Path) { Remove-Item $Path -Recurse -Force }
    New-Item -ItemType Directory $Path | Out-Null
    1..$Count | ForEach-Object { Copy-Item $tiny (Join-Path $Path ('clip{0:D4}.mp4' -f $_)) }
}

$Empty = Join-Path $WorkDir 'empty'
New-Item -ItemType Directory -Force $Empty | Out-Null
$Lib = Join-Path $WorkDir 'lib1000'
New-Folder $Lib 1000

# Windows makes a video's thumbnail the first time anything asks for it. The 1000-file folder stands
# for a library already seen, so ask Windows for its thumbnails once, the way Explorer does.
Add-Type -TypeDefinition @'
using System; using System.Runtime.InteropServices;
public static class ShellThumbnail {
    [ComImport, Guid("bcc18b79-ba16-442f-80c4-8a59c30c463b"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IShellItemImageFactory { [PreserveSig] int GetImage(Size size, int flags, out IntPtr bitmap); }
    [StructLayout(LayoutKind.Sequential)] struct Size { public int X, Y; }
    [DllImport("shell32.dll", CharSet = CharSet.Unicode, PreserveSig = false)]
    static extern void SHCreateItemFromParsingName(string path, IntPtr bindContext, [MarshalAs(UnmanagedType.LPStruct)] Guid iid, out IShellItemImageFactory item);
    [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr handle);
    /// <summary>True when Windows has (or now made) a picture for the file; 0x8 = thumbnail only, no icon.</summary>
    public static bool Make(string path) {
        IShellItemImageFactory item;
        SHCreateItemFromParsingName(path, IntPtr.Zero, typeof(IShellItemImageFactory).GUID, out item);
        IntPtr bitmap;
        int hr = item.GetImage(new Size { X = 64, Y = 64 }, 0x8, out bitmap);
        if (bitmap != IntPtr.Zero) DeleteObject(bitmap);
        return hr == 0;
    }
}
'@
$warm = Join-Path $WorkDir 'lib1000.thumbnails-made'
if (-not (Test-Path $warm)) {
    Write-Host 'asking Windows for the thumbnails of the 1000-file folder (once)'
    $made = @(Get-ChildItem $Lib -Filter *.mp4 | Where-Object { [ShellThumbnail]::Make($_.FullName) }).Count
    if ($made -ne 1000) { throw "Windows made $made of 1000 thumbnails." }
    New-Item -ItemType File $warm | Out-Null
}

# ───────────────────────────── the app's data folder ─────────────────────────────

function Restore-Data {
    if (-not (Test-Path $Aside)) {
        if (Test-Path (Join-Path $Data $Marker)) { Remove-Item $Data -Recurse -Force } # there was none before
        return
    }
    if (Test-Path $Data) {
        if (-not (Test-Path (Join-Path $Data $Marker))) {
            throw "$Aside holds your data from an interrupted measurement, and $Data was made after it. Keep the one you want, then run again."
        }
        Remove-Item $Data -Recurse -Force
    }
    Rename-Item $Aside (Split-Path $Data -Leaf)
}

function Set-TestData([string]$VideoFolder) {
    if (Test-Path $Data) {
        if (-not (Test-Path (Join-Path $Data $Marker))) { throw "Refusing to replace ${Data}: it is not this script's folder." }
        Remove-Item $Data -Recurse -Force
    }
    New-Item -ItemType Directory $Data | Out-Null
    New-Item -ItemType File (Join-Path $Data $Marker) | Out-Null
    [ordered]@{ 'onboarding/done' = $true; 'library/video-folder' = $VideoFolder; 'library/view' = 'List View' } |
        ConvertTo-Json | Set-Content (Join-Path $Data 'settings.json') -Encoding utf8
}

# ───────────────────────────── driving the app ─────────────────────────────

function Start-App([string]$File, [switch]$Frames) {
    $log = Join-Path $WorkDir ('marks-{0:yyyyMMdd-HHmmss-fff}.tsv' -f (Get-Date))
    $env:VLCALHULM_PERF_LOG = $log
    $env:VLCALHULM_PERF_FRAMES = $Frames ? '1' : $null
    try {
        $p = $File ? (Start-Process $Exe -ArgumentList "`"$File`"" -PassThru) : (Start-Process $Exe -PassThru)
    }
    finally {
        $env:VLCALHULM_PERF_LOG = $null
        $env:VLCALHULM_PERF_FRAMES = $null
    }
    [pscustomobject]@{ P = $p; Log = $log }
}

function Stop-App($App) {
    if (-not $App.P.HasExited) { $App.P.Kill(); $App.P.WaitForExit(10000) | Out-Null }
}

# Milliseconds since the app's process started: the same clock as its marks.
function Get-AppMs($App) { ([DateTime]::Now - $App.P.StartTime).TotalMilliseconds }

function Get-Marks($App, [string]$Name, [double]$After = -1) {
    if (-not (Test-Path $App.Log)) { return @() }
    @(Get-Content $App.Log | ForEach-Object {
        $n, $t, $v = $_ -split "`t"
        if ($n -eq $Name -and [double]$t -gt $After) { [pscustomobject]@{ Ms = [double]$t; Value = [double]$v } }
    })
}

function Wait-Mark($App, [string]$Name, [double]$After = -1, [int]$TimeoutSec = 60) {
    $sw = [Diagnostics.Stopwatch]::StartNew()
    while ($sw.Elapsed.TotalSeconds -lt $TimeoutSec) {
        $m = Get-Marks $App $Name $After | Select-Object -First 1
        if ($m) { return $m }
        if ($App.P.HasExited) { throw "The app closed while waiting for '$Name'." }
        Start-Sleep -Milliseconds 50
    }
    throw "Timed out waiting for '$Name'."
}

function Get-Memory($App) {
    $App.P.Refresh()
    [pscustomobject]@{ WorkingMB = $App.P.WorkingSet64 / 1MB; PrivateMB = $App.P.PrivateMemorySize64 / 1MB }
}

# The main window (the process can own other top-level windows, such as tooltips).
function Get-Window($App) {
    $sw = [Diagnostics.Stopwatch]::StartNew()
    while ($sw.Elapsed.TotalSeconds -lt 30) {
        $App.P.Refresh()
        if ($App.P.MainWindowHandle -ne 0) { return $UIA::FromHandle($App.P.MainWindowHandle) }
        Start-Sleep -Milliseconds 100
    }
    throw 'The app window did not appear.'
}

# Clicks the first visible, enabled element with this name; returns when (app clock) it clicked.
function Invoke-Named($App, $Window, [string]$Name) {
    $cond = [System.Windows.Automation.PropertyCondition]::new($UIA::NameProperty, $Name)
    $sw = [Diagnostics.Stopwatch]::StartNew()
    $why = 'not found'
    while ($sw.Elapsed.TotalSeconds -lt 30) {
        foreach ($e in $Window.FindAll($Descendants, $cond)) {
            $pattern = $null
            if ($e.Current.IsOffscreen -or -not $e.Current.IsEnabled) { $why = 'off screen or disabled'; continue }
            if (-not $e.TryGetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern, [ref]$pattern)) {
                $why = "a $($e.Current.ControlType.ProgrammaticName) that cannot be clicked"
                continue
            }
            $at = Get-AppMs $App
            try { $pattern.Invoke() }
            catch [System.Management.Automation.MethodInvocationException] { # e.g. the row was recycled meanwhile: look again
                $why = $_.Exception.InnerException.Message
                continue
            }
            return $at
        }
        Start-Sleep -Milliseconds 100
    }
    throw "Could not click '$Name': $why."
}

# The library list's scroller: of the vertically scrollable elements, the one showing the least of its content.
function Get-Scroller($Window) {
    $cond = [System.Windows.Automation.PropertyCondition]::new($UIA::IsScrollPatternAvailableProperty, $true)
    $Window.FindAll($Descendants, $cond) |
        ForEach-Object { $_.GetCurrentPattern([System.Windows.Automation.ScrollPattern]::Pattern) } |
        Where-Object { $_.Current.VerticallyScrollable } |
        Sort-Object { $_.Current.VerticalViewSize } | Select-Object -First 1
}

function Measure-Load($App, [int]$Seconds) {
    $App.P.Refresh()
    $cpu0 = $App.P.TotalProcessorTime
    $sw = [Diagnostics.Stopwatch]::StartNew()
    $decode = $null
    try {
        $sets = Get-Counter "\GPU Engine(pid_$($App.P.Id)_*engtype_VideoDecode)\Utilization Percentage" `
            -SampleInterval 1 -MaxSamples $Seconds -ErrorAction Stop
        $decode = ($sets | ForEach-Object { ($_.CounterSamples | Measure-Object CookedValue -Sum).Sum } |
            Measure-Object -Average).Average
    }
    catch {
        $script:Notes.Add("GPU VideoDecode counter unavailable for this process ($($_.Exception.Message.Trim())).")
        Start-Sleep -Seconds ([Math]::Max(0, $Seconds - $sw.Elapsed.TotalSeconds))
    }
    $App.P.Refresh()
    $cpu = ($App.P.TotalProcessorTime - $cpu0).TotalMilliseconds / $sw.Elapsed.TotalMilliseconds / [Environment]::ProcessorCount * 100
    [pscustomobject]@{ CpuPct = $cpu; DecodePct = $decode }
}

function Get-Percentile([double[]]$Values, [double]$P) {
    $sorted = @($Values | Sort-Object)
    $sorted[[Math]::Min($sorted.Count - 1, [int][Math]::Floor($P * ($sorted.Count - 1) + 0.5))]
}

# ───────────────────────────── measurements ─────────────────────────────

$R = [ordered]@{}
$script:Notes = [Collections.Generic.List[string]]::new()

Restore-Data # a run that was interrupted
if (Test-Path $Data) { Rename-Item $Data (Split-Path $Aside -Leaf) }
try {
    Write-Host "start-up with an empty library x$Runs"
    $starts = @()
    for ($i = 1; $i -le $Runs; $i++) {
        Set-TestData $Empty
        $app = Start-App
        try {
            $starts += (Wait-Mark $app 'first-frame').Ms
            if ($i -eq $Runs) { Start-Sleep -Seconds 3; $R.MemoryEmpty = Get-Memory $app }
        }
        finally { Stop-App $app }
    }
    $R.StartupFirstMs = $starts[0]
    $R.StartupMedianMs = Get-Percentile $starts 0.5
    $R.StartupAllMs = $starts

    # The app opens on Videos, so the library folder is listed at start-up.
    Write-Host 'start-up with the 1000-file folder, then a click on its first row'
    Set-TestData $Lib
    $app = Start-App
    try {
        $R.StartupFolderMs = (Wait-Mark $app 'first-frame').Ms
        $list = Wait-Mark $app 'list'
        $R.FolderListMs = $list.Ms - (Wait-Mark $app 'list-start').Ms
        $R.FolderItems = $list.Value
        Start-Sleep -Seconds 3
        $R.MemoryFolder = Get-Memory $app
        $w = Get-Window $app # after the first frame: early on, the main window handle can be a different window
        $clicked = Invoke-Named $app $w 'clip0001.mp4'
        $video = Wait-Mark $app 'video-out' $clicked
        $init = Wait-Mark $app 'libvlc-init'
        $R.ClickToVideoMs = $video.Ms - $clicked
        $R.ClickToEngineStartMs = $init.Ms - $init.Value - $clicked # when libvlc started being created
        $R.ClickToOpenMs = (Wait-Mark $app 'open' $clicked).Ms - $clicked
        $R.LibvlcInitMs = $init.Value
    }
    finally { Stop-App $app }

    foreach ($clip in @(@{ Key = '1080p'; Path = $clip1080 }, @{ Key = '4K'; Path = $clip4k })) {
        Write-Host "playing $($clip.Key)"
        Set-TestData $Empty
        $app = Start-App -File $clip.Path
        try {
            $video = Wait-Mark $app 'video-out'
            $open = Wait-Mark $app 'open'
            Start-Sleep -Seconds 3
            $R["Play$($clip.Key)"] = [ordered]@{
                LaunchToVideoMs = $video.Ms
                OpenToVideoMs = $video.Ms - $open.Ms
                LibvlcInitMs = (Wait-Mark $app 'libvlc-init').Value
                Load = Measure-Load $app 10
                Memory = Get-Memory $app
            }
        }
        finally { Stop-App $app }
    }

    # A folder of videos Windows has never made thumbnails for, opened at start-up; then the same
    # folder in a new launch. Waits up to 30 s for the rows on screen to get their pictures.
    $thumbs = Join-Path $WorkDir ('thumbs-{0:yyyyMMddHHmmss}' -f (Get-Date))
    New-Folder $thumbs 500
    try {
        foreach ($pass in 'New', 'Again') {
            Write-Host "thumbnails of a 500-file folder ($pass)"
            Set-TestData $thumbs
            $app = Start-App
            try {
                $null = Wait-Mark $app 'list'
                $sw = [Diagnostics.Stopwatch]::StartNew()
                $frozen = 0
                do {
                    Start-Sleep -Milliseconds 250
                    $app.P.Refresh()
                    if (-not $app.P.Responding) { $frozen += 250 }
                    $requested = @(Get-Marks $app 'thumb-start').Count
                    $done = Get-Marks $app 'thumb'
                } while ($sw.Elapsed.TotalSeconds -lt 30 -and ($requested -eq 0 -or $done.Count -lt $requested))
                $first = (Get-Marks $app 'thumb-start' | Select-Object -First 1).Ms
                $R["Thumbnails$pass"] = [ordered]@{
                    Requested = $requested
                    Finished = $done.Count
                    WithPicture = @($done | Where-Object Value -EQ 1).Count
                    AllFinishedMs = $done.Count -eq $requested ? ($done | Measure-Object Ms -Maximum).Maximum - $first : $null
                    NotRespondingMs = $frozen
                }
            }
            finally { Stop-App $app }
        }
    }
    finally { Remove-Item $thumbs -Recurse -Force }

    # Each jump of the scroll bar shows a screen of rows the list has not made yet; the frame that
    # draws them is the one that can stutter. (UI Automation is too slow for a continuous scroll.)
    Write-Host 'jumping through the 1000-file folder'
    Set-TestData $Lib
    $app = Start-App -Frames
    try {
        $null = Wait-Mark $app 'list'
        Start-Sleep -Seconds 3
        $scroller = Get-Scroller (Get-Window $app)
        if (-not $scroller) { throw 'Found no scrollable library list.' }
        $settled = Get-AppMs $app
        $jumps = @()
        for ($p = 5; $p -le 100; $p += 5) {
            $at = Get-AppMs $app
            $scroller.SetScrollPercent([System.Windows.Automation.ScrollPattern]::NoScroll, $p)
            $jumps += $at
            Start-Sleep -Milliseconds 600
        }
        $worst = @(foreach ($at in $jumps) {
            (Get-Marks $app 'frame' $at | Where-Object Ms -LE ($at + 500) | Measure-Object Value -Maximum).Maximum
        })
        $idle = @(Get-Marks $app 'frame' ($settled - 1000) | Where-Object Ms -LT $settled | ForEach-Object Value)
        $R.Scroll = [ordered]@{
            Jumps = $jumps.Count
            IdleFrameMs = Get-Percentile $idle 0.5
            WorstFrameMedianMs = Get-Percentile $worst 0.5
            WorstFrameMaxMs = ($worst | Measure-Object -Maximum).Maximum
            JumpsOver33Ms = @($worst | Where-Object { $_ -gt 33.4 }).Count
        }
    }
    finally { Stop-App $app }

    $files = Get-ChildItem (Split-Path $Exe) -Recurse -File
    $R.PublishedMB = ($files | Measure-Object Length -Sum).Sum / 1MB
    $R.PublishedFiles = $files.Count
}
finally {
    Get-Process VlcAlHulm -ErrorAction SilentlyContinue | Where-Object Path -EQ $Exe | Stop-Process -Force
    Restore-Data
    Remove-Item (Join-Path $WorkDir 'marks-*.tsv') -ErrorAction SilentlyContinue
}

# ───────────────────────────── report ─────────────────────────────

$os = Get-CimInstance Win32_OperatingSystem
$commit = git -C $PSScriptRoot rev-parse --short HEAD 2>$null
if (git -C $PSScriptRoot status --porcelain 2>$null) { $commit = "$commit + local changes" }
$R.Machine = [ordered]@{
    Date = (Get-Date).ToString('yyyy-MM-dd HH:mm')
    Commit = $commit
    Windows = "$($os.Caption) $($os.BuildNumber)"
    Cpu = (Get-CimInstance Win32_Processor | Select-Object -First 1).Name.Trim() + " ($([Environment]::ProcessorCount) threads)"
    Gpu = (Get-CimInstance Win32_VideoController).Name -join ', '
    RamGB = [Math]::Round((Get-CimInstance Win32_ComputerSystem).TotalPhysicalMemory / 1GB)
}
$R.Notes = $script:Notes

function ms($v) { '{0:N0} ms' -f $v }
function mem($m) { '{0:N0} MB working set, {1:N0} MB private' -f $m.WorkingMB, $m.PrivateMB }
function load($l) {
    $decode = $null -eq $l.DecodePct ? 'n/a' : ('{0:N1}%' -f $l.DecodePct)
    'CPU {0:N1}% of all threads, GPU video decode {1}' -f $l.CpuPct, $decode
}
function thumbs($t) {
    $all = $null -eq $t.AllFinishedMs ? 'not all within 30 s' : ('all in {0:N0} ms' -f $t.AllFinishedMs)
    '{0} of {1} rows on screen finished ({2}), {3} with a picture; window not responding for {4:N1} s' -f `
        $t.Finished, $t.Requested, $all, $t.WithPicture, ($t.NotRespondingMs / 1000)
}

@"

Machine: $($R.Machine.Cpu); $($R.Machine.Gpu); $($R.Machine.RamGB) GB; $($R.Machine.Windows)
Build: $($R.Machine.Commit), Release x64, measured $($R.Machine.Date)

| Measure | Result |
|---|---|
| Start-up, empty library: process start → first frame | median $(ms $R.StartupMedianMs) of $Runs (first launch $(ms $R.StartupFirstMs)) |
| Start-up on the 1000-file folder: process start → first frame | $(ms $R.StartupFolderMs) (listing the folder took $(ms $R.FolderListMs) for $($R.FolderItems) items) |
| "Open with" a file: process start → first video output | 1080p $(ms $R.Play1080p.LaunchToVideoMs), 4K $(ms $R.Play4K.LaunchToVideoMs) |
| libvlc start-up (``new LibVLC`` + ``MediaPlayer``) | $(ms $R.LibvlcInitMs) |
| Click a library row → first video output (engine not started yet) | $(ms $R.ClickToVideoMs): libvlc starts at +$(ms $R.ClickToEngineStartMs), media opens at +$(ms $R.ClickToOpenMs) |
| Media open → first video output (engine ready) | 1080p $(ms $R.Play1080p.OpenToVideoMs), 4K $(ms $R.Play4K.OpenToVideoMs) |
| Memory, empty library | $(mem $R.MemoryEmpty) |
| Memory, 1000-file folder open | $(mem $R.MemoryFolder) |
| Memory, playing 1080p H.264 | $(mem $R.Play1080p.Memory) |
| Memory, playing 4K HEVC | $(mem $R.Play4K.Memory) |
| Load, playing 1080p H.264 (10 s) | $(load $R.Play1080p.Load) |
| Load, playing 4K HEVC (10 s) | $(load $R.Play4K.Load) |
| Thumbnails, 500 videos Windows has no thumbnails for yet | $(thumbs $R.ThumbnailsNew) |
| Thumbnails, same folder in a new launch | $(thumbs $R.ThumbnailsAgain) |
| Scroll bar jumps in the 1000-file folder: worst frame after each jump | median $('{0:N1}' -f $R.Scroll.WorstFrameMedianMs) ms, max $('{0:N1}' -f $R.Scroll.WorstFrameMaxMs) ms, $($R.Scroll.JumpsOver33Ms) of $($R.Scroll.Jumps) jumps over 33 ms (idle frame $('{0:N1}' -f $R.Scroll.IdleFrameMs) ms) |
| Published size | $('{0:N1}' -f $R.PublishedMB) MB, $($R.PublishedFiles) files |
"@
foreach ($n in $R.Notes) { "Note: $n" }
if ($Json) { $R | ConvertTo-Json -Depth 5 | Set-Content $Json -Encoding utf8 }
