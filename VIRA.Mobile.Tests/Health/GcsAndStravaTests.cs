using System.Net;
using System.Text;
using VIRA.Mobile.SharedModels;
using VIRA.Mobile.SharedServices;
using Xunit;

namespace VIRA.Mobile.Tests.Health;

[Collection("global-state")]
public class DangerousCommandGateTests : IDisposable
{
    private DateTime _t = new(2026, 12, 29, 12, 0, 0, DateTimeKind.Utc);
    public DangerousCommandGateTests() { DangerousCommandGate.Now = () => _t; DangerousCommandGate.Reset(); }
    public void Dispose() { DangerousCommandGate.Reset(); DangerousCommandGate.Now = () => DateTime.UtcNow; }

    [Theory]
    [InlineData("arm", true)] [InlineData("force_arm", true)] [InlineData("disarm", true)] [InlineData("force_disarm", true)]
    [InlineData("start_mission", true)] [InlineData("reboot", true)] [InlineData("takeoff:15", true)] [InlineData("takeoff", true)]
    [InlineData("mode:AUTO", true)] [InlineData(" ARM ", true)]
    [InlineData("rtl", false)] [InlineData("land", false)] [InlineData("pause_mission", false)] [InlineData("continue_mission", true)]
    [InlineData("mode:LOITER", false)] [InlineData("", false)] [InlineData(null, false)]
    public void Classifies(string? cmd, bool danger) => Assert.Equal(danger, DangerousCommandGate.RequiresConfirmation(cmd));

    [Theory] [InlineData("takeoff:15", null)] [InlineData("takeoff", null)] [InlineData("takeoff:120", null)]
    [InlineData("takeoff:121", "Ketinggian")] [InlineData("takeoff:0", "Ketinggian")] [InlineData("takeoff:-5", "Ketinggian")] [InlineData("takeoff:abc", "Ketinggian")]
    [InlineData("arm", null)]
    public void ValidatesTakeoffAltitude(string cmd, string? expectErr)
    {
        var e = DangerousCommandGate.Validate(cmd);
        if (expectErr == null) Assert.Null(e); else Assert.Contains(expectErr, e);
    }

    [Fact] public async Task Confirm_SendsExactlyOnce()
    {
        var sent = new List<(string, string)>();
        Task<string> Send(string d, string c) { sent.Add((d, c)); return Task.FromResult("OK"); }
        Assert.Contains("konfirmasi", DangerousCommandGate.Request("eagle-1", "arm"));
        Assert.True(DangerousCommandGate.HasPending);
        Assert.Empty(sent);                                   // belum terkirim sebelum konfirmasi
        Assert.Contains("ARM", await DangerousCommandGate.ConfirmAsync(Send));
        Assert.Equal(new[] { ("eagle-1", "arm") }, sent);
        Assert.Contains("Tidak ada", await DangerousCommandGate.ConfirmAsync(Send)); // tidak bisa dipakai dua kali
        Assert.Single(sent);
    }

    [Fact] public async Task Expired_IsNotSent()
    {
        var sent = 0;
        DangerousCommandGate.Request("d", "takeoff:20");
        _t += TimeSpan.FromSeconds(31);
        Assert.False(DangerousCommandGate.HasPending);
        Assert.Contains("kedaluwarsa", await DangerousCommandGate.ConfirmAsync((d, c) => { sent++; return Task.FromResult("x"); }));
        Assert.Equal(0, sent);
    }

    [Fact] public async Task Cancel_Prevents()
    {
        var sent = 0;
        DangerousCommandGate.Request("d", "force_arm");
        Assert.Contains("dibatalkan", DangerousCommandGate.Cancel());
        await DangerousCommandGate.ConfirmAsync((d, c) => { sent++; return Task.FromResult("x"); });
        Assert.Equal(0, sent);
    }

    [Fact] public async Task NewRequest_ReplacesOld()
    {
        var sent = new List<string>();
        DangerousCommandGate.Request("d", "arm");
        DangerousCommandGate.Request("d", "disarm");
        await DangerousCommandGate.ConfirmAsync((d, c) => { sent.Add(c); return Task.FromResult("x"); });
        Assert.Equal(new[] { "disarm" }, sent);
    }

    [Fact] public void Request_IncludesPilotNote_WhenGiven()
        => Assert.Contains("kurang tidur", DangerousCommandGate.Request("d", "arm", "kurang tidur"));
}

[Collection("global-state")]
public class GcsPatternTests : IDisposable
{
    public GcsPatternTests() { DangerousCommandGate.Reset(); ViraModeService.Instance.Set(ViraMode.Harian); }
    public void Dispose() { DangerousCommandGate.Reset(); ViraModeService.Instance.Set(ViraMode.Harian); }
    private static PatternRegistry Reg() => new(new TaskManager(), new WeatherApiService(new HttpClient()), new NewsApiService(new HttpClient()));

    [Theory]
    [InlineData("konfirmasi", "eagle_confirm")] [InlineData("ya konfirmasi", "eagle_confirm")] [InlineData("Konfirmasi perintah.", "eagle_confirm")]
    [InlineData("batal", "eagle_cancel")] [InlineData("batalkan perintah", "eagle_cancel")]
    [InlineData("kesiapan pilot", "pilot_readiness")]
    [InlineData("masuk mode gcs", "vira_set_mode")] [InlineData("mode sehat", "vira_set_mode")] [InlineData("ganti ke mode harian", "vira_set_mode")]
    [InlineData("olahraga terakhir", "workout_last")] [InlineData("laporan olahraga", "workout_week")] [InlineData("olahraga minggu ini", "workout_week")]
    [InlineData("hubungkan strava", "strava_connect")]
    public void Routes(string input, string id)
    {
        var m = Reg().FindMatch(input);
        Assert.NotNull(m); Assert.Equal(id, m!.Pattern.Id);
    }

    [Theory] [InlineData("saya tidak konfirmasi apa-apa soal itu")] [InlineData("batal ikut rapat besok")]
    public void Confirm_DoesNotHijackNormalSentences(string input)
    {
        var m = Reg().FindMatch(input);
        Assert.True(m == null || (m.Pattern.Id != "eagle_confirm" && m.Pattern.Id != "eagle_cancel"));
    }

    [Theory] [InlineData("arm drone", "ARM")] [InlineData("disarm drone", "DISARM")] [InlineData("takeoff drone 20 meter", "TAKEOFF")]
    [InlineData("mulai misi drone", "MULAI MISI")] [InlineData("ubah mode drone ke auto", "MODE AUTO")]
    public async Task DangerousVoiceCommands_AreHeldForConfirmation(string input, string label)
    {
        var m = Reg().FindMatch(input);
        Assert.NotNull(m);
        // tanpa perangkat online handler tidak bisa menemukan device → tidak boleh mengirim apa pun
        var r = await m!.Pattern.Handler.HandleAsync(m.Match, new ConversationContext());
        Assert.DoesNotContain("dikirim:", r.Response);
        Assert.False(DangerousCommandGate.HasPending && !r.Response.Contains(label));
    }

    [Fact] public async Task Takeoff_TooHigh_Rejected_BeforeAnything()
    {
        var m = Reg().FindMatch("takeoff drone 500 meter");
        var r = await m!.Pattern.Handler.HandleAsync(m.Match, new ConversationContext());
        Assert.Contains("1–120", r.Response);
        Assert.False(DangerousCommandGate.HasPending);
    }

    [Fact] public async Task SetMode_Changes_AndDescribes()
    {
        var m = Reg().FindMatch("masuk mode gcs");
        var r = await m!.Pattern.Handler.HandleAsync(m.Match, new ConversationContext());
        Assert.Equal(ViraMode.Gcs, ViraModeService.Instance.Mode);
        Assert.Contains("konfirmasi", r.Response);
        Assert.Contains("MODE GCS", ViraModeService.Instance.PromptAddon());
    }

    [Fact] public async Task Confirm_WithNothingPending_IsHarmless()
    {
        var m = Reg().FindMatch("konfirmasi");
        var r = await m!.Pattern.Handler.HandleAsync(m.Match, new ConversationContext());
        Assert.Contains("Tidak ada perintah", r.Response);
    }

    [Fact] public void PilotReadiness_FlagsTiredPilot()
    {
        var c = new DateTime(2026, 12, 29, 8, 0, 0);
        var h = new HealthService(() => c);
        Assert.Null(h.PilotReadinessNote());
        h.SetSleep(TimeSpan.FromHours(3.5)); h.RecordHeartRate(115);
        var n = h.PilotReadinessNote();
        Assert.Contains("tidur", n); Assert.Contains("115", n);
        Assert.Contains("istirahat", h.PilotReadinessReport());
    }

    [Fact] public void Mode_Parse_Restore()
    {
        Assert.True(ViraModeService.TryParse("Olahraga", out var m)); Assert.Equal(ViraMode.Sehat, m);
        Assert.False(ViraModeService.TryParse("xyz", out _));
        var s = new ViraModeService(); s.Restore("Gcs"); Assert.Equal(ViraMode.Gcs, s.Mode);
        s.Restore("garbage"); Assert.Equal(ViraMode.Gcs, s.Mode);
        s.Restore("99"); Assert.Equal(ViraMode.Gcs, s.Mode);
    }
}

public class StravaTests
{
    private sealed class Fake : HttpMessageHandler
    {
        public List<(HttpMethod M, string Url, string Body, string? Auth)> Calls = new();
        public Func<HttpRequestMessage, string, HttpResponseMessage> Respond = (_, _) => new(HttpStatusCode.OK);
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage r, CancellationToken ct)
        {
            var body = r.Content == null ? "" : await r.Content.ReadAsStringAsync(ct);
            Calls.Add((r.Method, r.RequestUri!.ToString(), body, r.Headers.Authorization?.ToString()));
            return Respond(r, body);
        }
    }
    private static HttpResponseMessage Json(string j, HttpStatusCode c = HttpStatusCode.OK) => new(c) { Content = new StringContent(j, Encoding.UTF8, "application/json") };
    private static long Epoch(DateTime u) => new DateTimeOffset(u, TimeSpan.Zero).ToUnixTimeSeconds();
    private static readonly DateTime Now = new(2026, 12, 29, 6, 0, 0, DateTimeKind.Utc);

    private static (StravaService s, Fake f, Func<string?> stored) Make()
    {
        var f = new Fake();
        string? store = null;
        var s = new StravaService(new HttpClient(f), () => Now) { ClientId = "123", ClientSecret = "sec" };
        s.AttachStorage(() => store, v => store = v);
        return (s, f, () => store);
    }

    private const string TokenJson = "{\"access_token\":\"AT1\",\"refresh_token\":\"RT1\",\"expires_at\":%EXP%,\"scope\":\"read,activity:read\"}";
    private static string Tok(long exp) => TokenJson.Replace("%EXP%", exp.ToString());

    [Fact] public void AuthorizeUrl_HasRequiredParams()
    {
        var (s, _, _) = Make();
        var u = s.BuildAuthorizeUrl("vira://localhost/strava", "st8");
        Assert.StartsWith("https://www.strava.com/oauth/mobile/authorize?", u);
        Assert.Contains("client_id=123", u); Assert.Contains("response_type=code", u);
        Assert.Contains("scope=activity%3Aread", u); Assert.Contains("state=st8", u);
        Assert.Contains("redirect_uri=vira%3A%2F%2Flocalhost%2Fstrava", u);
        Assert.DoesNotContain("sec", u.Replace("scope", "").Replace("response", "")); // secret tidak boleh ada di URL
    }

    [Fact] public async Task Callback_Success_StoresTokens()
    {
        var (s, f, stored) = Make();
        f.Respond = (_, _) => Json(Tok(Epoch(Now) + 21600));
        var (ok, _) = await s.HandleCallbackAsync(new Uri("vira://localhost/strava?state=S&code=C1&scope=read,activity:read"), "S");
        Assert.True(ok); Assert.True(s.IsConnected);
        Assert.Contains("grant_type=authorization_code", f.Calls[0].Body); Assert.Contains("code=C1", f.Calls[0].Body);
        Assert.Contains("RT1", stored()!);
    }

    [Theory]
    [InlineData("vira://localhost/strava?state=EVIL&code=C", "S")]      // state salah (CSRF)
    [InlineData("vira://localhost/strava?code=C", "S")]                  // tanpa state
    [InlineData("vira://localhost/strava?state=S&code=C", null)]         // tidak ada state tersimpan
    [InlineData("vira://localhost/strava?state=S&error=access_denied", "S")]
    [InlineData("vira://localhost/strava?state=S", "S")]                 // tanpa code
    [InlineData("vira://localhost/strava?state=S&code=C&scope=read", "S")] // izin aktivitas tidak dicentang
    public async Task Callback_Rejects_BadInputs_WithoutNetwork(string url, string? state)
    {
        var (s, f, _) = Make();
        var (ok, msg) = await s.HandleCallbackAsync(new Uri(url), state);
        Assert.False(ok); Assert.False(s.IsConnected); Assert.Empty(f.Calls); Assert.NotEmpty(msg);
    }

    [Fact] public async Task Callback_BadCredentials_Reported()
    {
        var (s, f, _) = Make();
        f.Respond = (_, _) => Json("{\"message\":\"Bad Request\"}", HttpStatusCode.BadRequest);
        var (ok, msg) = await s.HandleCallbackAsync(new Uri("vira://localhost/strava?state=S&code=C&scope=activity:read"), "S");
        Assert.False(ok); Assert.Contains("Client ID/Secret", msg); Assert.False(s.IsConnected);
    }

    [Fact] public async Task Sync_FreshToken_NoRefresh_ParsesActivities()
    {
        var (s, f, _) = Make();
        f.Respond = (r, _) => r.RequestUri!.AbsolutePath.EndsWith("oauth/token") ? Json(Tok(Epoch(Now) + 21600))
            : Json("[{\"id\":9,\"name\":\"Pagi\",\"sport_type\":\"Run\",\"start_date_local\":\"2026-12-29T05:30:00Z\",\"distance\":5000.0,\"moving_time\":1500,\"total_elevation_gain\":20,\"average_speed\":3.33,\"average_heartrate\":150.2,\"max_heartrate\":171}]");
        await s.HandleCallbackAsync(new Uri("vira://localhost/strava?state=S&code=C&scope=activity:read"), "S");
        f.Calls.Clear();
        var (ok, _) = await s.SyncAsync(force: true);
        Assert.True(ok);
        Assert.Single(f.Calls); Assert.Equal("Bearer AT1", f.Calls[0].Auth); Assert.Contains("/athlete/activities", f.Calls[0].Url);
        var rep = s.LastActivityReport();
        Assert.Contains("5,0 km", rep); Assert.Contains("5:00/km", rep); Assert.Contains("25:00", rep); Assert.Contains("150", rep); Assert.Contains("Lari", rep);
    }

    [Fact] public async Task Sync_ExpiredToken_Refreshes_AndRotatesRefreshToken()
    {
        var (s, f, stored) = Make();
        var n = 0;
        f.Respond = (r, body) =>
        {
            if (r.RequestUri!.AbsolutePath.EndsWith("oauth/token"))
            {
                n++;
                return n == 1 ? Json(Tok(Epoch(Now) + 60))   // hampir kedaluwarsa
                    : Json("{\"access_token\":\"AT2\",\"refresh_token\":\"RT2\",\"expires_at\":" + (Epoch(Now) + 21600) + "}");
            }
            return Json("[]");
        };
        await s.HandleCallbackAsync(new Uri("vira://localhost/strava?state=S&code=C&scope=activity:read"), "S");
        f.Calls.Clear();
        var (ok, _) = await s.SyncAsync(force: true);
        Assert.True(ok);
        Assert.Contains("grant_type=refresh_token", f.Calls[0].Body); Assert.Contains("refresh_token=RT1", f.Calls[0].Body);
        Assert.Equal("Bearer AT2", f.Calls[1].Auth);
        Assert.Contains("RT2", stored()!); Assert.DoesNotContain("RT1", stored()!); // refresh token lama tidak boleh tersisa
    }

    [Fact] public async Task Sync_RevokedRefresh_DisconnectsCleanly()
    {
        var (s, f, stored) = Make();
        var n = 0;
        f.Respond = (r, _) => ++n == 1 ? Json(Tok(Epoch(Now) + 10)) : Json("{}", HttpStatusCode.BadRequest);
        await s.HandleCallbackAsync(new Uri("vira://localhost/strava?state=S&code=C&scope=activity:read"), "S");
        var (ok, msg) = await s.SyncAsync(force: true);
        Assert.False(ok); Assert.Contains("Hubungkan ulang", msg); Assert.False(s.IsConnected); Assert.Null(stored());
    }

    [Fact] public async Task Sync_NetworkDown_KeepsTokens()
    {
        var (s, f, stored) = Make();
        var n = 0;
        f.Respond = (r, _) => { if (++n == 1) return Json(Tok(Epoch(Now) + 10)); throw new HttpRequestException("offline"); };
        await s.HandleCallbackAsync(new Uri("vira://localhost/strava?state=S&code=C&scope=activity:read"), "S");
        var (ok, msg) = await s.SyncAsync(force: true);
        Assert.False(ok); Assert.True(s.IsConnected); Assert.NotNull(stored());
        Assert.Contains("internet", msg);
    }

    [Fact] public async Task Sync_401_And_429_AreHandled()
    {
        var (s, f, _) = Make();
        f.Respond = (r, _) => r.RequestUri!.AbsolutePath.EndsWith("oauth/token") ? Json(Tok(Epoch(Now) + 21600)) : Json("[]", (HttpStatusCode)429);
        await s.HandleCallbackAsync(new Uri("vira://localhost/strava?state=S&code=C&scope=activity:read"), "S");
        var (ok, msg) = await s.SyncAsync(force: true);
        Assert.False(ok); Assert.Contains("Batas", msg); Assert.True(s.IsConnected);
        f.Respond = (r, _) => Json("{}", HttpStatusCode.Unauthorized);
        (ok, msg) = await s.SyncAsync(force: true);
        Assert.False(ok); Assert.False(s.IsConnected);
    }

    [Fact] public async Task Disconnect_ClearsEverything()
    {
        var (s, f, stored) = Make();
        f.Respond = (_, _) => Json(Tok(Epoch(Now) + 21600));
        await s.HandleCallbackAsync(new Uri("vira://localhost/strava?state=S&code=C&scope=activity:read"), "S");
        await s.DisconnectAsync();
        Assert.False(s.IsConnected); Assert.Null(stored()); Assert.Empty(s.Cached);
        Assert.Contains(f.Calls, c => c.Url.Contains("deauthorize"));
    }

    [Fact] public void NotConnected_GivesSetupHelp()
    {
        var s = new StravaService(new HttpClient(new Fake()), () => Now);
        Assert.Contains("strava.com/settings/api", s.NotConnectedMessage());
    }

    [Fact] public void ParseActivities_ToleratesMissingFields_AndBadJson()
    {
        var l = StravaService.ParseActivities("[{\"id\":1,\"start_date_local\":\"2026-12-29T05:30:00Z\"},{\"name\":\"tanpa tanggal\"},{\"start_date_local\":123}]");
        Assert.Single(l!); Assert.Null(l![0].AvgHr); Assert.Equal(0, l[0].DistanceM);
        Assert.Null(StravaService.ParseActivities("bukan json")); Assert.Null(StravaService.ParseActivities("{}"));
        Assert.Empty(StravaService.ParseActivities("[]")!);
    }

    [Fact] public void Report_NoPaceDivByZero_ForZeroDistance()
    {
        var a = new WorkoutActivity { SportType = "Run", Name = "x", Start = new DateTime(2026, 12, 29, 6, 0, 0), DistanceM = 0, MovingSec = 600 };
        var t = StravaService.Format(a);
        Assert.DoesNotContain("Pace", t);
    }

    [Fact] public async Task WeeklyReport_Aggregates_AndFiltersOld()
    {
        var (s, f, _) = Make();
        f.Respond = (r, _) => r.RequestUri!.AbsolutePath.EndsWith("oauth/token") ? Json(Tok(Epoch(Now) + 21600)) : Json(
            "[{\"id\":1,\"name\":\"a\",\"sport_type\":\"Run\",\"start_date_local\":\"2026-12-28T05:00:00Z\",\"distance\":10000,\"moving_time\":3000,\"total_elevation_gain\":50,\"average_heartrate\":150}," +
            "{\"id\":2,\"name\":\"b\",\"sport_type\":\"Ride\",\"start_date_local\":\"2026-12-26T05:00:00Z\",\"distance\":20000,\"moving_time\":3600,\"total_elevation_gain\":100}," +
            "{\"id\":3,\"name\":\"lama\",\"sport_type\":\"Run\",\"start_date_local\":\"2026-12-10T05:00:00Z\",\"distance\":99000,\"moving_time\":999}]");
        await s.HandleCallbackAsync(new Uri("vira://localhost/strava?state=S&code=C&scope=activity:read"), "S");
        await s.SyncAsync(force: true);
        var r = s.WeeklyReport(new DateTime(2026, 12, 29, 12, 0, 0));
        Assert.Contains("2 sesi", r); Assert.Contains("30,0 km", r); Assert.DoesNotContain("99", r); Assert.Contains("Sepeda", r);
    }

    [Fact] public async Task AiContext_OnlyForWorkoutQuestions()
    {
        var (s, f, _) = Make();
        Assert.Equal("", s.ContextFor("olahraga terakhir"));
        f.Respond = (r, _) => r.RequestUri!.AbsolutePath.EndsWith("oauth/token") ? Json(Tok(Epoch(Now) + 21600)) :
            Json("[{\"id\":1,\"name\":\"a\",\"sport_type\":\"Run\",\"start_date_local\":\"2026-12-28T05:00:00Z\",\"distance\":10000,\"moving_time\":3000}]");
        await s.HandleCallbackAsync(new Uri("vira://localhost/strava?state=S&code=C&scope=activity:read"), "S");
        await s.SyncAsync(force: true);
        Assert.Contains("DATA OLAHRAGA", s.ContextFor("bagaimana olahraga lari saya"));
        Assert.Equal("", s.ContextFor("cuaca besok"));
    }

    [Fact] public async Task Sync_UsesCache_Within10Min()
    {
        var (s, f, _) = Make();
        f.Respond = (r, _) => r.RequestUri!.AbsolutePath.EndsWith("oauth/token") ? Json(Tok(Epoch(Now) + 21600)) :
            Json("[{\"id\":1,\"name\":\"a\",\"sport_type\":\"Run\",\"start_date_local\":\"2026-12-28T05:00:00Z\",\"distance\":1000,\"moving_time\":300}]");
        await s.HandleCallbackAsync(new Uri("vira://localhost/strava?state=S&code=C&scope=activity:read"), "S");
        await s.SyncAsync(force: true);
        var calls = f.Calls.Count;
        var (ok, msg) = await s.SyncAsync();
        Assert.True(ok); Assert.Equal("cache", msg); Assert.Equal(calls, f.Calls.Count);
    }
}
