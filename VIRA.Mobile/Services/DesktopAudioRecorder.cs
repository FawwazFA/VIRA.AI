#if !__ANDROID__
using System.Diagnostics;
using VIRA.Mobile.SharedServices;

namespace VIRA.Mobile.Services;

/// <summary>
/// Desktop implementation of IAudioRecorder.
/// Linux: uses 'aplay' (ALSA) for playback, 'arecord' for recording.
/// Windows/macOS: uses NAudio WaveInEvent/WaveOutEvent.
/// </summary>
public class DesktopAudioRecorder : IAudioRecorder
{
    private NAudio.Wave.WaveInEvent? _waveIn;
    private volatile bool _stopRequested;

    // VAD (Voice Activity Detection) state
    private bool _vadSpeechDetected;
    private int _vadSilenceChunkCount;
    private float _vadRmsThreshold;
    private int _vadSilenceChunkThreshold;
    private int _vadGracePeriodChunks;
    private int _vadTotalChunks;

    public bool IsAvailable
    {
        get
        {
            if (OperatingSystem.IsLinux())
            {
                try
                {
                    var psi = new ProcessStartInfo
                    {
                        FileName = "arecord",
                        Arguments = "--version",
                        RedirectStandardOutput = true,
                        UseShellExecute = false,
                        CreateNoWindow = true
                    };
                    using var p = Process.Start(psi);
                    p?.WaitForExit(2000);
                    return p?.ExitCode == 0;
                }
                catch { return false; }
            }
            else
            {
                try { return NAudio.Wave.WaveInEvent.DeviceCount > 0; }
                catch { return false; }
            }
        }
    }

    // ─── Record ───────────────────────────────────────────────────────────────

    public async Task<byte[]> RecordAsync(int maxSeconds = 10, CancellationToken cancellationToken = default)
    {
        _stopRequested = false;

        if (OperatingSystem.IsLinux())
            return await RecordViaArecordAsync(maxSeconds, cancellationToken);
        else
            return await RecordViaWaveInAsync(maxSeconds, cancellationToken);
    }

    private async Task<byte[]> RecordViaArecordAsync(int maxSeconds, CancellationToken ct)
    {
        var deviceArg = ResolveRecordDevice();

        if (!string.IsNullOrEmpty(deviceArg))
        {
            var result = await TryRecordWithDeviceAsync(deviceArg, maxSeconds, ct);
            if (result.Length > 0)
                return result;
        }

        return await TryRecordWithDeviceAsync(string.Empty, maxSeconds, ct);
    }

    private async Task<byte[]> TryRecordWithDeviceAsync(string deviceArg, int maxSeconds, CancellationToken ct)
    {
        InitializeVadSettings();

        var args = $"-f S16_LE -r 16000 -c 1 -t raw -d {maxSeconds}";
        if (!string.IsNullOrEmpty(deviceArg))
            args = $"{deviceArg} {args}";

        var psi = new ProcessStartInfo
        {
            FileName = "arecord",
            Arguments = args,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true
        };

        using var process = Process.Start(psi);
        if (process == null)
            return Array.Empty<byte>();

        var ms = new MemoryStream();
        var buffer = new byte[4096];

        try
        {
            while (!ct.IsCancellationRequested && !_stopRequested)
            {
                var read = await process.StandardOutput.BaseStream.ReadAsync(buffer, 0, buffer.Length, ct);
                if (read == 0) break;

                var rms = CalculateRms(buffer, read);
                var shouldStop = ProcessVadChunk(rms);

                await ms.WriteAsync(buffer, 0, read, ct);

                if (shouldStop)
                {
                    _stopRequested = true;
                    break;
                }
            }
        }
        catch (OperationCanceledException) { }

        if (!_stopRequested)
        {
            try { process.Kill(true); } catch { }
        }

        try { process.WaitForExit(1000); } catch { }

        var pcm = ms.ToArray();

        if (pcm.Length == 0)
            return Array.Empty<byte>();

        return BuildWav(pcm, 16000, 1, 16);
    }

    private static string ResolveRecordDevice()
    {
        var envDevice = Environment.GetEnvironmentVariable("VIRA_RECORD_DEVICE");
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
                if (!l.Contains("capture") && !l.Contains("dmic") && !l.Contains("mic") && !l.Contains("array") && !l.Contains("webcam"))
                    continue;

                var match = System.Text.RegularExpressions.Regex.Match(line, @"card (\d+).*device (\d+)");
                if (match.Success)
                {
                    var hwId = $"plughw:{match.Groups[1].Value},{match.Groups[2].Value}";
                    var score = 0;
                    if (l.Contains("dmic")) score += 30;
                    if (l.Contains("array")) score += 20;
                    if (l.Contains("microphone") || l.Contains("mic")) score += 15;
                    if (l.Contains("capture")) score += 10;
                    if (l.Contains("webcam")) score += 5;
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

    private async Task<byte[]> RecordViaWaveInAsync(int maxSeconds, CancellationToken cancellationToken)
    {
        InitializeVadSettings();

        var pcmData = new List<byte>();
        var tcs = new TaskCompletionSource<bool>();
        var vadCts = new CancellationTokenSource();

        _waveIn = new NAudio.Wave.WaveInEvent
        {
            WaveFormat = new NAudio.Wave.WaveFormat(16000, 16, 1),
            BufferMilliseconds = 40
        };

        _waveIn.DataAvailable += (_, e) =>
        {
            if (e.BytesRecorded > 0)
            {
                var samples = new short[e.BytesRecorded / 2];
                Buffer.BlockCopy(e.Buffer, 0, samples, 0, e.BytesRecorded);
                var rms = CalculateRms(samples);
                var shouldStop = ProcessVadChunk(rms);

                pcmData.AddRange(e.Buffer.Take(e.BytesRecorded));

                if (shouldStop && !vadCts.IsCancellationRequested)
                {
                    vadCts.Cancel();
                    _stopRequested = true;
                }
            }
        };

        _waveIn.RecordingStopped += (_, _) => tcs.TrySetResult(true);
        _waveIn.StartRecording();

        using var cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, vadCts.Token);
        cts.CancelAfter(TimeSpan.FromSeconds(maxSeconds));

        try { await Task.Delay(TimeSpan.FromSeconds(maxSeconds), cts.Token); }
        catch (OperationCanceledException) { }

        _waveIn.StopRecording();
        await tcs.Task;
        _waveIn.Dispose();
        _waveIn = null;

        return BuildWav(pcmData.ToArray(), 16000, 1, 16);
    }

    // ─── Play ─────────────────────────────────────────────────────────────────

    public async Task PlayAsync(byte[] audioData, CancellationToken cancellationToken = default)
    {
        if (audioData.Length == 0) return;

        if (OperatingSystem.IsLinux())
            await PlayViaAplayAsync(audioData, cancellationToken);
        else
            await PlayViaWaveOutAsync(audioData, cancellationToken);
    }

    private async Task PlayViaAplayAsync(byte[] audioData, CancellationToken ct)
    {
        try
        {
            var preferredArgs = ResolvePlaybackDeviceArgument();
            if (await TryPlayWithAplayArgsAsync(audioData, preferredArgs, ct))
                return;

            if (await TryPlayWithAplayArgsAsync(audioData, string.Empty, ct))
                return;

            if (!ct.IsCancellationRequested && await TryPlayViaPaplayAsync(audioData, ct))
                return;

            throw new InvalidOperationException("Linux audio playback failed on aplay and paplay");
        }
        catch (OperationCanceledException) { }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"[DesktopAudioRecorder] aplay error: {ex.Message}");
            throw;
        }
    }

    private static async Task<bool> TryPlayWithAplayArgsAsync(byte[] audioData, string args, CancellationToken ct)
    {
        var psi = new ProcessStartInfo
        {
            FileName = "aplay",
            Arguments = args,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true
        };

        using var process = Process.Start(psi);
        if (process == null)
            return false;

        await process.StandardInput.BaseStream.WriteAsync(audioData, 0, audioData.Length, ct);
        process.StandardInput.Close();

        await process.WaitForExitAsync(ct);
        return process.ExitCode == 0;
    }

    private static async Task<bool> TryPlayViaPaplayAsync(byte[] audioData, CancellationToken ct)
    {
        try
        {
            var tempPath = Path.Combine(Path.GetTempPath(), $"vira_audio_{Guid.NewGuid():N}.wav");
            await File.WriteAllBytesAsync(tempPath, audioData, ct);

            try
            {
                using var process = Process.Start(new ProcessStartInfo
                {
                    FileName = "paplay",
                    Arguments = tempPath,
                    UseShellExecute = false,
                    RedirectStandardError = true,
                    RedirectStandardOutput = true,
                    CreateNoWindow = true
                });

                if (process != null)
                {
                    await process.WaitForExitAsync(ct);
                    return process.ExitCode == 0;
                }
            }
            finally
            {
                try { if (File.Exists(tempPath)) File.Delete(tempPath); } catch { }
            }
        }
        catch
        {
        }

        return false;
    }

    private async Task PlayViaWaveOutAsync(byte[] audioData, CancellationToken cancellationToken)
    {
        var ext = DetectAudioExtension(audioData);
        var tempPath = System.IO.Path.Combine(System.IO.Path.GetTempPath(), $"vira_{Guid.NewGuid()}{ext}");

        await System.IO.File.WriteAllBytesAsync(tempPath, audioData, cancellationToken);

        try
        {
            using var reader = new NAudio.Wave.AudioFileReader(tempPath);
            using var waveOut = new NAudio.Wave.WaveOutEvent();
            waveOut.Init(reader);

            var tcs = new TaskCompletionSource<bool>();
            waveOut.PlaybackStopped += (_, _) => tcs.TrySetResult(true);
            waveOut.Play();

            await tcs.Task;
        }
        finally
        {
            try { if (System.IO.File.Exists(tempPath)) System.IO.File.Delete(tempPath); } catch { }
        }
    }

    public void Stop()
    {
        _stopRequested = true;
        _waveIn?.StopRecording();
    }

    // ─── Helpers ──────────────────────────────────────────────────────────────

    private static float CalculateRms(byte[] pcmBuffer, int length)
    {
        if (length == 0) return 0f;
        double sumSquares = 0;
        var sampleCount = length / 2;
        for (var i = 0; i < sampleCount; i++)
        {
            var sample = BitConverter.ToInt16(pcmBuffer, i * 2);
            sumSquares += (double)sample * sample;
        }
        return (float)Math.Sqrt(sumSquares / sampleCount) / short.MaxValue;
    }

    private static float CalculateRms(short[] samples)
    {
        if (samples.Length == 0) return 0f;
        double sumSquares = 0;
        foreach (var s in samples)
            sumSquares += (double)s * s;
        return (float)Math.Sqrt(sumSquares / samples.Length) / short.MaxValue;
    }

    private void InitializeVadSettings()
    {
        _vadSpeechDetected = false;
        _vadSilenceChunkCount = 0;
        _vadTotalChunks = 0;

        var thresholdRaw = Environment.GetEnvironmentVariable("VIRA_SPEECH_THRESHOLD");
        if (float.TryParse(thresholdRaw, out var threshold))
            _vadRmsThreshold = threshold;
        else
            _vadRmsThreshold = 0.03f;

        var timeoutRaw = Environment.GetEnvironmentVariable("VIRA_SILENCE_TIMEOUT");
        if (float.TryParse(timeoutRaw, out var timeoutSec))
            _vadSilenceChunkThreshold = (int)(timeoutSec * 25);
        else
            _vadSilenceChunkThreshold = (int)(1.5f * 25);

        _vadGracePeriodChunks = (int)(0.3f * 25);

        // Console.WriteLine($"[VAD] Threshold: {_vadRmsThreshold:F4}, SilenceTimeout: {_vadSilenceChunkThreshold} chunks, GracePeriod: {_vadGracePeriodChunks} chunks");
    }

    private bool ProcessVadChunk(float rms)
    {
        _vadTotalChunks++;

        if (!_vadSpeechDetected)
        {
            if (rms > _vadRmsThreshold)
            {
                _vadSpeechDetected = true;
                _vadSilenceChunkCount = 0;
                // Console.WriteLine($"[VAD] Speech detected at chunk {_vadTotalChunks} (RMS: {rms:F4})");
            }
            return false;
        }

        if (rms < _vadRmsThreshold)
        {
            _vadSilenceChunkCount++;
            if (_vadSilenceChunkCount >= _vadSilenceChunkThreshold && _vadTotalChunks > _vadGracePeriodChunks)
            {
                // Console.WriteLine($"[VAD] Silence detected for {_vadSilenceChunkCount} chunks, stopping recording");
                return true;
            }
        }
        else
        {
            _vadSilenceChunkCount = 0;
        }

        return false;
    }

    private static string DetectAudioExtension(byte[] data)
    {
        if (data.Length >= 3 && data[0] == 0xFF && (data[1] & 0xE0) == 0xE0) return ".mp3";
        if (data.Length >= 3 && data[0] == 0x49 && data[1] == 0x44 && data[2] == 0x33) return ".mp3";
        return ".wav";
    }

    private static string ResolvePlaybackDeviceArgument()
    {
        var envDevice = Environment.GetEnvironmentVariable("VIRA_PLAYBACK_DEVICE");
        if (!string.IsNullOrWhiteSpace(envDevice))
            return $"-D {envDevice}";

        try
        {
            var psi = new ProcessStartInfo
            {
                FileName = "aplay",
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
                var lowerLine = line.ToLowerInvariant();
                if (IsInputDevice(lowerLine))
                    continue;

                var match = System.Text.RegularExpressions.Regex.Match(line, @"card (\d+).*device (\d+)");
                if (match.Success)
                {
                    var hwId = $"plughw:{match.Groups[1].Value},{match.Groups[2].Value}";
                    var score = ScorePlaybackDevice(lowerLine);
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

    private static bool IsInputDevice(string deviceDescription)
    {
        return deviceDescription.Contains("dmic") ||
               deviceDescription.Contains("capture") ||
               deviceDescription.Contains("mic");
    }

    private static int ScorePlaybackDevice(string deviceDescription)
    {
        var score = 0;
        if (deviceDescription.Contains("analog")) score += 30;
        if (deviceDescription.Contains("speaker")) score += 20;
        if (deviceDescription.Contains("headphone") || deviceDescription.Contains("lineout")) score += 15;
        if (deviceDescription.Contains("hdmi")) score += 10;
        if (deviceDescription.Contains("generic")) score += 5;
        return score;
    }

    private static byte[] BuildWav(byte[] pcm, int sampleRate, int channels, int bitsPerSample)
    {
        int byteRate = sampleRate * channels * bitsPerSample / 8;
        int blockAlign = channels * bitsPerSample / 8;

        using var ms = new System.IO.MemoryStream();
        using var writer = new System.IO.BinaryWriter(ms);

        writer.Write(System.Text.Encoding.ASCII.GetBytes("RIFF"));
        writer.Write(36 + pcm.Length);
        writer.Write(System.Text.Encoding.ASCII.GetBytes("WAVE"));
        writer.Write(System.Text.Encoding.ASCII.GetBytes("fmt "));
        writer.Write(16);
        writer.Write((short)1);
        writer.Write((short)channels);
        writer.Write(sampleRate);
        writer.Write(byteRate);
        writer.Write((short)blockAlign);
        writer.Write((short)bitsPerSample);
        writer.Write(System.Text.Encoding.ASCII.GetBytes("data"));
        writer.Write(pcm.Length);
        writer.Write(pcm);

        return ms.ToArray();
    }
}
#endif
