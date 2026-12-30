using VIRA.Mobile.Services;
using VIRA.Mobile.SharedServices;
using VIRA.Mobile.SharedServices.Handlers;
using VIRA.Mobile.SharedModels;
using System.Diagnostics;

// ─────────────────────────────────────────────────────────────────────────────
// VIRA Desktop — Linux / Windows / macOS
// Tepuk tangan 2x → VIRA menyapa → dengarkan perintah → jawab via Gemini TTS
// ─────────────────────────────────────────────────────────────────────────────

Console.OutputEncoding = System.Text.Encoding.UTF8;
Console.Title = "VIRA — Virtual Intelligent Responsive Assistant";

PrintBanner();

// ── Load config ───────────────────────────────────────────────────────────────
var configPath = Path.Combine(
    Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
    ".vira", "config.env");

var config = LoadConfig(configPath);

var geminiKey = config.GetValueOrDefault("GEMINI_API_KEY")
             ?? Environment.GetEnvironmentVariable("GEMINI_API_KEY")
             ?? string.Empty;

var geminiVoice = config.GetValueOrDefault("GEMINI_VOICE") ?? "Sulafat";
var aiProvider  = config.GetValueOrDefault("AI_PROVIDER")  ?? "gemini";
var groqKey     = config.GetValueOrDefault("GROQ_API_KEY")
               ?? Environment.GetEnvironmentVariable("GROQ_API_KEY")
               ?? string.Empty;

if (string.IsNullOrEmpty(geminiKey) && string.IsNullOrEmpty(groqKey))
{
    Console.ForegroundColor = ConsoleColor.Red;
    Console.WriteLine("❌ API key tidak ditemukan!");
    Console.WriteLine($"   Buat file: {configPath}");
    Console.WriteLine("   Isi dengan:");
    Console.WriteLine("   GEMINI_API_KEY=your_key_here   (untuk TTS)");
    Console.WriteLine("   GROQ_API_KEY=your_key_here      (untuk Chat + STT)");
    Console.ResetColor();
    Console.WriteLine("\nTekan Enter untuk keluar...");
    Console.ReadLine();
    return;
}

Console.ForegroundColor = ConsoleColor.Green;
Console.WriteLine($"✅ Gemini key: {(string.IsNullOrEmpty(geminiKey) ? "tidak ada" : $"***{geminiKey[^4..]}")}");
Console.WriteLine($"✅ Groq key: {(string.IsNullOrEmpty(groqKey) ? "tidak ada" : $"***{groqKey[^4..]}")}");
Console.WriteLine($"✅ Voice: {geminiVoice}");
Console.WriteLine($"✅ AI provider: {aiProvider}");
Console.ResetColor();

// ── Build services ────────────────────────────────────────────────────────────
var http = new HttpClient();

// Voice service (Gemini TTS + STT)
var recorder = new DesktopAudioRecorder();
var voice    = new UnifiedVoiceService(http, recorder);
voice.SetApiKey(geminiKey);
voice.SetVoice(geminiVoice);
voice.SetLanguage("id-ID");
voice.SetGroqApiKey(groqKey);

// Chat service
IGeminiService chat;
if (aiProvider == "groq" && !string.IsNullOrEmpty(groqKey))
{
    var groq = new GroqChatbotService(new HttpClient());
    groq.SetApiKey(groqKey);
    chat = groq;
    Console.WriteLine("🚀 Chat: Groq (Llama 3.3 70B)");
}
else
{
    var gemini = new GeminiChatbotService(new HttpClient());
    gemini.SetApiKey(geminiKey);
    chat = gemini;
    Console.WriteLine("🤖 Chat: Gemini 2.0 Flash");
}

var patternRegistry = new PatternRegistry(
    new TaskManager(),
    new WeatherApiService(new HttpClient()),
    new NewsApiService(new HttpClient()));

// Clap detector
var clapSource   = new DesktopClapAudioSource();
var clapDetector = new ClapDetectorService(clapSource)
{
    ClapThreshold    = 0.16f,
    ClapWindowMs     = 800,
    SilenceThreshold = 0.03f,
    MinClapIntervalMs = 80,
    ChunkMs = 30,
};

// Orchestrator
var orchestrator = new ViraAssistantOrchestrator(clapDetector, voice, chat, recorder);

// ── Wire UI events ────────────────────────────────────────────────────────────
orchestrator.OnWakeUp += greeting =>
{
    Console.ForegroundColor = ConsoleColor.Cyan;
    Console.WriteLine($"\n🤖 VIRA: {greeting}");
    Console.ResetColor();
};

orchestrator.OnSpeechRecognized += text =>
{
    Console.ForegroundColor = ConsoleColor.Yellow;
    Console.WriteLine($"👤 Kamu: {text}");
    Console.ResetColor();
};

orchestrator.OnResponseReady += response =>
{
    Console.ForegroundColor = ConsoleColor.Cyan;
    Console.WriteLine($"🤖 VIRA: {response}");
    Console.ResetColor();
};

orchestrator.OnActionRequested += action =>
{
    if (action is OpenAppAction openAppAction)
    {
        ExecuteOpenAppActionDesktop(openAppAction);
        return;
    }

    if (action is string stringAction && !string.IsNullOrWhiteSpace(stringAction))
        ExecuteStringActionDesktop(stringAction);
};

orchestrator.OnListeningStateChanged += active =>
{
    if (active)
    {
        Console.ForegroundColor = ConsoleColor.Green;
        Console.Write("\r🎙️  Mendengarkan...                    ");
        Console.ResetColor();
    }
    else
    {
        Console.Write("\r👏 Tepuk 2x untuk aktifkan VIRA...    ");
    }
};

orchestrator.OnError += err =>
{
    Console.ForegroundColor = ConsoleColor.Red;
    Console.WriteLine($"\n❌ Error: {err}");
    Console.ResetColor();
};

// ── Start ─────────────────────────────────────────────────────────────────────
orchestrator.Enable();

Console.ForegroundColor = ConsoleColor.Green;
Console.WriteLine("\n✅ VIRA aktif! Tepuk tangan 2x untuk mulai bicara.");
Console.WriteLine("   Tekan Ctrl+C atau ketik 'exit' untuk keluar.\n");
Console.ResetColor();

Console.Write("👏 Tepuk 2x untuk aktifkan VIRA...    ");

// ── Interactive console loop ──────────────────────────────────────────────────
// Also allow typing commands directly (useful when mic not available)
using var cts = new CancellationTokenSource();

Console.CancelKeyPress += (_, e) =>
{
    e.Cancel = true;
    cts.Cancel();
};

// Read keyboard input in background
_ = Task.Run(async () =>
{
    while (!cts.Token.IsCancellationRequested)
    {
        try
        {
            if (Console.KeyAvailable)
            {
                var line = Console.ReadLine()?.Trim();
                if (string.IsNullOrEmpty(line)) continue;

                if (line.Equals("exit", StringComparison.OrdinalIgnoreCase) ||
                    line.Equals("quit", StringComparison.OrdinalIgnoreCase))
                {
                    cts.Cancel();
                    break;
                }

                if (line.Equals("clap", StringComparison.OrdinalIgnoreCase) ||
                    line.Equals("test", StringComparison.OrdinalIgnoreCase))
                {
                    Console.WriteLine("👏👏 Manual trigger...");
                    orchestrator.TriggerManually();
                    continue;
                }

                // Treat any other input as a direct voice command (skip STT)
                if (TryHandleDesktopCommand(line, patternRegistry))
                    continue;

                Console.ForegroundColor = ConsoleColor.Yellow;
                Console.WriteLine($"👤 Kamu (teks): {line}");
                Console.ResetColor();
            }
        }
        catch { /* ignore */ }

        await Task.Delay(100, cts.Token).ConfigureAwait(false);
    }
}, cts.Token);

// Wait for Ctrl+C or 'exit'
try { await Task.Delay(Timeout.Infinite, cts.Token); }
catch (OperationCanceledException) { }

// ── Shutdown ──────────────────────────────────────────────────────────────────
Console.WriteLine("\n\n👋 VIRA dimatikan. Sampai jumpa!");
orchestrator.Dispose();

// ─────────────────────────────────────────────────────────────────────────────
// Helpers
// ─────────────────────────────────────────────────────────────────────────────

static void PrintBanner()
{
    Console.ForegroundColor = ConsoleColor.Magenta;
    Console.WriteLine(@"
 ██╗   ██╗██╗██████╗  █████╗ 
 ██║   ██║██║██╔══██╗██╔══██╗
 ██║   ██║██║██████╔╝███████║
 ╚██╗ ██╔╝██║██╔══██╗██╔══██║
  ╚████╔╝ ██║██║  ██║██║  ██║
   ╚═══╝  ╚═╝╚═╝  ╚═╝╚═╝  ╚═╝
 Virtual Intelligent Responsive Assistant
");
    Console.ResetColor();
}

static Dictionary<string, string> LoadConfig(string path)
{
    var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
    if (!File.Exists(path)) return result;

    foreach (var line in File.ReadAllLines(path))
    {
        if (string.IsNullOrWhiteSpace(line) || line.StartsWith('#')) continue;
        var idx = line.IndexOf('=');
        if (idx < 0) continue;
        var key = line[..idx].Trim();
        var val = line[(idx + 1)..].Trim().Trim('"');
        result[key] = val;
    }
    return result;
}

static bool TryHandleDesktopCommand(string message, PatternRegistry registry)
{
    var patternMatch = registry.FindMatch(message);
    if (patternMatch == null)
        return false;

    var context = new ConversationContext();
    var result = patternMatch.Pattern.Handler
        .HandleAsync(patternMatch.Match, context)
        .GetAwaiter()
        .GetResult();

    if (!IsDesktopExecutableAction(result.Action))
        return false;

    Console.ForegroundColor = ConsoleColor.Cyan;
    Console.WriteLine($"🤖 VIRA: {result.Response}");
    Console.ResetColor();

    if (result.Action is OpenAppAction openAppAction)
    {
        ExecuteOpenAppActionDesktop(openAppAction);
    }
    else if (result.Action is string action && !string.IsNullOrWhiteSpace(action))
    {
        ExecuteStringActionDesktop(action);
    }

    return true;
}

static bool IsDesktopExecutableAction(object? action)
{
    if (action is OpenAppAction)
        return true;

    if (action is string str)
        return str.StartsWith("whatsapp:", StringComparison.OrdinalIgnoreCase)
            || str.StartsWith("call:", StringComparison.OrdinalIgnoreCase);

    return false;
}

static void ExecuteOpenAppActionDesktop(OpenAppAction action)
{
    if (action.Target == OpenAppHandler.AppTarget.Camera)
    {
        if (TryOpenLinuxCamera())
            return;

        Console.WriteLine("⚠️ Kamera tidak ditemukan. Install aplikasi kamera (contoh: cheese) untuk Linux desktop.");
        return;
    }

    if (action.Target == OpenAppHandler.AppTarget.Firefox)
    {
        if (TryStartProcess("firefox", "") || TryStartProcess("mozilla-firefox", ""))
            return;
    }

    if (action.Target == OpenAppHandler.AppTarget.Chrome)
    {
        if (TryStartProcess("google-chrome", "") || TryStartProcess("google-chrome-stable", "") || TryStartProcess("chromium", "") || TryStartProcess("chromium-browser", ""))
            return;
    }

    if (!string.IsNullOrWhiteSpace(action.FallbackUrl) && OpenUrl(action.FallbackUrl))
        return;

    Console.WriteLine($"⚠️ Gagal membuka {action.Label}. Coba install aplikasinya atau cek default browser.");
}

static void ExecuteStringActionDesktop(string action)
{
    if (action.StartsWith("whatsapp:", StringComparison.OrdinalIgnoreCase))
    {
        OpenUrl("https://wa.me");
        return;
    }

    if (action.StartsWith("call:", StringComparison.OrdinalIgnoreCase))
    {
        var target = action.Length > 5 ? action[5..].Trim() : string.Empty;
        if (!string.IsNullOrEmpty(target) && OpenUrl($"tel:{Uri.EscapeDataString(target)}"))
            return;

        Console.WriteLine("⚠️ Panggilan telepon tidak tersedia di environment desktop ini.");
        return;
    }
}

static bool TryOpenLinuxCamera()
{
    if (TryStartProcess("cheese", "")) return true;
    if (TryStartProcess("kamoso", "")) return true;
    if (TryStartProcess("gnome-snapshot", "")) return true;
    if (TryStartProcess("snapshot", "")) return true;
    return false;
}

static bool OpenUrl(string url)
{
    if (OperatingSystem.IsLinux())
        return TryStartProcess("xdg-open", url);

    if (OperatingSystem.IsMacOS())
        return TryStartProcess("open", url);

    if (OperatingSystem.IsWindows())
        return TryStartProcess("cmd", $"/c start \"\" \"{url}\"");

    return false;
}

static bool TryStartProcess(string fileName, string arguments)
{
    try
    {
        var process = new Process
        {
            StartInfo = new ProcessStartInfo
            {
                FileName = fileName,
                Arguments = arguments,
                UseShellExecute = false,
                RedirectStandardError = true,
                RedirectStandardOutput = false,
                CreateNoWindow = true
            }
        };

        process.Start();
        return true;
    }
    catch
    {
        return false;
    }
}
