using LibVLCSharp.Shared;
using Microsoft.UI.Dispatching;

namespace VlcAlHulm.Engine;

public enum PlaybackState { Idle, Opening, Playing, Paused, Ended, Error }

/// <summary>
/// The only place in the app that talks to VLC (libvlc via LibVLCSharp).
///
/// Keeping VLC behind this one class is what makes engine updates cheap:
/// a new VideoLAN.LibVLC.Windows / LibVLCSharp release only ever needs changes
/// here, never in the UI. The UI sees plain .NET events raised on its own thread.
/// See docs/UPDATING-VLC.md.
/// </summary>
public sealed class PlayerEngine : IDisposable
{
    private readonly DispatcherQueue _ui;
    private LibVLC? _libVlc;
    private MediaPlayer? _player;
    private string? _pendingOpen;

    public PlayerEngine(DispatcherQueue ui) => _ui = ui;

    public event EventHandler<PlaybackState>? StateChanged;
    /// <summary>Current time and total length, in milliseconds.</summary>
    public event EventHandler<(long Time, long Length)>? TimeChanged;

    public MediaPlayer? MediaPlayer => _player;
    public PlaybackState State { get; private set; } = PlaybackState.Idle;
    public string? CurrentSource { get; private set; }
    public long Time => _player?.Time ?? 0;
    public long Length => _player?.Length ?? 0;
    public bool IsReady => _player is not null;

    /// <summary>libvlc version string, shown in About.</summary>
    public string? EngineVersion => _libVlc?.Version;

    /// <summary>
    /// Call from VideoView.Initialized: the WinUI view hands over the Direct3D
    /// swap-chain options libvlc must render into.
    /// </summary>
    public void Initialize(string[] swapChainOptions)
    {
        Core.Initialize();
        _libVlc = new LibVLC(enableDebugLogs: false, swapChainOptions);
        _player = new MediaPlayer(_libVlc);

        _player.Opening += (_, _) => Post(PlaybackState.Opening);
        _player.Playing += (_, _) => Post(PlaybackState.Playing);
        _player.Paused += (_, _) => Post(PlaybackState.Paused);
        _player.Stopped += (_, _) => Post(PlaybackState.Idle);
        _player.EndReached += (_, _) => Post(PlaybackState.Ended);
        _player.EncounteredError += (_, _) => Post(PlaybackState.Error);
        _player.TimeChanged += (_, e) => PostTime(e.Time);
        _player.LengthChanged += (_, _) => PostTime(_player.Time);

        if (_pendingOpen is { } pending)
        {
            _pendingOpen = null;
            Open(pending);
        }
    }

    /// <summary>Plays a local path or a network URL (http, rtsp, …).</summary>
    public void Open(string source)
    {
        // Set first: the UI shows the video view because of it, and only a shown
        // view raises Initialized, which is what lets a pending source play.
        CurrentSource = source;
        if (_libVlc is null || _player is null)
        {
            _pendingOpen = source; // the video view isn't ready yet
            return;
        }

        var isUrl = Uri.TryCreate(source, UriKind.Absolute, out var uri) && !uri.IsFile;
        using var media = isUrl
            ? new Media(_libVlc, uri!)
            : new Media(_libVlc, source, FromType.FromPath);
        _player.Play(media);
    }

    public void PlayPause()
    {
        if (_player is null) return;
        if (State == PlaybackState.Ended && CurrentSource is { } again)
        {
            Open(again);
            return;
        }
        if (_player.IsPlaying) _player.Pause(); else _player.Play();
    }

    public void Stop() => _player?.Stop();

    /// <summary>Seek to a fraction (0..1) of the media.</summary>
    public void Seek(double ratio)
    {
        if (_player is { IsSeekable: true }) _player.Position = (float)Math.Clamp(ratio, 0, 1);
    }

    public void SkipBy(TimeSpan delta)
    {
        if (_player is { IsSeekable: true })
            _player.Time = Math.Clamp(_player.Time + (long)delta.TotalMilliseconds, 0, Math.Max(0, _player.Length));
    }

    /// <summary>Volume 0..1.25 (VLC allows up to 125% in its UI).</summary>
    public double Volume
    {
        get => (_player?.Volume ?? 100) / 100.0;
        set { if (_player is not null) _player.Volume = (int)Math.Round(Math.Clamp(value, 0, 1.25) * 100); }
    }

    public bool Mute
    {
        get => _player?.Mute ?? false;
        set { if (_player is not null) _player.Mute = value; }
    }

    private void Post(PlaybackState state) => _ui.TryEnqueue(() =>
    {
        State = state;
        StateChanged?.Invoke(this, state);
    });

    private void PostTime(long time)
    {
        var length = _player?.Length ?? 0;
        _ui.TryEnqueue(() => TimeChanged?.Invoke(this, (time, length)));
    }

    public void Dispose()
    {
        _player?.Stop();
        _player?.Dispose();
        _libVlc?.Dispose();
    }
}
