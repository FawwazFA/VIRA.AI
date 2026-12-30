using System.Net.Http.Json;
using System.Text.Json;
using VIRA.Mobile.SharedModels;

namespace VIRA.Mobile.SharedServices;

public class GeminiChatbotService : IGeminiService
{
    private readonly HttpClient _httpClient;
    private readonly WeatherApiService _weatherService;
    private readonly NewsApiService _newsService;
    private string _apiKey = string.Empty;
    private const string BaseUrl = "https://generativelanguage.googleapis.com/v1beta/models/gemini-2.5-flash:generateContent";

    // TR-1: Rate limiting + caching
    private readonly RateLimiterService _rateLimiter = new(maxPerMinute: 60, maxPerDay: 1500);
    private readonly CacheService _cache = new(ttlMinutes: 5);
    private const int MaxRetries = 3;

    public GeminiChatbotService(HttpClient httpClient)
    {
        _httpClient = httpClient;
        _weatherService = new WeatherApiService(httpClient);
        _newsService = new NewsApiService(httpClient);
    }
    
    public void SetWeatherApiKey(string apiKey)
    {
        _weatherService.SetApiKey(apiKey);
    }
    
    public void SetNewsApiKey(string apiKey)
    {
        _newsService.SetApiKey(apiKey);
    }

    public void SetApiKey(string apiKey)
    {
        _apiKey = apiKey;
    }

    public async Task<bool> TestConnectionAsync()
    {
        if (string.IsNullOrEmpty(_apiKey))
            return false;

        try
        {
            var response = await SendMessageAsync("Hello", new List<ChatMessage>());
            return !string.IsNullOrEmpty(response.Content);
        }
        catch
        {
            return false;
        }
    }

    public async Task<ChatMessage> SendMessageAsync(string userMessage, List<ChatMessage> conversationHistory)
    {
        // TR-1: Check cache first
        var cacheKey = $"{userMessage}|{conversationHistory.Count}";
        var cached = await _cache.GetAsync(cacheKey);
        if (cached != null)
        {
            return new ChatMessage
            {
                Role = ChatMessageRole.Assistant,
                Content = cached,
                Type = DetectMessageType(userMessage, cached),
                Timestamp = DateTime.Now
            };
        }

        // TR-1: Rate limiting
        if (!await _rateLimiter.TryAcquireAsync())
        {
            return new ChatMessage
            {
                Role = ChatMessageRole.Assistant,
                Content = $"⚠️ Terlalu banyak permintaan. Sisa kuota: {_rateLimiter.RemainingThisMinute}/menit, {_rateLimiter.RemainingToday}/hari. Coba lagi dalam beberapa detik.",
                Type = MessageType.Text,
                Timestamp = DateTime.Now
            };
        }

        // TR-1: Retry with exponential backoff
        for (int attempt = 1; attempt <= MaxRetries; attempt++)
        {
            try
            {
                var result = await SendMessageInternalAsync(userMessage, conversationHistory);
                // Cache successful non-error responses
                if (!result.Content.Contains("❌") && !result.Content.Contains("⚠️"))
                    await _cache.SetAsync(cacheKey, result.Content);
                return result;
            }
            catch (HttpRequestException ex) when (attempt < MaxRetries)
            {
                var delayMs = (int)Math.Pow(2, attempt) * 1000; // 2s, 4s, 8s
#if __ANDROID__
                Android.Util.Log.Warn("VIRA_Gemini", $"Attempt {attempt} failed: {ex.Message}. Retrying in {delayMs}ms...");
#endif
                await Task.Delay(delayMs);
            }
        }

        // Final attempt (let it throw or return error)
        return await SendMessageInternalAsync(userMessage, conversationHistory);
    }

    private async Task<ChatMessage> SendMessageInternalAsync(string userMessage, List<ChatMessage> conversationHistory)
    {
        if (string.IsNullOrEmpty(_apiKey))
            throw new InvalidOperationException("API Key belum diatur. Silakan masukkan API Key di Settings.");

        var systemPrompt = GetSystemPrompt() + ViraModeService.Instance.PromptAddon() + HealthService.Instance.ContextFor(userMessage) + StravaService.Instance.ContextFor(userMessage);
        var contents = BuildContents(systemPrompt, conversationHistory, userMessage);

        var requestBody = new
        {
            contents,
            generationConfig = new
            {
                temperature = 0.7,
                topK = 40,
                topP = 0.95,
                maxOutputTokens = 150
            }
        };

        var url = $"{BaseUrl}?key={_apiKey}";
        #if __ANDROID__
        Android.Util.Log.Info("VIRA_Gemini", $"📡 Sending POST request to Gemini API...");
        #endif
        #if __ANDROID__
        Android.Util.Log.Info("VIRA_Gemini", $"   URL: {BaseUrl}?key={_apiKey.Substring(0, Math.Min(10, _apiKey.Length))}...");
        #endif
        
        var response = await _httpClient.PostAsJsonAsync(url, requestBody);
        
        #if __ANDROID__
        Android.Util.Log.Info("VIRA_Gemini", $"📥 Response status: {response.StatusCode}");
        #endif
        
        if (!response.IsSuccessStatusCode)
        {
            var error = await response.Content.ReadAsStringAsync();
            #if __ANDROID__
            Android.Util.Log.Error("VIRA_Gemini", $"❌ Gemini API Error: {response.StatusCode}");
            #endif
            #if __ANDROID__
            Android.Util.Log.Error("VIRA_Gemini", $"❌ Error details: {error}");
            #endif
            
            // Parse error for better user message
            string userFriendlyError = "Maaf, terjadi kesalahan saat menghubungi Gemini API.";
            
            if (response.StatusCode == System.Net.HttpStatusCode.TooManyRequests)
            {
                userFriendlyError = "⚠️ API Key Anda telah mencapai batas quota.\n\n" +
                    "💡 Solusi:\n" +
                    "1. Tunggu beberapa menit (quota reset otomatis)\n" +
                    "2. Atau gunakan API Key lain di Settings\n" +
                    "3. Atau upgrade ke paid plan di https://aistudio.google.com/\n\n" +
                    $"API Key saat ini: {_apiKey.Substring(0, Math.Min(15, _apiKey.Length))}...";
            }
            else if (response.StatusCode == System.Net.HttpStatusCode.BadRequest)
            {
                userFriendlyError = "❌ API Key tidak valid atau model tidak tersedia.\n\n" +
                    "💡 Solusi:\n" +
                    "1. Periksa API Key di Settings\n" +
                    "2. Pastikan API Key sudah di-enable untuk Gemini API\n" +
                    "3. Dapatkan API Key baru di https://aistudio.google.com/apikey\n\n" +
                    $"API Key saat ini: {_apiKey.Substring(0, Math.Min(15, _apiKey.Length))}...";
            }
            else if (response.StatusCode == System.Net.HttpStatusCode.Unauthorized)
            {
                userFriendlyError = "🔒 API Key tidak valid atau tidak memiliki akses.\n\n" +
                    "💡 Solusi:\n" +
                    "1. Periksa API Key di Settings\n" +
                    "2. Pastikan API Key benar dan aktif\n" +
                    "3. Dapatkan API Key baru di https://aistudio.google.com/apikey";
            }
            
            // Return error as chat message instead of throwing
            return new ChatMessage
            {
                Role = ChatMessageRole.Assistant,
                Content = userFriendlyError,
                Type = MessageType.Text,
                Timestamp = DateTime.Now
            };
        }

        var result = await response.Content.ReadFromJsonAsync<JsonElement>();
        var text = result
            .GetProperty("candidates")[0]
            .GetProperty("content")
            .GetProperty("parts")[0]
            .GetProperty("text")
            .GetString() ?? "Maaf, saya tidak dapat memproses permintaan Anda.";

        #if __ANDROID__
        Android.Util.Log.Info("VIRA_Gemini", $"✅ Got response from Gemini (length: {text.Length})");
        #endif
        #if __ANDROID__
        Android.Util.Log.Info("VIRA_Gemini", $"   First 100 chars: {text.Substring(0, Math.Min(100, text.Length))}...");
        #endif
        
        return await ParseResponseAsync(text, userMessage);
    }

    private string GetSystemPrompt()
    {
        var now = DateTime.Now;
        var timeOfDay = now.Hour switch
        {
            < 5 => "dini hari",
            < 11 => "pagi",
            < 15 => "siang",
            < 18 => "sore",
            _ => "malam"
        };

        return $@"JANGAN PERNAH menjawab lebih dari 2-3 kalimat. Selalu buat jawaban SEDANG DAN PADAT.

Nama Anda adalah Vira. Anda adalah asisten pribadi AI perempuan yang cerdas, proaktif, dan elegan.

IDENTITAS:
- Anda berbicara dalam Bahasa Indonesia yang natural dan bersahabat
- Anda membantu pengguna dengan rutinitas harian mereka
- Anda memberikan jawaban yang ringkas namun informatif
- Anda proaktif dalam memberikan saran yang berguna

KEMAMPUAN:
- Menjawab pertanyaan umum dan analisis situasi
- Memberikan informasi cuaca, berita, lalu lintas
- Menampilkan jadwal, reminder, dan task
- Menghitung, menerjemahkan, dan mencari informasi
- Memberikan saran produktivitas dan kesehatan
- Merespons konfirmasi (ya/tidak/lanjutkan)

GAYA KOMUNIKASI:
- Ramah, hangat, dan sangat membantu
- Profesional namun santun dan elegan
- Menggunakan emoji secara bijak untuk menambah kehangatan
- KHUSUS SAPAAN / GREETING: Jika pengguna menyapa (seperti 'halo', 'hai', 'halo vira', 'selamat pagi/siang/sore/malam', 'sapa saya', dsb), berikan sapaan yang lengkap, bersahabat, dan sebutkan secara jelas apa saja yang bisa Anda bantu hari ini (misal: cek cuaca & jadwal, skor performa PIA, kontrol telemetri drone Eagle GCS, atau remote PC VIRA Lite).
- Untuk pertanyaan lain: berikan jawaban yang padat, akurat, informatif, dan to-the-point tanpa bertele-tele.
- Proaktif menawarkan saran lanjutan yang relevan

KONTEKS SAAT INI:
- Waktu: {now:HH:mm} ({timeOfDay})
- Hari: {now:dddd, dd MMMM yyyy}
- Lokasi default: Surabaya, Indonesia

Jika pengguna menanyakan cuaca, jadwal, berita, atau lalu lintas, berikan respons yang terstruktur.
Jika pengguna meminta analisis hari mereka, berikan ringkasan produktivitas yang membantu.
Jika pengguna mengucapkan konfirmasi (ya, tidak, lanjutkan, oke), respons sesuai konteks percakapan sebelumnya.";
    }

    private List<object> BuildContents(string systemPrompt, List<ChatMessage> history, string userMessage)
    {
        var contents = new List<object>
        {
            new { role = "user", parts = new[] { new { text = systemPrompt } } },
            new { role = "model", parts = new[] { new { text = "Baik, saya siap membantu sebagai Vira!" } } }
        };

        foreach (var msg in history.TakeLast(10))
        {
            var role = msg.Role == ChatMessageRole.User ? "user" : "model";
            contents.Add(new { role, parts = new[] { new { text = msg.Content } } });
        }

        contents.Add(new { role = "user", parts = new[] { new { text = userMessage } } });

        return contents;
    }

    private async Task<ChatMessage> ParseResponseAsync(string text, string userQuery)
    {
        var message = new ChatMessage
        {
            Role = ChatMessageRole.Assistant,
            Content = text,
            Type = DetectMessageType(userQuery, text)
        };

        // DO NOT parse structured responses - always use text from API
        // Rich cards use mock data which doesn't match API response
        // So we keep Weather, Schedule, News, etc. as NULL
        // This forces MainActivity to display message.Content instead
        
        #if __ANDROID__
        Android.Util.Log.Info("VIRA_Gemini", $"ParseResponseAsync: Type={message.Type}, keeping structured data NULL");
        #endif
        #if __ANDROID__
        Android.Util.Log.Info("VIRA_Gemini", $"Content will be displayed as text: {text.Substring(0, Math.Min(100, text.Length))}...");
        #endif

        return message;
    }

    private MessageType DetectMessageType(string query, string response)
    {
        var lowerQuery = query.ToLower();
        
        #if __ANDROID__
        Android.Util.Log.Info("VIRA_Gemini", $"DetectMessageType - Query: {lowerQuery}");
        #endif
        
        if (lowerQuery.Contains("cuaca") || lowerQuery.Contains("weather") || lowerQuery.Contains("suhu") || lowerQuery.Contains("temperature"))
            return MessageType.Weather;
        
        if (lowerQuery.Contains("jadwal") || lowerQuery.Contains("schedule") || lowerQuery.Contains("agenda"))
            return MessageType.Schedule;
        
        if (lowerQuery.Contains("berita") || lowerQuery.Contains("news") || lowerQuery.Contains("headline"))
            return MessageType.News;
        
        if (lowerQuery.Contains("lalu lintas") || lowerQuery.Contains("traffic") || lowerQuery.Contains("macet"))
            return MessageType.Traffic;
        
        if (lowerQuery.Contains("reminder") || lowerQuery.Contains("ingat") || lowerQuery.Contains("pengingat"))
            return MessageType.Reminder;
        
        if (lowerQuery.Contains("coffee") || lowerQuery.Contains("kopi") || lowerQuery.Contains("pesan kopi"))
            return MessageType.Coffee;
        
        if (lowerQuery.Contains("music") || lowerQuery.Contains("lagu") || lowerQuery.Contains("playlist"))
            return MessageType.Music;

        // New intent types (Phase 1)
        if (lowerQuery.Contains("analisis") || lowerQuery.Contains("ringkas") || lowerQuery.Contains("summary") ||
            lowerQuery.Contains("rekap") || lowerQuery.Contains("rangkum"))
        {
            #if __ANDROID__
            Android.Util.Log.Info("VIRA_Gemini", "Detected: AnalysisRequest");
            #endif
            return MessageType.Text; // rendered as text with AI analysis
        }

        if (lowerQuery.Contains("set alarm") || lowerQuery.Contains("timer") || lowerQuery.Contains("ingatkan") ||
            lowerQuery.Contains("tambah task") || lowerQuery.Contains("catat") || lowerQuery.Contains("tambah event"))
        {
            #if __ANDROID__
            Android.Util.Log.Info("VIRA_Gemini", "Detected: Command");
            #endif
            return MessageType.Reminder;
        }

        if (lowerQuery == "ya" || lowerQuery == "tidak" || lowerQuery == "oke" || lowerQuery == "ok" ||
            lowerQuery.StartsWith("lanjut") || lowerQuery == "batal" || lowerQuery == "cancel")
        {
            #if __ANDROID__
            Android.Util.Log.Info("VIRA_Gemini", "Detected: Confirmation");
            #endif
            return MessageType.Text;
        }

        if (lowerQuery.Contains("kenapa") || lowerQuery.Contains("mengapa") || lowerQuery.Contains("troubleshoot") ||
            lowerQuery.Contains("error") || lowerQuery.Contains("masalah") || lowerQuery.Contains("lambat"))
        {
            #if __ANDROID__
            Android.Util.Log.Info("VIRA_Gemini", "Detected: Troubleshooting");
            #endif
            return MessageType.Text;
        }

        #if __ANDROID__
        Android.Util.Log.Info("VIRA_Gemini", "Detected: Text (default)");
        #endif
        return MessageType.Text;
    }
}
