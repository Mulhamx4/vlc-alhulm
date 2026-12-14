namespace VlcAlHulm.Engine;

/// <summary>Which parts of <see cref="PlayerState"/> a change touched (plan 5, C4).</summary>
[Flags]
public enum PlayerParts
{
    None = 0,
    /// <summary>Playing, paused, ended …</summary>
    Status = 1,
    /// <summary>Time and length: several times a second while playing.</summary>
    Time = 2,
    /// <summary>The audio, video and subtitle tracks or the chapters.</summary>
    Tracks = 4,
    /// <summary>Volume or mute.</summary>
    Audio = 8,
    /// <summary>The playback speed.</summary>
    Rate = 16,
}

/// <summary>
/// Plan 5, C4: the player as the bars, the OSD and the mini player see it, in one object with one event
/// (<see cref="PlayerEngine.StateChanged"/>), instead of each reading the engine's properties on its own.
/// Times are in milliseconds; volume is 0..1.25.
/// </summary>
public sealed record PlayerState(
    PlaybackState Status,
    string? Source,
    long Time,
    long Length,
    bool Seekable,
    double Volume,
    bool Mute,
    double Rate,
    int AudioTrack,
    int SubtitleTrack,
    int Chapters)
{
    public bool IsPlaying => Status == PlaybackState.Playing;

    /// <summary>How far along, 0..1 (0 while the length is unknown).</summary>
    public double Ratio => Length > 0 ? Math.Clamp((double)Time / Length, 0, 1) : 0;
}

/// <summary>The state after a change, and what the change touched.</summary>
public sealed record PlayerChange(PlayerState State, PlayerParts What)
{
    public bool Has(PlayerParts part) => (What & part) != 0;
}
