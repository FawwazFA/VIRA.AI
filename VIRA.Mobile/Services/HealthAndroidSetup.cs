#if __ANDROID__
using Android.Content;
using VIRA.Mobile.SharedServices;

namespace VIRA.Mobile.Services;

/// <summary>Menghubungkan penyimpanan Android (SharedPreferences) ke Strava, mode VIRA, dan data kesehatan. Idempoten.</summary>
public static class HealthAndroidSetup
{
    private const string Prefs = "vira_settings";
    public const string RedirectUri = "vira://localhost/strava";
    private static bool _done;

    public static void Init(Context ctx)
    {
        var app = ctx.ApplicationContext ?? ctx;
        var prefs = app.GetSharedPreferences(Prefs, FileCreationMode.Private)!;

        // Konfigurasi server VIRA dipakai bersama oleh semua RemoteDeviceManagerService baru
        RemoteDeviceManagerService.DefaultServerUrl = prefs.GetString("vira_server_url", "http://103.142.21.178:5153") ?? "http://103.142.21.178:5153";
        RemoteDeviceManagerService.DefaultOwnerToken = SecureStore.Decrypt(prefs.GetString("vira_owner_token", "")) ?? "";

        WeatherApiService.DefaultKey = SecureStore.Decrypt(prefs.GetString("weather_api_key", "")) ?? "";
        NewsApiService.DefaultKey = SecureStore.Decrypt(prefs.GetString("news_api_key", "")) ?? "";

        var strava = StravaService.Instance;
        strava.ClientId = prefs.GetString("strava_client_id", null);
        strava.ClientSecret = SecureStore.Decrypt(prefs.GetString("strava_client_secret", null));
        if (_done) return;
        _done = true;

        // Token Strava dienkripsi (Android Keystore). Data lama tanpa awalan tetap terbaca lalu dimigrasi saat disimpan.
        strava.AttachStorage(
            () => SecureStore.Decrypt(prefs.GetString("strava_tokens", null)),
            v =>
            {
                var e = prefs.Edit()!;
                if (v == null) e.Remove("strava_tokens");
                else
                {
                    var enc = SecureStore.Encrypt(v);
                    if (enc == null) e.Remove("strava_tokens"); // gagal enkripsi → jangan simpan teks biasa
                    else e.PutString("strava_tokens", enc);
                }
                e.Apply();
            });

        AndroidLocalData.Init(app);
        ReminderAlarmReceiver.Wire(app);

        ViraModeService.Instance.Restore(prefs.GetString("vira_mode", null));
        ViraModeService.Instance.Changed += m => prefs.Edit()!.PutString("vira_mode", m.ToString())!.Apply();

        HealthService.Instance.UsePersistence(System.IO.Path.Combine(app.FilesDir!.AbsolutePath, "health.json"));
    }

    public static void SaveInfoKeys(Context ctx, string? weather, string? news)
    {
        var e = ctx.GetSharedPreferences(Prefs, FileCreationMode.Private)!.Edit()!;
        if (!string.IsNullOrWhiteSpace(weather)) { e.PutString("weather_api_key", SecureStore.Encrypt(weather.Trim()) ?? ""); WeatherApiService.DefaultKey = weather.Trim(); }
        if (!string.IsNullOrWhiteSpace(news)) { e.PutString("news_api_key", SecureStore.Encrypt(news.Trim()) ?? ""); NewsApiService.DefaultKey = news.Trim(); }
        e.Apply();
    }

    /// <summary>Simpan URL + owner token server VIRA (token dienkripsi Keystore).</summary>
    public static void SaveServerConfig(Context ctx, string? url, string? ownerToken)
    {
        var e = ctx.GetSharedPreferences(Prefs, FileCreationMode.Private)!.Edit()!;
        if (!string.IsNullOrWhiteSpace(url))
        {
            var u = url.Trim().TrimEnd('/');
            e.PutString("vira_server_url", u);
            RemoteDeviceManagerService.DefaultServerUrl = u;
        }
        if (!string.IsNullOrWhiteSpace(ownerToken))
        {
            e.PutString("vira_owner_token", SecureStore.Encrypt(ownerToken.Trim()) ?? "");
            RemoteDeviceManagerService.DefaultOwnerToken = ownerToken.Trim();
        }
        e.Apply();
    }

    public static void SaveStravaCredentials(Context ctx, string id, string secret)
    {
        ctx.GetSharedPreferences(Prefs, FileCreationMode.Private)!.Edit()!
            .PutString("strava_client_id", id.Trim())!.PutString("strava_client_secret", SecureStore.Encrypt(secret.Trim()) ?? "")!.Apply();
        StravaService.Instance.ClientId = id.Trim();
        StravaService.Instance.ClientSecret = secret.Trim();
    }

    /// <summary>Buka halaman izin Strava di browser. State acak disimpan untuk mencegah pemalsuan callback.</summary>
    public static bool BeginStravaAuth(Context ctx)
    {
        var s = StravaService.Instance;
        if (!s.IsConfigured) return false;
        var state = Guid.NewGuid().ToString("N");
        ctx.GetSharedPreferences(Prefs, FileCreationMode.Private)!.Edit()!.PutString("strava_state", state)!.Apply();
        var intent = new Intent(Intent.ActionView, Android.Net.Uri.Parse(s.BuildAuthorizeUrl(RedirectUri, state)));
        intent.AddFlags(ActivityFlags.NewTask);
        ctx.StartActivity(intent);
        return true;
    }

    public static string? TakeState(Context ctx)
    {
        var p = ctx.GetSharedPreferences(Prefs, FileCreationMode.Private)!;
        var st = p.GetString("strava_state", null);
        p.Edit()!.Remove("strava_state")!.Apply(); // sekali pakai
        return st;
    }
}
#endif
