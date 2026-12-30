using System.Text;
using System.Threading;
using System.Text.Json.Nodes;
using System.Net.Http.Json;
using System.Diagnostics;

namespace VIRA.Mobile.SharedServices;

/// <summary>
/// Cross-platform voice service using the best free-tier providers:
///   TTS: Gemini 2.5 Flash TTS (only free TTS available)
///   STT: Groq Whisper (near-unlimited free tier) with Gemini fallback
///   Chat: handled externally via IGeminiService (Groq or Gemini)
/// All platform differences are isolated in IAudioRecorder implementations.
/// </summary>
public class UnifiedVoiceService : IVoiceService
{
    private readonly HttpClient _httpClient;
    private readonly IAudioRecorder _recorder;

    // ── API keys ─────────────────────────────────────────────────────────────
    private string _geminiApiKey = string.Empty;
    private string _groqApiKey   = string.Empty;

    // ── TTS settings (Gemini) ─────────────────────────────────────────────────
    private string _ttsVoice = "Sulafat";

    // ── STT settings ──────────────────────────────────────────────────────────
    private string _sttLanguageHint = "id-ID";

#if !__ANDROID__
    // ── Linux TTS availability cache (probed once) ────────────────────────────
    private readonly HashSet<string> _availableLinuxTtsTools = new(StringComparer.OrdinalIgnoreCase);
#endif

    // ── Endpoints ─────────────────────────────────────────────────────────────
    private const string GeminiBaseUrl = "https://generativelanguage.googleapis.com/v1beta";
    private const string GroqSttUrl    = "https://api.groq.com/openai/v1/audio/transcriptions";
    private const string TtsModel      = "gemini-2.5-flash-preview-tts";
    private const string GeminiSttModel = "gemini-2.5-flash";

    public bool IsAvailable => _recorder.IsAvailable && (!string.IsNullOrEmpty(_geminiApiKey) || !string.IsNullOrEmpty(_groqApiKey));

    public UnifiedVoiceService(HttpClient httpClient, IAudioRecorder recorder)
    {
        _httpClient = httpClient;
        _recorder   = recorder;
#if !__ANDROID__
        ProbeLinuxTtsTools();
#endif
    }

#if !__ANDROID__
    private void ProbeLinuxTtsTools()
    {
        var tools = new[] { "espeak-ng", "espeak", "spd-say" };
        foreach (var tool in tools)
        {
            try
            {
                var psi = new ProcessStartInfo
                {
                    FileName = "which",
                    Arguments = tool,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    UseShellExecute = false,
                    CreateNoWindow = true
                };
                using var p = Process.Start(psi);
                p?.WaitForExit(2000);
                if (p?.ExitCode == 0)
                {
                    _availableLinuxTtsTools.Add(tool);
                    Log($"🔍 Linux TTS probe found: {tool}");
                }
            }
            catch { }
        }
    }
#endif

    // ─── Configuration ────────────────────────────────────────────────────────

    public void SetApiKey(string key) => _geminiApiKey = key ?? string.Empty;
    public void SetGroqApiKey(string key) => _groqApiKey = key ?? string.Empty;
    public void SetVoice(string voiceName) { if (!string.IsNullOrWhiteSpace(voiceName)) _ttsVoice = voiceName; }
    public void SetLanguage(string bcp47) => _sttLanguageHint = bcp47;

    // ── Backward-compat shims ────────────────────────────────────────────────
    public void SetGeminiApiKey(string key)  => SetApiKey(key);
    public void SetGeminiVoice(string voice) => SetVoice(voice);

    public void Configure(string? geminiKey = null, string? geminiVoice = null, string? language = null, string? groqKey = null)
    {
        if (geminiKey   != null) SetApiKey(geminiKey);
        if (geminiVoice != null) SetVoice(geminiVoice);
        if (language    != null) SetLanguage(language);
        if (groqKey     != null) SetGroqApiKey(groqKey);
    }

    // ─── IVoiceService: TTS (Gemini only) ─────────────────────────────────────

    public async Task SpeakAsync(string text, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(text)) return;
        text = CleanTextForSpeech(text);
        if (cancellationToken.IsCancellationRequested) return;

        try
        {
            if (string.IsNullOrEmpty(_geminiApiKey))
                throw new InvalidOperationException("Gemini API key not set for TTS");

            var audioBytes = await SynthesizeAsync(text);
            if (audioBytes.Length > 0)
                await _recorder.PlayAsync(audioBytes, cancellationToken);
        }
        catch (Exception ex)
        {
            Log($"❌ SpeakAsync failed: {ex.Message}");
            var fallbackSpoken = await TrySpeakViaLocalLinuxTtsAsync(text);
            if (!fallbackSpoken)
                Log("❌ SpeakAsync fallback failed");
        }
    }

    public async Task SpeakGreetingAsync(string text, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(text)) return;
        text = CleanTextForSpeech(text);
        if (cancellationToken.IsCancellationRequested) return;

#if !__ANDROID__
        // Try spd-say first for instant greeting (speaks directly through PulseAudio)
        if (_availableLinuxTtsTools.Contains("spd-say"))
        {
            var compactText = text.Replace('\n', ' ').Replace('\r', ' ').Trim();
            try
            {
                using var cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                cts.CancelAfter(TimeSpan.FromSeconds(10)); // 10-second timeout

                using var process = Process.Start(new ProcessStartInfo
                {
                    FileName = "spd-say",
                    Arguments = $"-l id+female_whisper -w \"{compactText.Replace("\"", "'")}\"",
                    UseShellExecute = false,
                    RedirectStandardError = true,
                    RedirectStandardOutput = true,
                    CreateNoWindow = true
                });

                if (process != null)
                {
                    await process.WaitForExitAsync(cts.Token);
                    if (process.ExitCode == 0)
                    {
                        Log("✅ Greeting played via spd-say (instant, direct speaker)");
                        return;
                    }
                }
            }
            catch (Exception ex)
            {
                Log($"⚠️ spd-say greeting failed: {ex.Message}");
            }
        }
#endif

        // Fall back to Gemini TTS
        await SpeakAsync(text, cancellationToken);
    }

    private async Task<bool> TrySpeakViaLocalLinuxTtsAsync(string text)
    {
#if !__ANDROID__
        if (!OperatingSystem.IsLinux() || string.IsNullOrWhiteSpace(text))
            return false;

        if (_availableLinuxTtsTools.Count == 0)
        {
            Log("❌ No local TTS tools available (espeak-ng, espeak). Install at least one for Linux TTS fallback.");
            return false;
        }

        var compactText = text.Replace('\n', ' ').Replace('\r', ' ').Trim();
        var outputWav = Path.Combine(Path.GetTempPath(), $"vira_tts_{Guid.NewGuid():N}.wav");

        var commands = new List<(string File, string Args)>();

        if (_availableLinuxTtsTools.Contains("espeak-ng"))
            commands.Add(("espeak-ng", $"-v id -s 145 -p 45 -a 90 -z -w \"{outputWav}\" \"{compactText.Replace("\"", "'")}\""));

        if (_availableLinuxTtsTools.Contains("espeak"))
            commands.Add(("espeak", $"-v id -s 145 -p 45 -a 90 -z -w \"{outputWav}\" \"{compactText.Replace("\"", "'")}\""));

        foreach (var cmd in commands)
        {
            try
            {
                using var process = Process.Start(new ProcessStartInfo
                {
                    FileName = cmd.File,
                    Arguments = cmd.Args,
                    UseShellExecute = false,
                    RedirectStandardError = true,
                    RedirectStandardOutput = true,
                    CreateNoWindow = true
                });

                if (process == null)
                    continue;

                await process.WaitForExitAsync();

                if (process.ExitCode == 0 && File.Exists(outputWav))
                {
                    var wavBytes = await File.ReadAllBytesAsync(outputWav);
                    if (wavBytes.Length > 44)
                    {
                        await _recorder.PlayAsync(wavBytes);
                        Log($"✅ Local Linux TTS fallback used: {cmd.File} (via recorder playback)");
                        return true;
                    }
                }
            }
            catch
            {
            }
            finally
            {
                try
                {
                    if (File.Exists(outputWav))
                        File.Delete(outputWav);
                }
                catch
                {
                }
            }
        }

        return false;
#else
        return false;
#endif
    }

    private async Task<byte[]> SynthesizeAsync(string text)
    {
        Log($"🔊 TTS: \"{text.Substring(0, Math.Min(60, text.Length))}...\"");

        var prompt = $"Ucapkan teks berikut dengan natural, ramah, dan jelas dalam Bahasa Indonesia:\n{text}";

        var body = new
        {
            contents = new[]
            {
                new { parts = new[] { new { text = prompt } } }
            },
            generationConfig = new
            {
                responseModalities = new[] { "AUDIO" },
                speechConfig = new
                {
                    voiceConfig = new
                    {
                        prebuiltVoiceConfig = new { voiceName = _ttsVoice }
                    }
                }
            }
        };

        var url = $"{GeminiBaseUrl}/models/{TtsModel}:generateContent?key={_geminiApiKey}";
        using var req = new HttpRequestMessage(HttpMethod.Post, url);
        req.Content = JsonContent.Create(body);

        var resp = await _httpClient.SendAsync(req);
        if (!resp.IsSuccessStatusCode)
        {
            var err = await resp.Content.ReadAsStringAsync();
            Log($"❌ Gemini TTS {resp.StatusCode}: {err[..Math.Min(200, err.Length)]}");
            throw new HttpRequestException($"Gemini TTS error: {resp.StatusCode}");
        }

        var json = await resp.Content.ReadAsStringAsync();
        var node = JsonNode.Parse(json);

        var base64 = node?["candidates"]?[0]?["content"]?["parts"]?[0]?["inlineData"]?["data"]
                         ?.GetValue<string>();

        if (string.IsNullOrEmpty(base64))
        {
            Log("❌ Gemini TTS: no audio in response");
            throw new InvalidOperationException("Gemini TTS returned no audio data");
        }

        var pcm = Convert.FromBase64String(base64);
        Log($"✅ TTS: {pcm.Length} PCM bytes → wrapping in WAV");

        return BuildWav(pcm, sampleRate: 24000, channels: 1, bitsPerSample: 16);
    }

    // Public wrapper for SentenceTtsQueue with cancellation support
    public async Task<byte[]> SynthesizeAsync(string text, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return await SynthesizeAsync(text);
    }

    // ─── IVoiceService: STT (Groq Whisper → Gemini fallback) ─────────────────

    public async Task<string> RecognizeSpeechAsync(CancellationToken cancellationToken)
    {
        if (cancellationToken.IsCancellationRequested) return string.Empty;
        if (!_recorder.IsAvailable)
        {
            Log("STT skipped — recorder not available");
            return string.Empty;
        }
        if (string.IsNullOrEmpty(_groqApiKey) && string.IsNullOrEmpty(_geminiApiKey))
        {
            Log("STT skipped — no API key set");
            return string.Empty;
        }

        byte[] wavData;
        try
        {
            Log("🎙️ Recording...");
            wavData = await _recorder.RecordAsync(maxSeconds: 5, cancellationToken: cancellationToken);
        }
        catch (Exception ex)
        {
            Log($"❌ Recording failed: {ex.Message}");
            return string.Empty;
        }

        if (wavData.Length == 0)
        {
            Log("STT skipped — no audio captured");
            return string.Empty;
        }

        // Prefer Groq Whisper (near-unlimited free tier)
        if (!string.IsNullOrEmpty(_groqApiKey))
        {
            var result = await TranscribeViaGroqAsync(wavData);
            if (!string.IsNullOrEmpty(result))
                return result;
        }

        // Fallback to Gemini STT
        if (!string.IsNullOrEmpty(_geminiApiKey))
        {
            var result = await TranscribeViaGeminiAsync(wavData);
            if (!string.IsNullOrEmpty(result))
                return result;
        }

        return string.Empty;
    }

    private async Task<string> TranscribeViaGroqAsync(byte[] wavData)
    {
        try
        {
            Log($"📡 STT (Groq): sending {wavData.Length} bytes...");

            using var content = new MultipartFormDataContent();
            var audioContent = new ByteArrayContent(wavData);
            audioContent.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue("audio/wav");
            content.Add(audioContent, "file", "recording.wav");
            content.Add(new StringContent("whisper-large-v3"), "model");
            content.Add(new StringContent(_sttLanguageHint), "language");
            content.Add(new StringContent("verbose"), "response_format");

            using var req = new HttpRequestMessage(HttpMethod.Post, GroqSttUrl);
            req.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", _groqApiKey);
            req.Content = content;

            var resp = await _httpClient.SendAsync(req);
            if (!resp.IsSuccessStatusCode)
            {
                var err = await resp.Content.ReadAsStringAsync();
                Log($"❌ Groq STT {resp.StatusCode}: {err[..Math.Min(200, err.Length)]}");
                return string.Empty;
            }

            var json = await resp.Content.ReadAsStringAsync();
            var node = JsonNode.Parse(json);
            var text = node?["text"]?.GetValue<string>()?.Trim() ?? string.Empty;

            if (!string.IsNullOrEmpty(text))
            {
                Log($"✅ Groq STT: \"{text[..Math.Min(80, text.Length)]}\"");
                return text;
            }

            return string.Empty;
        }
        catch (Exception ex)
        {
            Log($"❌ Groq STT failed: {ex.Message}");
            return string.Empty;
        }
    }

    private async Task<string> TranscribeViaGeminiAsync(byte[] wavData)
    {
        try
        {
            Log($"📡 STT (Gemini fallback): sending {wavData.Length} bytes...");

            var base64Audio = Convert.ToBase64String(wavData);

            var body = new
            {
                contents = new[]
                {
                    new
                    {
                        parts = new object[]
                        {
                            new
                            {
                                inline_data = new
                                {
                                    mime_type = "audio/wav",
                                    data      = base64Audio
                                }
                            },
                            new
                            {
                                text = $"Transkripsi audio ini secara akurat dalam bahasa yang digunakan. " +
                                       $"Jika bahasa tidak jelas, asumsikan {_sttLanguageHint}. " +
                                       $"Kembalikan HANYA teks transkripsi, tanpa penjelasan tambahan."
                            }
                        }
                    }
                }
            };

            var url = $"{GeminiBaseUrl}/models/{GeminiSttModel}:generateContent?key={_geminiApiKey}";
            using var req = new HttpRequestMessage(HttpMethod.Post, url);
            req.Content = JsonContent.Create(body);

            var resp = await _httpClient.SendAsync(req);
            if (!resp.IsSuccessStatusCode)
            {
                var err = await resp.Content.ReadAsStringAsync();
                Log($"❌ Gemini STT {resp.StatusCode}: {err[..Math.Min(200, err.Length)]}");
                return string.Empty;
            }

            var json = await resp.Content.ReadAsStringAsync();
            var node = JsonNode.Parse(json);

            var transcript = node?["candidates"]?[0]?["content"]?["parts"]?[0]?["text"]
                                 ?.GetValue<string>()?.Trim() ?? string.Empty;

            if (!string.IsNullOrEmpty(transcript))
                Log($"✅ Gemini STT: \"{transcript[..Math.Min(80, transcript.Length)]}\"");

            return transcript;
        }
        catch (Exception ex)
        {
            Log($"❌ Gemini STT failed: {ex.Message}");
            return string.Empty;
        }
    }

    // ─── IVoiceService: Audio playback ───────────────────────────────────────

    public async Task PlayAudioAsync(byte[] audioData, CancellationToken cancellationToken)
    {
        if (audioData.Length == 0) return;
        try   { await _recorder.PlayAsync(audioData, cancellationToken); }
        catch (Exception ex) { Log($"❌ PlayAudio failed: {ex.Message}"); }
    }

    public void StopAudio() => _recorder.Stop();

    // ─── Helpers ──────────────────────────────────────────────────────────────

    private static string CleanTextForSpeech(string text)
    {
        text = System.Text.RegularExpressions.Regex.Replace(text, @"\*\*(.*?)\*\*", "$1");
        text = System.Text.RegularExpressions.Regex.Replace(text, @"\*(.*?)\*",     "$1");
        text = System.Text.RegularExpressions.Regex.Replace(text, @"^#{1,6}\s+",   "",
                   System.Text.RegularExpressions.RegexOptions.Multiline);
        text = System.Text.RegularExpressions.Regex.Replace(text, @"```[\s\S]*?```", "");
        text = System.Text.RegularExpressions.Regex.Replace(text, @"`(.*?)`",       "$1");
        return text.Trim();
    }

    private static byte[] BuildWav(byte[] pcm, int sampleRate, int channels, int bitsPerSample)
    {
        int byteRate   = sampleRate * channels * bitsPerSample / 8;
        int blockAlign = channels * bitsPerSample / 8;

        using var ms = new System.IO.MemoryStream();
        using var w  = new System.IO.BinaryWriter(ms);

        w.Write(System.Text.Encoding.ASCII.GetBytes("RIFF"));
        w.Write(36 + pcm.Length);
        w.Write(System.Text.Encoding.ASCII.GetBytes("WAVE"));
        w.Write(System.Text.Encoding.ASCII.GetBytes("fmt "));
        w.Write(16);
        w.Write((short)1);              // PCM
        w.Write((short)channels);
        w.Write(sampleRate);
        w.Write(byteRate);
        w.Write((short)blockAlign);
        w.Write((short)bitsPerSample);
        w.Write(System.Text.Encoding.ASCII.GetBytes("data"));
        w.Write(pcm.Length);
        w.Write(pcm);

        return ms.ToArray();
    }

    private static void Log(string msg) =>
        System.Diagnostics.Debug.WriteLine($"[UnifiedVoiceService] {msg}");
}
