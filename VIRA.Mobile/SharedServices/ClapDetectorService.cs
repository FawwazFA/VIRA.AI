namespace VIRA.Mobile.SharedServices;

/// <summary>
/// Detects double-clap (2 sharp audio spikes within a short window) from the microphone.
/// Works on all platforms — uses IAudioRecorder for platform-specific audio capture.
///
/// Algorithm:
///   1. Continuously sample audio in small chunks (50ms)
///   2. Calculate RMS amplitude of each chunk
///   3. A "clap" = RMS spike above threshold after a quiet period
///   4. Two claps within ClapWindowMs = double-clap detected → fire ClapDetected event
///
/// Tuning:
///   - ClapThreshold: raise if too many false positives, lower if claps not detected
///   - ClapWindowMs:  max time between two claps (default 800ms)
///   - SilenceThreshold: RMS below this = silence between claps
/// </summary>
public class ClapDetectorService : IDisposable
{
    // ── Events ────────────────────────────────────────────────────────────────
    /// <summary>Fired when a double-clap is detected. Always raised on a background thread.</summary>
    public event Action? ClapDetected;

    /// <summary>Fired when the detector starts or stops listening.</summary>
    public event Action<bool>? ListeningStateChanged;

    // ── Tuning parameters ─────────────────────────────────────────────────────
    /// <summary>RMS amplitude (0–1) that counts as a clap spike. Default: 0.25</summary>
    public float ClapThreshold { get; set; } = 0.25f;

    /// <summary>RMS below this = silence. Default: 0.05</summary>
    public float SilenceThreshold { get; set; } = 0.05f;

    /// <summary>Max milliseconds between two claps to count as double-clap. Default: 800ms</summary>
    public int ClapWindowMs { get; set; } = 800;

    /// <summary>Min milliseconds between two claps (avoid counting one clap twice). Default: 100ms</summary>
    public int MinClapIntervalMs { get; set; } = 100;

    /// <summary>Audio chunk size in milliseconds. Smaller = more responsive but more CPU. Default: 40ms</summary>
    public int ChunkMs { get; set; } = 40;

    // ── State ─────────────────────────────────────────────────────────────────
    public bool IsListening { get; private set; }
    public bool IsPaused { get; private set; }

    private CancellationTokenSource? _cts;
    private DateTime _lastClapTime = DateTime.MinValue;
    private int _clapCount = 0;
    private bool _wasAboveThreshold = false;
    private int _warmupChunksRemaining = 0;
    private float _noiseFloor = 0.02f;

    // ── Audio capture ─────────────────────────────────────────────────────────
    // Platform-specific audio capture — injected or created internally
    private readonly IClapAudioSource _audioSource;

    public ClapDetectorService(IClapAudioSource audioSource)
    {
        _audioSource = audioSource;
    }

    // ─── Public API ───────────────────────────────────────────────────────────

    /// <summary>Start listening for claps in the background.</summary>
    public void Start()
    {
        if (IsListening) return;

        _cts = new CancellationTokenSource();
        IsListening = true;
        _warmupChunksRemaining = 6;
        _noiseFloor = Math.Max(0.01f, SilenceThreshold);
        ListeningStateChanged?.Invoke(true);

        Task.Run(() => ListenLoopAsync(_cts.Token));
        Log("🎤 Clap detector started");
    }

    /// <summary>Stop listening.</summary>
    public void Stop()
    {
        if (!IsListening) return;

        _cts?.Cancel();
        IsListening = false;
        IsPaused = false;
        ListeningStateChanged?.Invoke(false);
        Log("⏹️ Clap detector stopped");
    }

    /// <summary>Pause listening temporarily (stops audio source but keeps state for quick resume).</summary>
    public async Task PauseAsync()
    {
        if (!IsListening || IsPaused) return;

        IsPaused = true;
        await _audioSource.StopAsync();
        Log("⏸️ Clap detector paused");
    }

    /// <summary>Resume listening after a pause.</summary>
    public async Task ResumeAsync()
    {
        if (!IsListening || !IsPaused) return;

        IsPaused = false;
        _warmupChunksRemaining = 6;
        await _audioSource.StartAsync(_cts?.Token ?? CancellationToken.None);
        Log("▶️ Clap detector resumed");
    }

    // ─── Detection loop ───────────────────────────────────────────────────────

    private async Task ListenLoopAsync(CancellationToken ct)
    {
        try
        {
            await _audioSource.StartAsync(ct);
            // Console.WriteLine("[ClapDetector] ✅ Audio source started, listening...");

            var chunkCount = 0;
            while (!ct.IsCancellationRequested)
            {
                var chunk = await _audioSource.ReadChunkAsync(ChunkMs, ct);
                if (chunk == null || chunk.Length == 0) continue;

                chunkCount++;
                var rms = CalculateRms(chunk);

                if (chunkCount <= 5)
                    // Console.WriteLine($"[ClapDetector] Chunk {chunkCount}: {chunk.Length} samples, RMS={rms:F4}");

                if (_warmupChunksRemaining > 0)
                {
                    _warmupChunksRemaining--;
                    continue;
                }

                ProcessAmplitude(rms);
            }
        }
        catch (OperationCanceledException)
        {
            // Normal stop
        }
        catch (Exception ex)
        {
            // Console.WriteLine($"[ClapDetector] ❌ Error: {ex.Message}");
        }
        finally
        {
            await _audioSource.StopAsync();
        }
    }

    private void ProcessAmplitude(float rms)
    {
        var now = DateTime.UtcNow;
        var dynamicThreshold = GetDynamicClapThreshold();
        var releaseThreshold = Math.Max(SilenceThreshold, dynamicThreshold * 0.55f);

        if (!_wasAboveThreshold)
            _noiseFloor = (_noiseFloor * 0.92f) + (rms * 0.08f);

        // Detect rising edge: was quiet, now loud = clap onset
        if (!_wasAboveThreshold && rms >= dynamicThreshold)
        {
            _wasAboveThreshold = true;

            var msSinceLast = (now - _lastClapTime).TotalMilliseconds;

            if (msSinceLast >= MinClapIntervalMs)
            {
                if (_clapCount == 0)
                {
                    // First clap
                    _clapCount = 1;
                    _lastClapTime = now;
                    Log($"👏 Clap 1 detected (RMS={rms:F3})");
                }
                else if (_clapCount == 1 && msSinceLast <= ClapWindowMs)
                {
                    // Second clap within window → double-clap!
                    _clapCount = 0;
                    _lastClapTime = DateTime.MinValue;
                    Log($"👏👏 DOUBLE CLAP! (interval={msSinceLast:F0}ms, RMS={rms:F3})");
                    Task.Run(() => ClapDetected?.Invoke());
                }
                else
                {
                    // Too slow — reset, this becomes first clap
                    _clapCount = 1;
                    _lastClapTime = now;
                    Log($"👏 Clap reset (was too slow: {msSinceLast:F0}ms), new clap 1");
                }
            }
        }
        else if (_wasAboveThreshold && rms < releaseThreshold)
        {
            // Falling edge: back to silence
            _wasAboveThreshold = false;
        }

        // Reset if first clap was too long ago
        if (_clapCount == 1 && (now - _lastClapTime).TotalMilliseconds > ClapWindowMs * 2)
        {
            _clapCount = 0;
            Log("👏 Clap 1 expired (timeout)");
        }
    }

    // ─── Helpers ──────────────────────────────────────────────────────────────

    /// <summary>Calculate Root Mean Square amplitude of a PCM-16 buffer (range 0–1).</summary>
    private static float CalculateRms(short[] samples)
    {
        if (samples.Length == 0) return 0f;

        double sumSquares = 0;
        foreach (var s in samples)
            sumSquares += (double)s * s;

        return (float)Math.Sqrt(sumSquares / samples.Length) / short.MaxValue;
    }

    private float GetDynamicClapThreshold()
    {
        var adaptive = _noiseFloor * 2.2f;
        return Math.Clamp(Math.Max(ClapThreshold, adaptive), 0.08f, 0.85f);
    }

    private static void Log(string msg) =>
        System.Diagnostics.Debug.WriteLine($"[ClapDetector] {msg}");

    public void Dispose()
    {
        Stop();
        _cts?.Dispose();
    }
}

/// <summary>
/// Abstraction for continuous low-latency audio capture used by ClapDetectorService.
/// Separate from IAudioRecorder (which records full utterances for STT).
/// </summary>
public interface IClapAudioSource
{
    Task StartAsync(CancellationToken ct);
    Task<short[]?> ReadChunkAsync(int chunkMs, CancellationToken ct);
    Task StopAsync();
    Task PauseAsync();
    Task ResumeAsync();
}
