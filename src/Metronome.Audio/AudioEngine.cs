using System;
using System.Runtime.Versioning;
using System.Threading.Tasks;
using Metronome.Core;
using NAudio.Wave;

namespace Metronome.Audio;

/// <summary>
/// Playback engine: one WASAPI shared / event-driven pipeline (NAudio 3 <c>WasapiPlayer</c>).
/// The device pulls samples from <see cref="MetronomeSampleProvider"/>; the UI only sends
/// immutable snapshots and reads back the slot indicator. No DispatcherTimer, Task.Delay or
/// Thread.Sleep takes part in click generation.
/// </summary>
[SupportedOSPlatform("windows")]
public sealed class AudioEngine : IDisposable, IAsyncDisposable
{
    /// <summary>Internal render sample rate; WASAPI shared mode converts to the device mix format.</summary>
    public const int RenderSampleRate = 48_000;

    /// <summary>
    /// Shared-mode WASAPI latency. 50 ms is a conservative, reliable value (default is 200 ms);
    /// it can be lowered only after testing against underruns/pops (see README).
    /// </summary>
    public const int LatencyMilliseconds = 50;

    private readonly ClickCache _cache = new(RenderSampleRate);
    private readonly SlotScheduler _scheduler;
    private readonly MetronomeSampleProvider _provider;
    private readonly object _gate = new();

    private IWavePlayer? _player;
    private bool _stoppedHooked;

    public AudioEngine() : this(MetronomeSettings.CreateDefault()) { }

    public AudioEngine(MetronomeSettings initial)
    {
        _scheduler = new SlotScheduler(RenderSampleRate, initial);
        _provider = new MetronomeSampleProvider(_cache, _scheduler);
    }

    public bool IsPlaying { get; private set; }

    /// <summary>Current slot (0-based) for the visual indicator, -1 when idle. Polling only: never drives the clock.</summary>
    public int CurrentSlot => _provider.LastSlotIndex;

    /// <summary>Raised on device failures with a user-readable (Italian) message. Never throws to the caller.</summary>
    public event EventHandler<string>? EngineError;

    /// <summary>Raised when playback stopped unexpectedly (device unplugged, driver error).</summary>
    public event EventHandler? PlaybackEnded;

    /// <summary>Starts playback from slot 1 of the next bar with the given snapshot.</summary>
    public void Start(MetronomeSettings settings)
    {
        settings.Validate();
        lock (_gate)
        {
            try
            {
                StopCore();
                DestroyPlayer(); // WasapiPlayer cannot be re-initialized: rebuild it on every Start

                _scheduler.Reset(settings);
                _provider.Reset();
                _provider.ApplyMasterVolume(settings.MasterVolume, muted: false);

                _player = new WasapiPlayerBuilder()
                    .WithEventSync()
                    .WithLatency(LatencyMilliseconds)
                    .WithMmcssThreadPriority("Pro Audio")
                    .Build();
                _player.PlaybackStopped += OnPlaybackStopped;
                _stoppedHooked = true;

                _player.Init(_provider);
                _player.Play();
                IsPlaying = true;
            }
            catch (Exception ex)
            {
                IsPlaying = false;
                DestroyPlayer();
                EngineError?.Invoke(this, $"Dispositivo audio non disponibile: {ex.Message}");
            }
        }
    }

    /// <summary>Stops immediately: no new clicks are produced and the pending tail is dropped (no ghost clicks).</summary>
    public void Stop()
    {
        lock (_gate)
        {
            StopCore();
        }
    }

    private void StopCore()
    {
        if (_player is not null && IsPlaying)
        {
            try { _player.Stop(); }
            catch (Exception ex) { EngineError?.Invoke(this, $"Errore durante lo stop: {ex.Message}"); }
        }
        IsPlaying = false;
        _provider.Flush();
    }

    private void DestroyPlayer()
    {
        if (_player is null) return;
        if (_stoppedHooked)
        {
            _player.PlaybackStopped -= OnPlaybackStopped;
            _stoppedHooked = false;
        }
        try { _player.Dispose(); }
        catch (Exception) { /* teardown is best-effort */ }
        _player = null;
    }

    /// <summary>
    /// Applies a new settings snapshot during playback: musical changes take effect from the
    /// next slot, meter changes from the next bar start. The device is never restarted.
    /// </summary>
    public void Update(MetronomeSettings settings)
    {
        settings.Validate();
        if (IsPlaying)
            _scheduler.RequestSettings(settings);
        _provider.ApplyMasterVolume(settings.MasterVolume, muted: false);
    }

    /// <summary>Immediate master volume/mute change (no slot-boundary wait, no device restart).</summary>
    public void SetMasterVolume(double volume, bool muted)
        => _provider.ApplyMasterVolume(volume, muted);

    private void OnPlaybackStopped(object? sender, StoppedEventArgs e)
    {
        if (e.Exception is not null)
        {
            IsPlaying = false;
            _provider.Flush();
            EngineError?.Invoke(this, $"Il dispositivo audio si e interrotto: {e.Exception.Message}");
            PlaybackEnded?.Invoke(this, EventArgs.Empty);
        }
    }

    public void Dispose()
    {
        lock (_gate)
        {
            StopCore();
            DestroyPlayer();
        }
        GC.SuppressFinalize(this);
    }

    public async ValueTask DisposeAsync()
    {
        IWavePlayer? player;
        lock (_gate)
        {
            StopCore();
            if (_player is not null && _stoppedHooked)
                _player.PlaybackStopped -= OnPlaybackStopped;
            _stoppedHooked = false;
            player = _player;
            _player = null;
        }
        if (player is IAsyncDisposable asyncDisposable)
            await asyncDisposable.DisposeAsync().ConfigureAwait(false);
        else
            player?.Dispose();
        GC.SuppressFinalize(this);
    }
}
