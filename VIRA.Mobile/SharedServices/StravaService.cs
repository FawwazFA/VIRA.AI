using System.Globalization;
using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace VIRA.Mobile.SharedServices;

public sealed class WorkoutActivity
{
    public long Id { get; set; }
    public string Name { get; set; } = "";
    public string SportType { get; set; } = "";
    public DateTime Start { get; set; }          // waktu lokal (start_date_local)
    public double DistanceM { get; set; }
    public int MovingSec { get; set; }
    public double ElevationM { get; set; }
    public double AvgSpeedMs { get; set; }
    public double? AvgHr { get; set; }
    public double? MaxHr { get; set; }
}

public sealed class StravaTokens
{
    public string AccessToken { get; set; } = "";
    public string RefreshToken { get; set; } = "";
    public long ExpiresAt { get; set; }          // epoch detik
    public string? Scope { get; set; }
}

/// <summary>
/// Integrasi Strava (OAuth2 + aktivitas). Client ID/Secret diisi pengguna sendiri — tidak ada kunci bawaan.
/// Huawei Health dapat menyinkronkan olahraga ke Strava, sehingga data band Huawei masuk lewat jalur ini.
/// </summary>
public sealed class StravaService
{
    public static StravaService Instance { get; } = new();

    public const string Scope = "activity:read";
    private static readonly TimeSpan SyncCache = TimeSpan.FromMinutes(10);
    private static readonly Regex WorkoutWords = new(
        @"\b(olahraga|lari|sepeda|renang|workout|latihan|strava|aktivitas|jogging|gowes|pace|kilometer|km)\b",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private readonly HttpClient _http;
    private readonly Func<DateTime> _utcNow;
    private readonly SemaphoreSlim _sync = new(1, 1);
    private Func<string?> _load = () => null;
    private Action<string?> _save = _ => { };
    private StravaTokens? _tokens;
    private bool _tokensLoaded;
    /// <summary>Naik tiap kali token diputus; refresh yang sedang berjalan tidak boleh menghidupkan token lama.</summary>
    private int _tokenGeneration;
    private List<WorkoutActivity> _cache = new();
    private DateTime _lastSync = DateTime.MinValue;

    public string? ClientId { get; set; }
    public string? ClientSecret { get; set; }

    public StravaService(HttpClient? http = null, Func<DateTime>? utcNow = null)
    {
        _http = http ?? new HttpClient { Timeout = TimeSpan.FromSeconds(20) };
        _utcNow = utcNow ?? (() => DateTime.UtcNow);
    }

    public void AttachStorage(Func<string?> load, Action<string?> save) { _load = load; _save = save; _tokensLoaded = false; }

    public bool IsConfigured => !string.IsNullOrWhiteSpace(ClientId) && !string.IsNullOrWhiteSpace(ClientSecret);

    public bool IsConnected { get { EnsureLoaded(); return _tokens != null; } }

    public IReadOnlyList<WorkoutActivity> Cached => _cache;

    private void EnsureLoaded()
    {
        if (_tokensLoaded) return;
        _tokensLoaded = true;
        try { var j = _load(); if (!string.IsNullOrEmpty(j)) _tokens = JsonSerializer.Deserialize<StravaTokens>(j); } catch { _tokens = null; }
    }

    private void SetTokens(StravaTokens? t)
    {
        _tokens = t; _tokensLoaded = true;
        _save(t == null ? null : JsonSerializer.Serialize(t));
    }

    // ─── OAuth ────────────────────────────────────────────────────────────────

    public string BuildAuthorizeUrl(string redirectUri, string state) =>
        "https://www.strava.com/oauth/mobile/authorize" +
        $"?client_id={Uri.EscapeDataString(ClientId ?? "")}" +
        $"&redirect_uri={Uri.EscapeDataString(redirectUri)}" +
        "&response_type=code&approval_prompt=auto" +
        $"&scope={Uri.EscapeDataString(Scope)}" +
        $"&state={Uri.EscapeDataString(state)}";

    /// <summary>Proses redirect dari Strava: validasi state & scope, tukar code dengan token.</summary>
    public async Task<(bool Ok, string Message)> HandleCallbackAsync(Uri callback, string? expectedState)
    {
        var q = ParseQuery(callback.Query);
        if (q.TryGetValue("error", out var err))
            return (false, err == "access_denied" ? "Izin Strava ditolak." : $"Strava menolak: {err}");
        if (string.IsNullOrEmpty(expectedState) || !q.TryGetValue("state", out var st) || st != expectedState)
            return (false, "Respons Strava tidak valid (state tidak cocok). Coba hubungkan ulang.");
        if (!q.TryGetValue("code", out var code) || string.IsNullOrEmpty(code))
            return (false, "Strava tidak mengirim kode otorisasi.");
        // Pengguna bisa mencabut centang izin di layar Strava.
        if (q.TryGetValue("scope", out var granted) &&
            !granted.Split(',', ' ').Contains("activity:read") && !granted.Split(',', ' ').Contains("activity:read_all"))
            return (false, "Izin “lihat aktivitas” tidak dicentang. Hubungkan ulang dan biarkan izin aktivitas tercentang.");
        if (!IsConfigured) return (false, "Client ID/Secret Strava belum diisi.");

        var (ok, body, status) = await PostFormAsync("https://www.strava.com/api/v3/oauth/token", new()
        {
            ["client_id"] = ClientId!, ["client_secret"] = ClientSecret!, ["code"] = code, ["grant_type"] = "authorization_code"
        });
        if (!ok) return (false, status == HttpStatusCode.BadRequest || status == HttpStatusCode.Unauthorized
            ? "Strava menolak Client ID/Secret atau kode sudah dipakai. Periksa pengaturan aplikasi Strava Anda." : $"Gagal menukar token ({(int)status}).");
        var t = ParseTokens(body, null);
        if (t == null) return (false, "Respons token Strava tidak dapat dibaca.");
        SetTokens(t);
        _lastSync = DateTime.MinValue;
        return (true, "Strava terhubung ✅");
    }

    private StravaTokens? ParseTokens(string json, StravaTokens? previous)
    {
        try
        {
            using var d = JsonDocument.Parse(json); var r = d.RootElement;
            var access = r.GetProperty("access_token").GetString();
            var refresh = r.GetProperty("refresh_token").GetString();
            if (string.IsNullOrEmpty(access) || string.IsNullOrEmpty(refresh)) return null;
            return new StravaTokens
            {
                AccessToken = access, RefreshToken = refresh,
                ExpiresAt = r.GetProperty("expires_at").GetInt64(),
                Scope = r.TryGetProperty("scope", out var sc) ? sc.GetString() : previous?.Scope
            };
        }
        catch { return null; }
    }

    private async Task<string?> GetAccessTokenAsync()
    {
        EnsureLoaded();
        if (_tokens == null) return null;
        var now = new DateTimeOffset(_utcNow(), TimeSpan.Zero).ToUnixTimeSeconds();
        if (_tokens.ExpiresAt - now > 300) return _tokens.AccessToken;
        if (!IsConfigured) return null;

        var gen = _tokenGeneration;
        var (ok, body, status) = await PostFormAsync("https://www.strava.com/api/v3/oauth/token", new()
        {
            ["client_id"] = ClientId!, ["client_secret"] = ClientSecret!, ["grant_type"] = "refresh_token", ["refresh_token"] = _tokens.RefreshToken
        });
        if (!ok)
        {
            // 400/401 = refresh token tidak berlaku lagi → perlu hubungkan ulang. Gangguan jaringan: pertahankan token.
            if (gen != _tokenGeneration) return null; // sudah diputus pengguna
            if (status is HttpStatusCode.BadRequest or HttpStatusCode.Unauthorized) SetTokens(null);
            return null;
        }
        var t = ParseTokens(body, _tokens);
        if (t == null) return null;
        // Pengguna memutus Strava saat refresh berjalan → jangan hidupkan kembali tokennya.
        if (gen != _tokenGeneration) return null;
        SetTokens(t); // refresh token lama langsung tidak berlaku — simpan segera
        return t.AccessToken;
    }

    public async Task DisconnectAsync()
    {
        EnsureLoaded();
        var access = _tokens?.AccessToken;
        _tokenGeneration++;
        SetTokens(null); _cache = new(); _lastSync = DateTime.MinValue;
        if (!string.IsNullOrEmpty(access))
            try { await PostFormAsync("https://www.strava.com/oauth/deauthorize", new() { ["access_token"] = access }); } catch { }
    }

    // ─── Sinkronisasi aktivitas ──────────────────────────────────────────────

    public async Task<(bool Ok, string Message)> SyncAsync(bool force = false)
    {
        if (!IsConnected) return (false, NotConnectedMessage());
        await _sync.WaitAsync();
        try
        {
            if (!force && _utcNow() - _lastSync < SyncCache && _cache.Count > 0) return (true, "cache");
            var token = await GetAccessTokenAsync();
            if (token == null) return (false, IsConnected ? "Tidak dapat memperbarui sesi Strava (periksa koneksi internet)." : "Sesi Strava berakhir. Hubungkan ulang Strava.");

            var after = new DateTimeOffset(_utcNow().AddDays(-30), TimeSpan.Zero).ToUnixTimeSeconds();
            using var req = new HttpRequestMessage(HttpMethod.Get, $"https://www.strava.com/api/v3/athlete/activities?after={after}&per_page=60");
            req.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", token);
            using var resp = await _http.SendAsync(req);
            if (resp.StatusCode == HttpStatusCode.Unauthorized) { SetTokens(null); return (false, "Akses Strava dicabut. Hubungkan ulang Strava."); }
            if ((int)resp.StatusCode == 429) return (false, "Batas permintaan Strava tercapai. Coba lagi beberapa menit lagi.");
            if (!resp.IsSuccessStatusCode) return (false, $"Strava error {(int)resp.StatusCode}.");

            var list = ParseActivities(await resp.Content.ReadAsStringAsync());
            if (list == null) return (false, "Respons aktivitas Strava tidak dapat dibaca.");
            _cache = list.OrderByDescending(a => a.Start).ToList();
            _lastSync = _utcNow();
            return (true, $"{_cache.Count} aktivitas");
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            return (false, "Tidak dapat menghubungi Strava (periksa internet).");
        }
        finally { _sync.Release(); }
    }

    public static List<WorkoutActivity>? ParseActivities(string json)
    {
        try
        {
            using var d = JsonDocument.Parse(json);
            if (d.RootElement.ValueKind != JsonValueKind.Array) return null;
            var list = new List<WorkoutActivity>();
            foreach (var e in d.RootElement.EnumerateArray())
            {
                if (!e.TryGetProperty("start_date_local", out var sd) || sd.ValueKind != JsonValueKind.String) continue;
                if (!DateTimeOffset.TryParse(sd.GetString(), CultureInfo.InvariantCulture, DateTimeStyles.None, out var start)) continue;
                list.Add(new WorkoutActivity
                {
                    Id = e.TryGetProperty("id", out var id) && id.TryGetInt64(out var idv) ? idv : 0,
                    Name = Str(e, "name"),
                    SportType = e.TryGetProperty("sport_type", out _) ? Str(e, "sport_type") : Str(e, "type"),
                    Start = start.DateTime, // start_date_local berlabel Z tetapi sudah waktu lokal
                    DistanceM = Num(e, "distance") ?? 0,
                    MovingSec = (int)(Num(e, "moving_time") ?? 0),
                    ElevationM = Num(e, "total_elevation_gain") ?? 0,
                    AvgSpeedMs = Num(e, "average_speed") ?? 0,
                    AvgHr = Num(e, "average_heartrate"),
                    MaxHr = Num(e, "max_heartrate"),
                });
            }
            return list;
        }
        catch { return null; }
    }

    private static string Str(JsonElement e, string n) => e.TryGetProperty(n, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() ?? "" : "";
    private static double? Num(JsonElement e, string n) => e.TryGetProperty(n, out var v) && v.ValueKind == JsonValueKind.Number ? v.GetDouble() : null;

    // ─── Laporan ──────────────────────────────────────────────────────────────

    public string NotConnectedMessage() => IsConfigured
        ? "Strava belum terhubung. Katakan “hubungkan strava”."
        : "Strava belum diatur. Buat aplikasi di strava.com/settings/api, isi Client ID & Secret di layar Band & Kesehatan, lalu “hubungkan strava”.";

    public static string SportName(string t) => t switch
    {
        "Run" => "Lari", "TrailRun" => "Lari trail", "VirtualRun" => "Lari virtual", "Walk" => "Jalan", "Hike" => "Hiking",
        "Ride" or "GravelRide" or "MountainBikeRide" or "EBikeRide" => "Sepeda", "VirtualRide" => "Sepeda virtual",
        "Swim" => "Renang", "WeightTraining" => "Angkat beban", "Workout" => "Latihan", "Yoga" => "Yoga", "" => "Aktivitas", _ => t
    };

    private static bool IsFoot(string t) => t is "Run" or "TrailRun" or "VirtualRun" or "Walk" or "Hike";
    private static string F1(double v) => v.ToString("0.0", CultureInfo.InvariantCulture).Replace('.', ',');
    private static string Dur(int s) => s >= 3600 ? $"{s / 3600}:{s % 3600 / 60:00}:{s % 60:00}" : $"{s / 60}:{s % 60:00}";

    public static string Format(WorkoutActivity a)
    {
        var sb = new StringBuilder($"{SportName(a.SportType)} — {a.Name}, {a.Start.ToString("d MMM HH:mm", new CultureInfo("id-ID"))}");
        var km = a.DistanceM / 1000.0;
        sb.Append($"\n• Jarak {F1(km)} km • Waktu {Dur(a.MovingSec)}");
        if (km >= 0.1 && IsFoot(a.SportType)) { var pace = (int)(a.MovingSec / km); sb.Append($" • Pace {pace / 60}:{pace % 60:00}/km"); }
        else if (a.AvgSpeedMs > 0) sb.Append($" • {F1(a.AvgSpeedMs * 3.6)} km/jam");
        if (a.ElevationM >= 1) sb.Append($" • Naik {a.ElevationM:0} m");
        if (a.AvgHr != null) sb.Append($"\n• Detak jantung rata-rata {a.AvgHr:0}" + (a.MaxHr != null ? $" (maks {a.MaxHr:0}) BPM" : " BPM"));
        return sb.ToString();
    }

    public string LastActivityReport()
    {
        if (_cache.Count == 0) return "Belum ada aktivitas dalam 30 hari terakhir di Strava.";
        return "🏅 Olahraga terakhir:\n" + Format(_cache[0]);
    }

    public string WeeklyReport(DateTime? nowLocal = null)
    {
        var now = nowLocal ?? DateTime.Now;
        var from = now.Date.AddDays(-6);
        var w = _cache.Where(a => a.Start >= from && a.Start <= now.AddMinutes(1)).ToList();
        if (w.Count == 0) return "Belum ada olahraga tercatat 7 hari terakhir di Strava.";
        var sb = new StringBuilder($"📊 Olahraga 7 hari terakhir: {w.Count} sesi\n");
        sb.AppendLine($"• Total jarak {F1(w.Sum(a => a.DistanceM) / 1000)} km • Waktu {Dur(w.Sum(a => a.MovingSec))} • Naik {w.Sum(a => a.ElevationM):0} m");
        foreach (var g in w.GroupBy(a => SportName(a.SportType)).OrderByDescending(g => g.Count()))
            sb.AppendLine($"• {g.Key}: {g.Count()}× ({F1(g.Sum(a => a.DistanceM) / 1000)} km)");
        var hr = w.Where(a => a.AvgHr != null).ToList();
        if (hr.Count > 0) sb.AppendLine($"• Detak jantung rata-rata sesi: {hr.Average(a => a.AvgHr!.Value):0} BPM");
        sb.Append("ℹ️ Sumber: Strava (termasuk data Huawei Health bila disinkronkan).");
        return sb.ToString();
    }

    /// <summary>Konteks untuk AI hanya bila pesan membahas olahraga dan data sudah ada.</summary>
    public string ContextFor(string? userMessage)
    {
        if (string.IsNullOrWhiteSpace(userMessage) || _cache.Count == 0 || !WorkoutWords.IsMatch(userMessage)) return "";
        return "\n\nDATA OLAHRAGA PENGGUNA (Strava; gunakan apa adanya, jangan mengarang):\n- Terakhir: " + Format(_cache[0]).Replace("\n", " ") +
               "\n- " + WeeklyReport().Split('\n').Skip(1).FirstOrDefault()?.TrimStart('•', ' ');
    }

    // ─── HTTP ─────────────────────────────────────────────────────────────────

    private async Task<(bool Ok, string Body, HttpStatusCode Status)> PostFormAsync(string url, Dictionary<string, string> form)
    {
        try
        {
            using var resp = await _http.PostAsync(url, new FormUrlEncodedContent(form));
            return (resp.IsSuccessStatusCode, await resp.Content.ReadAsStringAsync(), resp.StatusCode);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            return (false, "", HttpStatusCode.ServiceUnavailable);
        }
    }

    private static Dictionary<string, string> ParseQuery(string query)
    {
        var d = new Dictionary<string, string>();
        foreach (var part in query.TrimStart('?').Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            var i = part.IndexOf('=');
            var k = Uri.UnescapeDataString(i < 0 ? part : part[..i]);
            var v = i < 0 ? "" : Uri.UnescapeDataString(part[(i + 1)..].Replace('+', ' '));
            d[k] = v;
        }
        return d;
    }
}
