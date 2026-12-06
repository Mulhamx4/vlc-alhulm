# PROJECT_MAP — VLC الحلم

Last updated: 2026-12-04 · Mode of last change: EXECUTE (plans approved; W0 baseline measured, see `docs/PERFORMANCE.md`; C1: settings the app does not apply are shaded as incomplete; F0.3: one icon line weight; F0.2: app-styled dialogs)

This file describes the project **as it actually is**, not as intended. If code exists but
isn't connected, it belongs in [ORPHANS_AND_PENDING] until it is connected and verified.

Goal of the project: a media player whose UI matches the Figma Community file "VLC Redesign"
by Juxtopposed (CC BY 4.0), as one native app per OS on the VLC engine. Windows first;
macOS (Liquid Glass) after Windows is accepted; Linux later. Engine updates must need only
small changes (all libvlc calls live in `Engine/PlayerEngine.cs`, see `docs/UPDATING-VLC.md`).

## [TECH_STACK]

| Package / tool | Version | Why it's here | Verified |
|---|---|---|---|
| .NET | 10 (`net10.0-windows10.0.19041.0`) | app runtime, self-contained | ✅ builds 2026-12-03 |
| Microsoft.WindowsAppSDK | 1.8.260921001 | WinUI 3, unpackaged, native caption buttons | ✅ builds 2026-12-03 |
| Microsoft.Windows.SDK.BuildTools | 10.0.28000.3231 | Windows SDK projections | ✅ builds 2026-12-03 |
| LibVLCSharp.WinUI | 3.10.2 | VideoView + .NET binding of libvlc | ✅ plays 2026-12-03 |
| VideoLAN.LibVLC.Windows | 3.0.24 | the VLC engine (libvlc 3) | ✅ plays 2026-12-03 |
| Python 3 (tools only) | any 3.x | `tools/gen_*.py` regenerate icons, theme tokens, settings from `design/` | ✅ |
| PowerShell 7.4+ and ffmpeg (tools only) | pwsh 7.4+, any ffmpeg with libx264 / libx265 | `tools/perf.ps1` measures the app; ffmpeg makes its test media once | ✅ ran 2026-12-04 |

Runtime: Windows 10 19041+ / Windows 11, x64. Build: `dotnet build windows/src/VlcAlHulm`.

## [SYSTEM_FLOW]

```
1. Launch                     → library page, Videos section (the library folder; a message when it is empty or missing)
2. Sidebar section            → Videos / Music: folders of the user library, crumbs, back/forward
                                Playlists: "Create playlist" row + saved playlists
                                Recent: last 100 played; Network: hint + open-stream button
3. Click a file               → player page plays it; the folder (or playlist) becomes the queue
   Click a folder / playlist  → navigates into it
   Right-click a row          → file / folder / playlist menu (play, queue, playlists, properties…)
4. Player                     → controls bar, panels (playback, video, audio, subtitles, queue),
                                right-click menu on the video, ··· menu in the title bar
   Esc                        → closes a dialog / panel, then leaves full screen, then shows hidden UI
5. Back to library            → mini player in the corner keeps playing
6. Settings (Ctrl+P)          → 14 tabs, every change saved to settings.json and applied live;
                                rows the app does not apply yet are shaded "Incomplete" with the control disabled
7. Close the window           → how far the current file got is stored (progress bar in the library)
Empty states: empty folder / library missing / empty playlist / no search results each show a message.
Errors: unreadable file or stream → message dialog; unsaved stores never stop playback.
```

## [ARCHITECTURE]

```
windows/src/VlcAlHulm/
  App.xaml(.cs)             — starts the window (a file on the command line plays at once); no single-instance check
  MainWindow.xaml(.cs)      — layout, library sections, navigation, playback wiring, shortcuts
  MainWindow.Menus.cs       — ··· menu, right-click menu of the video, open folder/disc
  MainWindow.Panels.cs      — player panels (tracks, playback, queue, bookmarks, chapters)
  MainWindow.Settings.cs    — settings window host, applying settings, confirm dialog
  MainWindow.Playlists.cs   — Playlists section, New Playlist dialog, library row menus
  MainWindow.Thumbnails.cs  — row thumbnails + watch progress
  MainWindow.Dialogs.cs     — Open Network Stream, Keyboard Shortcuts
  MainWindow.Tracks.cs      — Add Subtitles / Add Audio Tracks dialog, stored external tracks
  MainWindow.Music.cs       — Player - Music (cover, blurred backdrop, title - artist)
  MainWindow.LibraryTools.cs — library toolbar: View Options (list / grid), Sorting Options, More (folder menu)
  MainWindow.Customize.cs   — the player's bars (title / top row / controls) built from a layout, Customize Player dialog
  MainWindow.Onboarding.cs  — first run: welcome + media folder, theme + accent over a picture of the player, basic shortcuts
  Player/BarLayout.cs       — the bar layout: three ordered lists of item ids, parse / move / insert / remove
  Engine/PlayerEngine.cs    — the only file that calls libvlc
  Perf.cs                   — timing marks for tools/perf.ps1, written only when VLCALHULM_PERF_LOG is set
  Library/                  — Library (folders), RecentStore, PlaylistStore, ProgressStore, ExternalTrackStore
  Settings/                 — SettingsStore, SettingsView, SettingControls (Ui helpers)
  Player/PlayerPanel.cs     — the 400px panels over the video
  MainWindow.VideoTransform.cs — flip / rotate as a transform on the video surface (not a libvlc filter)
  Controls/AppFonts.cs — the font chain (Inter, then the chosen Arabic font: IBM Plex Sans Arabic / Noto Sans Arabic / Readex Pro, all in Assets/Fonts, OFL) and switching it live
  Controls/Osd.cs — the feedback pill over the video (note 12); MainWindow.Osd.cs places it from the settings, and each command's `Shows` (Player/Commands.cs) says what it shows
  Motion/MotionTokens.cs — the appear / disappear timings of plan 4 U4 (120 / 200 / 300 ms, off with Windows' animation effects); dialogs use them so far
  Player/Commands.cs + MainWindow.Commands.cs — the command list (keys, menus, shortcut dialog, onboarding, bar items read it)
  Controls/                 — VIcon (one line weight at every size), IconSheet (developer page: VLCALHULM_ICON_SHEET=1), SeekBar, VolumeBar, MenuSheet, DialogFrame, Theme, Glyphs, Loc (Arabic / RTL)
  Assets/Fonts/             — Inter.ttf + OFL.txt (the design's typeface, loaded by URI in Styles.xaml)
  Assets/strings.ar.json    — English → Arabic UI strings; {0}…{3} any text, {n} a number
  Themes/                   — Tokens.g.xaml (generated from design/tokens.json), Styles.xaml
  Generated/IconData.g.cs   — Figma icons as vector paths (tools/gen_icons.py)
  Assets/settings.json      — settings schema (tools/gen_settings.py); each row's "wired" is stamped by tools/audit_settings.py
design/figma/               — exported Figma nodes (JSON) used as the source for layouts
tools/                      — generators for icons, tokens, settings; audit_settings.py (which settings the app applies, CI check);
                              perf.ps1 (performance baseline, docs/PERFORMANCE.md)
```

**Data model** (all in `%LocalAppData%\VlcAlHulm\`):
`settings.json` {id: value; also library/sort, library/view, player/bars ("title|top|controls" item ids), library/video-folder (onboarding's media folder, the Videos root), onboarding/done (bool)} · `recent.json` [path] · `playlists.json` [{Name, Thumbnail, Items[], Created}] ·
`progress.json` {path: fraction 0..1} · `subtitles.json` / `audio-tracks.json` {videoPath: [trackPath]}

**State ownership:** playback state lives in `PlayerEngine`; library location (`_section`, `_folder`,
`_entries`) and the queue live in `MainWindow`; each store owns its file.
**Boundaries:** only `Engine/` touches libvlc; `Library/` and `Settings/SettingsStore` have no UI.

## [VERIFIABLE_GOALS]

Verify = run the app and drive it through UI Automation / real clicks, with screenshots.

| ID | Goal (observable behavior) | Verify by | Status |
|---|---|---|---|
| GOAL-1 | Videos/Music show the user's folders; crumbs, back and forward move between them | manual: open Videos, enter a folder, back | verified |
| GOAL-2 | Clicking a file plays it with working play/pause, seek, volume, full screen | manual: play a test clip | verified |
| GOAL-3 | Settings: every tab renders, changes persist in settings.json and apply live | manual: change accent, reopen; `python tools/audit_settings.py` lists the rows no code applies | **partial** — renders and persists all 217 rows; 45 are applied, the other 172 change nothing and are shown shaded as incomplete (C-1, see ORPHANS) |
| GOAL-4 | Player panels: playback speed, tracks, subtitles, queue, bookmarks work | manual: open each panel while playing | verified (Chapters tab not checked: no chaptered file) |
| GOAL-5 | ··· menu and video right-click menu match Figma, nested submenus act | manual: Video › Aspect Ratio 16:9, Mute twice | verified |
| GOAL-6 | Playlists: create, rename, add file, open, remove file | manual: "Road Trip" flow 2026-12-03 | verified (Delete, Export, Shuffle not exercised) |
| GOAL-7 | Library rows show a video frame and the watched fraction | manual: play 7 s, close, Recent shows bar | verified |
| GOAL-8 | Open Network Stream: several URLs, optional playlist name | manual: dialog, Play enables on a valid URL | verified UI (playing a real stream not exercised) |
| GOAL-9 | Keyboard Shortcuts dialog lists the real shortcuts, search filters | manual: search "mute" | verified |
| GOAL-10 | Library "More" button opens the folder menu (Figma 2139:8935): Add File / Add Folder (copy in, never overwrite), Edit Subtitle / Audio Tracks, Resync, Info; in an open playlist the playlist menu | manual: test folder in Videos, Info counts, file added outside → Resync shows it 2026-12-03 | verified (Add File / Add Folder not exercised: file pickers don't open while the screen is locked) |
| GOAL-11 | "View options" switches list ↔ grid view (Figma 858:3290, card 2151:9673); grid cards show a 256px frame and the watched bar; the choice is kept | manual: Videos + Recent in Grid View, back to List View, settings.json 2026-12-03 | verified |
| GOAL-12 | Sort button opens Sorting Options (Figma 856:2215) and sorts accordingly; Artist / Album / Track / Disc (from the files' tags) only in Music; the choice is kept; the play queue follows the shown order | manual: tagged test mp3s + dated clips, every order checked by on-screen row position 2026-12-03 | verified (Watched / Unwatched First not exercised: both test clips were watched) |
| GOAL-13 | Add Subtitles dialog pairs a folder's videos with subtitle files (Figma 1911:7545…); the pick loads whenever the video plays | manual: media/ + Subs/ .srt, pair, Save, play → subtitle on screen 2026-12-03 | verified (dialog opened from code: screen was locked, so the right-click path was not clicked; audio twin built on the same code, not played) |
| GOAL-14 | Player - Music layout for audio files (Figma 4767:23726): blurred cover behind a 738px cover and "Title - Artist"; the mini player shows the cover; a chosen visualizer replaces it | manual: tagged mp3 with cover, mp3 without, then a video 2026-12-03 | verified |
| GOAL-15 | Player - customize (Figma 2107:5604, 2160:6137…8732): "Customize Player" in the ··· menu opens a palette over the video; the bars stay live with each item outlined; items move by drag or by their menu (Move Left / Right, Move to another bar, Remove, Add from the palette); Save stores "player/bars", Cancel restores | manual via UIA 2026-12-03: added Snapshot (PNG written), moved Seek Bar to the top row, saved, restarted (layout kept), moved back and removed via menus (default string saved), Forward 10s (+10 s), Shuffle (state On), Picture in Picture (2103x1182 → 860x360 → back), opened from the library (returns there), full screen bars | verified — the drag gestures and the visual match are NOT checked: the session was locked (no mouse, no window rendering) |
| GOAL-16 | Onboarding on first launch (Figma 1899:3055, 1902:3670…6465, 1902:6770): Welcome with the media folder (field + Browse; Next refuses a missing folder), theme + accent picked live over a picture of the player, the basic shortcuts; Finish stores onboarding/done; skipped when the app is opened with a file. New keys for that list: < > (item), , . (frame), V B (subtitle / audio track), Q (queue), L (sidebar), Shift+S (snapshot); Ctrl+Q restored (it was commented out) | manual via UIA 2026-12-03: launch without onboarding/done shows it; bad folder → "There is no folder…" and stays; Light / Blue accent selected and saved; Back / Next between steps; Finish → library lists the chosen folder; restart → no onboarding | verified — visual match NOT checked and the new keys NOT pressed: the session was locked (no window rendering, no keyboard input). Record left out of the shortcut list (no record API) |
| GOAL-17 | Light theme matches "Player - Light" (2425:13624) across library, panels, menus, dialogs. Text on surfaces uses the role tokens Text.Strong / Text.Heading (Figma leaves FG/1, FG/2 light in both modes); every token used in code exists in the Light dictionary | script: tokens used in code ⊆ Light dictionary; manual 2026-12-04: theme Light — library, player bar, Subtitles panel captured | verified (main menu flyout and dialogs not captured: popups don't show in window captures) |
| GOAL-18 | Settings › General › Interface language "العربية" mirrors the layout right-to-left and shows every UI string in Arabic, live; "English" restores both live. Video, title bar, player bars, pictures, key captions and the user's file names stay as they are; directional icons mirror | manual 2026-12-04: library, player + Subtitles/Playback panels, Settings, main menu, Shortcuts in Arabic; live switch ar→en→ar restores text and layout | verified |
| GOAL-19 | Inter is shipped with the app (Assets/Fonts/Inter.ttf, Inter 4.001 variable, OFL.txt beside it) and used for all UI text, stock menus/tooltips/dialogs included; Segoe UI fills in Arabic, which Inter lacks | manual 2026-12-04: the running app holds the bundled Inter.ttf open (file released when the app closes); Welcome screen renders in Inter | verified |
| GOAL-20 | Settings › Playback › "Continue where you left off" acts when a file with saved progress opens: Ask shows the "You’ve watched till hh:mm:ss already · Continue Watching" pill (Figma 2107:5627, 52px, bottom of the video, leaves after 10 s / on click / on leaving the player) and the button jumps there; Always jumps there by itself; Never does neither | manual 2026-12-04 (UIA): Ask — pill, clicking it jumps to 0:56 (saved 0:54); Always — opens at 0:57, no pill; Never — 0:03, no pill; play 19 s, close normally, reopen — pill says 00:00:19; Arabic pill reads RTL | verified |
| GOAL-21 | In the player, a rail section opens the library beside it (Figma 4778:25123 "Frame 20": 377px, #0E0E0E 95%): back/forward, the last two crumbs after "...", more, "Open in library", item count, sort, search, Add, and the folder's rows (thumbnail, watched bar, playing colour). It is the library page's own state; the same section again, a tap on the video, or leaving the player closes it | manual 2026-12-04 (UIA + screenshots): Videos opens it (2 items), NVIDIA → crumbs "Videos ▸ NVIDIA", Back returns, Videos again closes, Recent switches, Open in library goes to the page; two deep shows "... ▸ NVIDIA ▸ Call of D…"; search → "No results."; Arabic: panel on the right beside the rail, mirrored, separators point left | verified |
| W-0 | `docs/PERFORMANCE.md` holds a baseline for start-up, open-to-video, memory, CPU / GPU decode, thumbnails, scrolling and size, produced by `tools/perf.ps1` on a Release build; the user's data folder is restored after every run | `pwsh tools\perf.ps1` 2026-12-04: full run, exit 0, 166 s; `%LocalAppData%\VlcAlHulm` back with its own files and no `perf-run` marker after each of 8 runs (3 of them failed midway) | verified — cold start not measured (needs a reboot); scrolling measured as the app's frame intervals after 20 scroll-bar jumps, not with PresentMon (not installed) |
| F-8 | Flip (None / Horizontal / Vertical) and Rotate (0 / 90 / 180 / 270) act on the video surface (`MainWindow.VideoTransform.cs`: the VideoView in a canvas, sized for a quarter turn, then scaled / turned), at once, without reopening the file and with hardware decoding kept; libvlc's transform filter (reopen + `:avcodec-hw=none`) is gone | real clicks on the player's Video panel 2026-12-04, paused at 5 s: Horizontal reverses the colour bars and the burned-in clock, Vertical turns the diagonal upside down, None restores, Rotate 90 turns the picture and fits it to the height, 0 restores; the time stays at 5 s (all captured) | verified — the old filter path's failure was not reproduced first (the first scripted click never reached the control); 180 / 270 and the mini player not captured; the choice is per session, not saved |
| W-2 | Hardware decoding: on by default and confirmed (libvlc log: "Using D3D11VA (NVIDIA GeForce RTX 3080 …) for hardware decoding"); Settings › Performance › Hardware-accelerated decoding (Automatic / Direct3D 11 / DXVA 2 / Off) now applies, also to a file opened at launch (per-file options reach the engine before it opens it; the audio visualizer had the same gap). `VLCALHULM_LIBVLC_LOG=<file>` writes libvlc's log for developers | `VLCALHULM_LIBVLC_LOG` on the 1080p test clip 2026-12-04: Automatic picks d3d11va; Off logs "no hw decoder modules matched" and uses 21 % of a core against 3–8 % | verified — Direct3D 11 / DXVA 2 choices not run; the 4K CPU / GPU measurement is still W0-style work (the test clips are synthetic and cheap to decode) |
| F-2 | The title bar is one grid: every button 32x32 with a 16px icon (line 1.25, the weight of Windows' caption buttons), 8 apart, 16 before the file name, all centred on the caption buttons' middle line; the file name shortens with "…" before it reaches the groups beside it. A title item moved to a lower bar gets its own look back | captured 2026-12-04 at 100 %: the fullscreen icon's centre 15.5px down, level with the caption glyphs, at the same weight; ···, sidebar and folder 16px | verified at 100 % only — 150 % not captured; the trimming is code-read, not seen with a long name |
| F-13 | One icon line weight: done by F-0.3 (every stroke 1.5, 1.25 at 16px, whatever the Figma part says; Segoe glyphs redrawn; Grid / List inside 2..22) | see F-0.3 | verified (F-0.3) |
| F-7 | A button no longer stays lit after its menu or panel closes: a menu opened with the mouse gives the button its focus back without the keyboard ring, Esc included (that ring was the "lit" look) | real clicks 2026-12-04 on ···, Audio tracks, Subtitles, Playback settings, Queue, each closed by clicking it again, by Esc and by a click on the video: before the fix ··· after Esc was 78 brightness against 33 at rest (a white focus ring, captured); after it every case is at rest | verified — keyboard users still get the ring when they open a menu with the keyboard |
| F-4 | The player starts without its sidebar; the sidebar button or T (YouTube keys) / L (VLC keys) shows it, and the choice is kept in Interface › "Show the sidebar in the player" (off at first) | manual via simulated keys 2026-12-04: fresh settings, file opened, no sidebar; T shows it; after a restart it is still shown; T hides it | verified |
| F-16 | The library's view button shows the current view (grid or list icon) | manual 2026-12-04: List View shows the list icon; View options › Grid View turns it into the grid icon (captured) | verified — the library beside the player uses the same button |
| F-1 | The volume icon follows the level: a cross when muted or at 0, then one wave under 34 %, two under 67 %, three above; unmuting returns to the level before (mute does not touch it). The engine keeps the mute state itself (libvlc read back the old one) | manual 2026-12-04: ↓ / ↑ / M on the player, the icon captured at 100, 65, 30, 0, 50 %, muted and unmuted | verified — the mini player and OSD icons come with notes 19 and 12 |
| F-11 | The volume level ("80 %", 0–125) shows in a small dark bubble (Figma "audio value") above the wedge while the pointer is on it, while dragging and on the wheel, and goes a second after the pointer leaves | manual 2026-12-04 with real pointer moves: hover shows "50 %", the wheel "55 %", 1.8 s after leaving nothing; captured over the bar | verified — the keyboard's OSD comes with note 12 |
| F-20 | Windows quits with Alt + F4 (the system's key, listed on the Quit command and in the menus, not bound by the app); Ctrl + Q does nothing; closing saves where each file was left | manual via simulated keys 2026-12-04: Ctrl + Q leaves the app running, Alt + F4 closes it and `progress.json` holds the open file at 0.667 | verified — macOS (⌘Q) and Linux (Ctrl + Q) keys come with those ports |
| F-Y4 | Two key styles, YouTube by default (Settings › Controls › Shortcut style): YouTube — Space / K play, J / L ∓10 s, ← / → ∓5 s, Shift + P / N item, Shift + < / > speed by 0.25, C subtitles on / off, T sidebar, I picture in picture, 0 … 9 jump to 0 … 90 %, Ctrl + ← / → chapter (a long skip without chapters), ? the shortcut list; VLC — the keys before. The style rebinds live; the shortcut list and the onboarding keycaps follow it. Plain Space reaches the player even when a player button has the focus; a seek while paused moves the time label | manual via simulated keys 2026-12-04 on the 30 s test clip: YouTube — K pauses, 5 → 15 s, L → 25 s, J → 15 s, → → 20 s, T hides and shows the sidebar; VLC (set in settings.json) — Space pauses with the ··· button focused, → +10 s, J does nothing, L toggles the sidebar | verified — switching the style from the Settings screen not driven by UI (same `ApplySetting` path as every row); the onboarding "control style" question comes with note 15 (F-M4); with a menu sheet open Space still pauses rather than choosing the item |
| F-0.1 | One command list (`Player/Commands.cs` types, `MainWindow.Commands.cs` list): each command has an id, a name, a section, what it does and its keys. The key bindings, the Keyboard Shortcuts dialog (every command that has keys, all its keys: "F  /  F11", "P  /  <", each skip direction on its own row), the onboarding's keycaps, the ··· / right-click menus' captions and the customizable bar items all come from it, so a key is written once | manual via UIA 2026-12-04, English and Arabic, on a throwaway data folder: Q opens the queue; the ··· menu shows Ctrl + O / Ctrl + P / Shift + F1; the dialog lists "Very short skip forward = Shift + →", "Toggle fullscreen = F  /  F11", "Previous item = P  /  <", "Long skip back = Ctrl + ←" and leaves out keyless commands; onboarding step 3 shows < / >, SHIFT + S, ← / →, Space | verified — the availability / OSD / remote-allowed fields of the plan's command come with notes 10, 12 and the remote plan; no key is rebindable yet |
| F-0.2 | Messages (errors, Info, Properties, About) and confirmations (delete playlist, reset settings, clear history) use the app's dialog frame (`DialogFrame`: dark card, title bar with close, "Close" / "Cancel" left, the accent action right) instead of Windows' `ContentDialog`; message text wraps and can be selected; a dialog opened over another returns to it when closed | manual via UIA 2026-12-04, English and Arabic, on a throwaway data folder: ··· › About VLC shows the framed message, Close shuts it; Settings › Privacy › Clear history now asks in the frame over Settings (RTL in Arabic), Cancel keeps Settings open and the data; `ContentDialog` searched in the sources: none | verified — the stacked case (a message over an open dialog) not exercised |
| F-0.3 | Every UI icon draws its line at one weight whatever its size: 1.5px at 20 and 24, 1.25px at 16 and below (it used to shrink with the icon, 0.81px at 13); illustrations above 24px still scale. No font glyphs remain: sort, search and the breadcrumb separator are drawn icons; Grid / List sit inside the 2..22 safe area | developer page `VLCALHULM_ICON_SHEET=1` (every icon at 16 / 20 / 24); manual 2026-12-04: sheet and library captured, equal weight at all three sizes; `FontIcon` searched in the sources: none | verified — Arabic not re-captured (only the crumb separator mirrors, unchanged rule) |
| F-5 | The settings switches are the Windows ToggleSwitch (`Settings/SettingControls.cs` `SettingToggle` wraps one, as ToggleSwitch is sealed) in the app's accent colour, with "On" / "Off" in the app's language; the 76 toggle rows and the panels' unavailable switches use it; Narrator reads the row's (translated) name and the on/off state | `verify_n5.ps1` 2026-12-04, English and Arabic: on Interface > "Show the sidebar in the player" UIA finds class ToggleSwitch by the row's name; a real click turns it on and settings.json holds true, Space turns it off (false) and on again (true); captures show the accent fill and "On" / "تشغيل", mirrored right to left in Arabic | verified — that row's Arabic name was missing and is added; disabled (unwired) rows show the grey disabled look |
| U-6 | Arabic text is drawn in a shipped Arabic font after Inter (`Controls/AppFonts.cs`; Inter keeps the Latin letters, also in mixed lines): IBM Plex Sans Arabic 1.101 by default (Light / Regular / Medium / SemiBold joined into one `.ttc`), Noto Sans Arabic 2.012 or Readex Pro 1.205 (variable), from google/fonts, licences in `Assets/Fonts/OFL.txt` and credited in About. Settings › Interface › Skin › "Arabic font" switches it at once: the text on screen and what is built afterwards | `verify_u6.ps1` 2026-12-04, Arabic UI: library, ··· menu and Settings › Interface captured for each font, the three clearly different and IBM Plex's weights distinct (section titles vs rows); live: picking Readex Pro from the dropdown with real clicks saves it and redraws the open Settings page, and the ··· menu opened afterwards matches a Readex Pro launch | verified — the user confirmed IBM Plex as the default after the comparison (2026-12-05); the Quran page does not exist yet; dialogs not captured; the mixed-line baseline looked even, so no merged font |
| U-1 | One icon system: no `FontIcon` / Segoe icon glyph anywhere in the code (every icon is a drawn `VIcon`, one line weight from F-0.3); UI icons at 16 / 20 / 24 only (the Settings info icon and "Open Advanced Settings" moved from 18 to 16); the play triangle is optically centred (moved right by 0.7 of 24, half the gap between its box centre and its centroid) | code search 2026-12-05: no FontIcon, SymbolIcon or Segoe icon font; remaining sizes outside 16/20/24 are illustrations (empty states 40/96/160, the onboarding's scaled-down player at 13) | verified by search — the play nudge was not measured on a capture |
| U-2 | Button states: a button never stays lit after its menu, panel or dialog closes; the focus ring shows only for the keyboard | F-7's real-click tour (menus and panels, 2026-12-04); a closing dialog hands the focus back to the window, not to a button (`verify_u3.ps1`) | verified — no new tour of every button |
| U-3 | Every dialog is a `DialogFrame` (all 8): Esc closes (also from inside a text box), Enter runs the action unless a button or a multi-line box has the focus, Tab cycles inside the dialog, the first field gets the focus, and it fades in (window dims over 200 ms eased out, the card from 96 %) and out (120 ms) | `verify_u3.ps1` 2026-12-05, real clicks and keys: New Playlist opens with the focus in the name field, 14 Tabs stay in the dialog, typing a name and Enter saves it to playlists.json; Ctrl + N then Esc from the URL box closes the network dialog; the dimming measured going 14 → 3 brightness over about 130 ms after the click | verified — fixed on the way: Esc from a text box did not close a dialog |
| F-12 | Plan 1 note 12 / plan 4 U12: a key or the wheel over the video shows one small pill in a corner (icon, value or name, a bar for the volume): play / pause, skips with their amount, volume and mute, speed, seek to n×10%, chapter, audio and subtitle track, snapshot, stop, next / previous, replay, shuffle; another key updates the same pill; Settings › Subtitles › On-Screen Messages: on / off, how long (0.5–5 s, 1 s to start) and the new "Feedback position" (four corners); plain values read left to right in Arabic | `verify_n12.ps1` 2026-12-05 with real keys on h264-1080p30.mp4: K pause / play, L "+10", Up "105%" with the bar, M mute, Shift+. "1.25×", L×3 one pill, 3 "30%", gone after 1.7 s; Arabic + Bottom left + 5 s: "-10" bottom left, still up after 2.5 s; off: no pill | verified — the wheel, chapters, track names and Narrator reading it are not checked |
| F-9 | Plan 1 note 9: every slider that has a start value shows a small ↺ at the end of its track while it is off that value (the track gives up 28 px so rows do not move); ↺ or a double-click on the track puts it back: the 17 Settings slider rows (their settings.json value), the panel's speed (1×), picture (0.5), equalizer bands (0 dB) and delays (0 s); a double-click on a band of the Settings equalizer puts it at 0 dB; a double-click on the volume wedge sets 100% | `verify_n9.ps1` 2026-12-06 with real clicks: speed 1.5× shows ↺, ↺ → 1× and ↺ gone; a click at 85% → 1.75× with ↺, a double-click → 1×; volume click → 36 %, double-click → 100 %; Settings › Subtitles "Show feedback for": click → 0.451 with ↺, ↺ → 0.111 (its start) and gone, click 0.635 then double-click → 0.111 | verified — picture, equalizer and delay sliders and the Settings equalizer bands use the same code but were not clicked; Arabic not checked |
| C-1 | Every Settings row the app does not apply yet stays on its page but shaded: label and control faded, an "Incomplete" badge ("غير مكتمل"), the control disabled and skipped by Tab, the tooltip "This setting doesn't work yet." ("هذا الإعداد لا يعمل بعد."); applied rows look as before. Each row of `Assets/settings.json` carries `wired`, stamped by `tools/audit_settings.py` (an id counts when code outside the settings screen reads it; comments, writes and the player panels' editor rows don't count); `gen_settings.py` keeps the stamps and CI fails on a stale one | `python tools/audit_settings.py --check` (CI step); manual via UIA 2026-12-04, English and Arabic: Interface page has 17 badges for its 17 unwired rows, the "Keep window above other windows" toggle is disabled and not focusable, the wired "Hide after" slider is enabled; regenerating settings.json gives the same file | verified — the faded rows and badges seen later in an Arabic capture of Privacy (F-0.2 check); the hover tooltip NOT seen |

## [ORPHANS_AND_PENDING]

| Item | Why it's here | Blocking? |
|---|---|---|
| 172 of 217 Settings rows (e.g. Video › Snapshots, Interface window options, Replay gain; also the default audio / subtitle track and preferred languages, which the player panels edit but nothing applies) | shown shaded as incomplete with the control disabled (C-1), read by no code. `python tools/audit_settings.py` lists them. Next: wire them in batches (`docs/plans/05-code-polish.md` C1); a row loses its shading as soon as code reads it and the stamp is rewritten | no — honest now, wired in batches |
| `Assets/Fonts/Quran/QuranSurah1.ttf`, `QuranSurah2.ttf` — elharrak fonts' surah-name calligraphy (one character per surah, all 114; map in `docs/plans/07-quran.md`), licence confirmed by the owner in `Assets/Fonts/Quran/LICENSE.txt` | Not in the csproj and read by no code yet: they are for the Quran player's recitation screen (plan 7), which is not built | no — by plan (Quran comes after music) |
| Seven plans (revision 3): feedback from the first trial with a YouTube-like video experience, music with a Spotify-like experience, Quran section, built-in remote with chat, UI polish, code polish, Windows optimization | `docs/plans/` — revision 3 written 2026-12-04: OSD is a small corner pill, Q2–Q8 answered (remote controls this player only; unwired settings shaded; YouTube shortcuts default with an onboarding choice; ayah text after a licence check; taskbar/tray features off by default plus an experimental in-taskbar option). Approved 2026-12-04 and being built in the order of `docs/plans/README.md`: done W0 (baseline), C1 (settings honesty), F-M0 (F0.1 command list, F0.2 dialog frame, F0.3 icon weight); F-M1 under way: notes 20, Y4, 4, 16, 1, 11, 2, 13, 7, 8 (with W2), 5; U6 (Arabic fonts); U1–U3 (icons, button states, dialogs); F-M1 done. F-M2 under way: 12 (OSD), 9 (slider reset). TrafficMonitor/Windhawk plugin route left as an idea only | no — by plan |
| Menu entries Record, Convert, Stream | shown disabled with a tooltip: libvlc 3 has no record API; convert/stream not built | no — deliberate |
| "From OpenSubtitles" (Add Subtitles origin) | shown disabled with a tooltip: needs an OpenSubtitles account + API key | no — needs a key from the user |
| Panel "Preset" dropdown (MainWindow.Panels.cs SettingsFooter) | one entry "Default Preset", choosing does nothing — dead UI | yes — needs presets design |
| Grid/List view switch in the library beside the player | the 337px panel only fits list rows (a grid card is 272px); the page keeps the switch | no — deliberate |
| Glass blur of menus, the Continue Watching pill and the library beside the player | popups and XAML over the video surface can't blur what is behind them; solid colours at 95% used | no — deliberate |
| macOS app (`macos/`) | starts after the Windows app is accepted | no — by plan |
| Customize palette items Record, HDR, Right Sidebar, Playlist Name, Favorite, Bookmark, Bookmarks | left out of the palette: no record API, HDR has no options, the library beside the player (GOAL-21) opens from the rail and has no bar button yet, the playing playlist isn't tracked, favorites and bookmark storage don't exist | no — add each with its feature |

## [INCIDENT_LOG]

```
2026-12-04  User trial of the Windows build (commit 93b4de8). Reported, not yet reproduced:
            - Video panel › Flip has no visible effect (libvlc transform filter via media options + Reload).
            - Bar / rail icons stay highlighted after use (focus ring or stuck pointer-over state suspected).
            Both are RESCUE items in docs/plans/01-feedback.md (#8, #7). Ctrl+Q quitting is against Windows
            convention (#20). The other 18 notes are feature requests, planned in the same file.
2026-12-04  Found by the W0 baseline (docs/PERFORMANCE.md), reproduced, not fixed:
            - Rows of videos Windows has no thumbnail for yet never get one: all rows on screen ask at once
              (104), none of StorageFile.GetThumbnailAsync completes in 30 s, again in a new launch. Windows can
              make them (IShellItemImageFactory gives a picture for the same files). Planned fix: W4.
            - Clicking a library row reaches the first picture after 2.4 s; libvlc starts only at +2.1 s, when
              VideoView.Initialized arrives. Planned fix: W3.
            - Windows makes no thumbnails for files under AppData (WTS_E_FAILEDEXTRACTION): the perf media lives
              in %USERPROFILE%\VlcAlHulm-perf.
```
