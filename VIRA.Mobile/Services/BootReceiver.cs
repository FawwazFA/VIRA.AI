#if __ANDROID__
using Android.App;
using Android.Content;
using Android.OS;

namespace VIRA.Mobile.Services;

/// <summary>
/// Auto-start BatteryAnalysisService saat device reboot.
/// </summary>
[BroadcastReceiver(Name = "com.vira.assistant.BootReceiver",
                   Enabled = true, Exported = true)]
[IntentFilter(new[] { Intent.ActionBootCompleted })]
public class BootReceiver : BroadcastReceiver
{
    public override void OnReceive(Context? context, Intent? intent)
    {
        if (intent?.Action != Intent.ActionBootCompleted || context == null) return;

        Android.Util.Log.Info("VIRA_Boot", "Boot completed — starting BatteryAnalysisService");

        try { ReminderAlarmReceiver.RescheduleAll(context); } catch (Exception ex) { Android.Util.Log.Warn("VIRA_Boot", $"Reschedule: {ex.Message}"); }

        var serviceIntent = new Intent(context, typeof(BatteryAnalysisService));
        if (Build.VERSION.SdkInt >= BuildVersionCodes.O)
            context.StartForegroundService(serviceIntent);
        else
            context.StartService(serviceIntent);
    }
}
#endif
