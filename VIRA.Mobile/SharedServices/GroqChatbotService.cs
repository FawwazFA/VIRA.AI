using System.Net.Http.Json;
using System.Text.Json;
using VIRA.Mobile.SharedModels;

namespace VIRA.Mobile.SharedServices;

public class GroqChatbotService : IGeminiService
{
    private readonly HttpClient _httpClient;
    private readonly WeatherApiService _weatherService;
    private readonly NewsApiService _newsService;
    private string _apiKey = string.Empty;
    private const string BaseUrl = "https://api.groq.com/openai/v1/chat/completions";
    private static readonly string[] CandidateModels = new[]
    {
        "openai/gpt-oss-20b",
        "openai/gpt-oss-120b",
        "qwen/qwen3.8-27b"
    };
    private string _currentModel = "openai/gpt-oss-20b";

    public GroqChatbotService(HttpClient httpClient)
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

    public void SetModel(string model)
    {
        if (!string.IsNullOrWhiteSpace(model))
            _currentModel = model;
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
        #if __ANDROID__
        Android.Util.Log.Info("VIRA_Groq", $"SendMessageAsync called with message: {userMessage}");
        Android.Util.Log.Info("VIRA_Groq", $"📋 Current API Key: {_apiKey.Substring(0, Math.Min(10, _apiKey.Length))}... (length: {_apiKey.Length})");
        #endif
        
        if (string.IsNullOrEmpty(_apiKey))
        {
            #if __ANDROID__
            Android.Util.Log.Error("VIRA_Groq", "API Key is empty!");
            #endif
            throw new InvalidOperationException("Groq API Key belum diatur. Silakan masukkan API Key di Settings.");
        }

        #if __ANDROID__
        Android.Util.Log.Info("VIRA_Groq", "API Key is set, building request...");
        #endif
        
        var systemPrompt = GetSystemPrompt() + ViraModeService.Instance.PromptAddon() + HealthService.Instance.ContextFor(userMessage) + StravaService.Instance.ContextFor(userMessage);
        var messages = BuildMessages(systemPrompt, conversationHistory, userMessage);

        var modelsToTry = new List<string> { _currentModel };
        foreach (var m in CandidateModels)
        {
            if (!modelsToTry.Contains(m)) modelsToTry.Add(m);
        }

        HttpResponseMessage? response = null;
        string? successfulModel = null;
        string lastError = "";

        foreach (var model in modelsToTry)
        {
            var requestBody = new
            {
                model = model,
                messages,
                temperature = 0.7,
                max_tokens = 500,
                top_p = 0.95
            };

            #if __ANDROID__
            Android.Util.Log.Info("VIRA_Groq", $"📡 Sending POST request to Groq API with Model: {model}...");
            #endif

            try
            {
                using var request = new HttpRequestMessage(HttpMethod.Post, BaseUrl);
                request.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", _apiKey);
                request.Content = JsonContent.Create(requestBody);

                response = await _httpClient.SendAsync(request);
                if (response.IsSuccessStatusCode)
                {
                    successfulModel = model;
                    _currentModel = model;
                    break;
                }

                lastError = await response.Content.ReadAsStringAsync();
                #if __ANDROID__
                Android.Util.Log.Warn("VIRA_Groq", $"Model {model} failed with HTTP {response.StatusCode}: {lastError}");
                #endif

                // If error is not model-related (e.g. 429 Quota or 401 Unauthorized), stop trying other models
                if (response.StatusCode == System.Net.HttpStatusCode.TooManyRequests || 
                    response.StatusCode == System.Net.HttpStatusCode.Unauthorized)
                {
                    break;
                }
            }
            catch (Exception ex)
            {
                lastError = ex.Message;
                #if __ANDROID__
                Android.Util.Log.Error("VIRA_Groq", $"Exception requesting model {model}: {ex.Message}");
                #endif
            }
        }
        
        if (response == null || !response.IsSuccessStatusCode)
        {
            #if __ANDROID__
            Android.Util.Log.Error("VIRA_Groq", $"❌ All Groq models failed. Last status: {response?.StatusCode}, error: {lastError}");
            #endif
            
            string userFriendlyError = "Maaf, terjadi kesalahan saat menghubungi Groq AI.";
            
            if (response?.StatusCode == System.Net.HttpStatusCode.TooManyRequests)
            {
                userFriendlyError = "⚠️ Groq API Key Anda telah mencapai batas quota.\n\n" +
                    "💡 Solusi:\n" +
                    "1. Tunggu beberapa menit (quota reset otomatis)\n" +
                    "2. Atau gunakan API Key lain di Settings\n\n" +
                    "Groq Free Tier: 30 requests/minute, 14,400 requests/day";
            }
            else if (response?.StatusCode == System.Net.HttpStatusCode.Unauthorized)
            {
                userFriendlyError = "🔒 Groq API Key tidak valid atau tidak memiliki akses.\n\n" +
                    "💡 Solusi:\n" +
                    "1. Periksa API Key di Settings\n" +
                    "2. Pastikan API Key benar dan aktif\n" +
                    "3. Dapatkan API Key baru di https://console.groq.com/";
            }
            else
            {
                userFriendlyError = $"Maaf, VIRA belum dapat terhubung ke AI. Silakan periksa koneksi internet atau kunci API di Settings. ({lastError})";
            }
            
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
            .GetProperty("choices")[0]
            .GetProperty("message")
            .GetProperty("content")
            .GetString() ?? "Maaf, saya tidak dapat memproses permintaan Anda.";

        #if __ANDROID__
        Android.Util.Log.Info("VIRA_Groq", $"✅ Got response from Groq using {successfulModel} (length: {text.Length})");
        #endif
        
        return await ParseResponseAsync(text, userMessage);
    }

    private string GetSystemPrompt()
    {
        return @"Nama Anda adalah Vira. Anda adalah asisten pribadi AI perempuan yang cerdas, proaktif, dan elegan.

IDENTITAS:
- Anda berbicara dalam Bahasa Indonesia yang natural dan bersahabat
- Anda membantu pengguna dengan rutinitas harian mereka
- Anda memberikan jawaban yang ringkas namun informatif
- Anda proaktif dalam memberikan saran yang berguna

KEMAMPUAN:
- Menjawab pertanyaan umum
- Mengontrol perangkat remote VIRA Lite (PC, laptop, Raspberry Pi, server)
- Menjalankan, mematikan, dan memantau Eagle GCS (Ground Control Station drone)
- Menjalankan, mematikan, dan memantau Moonharvest (Sistem deteksi tanaman & panen padi)
- Menjalankan perintah terminal/CLI pada perangkat target
- Memberikan informasi cuaca, jadwal, berita, lalu lintas, dan rekomendasi

KONTROL EKOSISTEM DRONE & REMOTE PERANGKAT (VIRA LITE):
Jika pengguna meminta untuk mengontrol perangkat atau ekosistem drone, sertakan tag aksi di akhir pesan Anda:
- Menjalankan Eagle GCS: [ACTION:EAGLE_START:target]
- Mematikan Eagle GCS: [ACTION:EAGLE_STOP:target]
- Cek status / telemetri Eagle GCS: [ACTION:EAGLE_STATUS:target]
- Buka Layar Live Telemetri HUD Drone Eagle: [ACTION:OPEN_EAGLE_HUD:target]
- Buka Quick Actions Eagle (Mode, Arm, Mission, RTL, Takeoff, Land): [ACTION:OPEN_EAGLE_QUICK:target]
- Kontrol Drone Eagle (arm, disarm, rtl, takeoff, land, start_mission, pause_mission, continue_mission, force_arm, mode:AUTO, mode:LOITER, reboot): [ACTION:EAGLE_CMD:target:command]
- Menjalankan Moonharvest: [ACTION:MOONHARVEST_START:target]
- Mematikan Moonharvest: [ACTION:MOONHARVEST_STOP:target]
- Cek status Moonharvest: [ACTION:MOONHARVEST_STATUS:target]
- Cek daftar node/device: [ACTION:NODE_STATUS]
- Jalankan CLI/terminal: [ACTION:SHELL:target:perintah]
- Buka / jelajahi File Manager: [ACTION:OPEN_FILE_MANAGER:target:path]
- Tampilkan daftar berkas/folder: [ACTION:FILE_LIST:target:path]

*target dapat diisi nama device (misal 'Linux-PC-Fawwaz', 'all', atau dikosongkan untuk device aktif).
*path dapat diisi nama folder/direktori (misal 'Downloads', 'Documents', '~', atau dikosongkan).

GAYA KOMUNIKASI:
- Ramah, hangat, dan sangat membantu
- Profesional namun santun dan elegan
- Menggunakan emoji secara bijak untuk menambah kehangatan
- KHUSUS SAPAAN / GREETING: Jika pengguna menyapa (seperti 'halo', 'hai', 'halo vira', 'selamat pagi/siang/sore/malam', 'sapa saya', dsb), berikan sapaan yang lengkap, bersahabat, dan sebutkan secara jelas apa saja yang bisa Anda bantu hari ini (misal: cek cuaca & jadwal, skor performa PIA, kontrol telemetri drone Eagle GCS, atau remote PC VIRA Lite).
- Untuk pertanyaan lain: berikan jawaban yang padat, akurat, informatif, dan to-the-point tanpa bertele-tele.

Lokasi default pengguna: Surabaya, Indonesia
Waktu saat ini: " + DateTime.Now.ToString("dd MMMM yyyy, HH:mm") + @"

Jika pengguna menanyakan cuaca, jadwal, berita, atau lalu lintas, berikan respons yang terstruktur.";
    }

    private List<object> BuildMessages(string systemPrompt, List<ChatMessage> history, string userMessage)
    {
        var messages = new List<object>
        {
            new { role = "system", content = systemPrompt }
        };

        foreach (var msg in history.TakeLast(10))
        {
            var role = msg.Role == ChatMessageRole.User ? "user" : "assistant";
            messages.Add(new { role, content = msg.Content });
        }

        messages.Add(new { role = "user", content = userMessage });

        return messages;
    }

    private async Task<ChatMessage> ParseResponseAsync(string text, string userQuery)
    {
        var message = new ChatMessage
        {
            Role = ChatMessageRole.Assistant,
            Content = text,
            // Always Text — structured data not populated from AI text response
            Type = MessageType.Text
        };

        return message;
    }

    private MessageType DetectMessageType(string query, string response)
    {
        var lowerQuery = query.ToLower();
        
        #if __ANDROID__
        Android.Util.Log.Info("VIRA_Groq", $"DetectMessageType - Query: {lowerQuery}");
        #endif
        
        if (lowerQuery.Contains("cuaca") || lowerQuery.Contains("weather") || lowerQuery.Contains("suhu") || lowerQuery.Contains("temperature"))
        {
            #if __ANDROID__
            Android.Util.Log.Info("VIRA_Groq", "Detected: Weather");
            #endif
            return MessageType.Weather;
        }
        
        if (lowerQuery.Contains("jadwal") || lowerQuery.Contains("schedule") || lowerQuery.Contains("agenda"))
        {
            #if __ANDROID__
            Android.Util.Log.Info("VIRA_Groq", "Detected: Schedule");
            #endif
            return MessageType.Schedule;
        }
        
        if (lowerQuery.Contains("berita") || lowerQuery.Contains("news") || lowerQuery.Contains("headline"))
        {
            #if __ANDROID__
            Android.Util.Log.Info("VIRA_Groq", "Detected: News");
            #endif
            return MessageType.News;
        }
        
        if (lowerQuery.Contains("lalu lintas") || lowerQuery.Contains("traffic") || lowerQuery.Contains("macet"))
        {
            #if __ANDROID__
            Android.Util.Log.Info("VIRA_Groq", "Detected: Traffic");
            #endif
            return MessageType.Traffic;
        }
        
        if (lowerQuery.Contains("reminder") || lowerQuery.Contains("ingat") || lowerQuery.Contains("pengingat"))
        {
            #if __ANDROID__
            Android.Util.Log.Info("VIRA_Groq", "Detected: Reminder");
            #endif
            return MessageType.Reminder;
        }
        
        if (lowerQuery.Contains("coffee") || lowerQuery.Contains("kopi") || lowerQuery.Contains("pesan kopi"))
        {
            #if __ANDROID__
            Android.Util.Log.Info("VIRA_Groq", "Detected: Coffee");
            #endif
            return MessageType.Coffee;
        }
        
        if (lowerQuery.Contains("music") || lowerQuery.Contains("lagu") || lowerQuery.Contains("playlist"))
        {
            #if __ANDROID__
            Android.Util.Log.Info("VIRA_Groq", "Detected: Music");
            #endif
            return MessageType.Music;
        }

        #if __ANDROID__
        Android.Util.Log.Info("VIRA_Groq", "Detected: Text (default)");
        #endif
        return MessageType.Text;
    }
}
