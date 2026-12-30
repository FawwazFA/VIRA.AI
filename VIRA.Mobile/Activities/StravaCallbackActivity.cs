using Android.App;
using Android.Content;
using Android.OS;
using Android.Widget;
using VIRA.Mobile.Services;
using VIRA.Mobile.SharedServices;

namespace VIRA.Mobile.Activities;

/// <summary>Menerima redirect vira://localhost/strava?code=… dari Strava lalu menukar token.</summary>
[Activity(Label = "Strava", Exported = true, NoHistory = true, LaunchMode = Android.Content.PM.LaunchMode.SingleTask, Theme = "@style/AppTheme")]
[IntentFilter(new[] { Intent.ActionView },
    Categories = new[] { Intent.CategoryDefault, Intent.CategoryBrowsable },
    DataScheme = "vira", DataHost = "localhost", DataPathPrefix = "/strava")]
public class StravaCallbackActivity : Activity
{
    protected override void OnCreate(Bundle? b)
    {
        base.OnCreate(b);
        HealthAndroidSetup.Init(this);
        Handle(Intent);
    }

    protected override void OnNewIntent(Intent? intent) { base.OnNewIntent(intent); Handle(intent); }

    private async void Handle(Intent? intent)
    {
        var data = intent?.Data;
        string msg;
        try
        {
            if (data == null) msg = "Callback Strava kosong.";
            else
            {
                var expected = HealthAndroidSetup.TakeState(this);
                var uri = new Uri(data.ToString()!);
                var (ok, m) = await StravaService.Instance.HandleCallbackAsync(uri, expected);
                msg = m;
                if (ok) _ = StravaService.Instance.SyncAsync(force: true);
            }
        }
        catch (Exception ex) { msg = "Gagal memproses Strava: " + ex.Message; }
        Toast.MakeText(this, msg, ToastLength.Long)?.Show();
        var back = new Intent(this, typeof(HealthBandActivity));
        back.AddFlags(ActivityFlags.ClearTop | ActivityFlags.SingleTop);
        StartActivity(back);
        Finish();
    }
}
