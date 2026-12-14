using System.Runtime.InteropServices;
using LibVLCSharp.Shared;
using LibVLCSharp.Shared.Structures;
using Microsoft.UI.Dispatching;

namespace VlcAlHulm.Engine;

public enum PlaybackState { Idle, Opening, Playing, Paused, Ended, Error }

/// <summary>An audio, video or subtitle track (or an audio device, whose Key is its device id).</summary>
public sealed record MediaTrack(int Id, string Name, string? Key = null);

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
    private LibVLC? _parserVlc; // ParseAsync's own, made only when it runs before the player's exists
    private MediaPlayer? _player;
    private (string Source, IReadOnlyList<string> Subtitles, IReadOnlyList<string> Audio)? _pendingOpen;
    private (IReadOnlyList<string> Subtitles, IReadOnlyList<string> Audio) _slaves = ([], []);

    public PlayerEngine(DispatcherQueue ui) => _ui = ui;

    /// <summary>Plan 5, C4: every change the UI shows (status, time, tracks, volume, speed), with what it touched.</summary>
    public event EventHandler<PlayerChange>? StateChanged;

    /// <summary>The player now, as <see cref="StateChanged"/> last told it.</summary>
    public PlayerState Current => new(State, CurrentSource, _time, _length, IsSeekable, _volume, _mute, _rate,
        AudioTrack, SubtitleTrack, _chapters);

    private long _time, _length;
    private int _chapters; // counted when the tracks change, not on every time tick

    public MediaPlayer? MediaPlayer => _player;
    public PlaybackState State { get; private set; } = PlaybackState.Idle;
    public string? CurrentSource { get; private set; }
    public long Time => _player?.Time ?? 0;
    public long Length => _player?.Length ?? 0;
    public bool IsReady => _player is not null;

    /// <summary>False for a live stream, which has no time line to move along or speed up.</summary>
    public bool IsSeekable => _player?.IsSeekable ?? false;

    /// <summary>libvlc version string, shown in About.</summary>
    public string? EngineVersion => _libVlc?.Version;

    /// <summary>
    /// Call from VideoView.Initialized: the WinUI view hands over the Direct3D
    /// swap-chain options libvlc must render into.
    /// </summary>
    public void Initialize(string[] swapChainOptions)
    {
        var started = System.Diagnostics.Stopwatch.GetTimestamp();
        Core.Initialize();
        // Developers: VLCALHULM_LIBVLC_LOG=<file> writes libvlc's own log there (which decoder, D3D11VA or not).
        var logPath = Environment.GetEnvironmentVariable("VLCALHULM_LIBVLC_LOG");
        _libVlc = new LibVLC(enableDebugLogs: !string.IsNullOrEmpty(logPath), [.. swapChainOptions, .. StartupOptions]);
        // Plan 5, C6: libvlc's messages join the app's log, as far down as Settings › Log details asks.
        _libVlc.Log += (_, e) => Log.FromLibVlc((int)e.Level, e.Module, e.Message);
        if (!string.IsNullOrEmpty(logPath))
        {
            _log = new StreamWriter(logPath, append: false) { AutoFlush = true };
            _libVlc.Log += (_, e) => { lock (_log) _log.WriteLine($"{e.Level} {e.Module}: {e.Message}"); };
        }
        _player = new MediaPlayer(_libVlc);
        Perf.Mark("libvlc-init", System.Diagnostics.Stopwatch.GetElapsedTime(started).TotalMilliseconds);

        _player.Opening += (_, _) => Post(PlaybackState.Opening);
        _player.Playing += (_, _) =>
        {
            // libvlc must not be called back from inside its own event callbacks (it can deadlock), so the
            // per-media fix-ups run on the UI thread.
            _ui.EnqueueGuarded(() =>
            {
                _player?.SetRate(_rate); // libvlc resets the rate for each new media
                if (_resumeAt > 0 && _player is { } p)
                {
                    p.Time = _resumeAt; // after Reload()
                    _resumeAt = 0;
                }
            });
            Perf.Mark("playing");
            Post(PlaybackState.Playing);
        };
        _player.Paused += (_, _) => Post(PlaybackState.Paused);
        _player.Stopped += (_, _) => Post(PlaybackState.Idle);
        _player.EndReached += (_, _) => Post(PlaybackState.Ended);
        _player.EncounteredError += (_, _) =>
        {
            Log.Error("player", $"Could not play {Log.Name(CurrentSource)}.");
            Post(PlaybackState.Error);
        };
        _player.TimeChanged += (_, e) => PostTime(e.Time);
        _player.LengthChanged += (_, _) => PostTime(_player.Time);
        _player.ESAdded += (_, _) => PostTracks();
        _player.ESDeleted += (_, _) => PostTracks();
        _player.ESSelected += (_, _) => PostTracks();
        _player.Vout += (_, _) =>
        {
            Perf.Mark("video-out");
            _ui.EnqueueGuarded(ApplyAdjust); // adjustments need a video output
        };

        ApplyEqualizer();

        if (_pendingOpen is { } pending)
        {
            _pendingOpen = null;
            Open(pending.Source, pending.Subtitles, pending.Audio);
        }
    }

    /// <summary>
    /// Plays a local path or a network URL (http, rtsp, …), with external subtitle and audio
    /// files attached as tracks; attached by the user, VLC selects them.
    /// </summary>
    public void Open(string source, IReadOnlyList<string>? subtitles = null, IReadOnlyList<string>? audio = null)
    {
        // Set first: the UI shows the video view because of it, and only a shown
        // view raises Initialized, which is what lets a pending source play.
        CurrentSource = source;
        _slaves = (subtitles ?? [], audio ?? []);
        if (_libVlc is null || _player is null)
        {
            _pendingOpen = (source, subtitles ?? [], audio ?? []); // the video view isn't ready yet
            return;
        }

        var isUrl = Uri.TryCreate(source, UriKind.Absolute, out var uri) && !uri.IsFile;
        using var media = isUrl
            ? new Media(_libVlc, uri!)
            : new Media(_libVlc, source, FromType.FromPath);
        foreach (var option in MediaOptions()) media.AddOption(option);
        foreach (var file in subtitles ?? []) media.AddSlave(MediaSlaveType.Subtitle, 4, new Uri(file).AbsoluteUri);
        foreach (var file in audio ?? []) media.AddSlave(MediaSlaveType.Audio, 4, new Uri(file).AbsoluteUri);
        Perf.Mark("open");
        _player.Play(media);
    }

    /// <summary>
    /// libvlc options given when the engine starts ("--freetype-font=…"); set before the video view is ready.
    /// </summary>
    public string[] StartupOptions { get; set; } = [];

    private long _resumeAt;

    /// <summary>Opens the current media again where it was, so per-media options (the visualizer) take effect.</summary>
    public void Reload()
    {
        if (CurrentSource is not { } source || _player is null) return;
        _resumeAt = _player.Time;
        Open(source, _slaves.Subtitles, _slaves.Audio);
    }

    /// <summary>Audio visualizer: "Disabled", "Spectrometer", "Scope", "Spectrum", "VU meter", "Goom". Applies on Reload.</summary>
    public string Visualizer { get; set; } = "Disabled";

    /// <summary>
    /// Hardware decoding (plan 6, W2): "Automatic" (libvlc picks, D3D11VA on Windows), "Direct3D 11",
    /// "DXVA 2" or "Off". Applies to the next file, or on Reload.
    /// </summary>
    public string HardwareDecoding { get; set; } = "Automatic";

    private IEnumerable<string> MediaOptions()
    {
        switch (HardwareDecoding)
        {
            case "Direct3D 11": yield return ":avcodec-hw=d3d11va"; break;
            case "DXVA 2": yield return ":avcodec-hw=dxva2"; break;
            case "Off": yield return ":avcodec-hw=none"; break;
        }
        switch (Visualizer)
        {
            case "Goom":
                yield return ":audio-visual=goom";
                break;
            case "Spectrometer" or "Scope" or "Spectrum" or "VU meter":
                yield return ":audio-visual=visual";
                yield return ":effect-list=" + (Visualizer == "VU meter" ? "vuMeter" : Visualizer.ToLowerInvariant());
                break;
        }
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
    // Each seek posts its new time: libvlc reports none while paused, and the time label and seek bar would stay put.
    public void Seek(double ratio)
    {
        if (_player is not { IsSeekable: true } player) return;
        ratio = Math.Clamp(ratio, 0, 1);
        player.Position = (float)ratio;
        PostTime((long)(ratio * player.Length));
    }

    public void SkipBy(TimeSpan delta)
    {
        if (_player is not { IsSeekable: true } player) return;
        var target = Math.Clamp(player.Time + (long)delta.TotalMilliseconds, 0, Math.Max(0, player.Length));
        player.Time = target;
        PostTime(target); // the target: Time may still read the old value
    }

    private double _volume = 1;

    /// <summary>Volume 0..1.25 (VLC allows up to 125% in its UI). Kept here, applied when the player starts.</summary>
    public double Volume
    {
        get => _volume;
        set
        {
            var volume = Math.Clamp(value, 0, 1.25);
            var changed = Math.Abs(volume - _volume) > 0.0001;
            _volume = volume;
            if (_player is not null) _player.Volume = (int)Math.Round(volume * 100);
            if (changed) Raise(PlayerParts.Audio);
        }
    }

    private bool _mute;

    /// <summary>Kept here: libvlc reports the old state for a moment after a change, and the icon read it back.</summary>
    public bool Mute
    {
        get => _mute;
        set
        {
            var changed = _mute != value;
            _mute = value;
            if (_player is not null) _player.Mute = value;
            if (changed) Raise(PlayerParts.Audio);
        }
    }

    private float _rate = 1;

    /// <summary>Playback speed (1 = normal). Kept across media, applied when each one starts.</summary>
    public double Rate
    {
        get => _rate;
        set
        {
            var rate = (float)Math.Clamp(value, 0.25, 4);
            var changed = rate != _rate;
            _rate = rate;
            _player?.SetRate(_rate);
            if (changed) Raise(PlayerParts.Rate);
        }
    }

    private float[]? _equalizer; // preamp, then the 10 bands, in dB

    /// <summary>libvlc's equalizer presets ("Flat", "Classical", "Club" …).</summary>
    public static IReadOnlyList<string> EqualizerPresets { get; } = ReadPresets();

    /// <summary>The preamp and 10 band values (dB) of a libvlc preset, or null.</summary>
    public static double[]? EqualizerPreset(string name)
    {
        var index = EqualizerPresets.ToList().IndexOf(name);
        if (index < 0) return null;
        using var eq = new Equalizer((uint)index);
        return [eq.Preamp, .. Enumerable.Range(0, (int)eq.BandCount).Select(b => (double)eq.Amp((uint)b))];
    }

    private static IReadOnlyList<string> ReadPresets()
    {
        try
        {
            Core.Initialize();
            using var eq = new Equalizer();
            return Enumerable.Range(0, (int)eq.PresetCount).Select(i => eq.PresetName((uint)i) ?? $"Preset {i + 1}").ToList();
        }
        catch (Exception e)
        {
            Log.Error("player", "libvlc could not list the audio devices.", e);
            return []; // libvlc missing: the dropdown just offers "None"
        }
    }

    /// <summary>Turns the equalizer on with these values (preamp, then the bands, in dB), or off with null.</summary>
    public void SetEqualizer(double[]? values)
    {
        _equalizer = values?.Select(v => (float)Math.Clamp(v, -20, 20)).ToArray();
        ApplyEqualizer();
    }

    private void ApplyEqualizer()
    {
        if (_player is null) return;
        if (_equalizer is not { Length: > 0 } values)
        {
            _player.UnsetEqualizer();
            return;
        }
        using var eq = new Equalizer();
        eq.SetPreamp(values[0]);
        for (uint band = 0; band < eq.BandCount && band + 1 < values.Length; band++) eq.SetAmp(values[band + 1], band);
        _player.SetEqualizer(eq);
    }

    // ───────────────────────────── Tracks ─────────────────────────────


    private static IReadOnlyList<MediaTrack> Tracks(TrackDescription[]? list) =>
        list?.Select(t => new MediaTrack(t.Id, string.IsNullOrWhiteSpace(t.Name) ? $"Track {t.Id}" : t.Name)).ToList() ?? [];

    /// <summary>libvlc lists "Disable" (id -1) first; the panels show it as "None".</summary>
    public IReadOnlyList<MediaTrack> AudioTracks => Tracks(_player?.AudioTrackDescription);
    public IReadOnlyList<MediaTrack> VideoTracks => Tracks(_player?.VideoTrackDescription);
    public IReadOnlyList<MediaTrack> SubtitleTracks => Tracks(_player?.SpuDescription);

    public int AudioTrack => _player?.AudioTrack ?? -1;
    public int VideoTrack => _player?.VideoTrack ?? -1;
    public int SubtitleTrack => _player?.Spu ?? -1;

    public void SetAudioTrack(int id) => _player?.SetAudioTrack(id);
    public void SetVideoTrack(int id) => _player?.SetVideoTrack(id);
    public void SetSubtitleTrack(int id) => _player?.SetSpu(id);

    /// <summary>Adds a subtitle file to the playing media and shows it.</summary>
    public bool AddSubtitleFile(string path) =>
        _player?.AddSlave(MediaSlaveType.Subtitle, new Uri(path).AbsoluteUri, true) ?? false;

    /// <summary>Adds an audio file (another language, a commentary) to the playing media as a track.</summary>
    public bool AddAudioFile(string path) =>
        _player?.AddSlave(MediaSlaveType.Audio, new Uri(path).AbsoluteUri, true) ?? false;

    /// <summary>Audio outputs of the default module: (id, name). The first entry is the system default.</summary>
    public IReadOnlyList<MediaTrack> AudioDevices =>
        _player?.AudioOutputDeviceEnum.Select((d, i) => new MediaTrack(i, d.Description ?? d.DeviceIdentifier ?? "", d.DeviceIdentifier)).ToList()
        ?? [];

    public string? AudioDevice => _player?.OutputDevice;

    public void SetAudioDevice(string? id)
    {
        if (_player is not null && id is not null) _player.SetOutputDevice(id);
    }

    /// <summary>Audio delay in seconds (positive = later).</summary>
    public double AudioDelay
    {
        get => (_player?.AudioDelay ?? 0) / 1_000_000.0;
        set => _player?.SetAudioDelay((long)(value * 1_000_000));
    }

    /// <summary>Subtitle delay in seconds (positive = later).</summary>
    public double SubtitleDelay
    {
        get => (_player?.SpuDelay ?? 0) / 1_000_000.0;
        set => _player?.SetSpuDelay((long)(value * 1_000_000));
    }

    /// <summary>"Mono", "Stereo", "Reverse stereo", "Left", "Right", "Dolby Surround".</summary>
    public void SetStereoMode(string mode)
    {
        if (_player is null) return;
        _player.SetChannel(mode switch
        {
            "Mono" => AudioOutputChannel.Left, // libvlc 3 has no mono downmix: one channel to both ears
            "Reverse stereo" => AudioOutputChannel.RStereo,
            "Left" => AudioOutputChannel.Left,
            "Right" => AudioOutputChannel.Right,
            "Dolby Surround" => AudioOutputChannel.Dolbys,
            _ => AudioOutputChannel.Stereo,
        });
    }

    // ───────────────────────────── Picture ─────────────────────────────

    /// <summary>"16:9", "4:3" … or null for the media's own.</summary>
    public string? AspectRatio
    {
        get => _player?.AspectRatio;
        set { if (_player is not null) _player.AspectRatio = value; }
    }

    /// <summary>Crop ratio "16:9" … or null for none.</summary>
    public string? Crop
    {
        get => _player?.CropGeometry;
        set { if (_player is not null) _player.CropGeometry = value; }
    }

    /// <summary>Zoom factor: 0 fits the window, 1 is the original size.</summary>
    public float Zoom
    {
        get => _player?.Scale ?? 0;
        set { if (_player is not null) _player.Scale = value; }
    }

    private float[]? _adjust; // hue (deg), brightness, contrast, saturation, gamma

    /// <summary>
    /// Picture adjustments, each 0..1 from the sliders (0.5 = unchanged), or null to turn them off.
    /// Mapped to libvlc's ranges: hue −180..180, brightness/contrast/saturation 0..2, gamma 0.01..10 (log).
    /// </summary>
    public void SetAdjust(double hue, double brightness, double contrast, double saturation, double gamma)
    {
        _adjust =
        [
            (float)(hue * 360 - 180),
            (float)(brightness * 2),
            (float)(contrast * 2),
            (float)(saturation * 2),
            (float)Math.Pow(10, gamma * 2 - 1), // 0.5 → 1
        ];
        ApplyAdjust();
    }

    private void ApplyAdjust()
    {
        if (_player is null || _adjust is null) return;
        var neutral = Math.Abs(_adjust[0]) < 0.5 && _adjust.Skip(1).All(v => Math.Abs(v - 1) < 0.01);
        _player.SetAdjustInt(VideoAdjustOption.Enable, neutral ? 0 : 1);
        if (neutral) return;
        _player.SetAdjustFloat(VideoAdjustOption.Hue, _adjust[0]);
        _player.SetAdjustFloat(VideoAdjustOption.Brightness, _adjust[1]);
        _player.SetAdjustFloat(VideoAdjustOption.Contrast, _adjust[2]);
        _player.SetAdjustFloat(VideoAdjustOption.Saturation, _adjust[3]);
        _player.SetAdjustFloat(VideoAdjustOption.Gamma, _adjust[4]);
    }

    // ───────────────────────────── Chapters ─────────────────────────────

    /// <summary>Chapters of the current title: name and start (ms).</summary>
    public IReadOnlyList<(string Name, long Start)> Chapters =>
        _player?.FullChapterDescriptions(-1).Select((c, i) => (string.IsNullOrWhiteSpace(c.Name) ? $"Chapter {i + 1}" : c.Name!, c.TimeOffset)).ToList()
        ?? [];

    public void SeekTo(long milliseconds)
    {
        if (_player is not { IsSeekable: true } player) return;
        var target = Math.Max(0, milliseconds);
        player.Time = target;
        PostTime(target);
    }

    /// <summary>Saves the current video frame, at its own size, as a PNG. False when there is no video.</summary>
    /// <summary>
    /// One frame on (libvlc's own step, which pauses) or back. libvlc 3 cannot step back,
    /// so that pauses and seeks one frame's length earlier.
    /// </summary>
    public void StepFrame(int direction)
    {
        if (_player is not { } player) return;
        if (direction > 0) { player.NextFrame(); return; }
        if (player.IsPlaying) player.SetPause(true);
        var fps = player.Fps > 1 ? player.Fps : 25;
        player.Time = Math.Max(0, player.Time - (long)Math.Ceiling(1000 / fps));
    }

    /// <summary>
    /// Writes the current frame to <paramref name="path"/> as PNG. A width and height of 0 keep the video's
    /// own size; otherwise libvlc scales the frame to them.
    /// </summary>
    public bool TakeSnapshot(string path, uint width = 0, uint height = 0) =>
        _player is { } player && player.TakeSnapshot(0, path, width, height);

    /// <summary>One stream of a file, as libvlc's parser reads it (plan 1 note 18). Zero where it does not say.</summary>
    public sealed record StreamFacts(string Kind, string Codec, string? Language, string? Description,
        int Width, int Height, double FrameRate, int Channels, int SampleRate, long Bitrate);

    /// <summary>What libvlc's parser reads from a file: its length in ms, its streams, and its tags.</summary>
    public sealed record MediaFacts(long Duration, IReadOnlyList<StreamFacts> Streams, IReadOnlyDictionary<string, string> Tags);

    private static readonly (MetadataType Type, string Name)[] FactTags =
    [
        (MetadataType.Title, "Title"), (MetadataType.Artist, "Artist"), (MetadataType.Album, "Album"),
        (MetadataType.AlbumArtist, "Album artist"), (MetadataType.Genre, "Genre"), (MetadataType.Date, "Date"),
        (MetadataType.TrackNumber, "Track"), (MetadataType.Copyright, "Copyright"), (MetadataType.Publisher, "Publisher"),
        (MetadataType.EncodedBy, "Encoded by"), (MetadataType.Description, "Description"),
    ];

    /// <summary>Reads a local file's streams and tags without playing it; null when libvlc can't parse it in 5 s.</summary>
    public async Task<MediaFacts?> ParseAsync(string path)
    {
        // The player's libvlc comes with the video view; before that (the library at start-up) a quiet one
        // of its own reads the file.
        var vlc = _libVlc ?? await Task.Run(() =>
        {
            Core.Initialize();
            return _parserVlc ??= new LibVLC("--no-video", "--no-audio", "--quiet");
        });
        using var media = new Media(vlc, path, FromType.FromPath);
        var status = await media.Parse(MediaParseOptions.ParseLocal, 5000);
        if (status != MediaParsedStatus.Done) return null;
        var streams = new List<StreamFacts>();
        foreach (var track in media.Tracks)
        {
            var kind = track.TrackType switch { TrackType.Video => "Video", TrackType.Audio => "Audio", TrackType.Text => "Subtitles", _ => null };
            if (kind is null) continue;
            var codec = media.CodecDescription(track.TrackType, track.Codec);
            if (string.IsNullOrWhiteSpace(codec)) codec = FourCc(track.Codec);
            var video = track.TrackType == TrackType.Video ? track.Data.Video : default;
            var audio = track.TrackType == TrackType.Audio ? track.Data.Audio : default;
            streams.Add(new StreamFacts(kind, codec, NullIfEmpty(track.Language), NullIfEmpty(track.Description),
                (int)video.Width, (int)video.Height, video.FrameRateDen > 0 ? (double)video.FrameRateNum / video.FrameRateDen : 0,
                (int)audio.Channels, (int)audio.Rate, track.Bitrate));
        }
        var tags = new Dictionary<string, string>();
        foreach (var (type, name) in FactTags)
        {
            if (media.Meta(type) is { Length: > 0 } value) tags[name] = value;
        }
        return new MediaFacts(media.Duration, streams, tags);

        static string? NullIfEmpty(string? text) => string.IsNullOrWhiteSpace(text) ? null : text.Trim();
        static string FourCc(uint code) =>
            new string([(char)(code & 0xFF), (char)((code >> 8) & 0xFF), (char)((code >> 16) & 0xFF), (char)(code >> 24)]).Trim('\0', ' ');
    }

    /// <summary>Frames read by <see cref="GrabFramesAsync"/>: all the same size, BGRA, null where one did not come.</summary>
    public sealed record FrameGrab(int Width, int Height, IReadOnlyList<byte[]?> Frames);

    /// <summary>
    /// Plan 1 note 3: pictures of a local file at the given times, at most <paramref name="maxWidth"/> x
    /// <paramref name="maxHeight"/>, read by a second libvlc player that has no window and no sound, seeks to
    /// key frames only and decodes in software, on a worker thread. Null when the file shows no picture.
    /// </summary>
    public Task<FrameGrab?> GrabFramesAsync(string path, IReadOnlyList<long> times, int maxWidth, int maxHeight, CancellationToken token) =>
        _libVlc is { } vlc
            ? Task.Run(() => new FrameGrabber(vlc, maxWidth, maxHeight).Run(path, times, token), token)
            : Task.FromResult<FrameGrab?>(null);

    /// <summary>One run of GrabFramesAsync: libvlc draws into memory through its video callbacks.</summary>
    private sealed class FrameGrabber(LibVLC vlc, int maxWidth, int maxHeight)
    {
        private readonly AutoResetEvent _shown = new(false);
        private IntPtr _buffer;
        private int _width, _height, _bytes;
        private volatile byte[]? _frame;
        // Kept in fields: libvlc holds these callbacks for as long as the player lives.
        private MediaPlayer.LibVLCVideoFormatCb? _format;
        private MediaPlayer.LibVLCVideoLockCb? _lock;
        private MediaPlayer.LibVLCVideoDisplayCb? _display;

        public FrameGrab? Run(string path, IReadOnlyList<long> times, CancellationToken token)
        {
            _format = Format;
            _lock = (_, planes) => { Marshal.WriteIntPtr(planes, _buffer); return IntPtr.Zero; };
            _display = (_, _) =>
            {
                if (_frame != null || _width == 0) return; // only the first picture of each opening
                var frame = new byte[_width * _height * 4];
                Marshal.Copy(_buffer, frame, 0, frame.Length); // copied here, before the next picture can overwrite it
                _frame = frame;
                _shown.Set();
            };
            try
            {
                using var player = new MediaPlayer(vlc) { Mute = true };
                player.SetVideoFormatCallbacks(_format, null);
                player.SetVideoCallbacks(_lock, null, _display);
                var frames = new List<byte[]?>(times.Count);
                var any = false;
                foreach (var time in times)
                {
                    if (token.IsCancellationRequested) break;
                    // Each sample is its own opening at :start-time. Seeking a paused player is not
                    // reliable in libvlc 3: after a few dozen seeks it keeps redrawing one old picture.
                    using var media = new Media(vlc, path, FromType.FromPath);
                    foreach (var option in new[] { ":no-audio", ":no-spu", ":avcodec-hw=none", ":no-sub-autodetect-file",
                                                   FormattableString.Invariant($":start-time={(time + 100) / 1000.0:0.###}") })
                        media.AddOption(option);
                    _frame = null;
                    _shown.Reset();
                    player.Media = media;
                    player.Play();
                    var shown = _shown.WaitOne(TimeSpan.FromSeconds(any ? 3 : 5));
                    player.Stop();
                    if (!shown && !any) return null; // no picture at the start: an audio file, or a format libvlc cannot draw here
                    any |= shown;
                    frames.Add(shown ? _frame : null);
                }
                return token.IsCancellationRequested ? null : new FrameGrab(_width, _height, frames);
            }
            finally
            {
                if (_buffer != IntPtr.Zero) Marshal.FreeHGlobal(_buffer);
                _shown.Dispose();
            }
        }

        /// <summary>RV32 (BGRA), scaled by libvlc to fit the box with the picture's shape kept.</summary>
        private uint Format(ref IntPtr opaque, IntPtr chroma, ref uint width, ref uint height, ref uint pitches, ref uint lines)
        {
            Marshal.Copy("RV32"u8.ToArray(), 0, chroma, 4);
            var scale = Math.Min((double)maxWidth / Math.Max(1, width), (double)maxHeight / Math.Max(1, height));
            _width = Math.Max(2, (int)Math.Round(width * scale / 2) * 2);
            _height = Math.Max(2, (int)Math.Round(height * scale / 2) * 2);
            width = (uint)_width;
            height = (uint)_height;
            pitches = (uint)(_width * 4);
            lines = (uint)_height;
            // A new size can come mid-file; the buffer follows it.
            if (_buffer != IntPtr.Zero && _bytes < _width * _height * 4) { Marshal.FreeHGlobal(_buffer); _buffer = IntPtr.Zero; }
            if (_buffer == IntPtr.Zero) { _bytes = _width * _height * 4; _buffer = Marshal.AllocHGlobal(_bytes); }
            return 1;
        }
    }

    /// <summary>The picture's size in pixels, (0, 0) without a video track.</summary>
    public (uint Width, uint Height) VideoSize
    {
        get
        {
            uint width = 0, height = 0;
            return _player is { } player && player.Size(0, ref width, ref height) ? (width, height) : (0, 0);
        }
    }

    private void Post(PlaybackState state) => _ui.EnqueueGuarded(() =>
    {
        State = state;
        Raise(PlayerParts.Status);
    });

    private void PostTracks() => _ui.EnqueueGuarded(() =>
    {
        _chapters = Chapters.Count;
        Raise(PlayerParts.Tracks);
    });

    private void PostTime(long time)
    {
        var length = _player?.Length ?? 0;
        _ui.EnqueueGuarded(() =>
        {
            (_time, _length) = (time, length);
            Raise(PlayerParts.Time);
        });
    }

    /// <summary>On the UI thread: the setters are called there, and the libvlc events are posted there first.</summary>
    private void Raise(PlayerParts what) => StateChanged?.Invoke(this, new PlayerChange(Current, what));

    private StreamWriter? _log;

    public void Dispose()
    {
        _player?.Stop();
        _player?.Dispose();
        _libVlc?.Dispose();
        _parserVlc?.Dispose();
        _log?.Dispose();
    }
}
