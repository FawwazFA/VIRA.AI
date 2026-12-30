#if !__ANDROID__
// ─────────────────────────────────────────────────────────────────────────────
// VIRA Desktop Setup — Windows / Linux / macOS
//
// Usage in your desktop entry point (Program.cs / App.xaml.cs):
//
//   var setup = new ViraDesktopSetup(geminiApiKey: "YOUR_KEY");
//   setup.Start();
//
//   // Wire events to your UI:
//   setup.Orchestrator.OnWakeUp          += () => ShowOverlay();
//   setup.Orchestrator.OnSpeechRecognized += text => ShowUserBubble(text);
//   setup.Orchestrator.OnResponseReady    += text => ShowViraBubble(text);
//
//   // On app exit:
//   setup.Stop();
// ─────────────────────────────────────────────────────────────────────────────

using VIRA.Mobile.Services;

namespace VIRA.Mobile.SharedServices;

/// <summary>
/// Convenience class that wires up the full VIRA always-on assistant for desktop.
/// Creates ClapDetectorService + UnifiedVoiceService + ViraAssistantOrchestrator
/// with a single call.
/// </summary>
public class ViraDesktopSetup : IDisposable
{
    public ViraAssistantOrchestrator Orchestrator { get; }
    public ClapDetectorService       ClapDetector { get; }
    public UnifiedVoiceService       VoiceService { get; }

    /// <param name="geminiApiKey">Gemini API key — used for TTS.</param>
    /// <param name="groqApiKey">Groq API key — used for STT (Whisper) and optionally chat.</param>
    /// <param name="geminiVoice">TTS voice name. Default: Sulafat (warm female).</param>
    /// <param name="chatService">
    ///   Optional: provide your own IGeminiService (e.g. GroqChatbotService).
    ///   If null, uses GroqChatbotService when groqApiKey provided, else GeminiChatbotService.
    /// </param>
    public ViraDesktopSetup(
        string geminiApiKey,
        string groqApiKey     = "",
        string geminiVoice   = "Sulafat",
        IGeminiService? chatService = null)
    {
        // 1. Audio recorder for STT (full utterance)
        var audioRecorder = new DesktopAudioRecorder();

        // 2. Voice service (Gemini TTS + Groq Whisper STT with Gemini fallback)
        VoiceService = new UnifiedVoiceService(new System.Net.Http.HttpClient(), audioRecorder);
        VoiceService.SetApiKey(geminiApiKey);
        VoiceService.SetVoice(geminiVoice);
        VoiceService.SetLanguage("id-ID");
        VoiceService.SetGroqApiKey(groqApiKey);

        // 3. Clap detector (continuous background listening)
        var clapSource = new DesktopClapAudioSource();
        ClapDetector   = new ClapDetectorService(clapSource)
        {
            ClapThreshold    = 0.16f,
            ClapWindowMs     = 800,
            SilenceThreshold = 0.03f,
            MinClapIntervalMs = 80,
            ChunkMs = 30
        };

        // 4. Chat service (Groq preferred, Gemini fallback)
        if (chatService == null)
        {
            if (!string.IsNullOrEmpty(groqApiKey))
            {
                var groq = new GroqChatbotService(new System.Net.Http.HttpClient());
                groq.SetApiKey(groqApiKey);
                chatService = groq;
            }
            else
            {
                var gemini = new GeminiChatbotService(new System.Net.Http.HttpClient());
                gemini.SetApiKey(geminiApiKey);
                chatService = gemini;
            }
        }

        // 5. Orchestrator — ties everything together
        Orchestrator = new ViraAssistantOrchestrator(ClapDetector, VoiceService, chatService, audioRecorder);
    }

    /// <summary>Start always-on clap detection.</summary>
    public void Start() => Orchestrator.Enable();

    /// <summary>Stop clap detection.</summary>
    public void Stop() => Orchestrator.Disable();

    public void Dispose() => Orchestrator.Dispose();
}
#endif
