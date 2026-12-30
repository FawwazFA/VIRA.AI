#if !__ANDROID__
using System.Globalization;
using System.Diagnostics;
using VIRA.Mobile.SharedServices;

namespace VIRA.Mobile.Services;

/// <summary>
/// Cross-platform clap audio source.
/// Linux: spawns 'arecord' (ALSA) process for real-time PCM capture.
/// Windows/macOS: uses NAudio WaveInEvent.
/// </summary>
public class DesktopClapAudioSource : IClapAudioSource, IDisposable
{
    private const int PreferredSampleRate = 16000;
    private const int Channels = 1;
    private const int BitsPerSample = 16;

    private readonly System.Collections.Concurrent.ConcurrentQueue<short[]> _chunks = new();
    private float _audioGain = 1.8f;
    private CancellationTokenSource? _cts;
    private Task? _captureTask;

    // Linux: arecord process
    private Process? _arecordProcess;
    private string? _cachedArecordDevice;

    // Windows/macOS: NAudio
    private NAudio.Wave.WaveInEvent? _waveIn;
    private int _activeBitsPerSample = 16;
    private int _linuxRestarting = 0;

    public Task StartAsync(CancellationToken ct)
    {
        _chunks.Clear();
        _audioGain = ReadGainFromEnvironment();
        _cts = CancellationTokenSource.CreateLinkedTokenSource(ct);

        var isLinux = OperatingSystem.IsLinux();

        if (isLinux)
        {
            StartArecord(_cts.Token);
        }
        else
        {
            StartWaveIn();
        }

        return Task.CompletedTask;
    }

    // ─── Linux: arecord ────────────────────────────────────────────────────────

    private void StartArecord(CancellationToken ct, bool useCachedDevice = false)
    {
        var device = useCachedDevice && !string.IsNullOrEmpty(_cachedArecordDevice)
            ? _cachedArecordDevice
            : ResolveArecordDevice();
        _cachedArecordDevice = device;
        var format = $"-f S16_LE -r {PreferredSampleRate} -c {Channels}";
        var args = $"{device} {format} -t raw";

        var psi = new ProcessStartInfo
        {
            FileName = "arecord",
            Arguments = args,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true
        };

        try
        {
            _arecordProcess = Process.Start(psi);
            if (_arecordProcess == null || _arecordProcess.HasExited)
            {
                var stderr = _arecordProcess?.StandardError.ReadToEnd() ?? "null process";
                TryFallbackArecord(ct);
                return;
            }

            // Drain stderr to prevent deadlocks
            _ = Task.Run(() =>
            {
                try { _arecordProcess.StandardError.ReadToEnd(); } catch { }
            }, ct);
        }
        catch (Exception ex)
        {
            TryFallbackArecord(ct);
            return;
        }

        _captureTask = Task.Run(() => ReadArecordStream(ct), ct);
    }

    private void TryFallbackArecord(CancellationToken ct)
    {
        var psi = new ProcessStartInfo
        {
            FileName = "arecord",
            Arguments = $"-f S16_LE -r {PreferredSampleRate} -c {Channels} -t raw",
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true
        };

        try
        {
            _arecordProcess = Process.Start(psi);
            if (_arecordProcess != null && !_arecordProcess.HasExited)
            {
                _captureTask = Task.Run(() => ReadArecordStream(ct), ct);
                return;
            }

            var stderr = _arecordProcess?.StandardError.ReadToEnd() ?? "null process";
        }
        catch (Exception ex)
        {
        }

        // Console.WriteLine("[DesktopClapAudio] No audio capture available");
    }

    private void ReadArecordStream(CancellationToken ct)
    {
        try
        {
            var stream = _arecordProcess?.StandardOutput.BaseStream;
            if (stream == null)
            {
                // Console.WriteLine("[DesktopClapAudio] ❌ arecord stream is null");
                return;
            }

            // Console.WriteLine("[DesktopClapAudio] Reading audio stream from arecord...");

            var buffer = new byte[PreferredSampleRate * Channels * (BitsPerSample / 8) / 25]; // ~40ms
            int totalChunks = 0;

            while (!ct.IsCancellationRequested && _arecordProcess != null && !_arecordProcess.HasExited)
            {
                int totalRead = 0;
                while (totalRead < buffer.Length)
                {
                    var read = stream.Read(buffer, totalRead, buffer.Length - totalRead);
                    if (read == 0)
                    {
                        // Console.WriteLine("[DesktopClapAudio] arecord stream ended (read=0)");
                        RestartLinuxCaptureIfNeeded(ct);
                        return;
                    }
                    totalRead += read;
                    if (ct.IsCancellationRequested) return;
                }

                totalChunks++;
                var samples = ConvertPcm16To16(buffer, totalRead, _audioGain);
                if (samples.Length > 0)
                {
                    _chunks.Enqueue(samples);
                    if (totalChunks <= 3)
                    {
                        var rms = CalculateRms(samples);
                        // Console.WriteLine($"[DesktopClapAudio] Chunk {totalChunks}: {samples.Length} samples, RMS={rms:F4}");
                    }
                }
            }
        }
        catch (OperationCanceledException)
        {
            // Console.WriteLine("[DesktopClapAudio] arecord read cancelled");
        }
        catch (Exception ex)
        {
            // Console.WriteLine($"[DesktopClapAudio] arecord read error: {ex.Message}");
            RestartLinuxCaptureIfNeeded(ct);
        }
    }

    private void RestartLinuxCaptureIfNeeded(CancellationToken ct)
    {
        if (!OperatingSystem.IsLinux() || ct.IsCancellationRequested)
            return;

        if (Interlocked.CompareExchange(ref _linuxRestarting, 1, 0) != 0)
            return;

        _ = Task.Run(async () =>
        {
            try
            {
                try
                {
                    if (_arecordProcess != null && !_arecordProcess.HasExited)
                        _arecordProcess.Kill(true);
                }
                catch { }

                await Task.Delay(250, ct).ConfigureAwait(false);
                if (ct.IsCancellationRequested) return;

                // Console.WriteLine("[DesktopClapAudio] Restarting arecord capture...");
                StartArecord(ct);
            }
            catch (OperationCanceledException) { }
            finally
            {
                Interlocked.Exchange(ref _linuxRestarting, 0);
            }
        }, ct);
    }

    private static float CalculateRms(short[] samples)
    {
        if (samples.Length == 0) return 0f;
        double sumSquares = 0;
        foreach (var s in samples)
            sumSquares += (double)s * s;
        return (float)Math.Sqrt(sumSquares / samples.Length) / short.MaxValue;
    }

    private static string ResolveArecordDevice()
    {
        var envDevice = Environment.GetEnvironmentVariable("VIRA_CLAP_ADEVICE");
        if (!string.IsNullOrWhiteSpace(envDevice))
            return $"-D {envDevice}";

        try
        {
            var psi = new ProcessStartInfo
            {
                FileName = "arecord",
                Arguments = "-l",
                RedirectStandardOutput = true,
                UseShellExecute = false,
                CreateNoWindow = true
            };

            using var proc = Process.Start(psi);
            if (proc == null) return "";

            var output = proc.StandardOutput.ReadToEnd();
            proc.WaitForExit(3000);

            string? bestDevice = null;
            var bestScore = -1;

            foreach (var line in output.Split('\n'))
            {
                var l = line.ToLowerInvariant();
                if (!l.Contains("capture") && !l.Contains("dmic") && !l.Contains("mic")) continue;

                var match = System.Text.RegularExpressions.Regex.Match(line, @"card (\d+).*device (\d+)");
                if (match.Success)
                {
                    var hwId = $"plughw:{match.Groups[1].Value},{match.Groups[2].Value}";
                    var score = 0;
                    if (l.Contains("dmic")) score += 30;
                    if (l.Contains("array")) score += 20;
                    if (l.Contains("microphone") || l.Contains("mic")) score += 15;
                    if (score > bestScore)
                    {
                        bestScore = score;
                        bestDevice = hwId;
                    }
                }
            }

            if (bestDevice != null)
                return $"-D {bestDevice}";
        }
        catch { }

        return "";
    }

    // ─── Windows/macOS: NAudio WaveInEvent ──────────────────────────────────────

    private void StartWaveIn()
    {
        var selectedDevice = ResolveWaveInDevice();
        var formatCandidates = new[]
        {
            new NAudio.Wave.WaveFormat(PreferredSampleRate, 16, Channels),
            new NAudio.Wave.WaveFormat(PreferredSampleRate, 32, Channels),
            new NAudio.Wave.WaveFormat(44100, 16, Channels),
            new NAudio.Wave.WaveFormat(48000, 16, Channels)
        };

        Exception? lastException = null;
        foreach (var format in formatCandidates)
        {
            try
            {
                _waveIn = new NAudio.Wave.WaveInEvent
                {
                    DeviceNumber = selectedDevice,
                    WaveFormat = format,
                    BufferMilliseconds = 40
                };

                _activeBitsPerSample = format.BitsPerSample;
                _waveIn.DataAvailable += OnWaveInDataAvailable;
                _waveIn.StartRecording();
                Debug($"[DesktopClapAudio] Started WaveIn device={selectedDevice} format={format.SampleRate}Hz/{format.BitsPerSample}bit gain={_audioGain:F2}");
                return;
            }
            catch (Exception ex)
            {
                lastException = ex;
                if (_waveIn != null)
                {
                    _waveIn.DataAvailable -= OnWaveInDataAvailable;
                    _waveIn.Dispose();
                    _waveIn = null;
                }
            }
        }

        throw new InvalidOperationException("Failed to start desktop clap capture with all supported audio formats.", lastException);
    }

    private void OnWaveInDataAvailable(object? _, NAudio.Wave.WaveInEventArgs e)
    {
        if (e.BytesRecorded == 0) return;

        short[] samples = _activeBitsPerSample switch
        {
            32 => ConvertPcm32To16(e.Buffer, e.BytesRecorded, _audioGain),
            _ => ConvertPcm16To16(e.Buffer, e.BytesRecorded, _audioGain)
        };

        if (samples.Length > 0)
            _chunks.Enqueue(samples);
    }

    private static int ResolveWaveInDevice()
    {
        var raw = Environment.GetEnvironmentVariable("VIRA_CLAP_DEVICE_NUMBER");
        if (int.TryParse(raw, out var explicitDevice) && explicitDevice >= 0 && explicitDevice < NAudio.Wave.WaveInEvent.DeviceCount)
            return explicitDevice;

        var bestIndex = 0;
        var bestScore = int.MinValue;

        for (var i = 0; i < NAudio.Wave.WaveInEvent.DeviceCount; i++)
        {
            var caps = NAudio.Wave.WaveInEvent.GetCapabilities(i);
            var name = caps.ProductName ?? string.Empty;
            var score = ScoreDeviceName(name);
            if (score > bestScore)
            {
                bestScore = score;
                bestIndex = i;
            }
        }

        return bestIndex;
    }

    // ─── Shared ────────────────────────────────────────────────────────────────

    public async Task<short[]?> ReadChunkAsync(int chunkMs, CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            if (_chunks.TryDequeue(out var chunk))
                return chunk;

            await Task.Delay(10, ct).ConfigureAwait(false);
        }
        return null;
    }

    public Task StopAsync()
    {
        try
        {
            _cts?.Cancel();
        }
        catch { }

        if (OperatingSystem.IsLinux())
        {
            try
            {
                if (_arecordProcess != null && !_arecordProcess.HasExited)
                {
                    _arecordProcess.Kill(true);
                    // Console.WriteLine("[DesktopClapAudio] arecord process killed");
                }
            }
            catch (Exception ex)
            {
                // Console.WriteLine($"[DesktopClapAudio] Error stopping arecord: {ex.Message}");
            }
        }
        else
        {
            try
            {
                if (_waveIn != null)
                {
                    _waveIn.StopRecording();
                    _waveIn.Dispose();
                    _waveIn = null;
                }
            }
            catch (Exception ex)
            {
                // Console.WriteLine($"[DesktopClapAudio] Error stopping WaveIn: {ex.Message}");
            }
        }

        return Task.CompletedTask;
    }

    public Task PauseAsync()
    {
        if (OperatingSystem.IsLinux())
        {
            try
            {
                if (_arecordProcess != null && !_arecordProcess.HasExited)
                {
                    _arecordProcess.Kill(true);
                    // Console.WriteLine("[DesktopClapAudio] arecord paused (process killed)");
                }
            }
            catch (Exception ex)
            {
                // Console.WriteLine($"[DesktopClapAudio] Error pausing arecord: {ex.Message}");
            }
        }
        else
        {
            try
            {
                if (_waveIn != null)
                {
                    _waveIn.StopRecording();
                    // Console.WriteLine("[DesktopClapAudio] WaveIn paused");
                }
            }
            catch (Exception ex)
            {
                // Console.WriteLine($"[DesktopClapAudio] Error pausing WaveIn: {ex.Message}");
            }
        }

        return Task.CompletedTask;
    }

    public Task ResumeAsync()
    {
        if (_cts == null || _cts.Token.IsCancellationRequested)
        {
            // Console.WriteLine("[DesktopClapAudio] Cannot resume: CTS is null or cancelled");
            return Task.CompletedTask;
        }

        if (OperatingSystem.IsLinux())
        {
            // Console.WriteLine("[DesktopClapAudio] Resuming arecord with cached device");
            StartArecord(_cts.Token, useCachedDevice: true);
        }
        else
        {
            try
            {
                if (_waveIn != null)
                {
                    _waveIn.StartRecording();
                    // Console.WriteLine("[DesktopClapAudio] WaveIn resumed");
                }
            }
            catch (Exception ex)
            {
                // Console.WriteLine($"[DesktopClapAudio] Error resuming WaveIn: {ex.Message}");
            }
        }

        return Task.CompletedTask;
    }

    public void Dispose() => StopAsync().GetAwaiter().GetResult();

    // ─── Audio conversion helpers ──────────────────────────────────────────────

    private static short[] ConvertPcm16To16(byte[] buffer, int bytesRecorded, float gain)
    {
        var samples = new short[bytesRecorded / 2];
        Buffer.BlockCopy(buffer, 0, samples, 0, bytesRecorded);

        if (Math.Abs(gain - 1f) < 0.0001f)
            return samples;

        for (var i = 0; i < samples.Length; i++)
        {
            var boosted = samples[i] * gain;
            if (boosted > short.MaxValue) boosted = short.MaxValue;
            else if (boosted < short.MinValue) boosted = short.MinValue;
            samples[i] = (short)boosted;
        }

        return samples;
    }

    private static short[] ConvertPcm32To16(byte[] buffer, int bytesRecorded, float gain)
    {
        var sampleCount = bytesRecorded / 4;
        var samples = new short[sampleCount];

        for (var i = 0; i < sampleCount; i++)
        {
            var value32 = BitConverter.ToInt32(buffer, i * 4);
            var normalized16 = value32 / 65536f;
            var boosted = normalized16 * gain;

            if (boosted > short.MaxValue) boosted = short.MaxValue;
            else if (boosted < short.MinValue) boosted = short.MinValue;

            samples[i] = (short)boosted;
        }

        return samples;
    }

    private static float ReadGainFromEnvironment()
    {
        var raw = Environment.GetEnvironmentVariable("VIRA_CLAP_GAIN");
        if (string.IsNullOrWhiteSpace(raw))
            return 1.8f;

        if (float.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out var gain))
            return Math.Clamp(gain, 1f, 5f);

        return 1.8f;
    }

    private static int ScoreDeviceName(string name)
    {
        var n = name.ToLowerInvariant();
        var score = 0;
        if (n.Contains("dmic")) score += 30;
        if (n.Contains("array")) score += 20;
        if (n.Contains("microphone") || n.Contains("mic")) score += 15;
        if (n.Contains("capture")) score += 10;
        if (n.Contains("webcam")) score += 5;
        return score;
    }

    private static void Debug(string msg) =>
        System.Diagnostics.Debug.WriteLine($"[DesktopClapAudio] {msg}");
}
#endif
