#if __ANDROID__
using Android.Media;
using VIRA.Mobile.SharedServices;

namespace VIRA.Mobile.Services;

/// <summary>
/// Android implementation of IClapAudioSource.
/// Uses AudioRecord for continuous low-latency PCM capture.
/// </summary>
public class AndroidClapAudioSource : IClapAudioSource
{
    private const int SampleRate    = 16000;
    private const ChannelIn Channel = ChannelIn.Mono;
    private const Encoding Format   = Encoding.Pcm16bit;

    private AudioRecord? _audioRecord;
    private readonly System.Collections.Concurrent.ConcurrentQueue<short[]> _chunks = new();
    private CancellationTokenSource? _readCts;

    public Task StartAsync(CancellationToken ct)
    {
        _chunks.Clear();
        _readCts = CancellationTokenSource.CreateLinkedTokenSource(ct);

        int bufferSize = AudioRecord.GetMinBufferSize(SampleRate, Channel, Format);
        if (bufferSize <= 0) bufferSize = 3200; // 100ms fallback

        _audioRecord = new AudioRecord(
            AudioSource.Mic, SampleRate, Channel, Format, bufferSize * 2);

        if (_audioRecord.State != State.Initialized)
            throw new InvalidOperationException("AudioRecord failed — check RECORD_AUDIO permission");

        _audioRecord.StartRecording();

        // Background read loop
        Task.Run(() => ReadLoopAsync(bufferSize, _readCts.Token));

        Android.Util.Log.Info("VIRA_Clap", "Started");
        return Task.CompletedTask;
    }

    private async Task ReadLoopAsync(int bufferSize, CancellationToken ct)
    {
        var buffer = new short[bufferSize / 2];
        while (!ct.IsCancellationRequested && _audioRecord != null)
        {
            int read = _audioRecord.Read(buffer, 0, buffer.Length);
            if (read > 0)
            {
                var chunk = new short[read];
                Array.Copy(buffer, chunk, read);
                _chunks.Enqueue(chunk);
            }
            await Task.Yield();
        }
    }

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

    public Task PauseAsync()
    {
        try { _audioRecord?.Stop(); } catch { }
        return Task.CompletedTask;
    }

    public Task ResumeAsync()
    {
        try { _audioRecord?.StartRecording(); } catch { }
        return Task.CompletedTask;
    }

    public Task StopAsync()
    {
        _readCts?.Cancel();
        try
        {
            _audioRecord?.Stop();
            _audioRecord?.Release();
            _audioRecord = null;
        }
        catch { /* ignore */ }

        Android.Util.Log.Info("VIRA_Clap", "Stopped");
        return Task.CompletedTask;
    }
}
#endif
