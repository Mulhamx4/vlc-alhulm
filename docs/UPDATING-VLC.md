# Updating the VLC engine

VLC الحلم is a new interface on top of the real VLC engine (**libvlc**), not a fork
of VLC's source. That is what keeps engine updates small.

| Piece | Comes from | Where it is pinned |
|---|---|---|
| libvlc (decoders, demuxers, filters, network…) | NuGet `VideoLAN.LibVLC.Windows` | `windows/src/VlcAlHulm/VlcAlHulm.csproj` |
| .NET binding + WinUI video view | NuGet `LibVLCSharp.WinUI` | same file |
| Every call into VLC | our code | `windows/src/VlcAlHulm/Engine/PlayerEngine.cs` (only this file) |

## The normal path: let Dependabot do it

1. Every week Dependabot checks NuGet. When VideoLAN publishes a new
   `VideoLAN.LibVLC.Windows` or `LibVLCSharp.WinUI`, it opens one pull request
   (group `vlc-engine`) that bumps the version numbers.
2. The **Windows** workflow builds that pull request.
3. Open the build artifact, play a few files (local video, music, a network
   stream), then merge.

That is the whole update for patch and minor releases (3.0.x → 3.0.y).

## By hand

```powershell
cd windows/src/VlcAlHulm
dotnet add package VideoLAN.LibVLC.Windows --version <new>
dotnet add package LibVLCSharp.WinUI --version <new>
dotnet build -p:Platform=x64
```

Do **not** add the plain `LibVLCSharp` package: `LibVLCSharp.WinUI` already
contains it under the same assembly name, and having both makes the video view
fail to load at start-up.

## Major versions (libvlc 4)

libvlc 4 changes parts of the API. When it ships on NuGet:

1. Bump both packages.
2. Fix the compile errors, all of which will be in `Engine/PlayerEngine.cs`.
   The UI only uses `PlayerEngine`'s own events and properties
   (`StateChanged`, `TimeChanged`, `Open`, `PlayPause`, `Seek`, `Volume`, …),
   so it should not need to change.
3. libvlc 4 also brings Windows ARM64 builds; add `ARM64` back to the CI matrix.

## Licences

libvlc and LibVLCSharp are LGPL-2.1. They are loaded as separate DLLs
(`libvlc\win-x64\`), which is what the LGPL asks for, and users can replace them.
