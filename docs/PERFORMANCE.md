# Performance

Every optimization in `docs/plans/06-windows-optimization.md` is judged against these numbers:
a change that does not move its number is dropped (plan 6, A2). Re-measure after each phase and
add a column; never overwrite the baseline.

## How to measure

```powershell
dotnet publish windows\src\VlcAlHulm\VlcAlHulm.csproj -c Release -p:Platform=x64 -o out\x64
pwsh tools\perf.ps1 -Json out\perf.json
```

- Close the app first. The script moves `%LocalAppData%\VlcAlHulm` aside, gives every launch the
  same clean settings, and puts your folder back at the end (also after an interrupted run).
- The first run makes the test media with ffmpeg in `%USERPROFILE%\VlcAlHulm-perf` (about 160 MB):
  a 30 s 1080p H.264 clip, a 30 s 4K HEVC clip and a 1000-file folder of 2 s clips. Not under
  AppData: Windows makes no thumbnails for files there (`WTS_E_FAILEDEXTRACTION`).
- The app writes timing marks only when `VLCALHULM_PERF_LOG` names a file (`Perf.cs`):
  `first-frame`, `list-start` / `list` (a library folder read), `libvlc-init` (its duration),
  `open`, `playing`, `video-out` (libvlc created the video output), `thumb-start` / `thumb`, and
  with `VLCALHULM_PERF_FRAMES=1` every UI frame interval.
- Times are milliseconds since the app's process started, the same clock in the app and the script.
- If the repository path is long, the XAML compiler fails (`WMC1006`, MAX_PATH). Build from a
  short path, for example `subst V: <repo>` and publish from `V:\`.

## Baseline — 2026-12-04

Build `33fa7ec` + the timing marks, Release x64 · i7-12700K (20 threads), RTX 3080 + UHD 770,
32 GB, Windows 11 Pro 26200 · raw numbers: [`perf/2026-12-04-baseline.json`](perf/2026-12-04-baseline.json)

| Measure | Baseline |
|---|---|
| Start-up, empty library: process start → first frame | 829 ms median of 5 (820–859) |
| Start-up on a 1000-file folder: process start → first frame | 1,054 ms (reading the folder: 16 ms) |
| "Open with" a file: process start → first video output | 1080p 945 ms · 4K 912 ms |
| libvlc start-up (`new LibVLC` + `MediaPlayer`) | 246 ms |
| Click a library row → first video output (engine not started yet) | **2,384 ms** — libvlc starts at +2,093 ms, the media opens at +2,344 ms |
| Media open → first video output (engine ready) | 1080p 54 ms · 4K 45 ms |
| Memory, empty library | 161 MB working set · 111 MB private |
| Memory, 1000-file folder open | 227 MB · 165 MB |
| Memory, playing 1080p H.264 | 281 MB · 245 MB |
| Memory, playing 4K HEVC | 404 MB · 395 MB |
| Load, playing 1080p H.264 (10 s) | CPU 0.1 % of all threads · GPU video decode engine 4.6 % |
| Load, playing 4K HEVC (10 s) | CPU 0.2 % · GPU video decode engine 7.2 % |
| Thumbnails, 1000-file folder Windows already has thumbnails for | 195 rows on screen, all with a picture within about 2 s (spot check, not in the script's table) |
| Thumbnails, 500 videos Windows has none for yet | **0 of 104 requests finished in 30 s**; the same on a second launch |
| Scroll-bar jumps through the 1000-file folder: worst frame after each jump | median 8.0 ms · max 28.5 ms · 0 of 20 jumps over 33 ms (idle frame 6.9 ms: a 144 Hz screen) |
| Published size | 248.1 MB · 760 files |

### What the baseline shows

1. **Opening a file from the library takes 2.4 s, and 2.1 s of it passes before libvlc even
   starts.** The engine is created in `VideoView.Initialized`, which comes late when the player
   page is shown for the first time. "Open with" (the player shown at start-up) reaches the first
   picture in under 1 s. This is W3's first target (plan 6: start the engine once, early).
2. **Thumbnails never arrive for videos Windows has not seen before.** The app asks for all rows
   on screen at once (104 here); none of the requests completes, even after 30 s and in a new
   launch. Windows itself can make these thumbnails: the same files get one through
   `IShellItemImageFactory` (what Explorer uses), and a folder that already has them loads 195
   pictures in about 2 s. In a real library this means a newly added folder keeps its icons.
   W4 (at most 2–4 requests at a time, cancel rows that leave the screen) is the planned fix; see
   the incident log in `PROJECT_MAP.md`.
3. **Playback is decoded on the GPU by default.** The GPU's video decode engine is busy for the
   app's process (4.6 % at 1080p, 7.2 % at 4K) while the CPU stays near zero. W2 still needs the
   libvlc log to name the decoder and the setting to switch it.
4. Reading a folder is cheap (16 ms for 1000 files); memory grows by about 65 MB with a 1000-file
   folder on screen and by about 240 MB while 4K plays.

### Not measured yet

- **Cold start** (first launch after a reboot): run the script right after a restart; its
  "first launch" figure is then the cold number.
- **Continuous scrolling with PresentMon** (plan 6, W0): PresentMon is not installed, and UI
  Automation cannot scroll continuously, so the table uses the app's own frame intervals after
  20 scroll-bar jumps. It shows stutter when new rows are built, not smoothness during a drag.
