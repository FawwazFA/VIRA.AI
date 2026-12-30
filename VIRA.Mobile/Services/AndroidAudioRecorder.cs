#if __ANDROID__
using Android.Media;
using VIRA.Mobile.SharedServices;

namespace VIRA.Mobile.Services;

/// <summary>
/// Android implementation of IAudioRecorder.
/// Records via AudioRecord (PCM) → converts to WAV in-memory.
/// Plays back MP3/WAV via MediaPlayer.
/// </summary>
public class AndroidAudioRecorder : IAudioRecorder
{
    private MediaPlayer? _mediaPlayer;
    private volatile bool _stopRequested;

    public bool IsAvailable => true;

    // ─── Record ───────────────────────────────────────────────────────────────

    public async Task<byte[]> RecordAsync(int maxSeconds = 10, CancellationToken cancellationToken = default)
    {
        _stopRequested = false;

        const int sampleRate = 16000;
        const ChannelIn channelConfig = ChannelIn.Mono;
        const Encoding audioFormat = Encoding.Pcm16bit;

        int bufferSize = AudioRecord.GetMinBufferSize(sampleRate, channelConfig, audioFormat);
        if (bufferSize <= 0) bufferSize = 4096;

        using var recorder = new AudioRecord(
            AudioSource.Mic,
            sampleRate,
            channelConfig,
            audioFormat,
            bufferSize * 4);

        if (recorder.State != State.Initialized)
            throw new InvalidOperationException("AudioRecord failed to initialize. Check RECORD_AUDIO permission.");

        var pcmData = new List<byte>();
        var buffer = new byte[bufferSize];
        var deadline = DateTime.UtcNow.AddSeconds(maxSeconds);

        recorder.StartRecording();
        Android.Util.Log.Info("VIRA_Audio", "🎙️ Recording started");

        await Task.Run(() =>
        {
            while (!_stopRequested && DateTime.UtcNow < deadline && !cancellationToken.IsCancellationRequested)
            {
                int read = recorder.Read(buffer, 0, buffer.Length);
                if (read > 0)
                    pcmData.AddRange(buffer.Take(read));
            }
        }, cancellationToken);

        recorder.Stop();
        Android.Util.Log.Info("VIRA_Audio", $"✅ Recording stopped — {pcmData.Count} PCM bytes");

        return BuildWav(pcmData.ToArray(), sampleRate, 1, 16);
    }

    // ─── Play ─────────────────────────────────────────────────────────────────

    public async Task PlayAsync(byte[] audioData, CancellationToken cancellationToken = default)
    {
        StopAudioInternal();

        var tempPath = System.IO.Path.Combine(
            Android.App.Application.Context.CacheDir?.AbsolutePath ?? "/data/local/tmp",
            $"vira_{Guid.NewGuid()}.mp3");

        await System.IO.File.WriteAllBytesAsync(tempPath, audioData, cancellationToken);

        var tcs = new TaskCompletionSource<bool>();
        _mediaPlayer = new MediaPlayer();
        _mediaPlayer.SetDataSource(tempPath);
        _mediaPlayer.Prepare();

        _mediaPlayer.Completion += (_, _) =>
        {
            CleanupMediaPlayer(tempPath);
            tcs.TrySetResult(true);
        };
        _mediaPlayer.Error += (_, e) =>
        {
            CleanupMediaPlayer(tempPath);
            tcs.TrySetResult(false);
            Android.Util.Log.Error("VIRA_Audio", $"MediaPlayer error: {e.What}");
        };

        _mediaPlayer.Start();
        await tcs.Task;
    }

    public void Stop()
    {
        _stopRequested = true;
        StopAudioInternal();
    }

    private void StopAudioInternal()
    {
        try
        {
            if (_mediaPlayer?.IsPlaying == true) _mediaPlayer.Stop();
            _mediaPlayer?.Release();
            _mediaPlayer = null;
        }
        catch { /* ignore */ }
    }

    private void CleanupMediaPlayer(string tempPath)
    {
        _mediaPlayer?.Release();
        _mediaPlayer = null;
        try { if (System.IO.File.Exists(tempPath)) System.IO.File.Delete(tempPath); } catch { }
    }

    // ─── WAV builder ──────────────────────────────────────────────────────────

    private static byte[] BuildWav(byte[] pcm, int sampleRate, int channels, int bitsPerSample)
    {
        int byteRate = sampleRate * channels * bitsPerSample / 8;
        int blockAlign = channels * bitsPerSample / 8;

        using var ms = new System.IO.MemoryStream();
        using var writer = new System.IO.BinaryWriter(ms);

        // RIFF header
        writer.Write(System.Text.Encoding.ASCII.GetBytes("RIFF"));
        writer.Write(36 + pcm.Length);
        writer.Write(System.Text.Encoding.ASCII.GetBytes("WAVE"));

        // fmt chunk
        writer.Write(System.Text.Encoding.ASCII.GetBytes("fmt "));
        writer.Write(16);           // chunk size
        writer.Write((short)1);     // PCM
        writer.Write((short)channels);
        writer.Write(sampleRate);
        writer.Write(byteRate);
        writer.Write((short)blockAlign);
        writer.Write((short)bitsPerSample);

        // data chunk
        writer.Write(System.Text.Encoding.ASCII.GetBytes("data"));
        writer.Write(pcm.Length);
        writer.Write(pcm);

        return ms.ToArray();
    }
}
#endif
