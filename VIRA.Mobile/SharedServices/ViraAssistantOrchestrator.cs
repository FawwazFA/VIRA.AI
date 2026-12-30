using VIRA.Mobile.SharedModels;
using VIRA.Mobile.SharedServices.Handlers;

namespace VIRA.Mobile.SharedServices;

/// <summary>
/// Coordinates the full VIRA assistant flow:
///   1. ClapDetectorService listens always in background
///   2. On double-clap → play chime → speak greeting → listen → AI → TTS
///
/// Greeting behavior:
///   - First activation of the day: "Selamat pagi/siang/sore/malam! Ada yang bisa saya bantu?"
///   - Subsequent activations: "Ya? Ada yang bisa saya bantu?" / "Saya di sini." / dll (rotasi)
///
/// Works on all platforms — no #if needed here.
/// </summary>
using System.Threading;

public class ViraAssistantOrchestrator : IDisposable
{
    // ── Dependencies ──────────────────────────────────────────────────────────
    private readonly ClapDetectorService _clapDetector;
    private readonly UnifiedVoiceService _voiceService;
    private readonly IGeminiService      _chatService;
    private readonly PatternRegistry     _patternRegistry;
#if !__ANDROID__
    private readonly IAudioRecorder      _audioRecorder;
    private readonly SentenceTtsQueue    _sentenceTtsQueue;
#endif

    // ── State ─────────────────────────────────────────────────────────────────
    private bool     _isProcessing  = false;
    // Cancellation token source to propagate cancellation through the orchestration pipeline
    private CancellationTokenSource _cts;
    private bool     _isEnabled     = false;
    // Short conversation history so VIRA remembers context across activations
    private readonly List<ChatMessage> _history = new();

    // ── Events ────────────────────────────────────────────────────────────────
    /// <summary>Fired when VIRA wakes up. Arg = greeting text that will be spoken.</summary>
    public event Action<string>? OnWakeUp;

    /// <summary>Fired when STT completes. Arg = recognized text.</summary>
    public event Action<string>? OnSpeechRecognized;

    /// <summary>Fired when AI response is ready. Arg = response text.</summary>
    public event Action<string>? OnResponseReady;
    public event Action<object>? OnActionRequested;

    /// <summary>Fired on any error.</summary>
    public event Action<string>? OnError;

    /// <summary>True = VIRA is actively listening/processing, False = idle.</summary>
    public event Action<bool>? OnListeningStateChanged;

    public bool IsEnabled => _isEnabled;

    public ViraAssistantOrchestrator(
        ClapDetectorService clapDetector,
        UnifiedVoiceService voiceService,
        IGeminiService chatService,
        IAudioRecorder? audioRecorder = null)
    {
        _clapDetector = clapDetector;
        _voiceService = voiceService;
        _chatService  = chatService;
        _patternRegistry = new PatternRegistry(
            TaskManager.Shared,
            new WeatherApiService(new HttpClient()),
            new NewsApiService(new HttpClient()));

#if !__ANDROID__
        _audioRecorder = audioRecorder;
        _sentenceTtsQueue = new SentenceTtsQueue(voiceService, audioRecorder);
#endif

        _clapDetector.ClapDetected += OnClapDetected;
    }

    // ─── Public API ───────────────────────────────────────────────────────────

    public void Enable()
    {
        if (_isEnabled) return;
        _isEnabled = true;
        _clapDetector.Start();
        Log("✅ Always-on assistant enabled — tepuk 2x untuk aktifkan VIRA");
    }

    public void Disable()
    {
        if (!_isEnabled) return;
        _isEnabled = false;
        _clapDetector.Stop();
        Log("⏹️ Always-on assistant disabled");
    }

    /// <summary>Manually trigger (same as double-clap). Useful for button/hotkey.</summary>
    public void TriggerManually() => OnClapDetected();

    // ─── Core flow ────────────────────────────────────────────────────────────

    /// <summary>Cancel current flow and reset state (desktop only).</summary>
    public void Stop()
    {
#if !__ANDROID__
        try { _cts?.Cancel(); } catch { }
        _isProcessing = false;
        // best-effort resume clap detector if paused
        try { _clapDetector?.ResumeAsync().ConfigureAwait(false); } catch { }
#endif
    }

    private void OnClapDetected()
    {
        if (_isProcessing)
        {
            Log("⚠️ Already processing — ignoring clap");
            return;
        }
        _ = Task.Run(RunAssistantFlowAsync);
    }

    private async Task RunAssistantFlowAsync()
    {
        _isProcessing = true;
        
        // Prepare cancellation token for the desktop path
        _cts = new CancellationTokenSource();
        var ct = _cts.Token;
        OnListeningStateChanged?.Invoke(true);

        try
        {
            // ── Step 1: Chime ──────────────────────────────────────────────
            await PlayActivationChimeAsync(ct);

            // ── Step 2: Greeting ───────────────────────────────────────────
            var greeting = BuildGreeting();
            Log($"👋 Greeting: \"{greeting}\"");
            OnWakeUp?.Invoke(greeting);

            // Speak greeting and listen at the same time is not possible,
            // so speak first then listen — feels natural like a real assistant
            await _voiceService.SpeakGreetingAsync(greeting, ct);

            // ── Step 3: Listen ─────────────────────────────────────────────
            Log("🎙️ Listening for command...");
            string? spokenText = null;
            try
            {
                await _clapDetector.PauseAsync();
                spokenText = await _voiceService.RecognizeSpeechAsync(ct);
            }
            finally
            {
                await _clapDetector.ResumeAsync();
            }

            if (string.IsNullOrWhiteSpace(spokenText))
            {
                Log("🔇 No speech detected");
                await _voiceService.SpeakAsync("Tidak ada yang terdengar. Tepuk lagi kalau butuh saya.", ct);
                return;
            }

            Log($"✅ Heard: \"{spokenText}\"");
            OnSpeechRecognized?.Invoke(spokenText);

            var conversationContext = new ConversationContext
            {
                PreviousMessages = new List<ChatMessage>(_history)
            };

            var patternMatch = _patternRegistry.FindMatch(spokenText);
            if (patternMatch != null)
            {
                var commandResult = await patternMatch.Pattern.Handler.HandleAsync(patternMatch.Match, conversationContext);
                if (!commandResult.DeferToAi && commandResult.Confidence >= RuleBasedProcessor.GetConfidenceThreshold() && (commandResult.Final || IsExecutableAction(commandResult.Action)))
                {
                    if (commandResult.Action != null)
                        OnActionRequested?.Invoke(commandResult.Action);

                    OnResponseReady?.Invoke(commandResult.Response);
                    await _voiceService.SpeakAsync(commandResult.Response, ct);
                    return;
                }
            }

            // ── Step 4: AI ─────────────────────────────────────────────────
            AI:
            Log("🤖 Sending to AI...");
            var aiMessage = await _chatService.SendMessageAsync(spokenText, _history);
            var response  = aiMessage?.Content ?? string.Empty;

            if (string.IsNullOrWhiteSpace(response))
            {
                await _voiceService.SpeakAsync("Maaf, saya tidak bisa memproses permintaan itu.", ct);
                return;
            }

            // Keep last 10 messages as rolling context (5 exchanges)
            _history.Add(new ChatMessage { Role = ChatMessageRole.User,      Content = spokenText });
            _history.Add(new ChatMessage { Role = ChatMessageRole.Assistant, Content = response  });
            if (_history.Count > 10) _history.RemoveRange(0, _history.Count - 10);

            Log($"✅ Response: \"{response[..Math.Min(80, response.Length)]}...\"");
            OnResponseReady?.Invoke(response);

            // ── Step 5: Speak response ─────────────────────────────────────
#if !__ANDROID__
            // Speed-optimized path: split into sentences and use concurrent TTS queue
            var sentences = SentenceSplitter.Split(response);
            if (response.Length < 100 || sentences.Count == 1)
            {
                // Short response: use legacy SpeakAsync for simplicity
                await _voiceService.SpeakAsync(response, ct);
            }
            else
            {
                // Long response: use sentence-level concurrent TTS
                await _sentenceTtsQueue.EnqueueAsync(sentences, ct);
            }
#else
            await _voiceService.SpeakAsync(response, ct);
#endif

            // ── Step 6: Konfirmasi sebelum standby ──────────────────────────
            await _voiceService.SpeakAsync("Ada lagi yang bisa saya bantu?", ct);
            
            // Dengarkan respons singkat (3 detik)
            await _clapDetector.PauseAsync();
            var lanjut = await _voiceService.RecognizeSpeechAsync(ct);
            await _clapDetector.ResumeAsync();
            
            if (!string.IsNullOrWhiteSpace(lanjut))
            {
                Log($"🔄 Lanjut: \"{lanjut}\"");
                _history.Add(new ChatMessage { Role = ChatMessageRole.User, Content = lanjut });
                // Lanjutkan conversation - loop back to AI
                goto AI;
            }
        }
            catch (Exception ex)
            {
                Log($"❌ Flow error: {ex.Message}");
                OnError?.Invoke(ex.Message);
                try { await _voiceService.SpeakAsync("Maaf, terjadi kesalahan.", ct); } catch { }
            }
        finally
        {
            _isProcessing = false;
            OnListeningStateChanged?.Invoke(false);
        }
    }

    // ─── Greeting builder ─────────────────────────────────────────────────────

    private string BuildGreeting()
    {
        var hour = DateTime.Now.Hour;
        var timeGreet = hour switch
        {
            >= 5  and < 11 => "Selamat pagi",
            >= 11 and < 15 => "Selamat siang",
            >= 15 and < 19 => "Selamat sore",
            _              => "Selamat malam"
        };

        return $"Halo! {timeGreet}. Saya Vira, siap membantu Anda hari ini. Ada yang bisa saya bantu?";
    }

    // ─── Activation chime ─────────────────────────────────────────────────────

    private async Task PlayActivationChimeAsync(CancellationToken ct)
    {
        try
        {
            // Two-tone chime: low then high (like a doorbell)
            var low  = GenerateTone(frequency: 660f, durationMs: 100, sampleRate: 44100);
            var high = GenerateTone(frequency: 880f, durationMs: 150, sampleRate: 44100);
            var chime = ConcatWav(low, high);
            await _voiceService.PlayAudioAsync(chime, ct);
        }
        catch { /* chime is optional */ }
    }

    private static byte[] GenerateTone(float frequency, int durationMs, int sampleRate)
    {
        int sampleCount = sampleRate * durationMs / 1000;
        var samples     = new short[sampleCount];

        for (int i = 0; i < sampleCount; i++)
        {
            double t        = (double)i / sampleRate;
            double envelope = Math.Min(1.0, (double)i / (sampleRate * 0.01))   // 10ms fade-in
                            * Math.Min(1.0, (double)(sampleCount - i) / (sampleRate * 0.02)); // 20ms fade-out
            samples[i] = (short)(Math.Sin(2 * Math.PI * frequency * t) * envelope * short.MaxValue * 0.5);
        }

        return WrapInWav(samples, sampleRate);
    }

    /// <summary>Concatenate two WAV byte arrays (same format) into one.</summary>
    private static byte[] ConcatWav(byte[] wav1, byte[] wav2)
    {
        // WAV data starts at byte 44 (after 44-byte header)
        const int headerSize = 44;
        var pcm1 = wav1.Skip(headerSize).ToArray();
        var pcm2 = wav2.Skip(headerSize).ToArray();
        var combined = pcm1.Concat(pcm2).ToArray();

        // Rebuild WAV with combined PCM (assume same format: 44100Hz, mono, 16-bit)
        var shorts = new short[combined.Length / 2];
        Buffer.BlockCopy(combined, 0, shorts, 0, combined.Length);
        return WrapInWav(shorts, 44100);
    }

    private static byte[] WrapInWav(short[] samples, int sampleRate)
    {
        using var ms = new System.IO.MemoryStream();
        using var w  = new System.IO.BinaryWriter(ms);
        int byteCount = samples.Length * 2;

        w.Write(System.Text.Encoding.ASCII.GetBytes("RIFF"));
        w.Write(36 + byteCount);
        w.Write(System.Text.Encoding.ASCII.GetBytes("WAVE"));
        w.Write(System.Text.Encoding.ASCII.GetBytes("fmt "));
        w.Write(16); w.Write((short)1); w.Write((short)1);
        w.Write(sampleRate); w.Write(sampleRate * 2);
        w.Write((short)2); w.Write((short)16);
        w.Write(System.Text.Encoding.ASCII.GetBytes("data"));
        w.Write(byteCount);
        foreach (var s in samples) w.Write(s);

        return ms.ToArray();
    }

    private static void Log(string msg) =>
        System.Diagnostics.Debug.WriteLine($"[ViraOrchestrator] {msg}");

    /// <summary>Aksi string yang benar-benar dijalankan MainActivity.ExecuteStringAction.</summary>
    private static readonly string[] ExecutablePrefixes =
    {
        "whatsapp:", "call:", "open_app:", "wa_send:", "take_photo", "find_contact:",
    };

    private static readonly HashSet<string> ExecutableExact =
        new(StringComparer.OrdinalIgnoreCase) { "list_apps", "a11y_settings" };

    private static bool IsExecutableAction(object? action)
    {
        if (action is OpenAppAction)
            return true;

        if (action is string str)
            return ExecutablePrefixes.Any(p => str.StartsWith(p, StringComparison.OrdinalIgnoreCase))
                || ExecutableExact.Contains(str);

        return false;
    }

    public void Dispose()
    {
        _clapDetector.ClapDetected -= OnClapDetected;
        Disable();
    }
}
