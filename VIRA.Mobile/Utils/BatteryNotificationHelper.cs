#if __ANDROID__
using Android.App;
using Android.Content;
using Android.OS;
using VIRA.Mobile.Services;

namespace VIRA.Mobile.Utils;

/// <summary>
/// Helper untuk membuat dan menampilkan notifikasi analisis baterai.
/// </summary>
public static class BatteryNotificationHelper
{
    private const string ChannelId = "vira_battery_channel";
    private const string ChannelName = "VIRA Battery Monitor";
    private const int AnalysisNotifId = 2002;

    public static void CreateChannel(Context context)
    {
        if (Build.VERSION.SdkInt < BuildVersionCodes.O) return;

        var manager = (NotificationManager?)context.GetSystemService(Context.NotificationService);
        if (manager == null) return;

        // Channel untuk analisis (bisa berbunyi)
        var analysisChannel = new NotificationChannel(
            ChannelId, ChannelName, NotificationImportance.Default)
        {
            Description = "Notifikasi analisis penggunaan baterai VIRA",
            LockscreenVisibility = NotificationVisibility.Public
        };
        analysisChannel.EnableVibration(false);
        manager.CreateNotificationChannel(analysisChannel);

        // Channel silent untuk status bar foreground service
        var silentChannel = new NotificationChannel(
            "vira_battery_silent", "VIRA Battery Status", NotificationImportance.Min)
        {
            Description = "Status baterai di background"
        };
        manager.CreateNotificationChannel(silentChannel);
    }

    /// <summary>Notifikasi silent untuk foreground service (wajib ada).</summary>
    public static Notification BuildSilentNotification(Context context, string title, string text)
    {
        var builder = new Notification.Builder(context, "vira_battery_silent")
            .SetContentTitle(title)
            .SetContentText(text)
            .SetSmallIcon(Android.Resource.Drawable.IcDialogInfo)
            .SetOngoing(true)
            .SetPriority((int)NotificationPriority.Min);

        return builder.Build();
    }

    /// <summary>Update notifikasi status bar dengan level baterai terkini.</summary>
    public static void UpdateStatusNotification(Context context, int notifId, int level, bool isCharging)
    {
        var manager = (NotificationManager?)context.GetSystemService(Context.NotificationService);
        if (manager == null) return;

        var icon = level switch
        {
            <= 10 => "🔴",
            <= 20 => "🟡",
            <= 50 => "🟠",
            _     => "🟢"
        };
        var statusText = isCharging ? $"Charging ⚡ {level}%" : $"{icon} {level}%";

        var notification = new Notification.Builder(context, "vira_battery_silent")
            .SetContentTitle("VIRA Battery Monitor")
            .SetContentText(statusText)
            .SetSmallIcon(Android.Resource.Drawable.IcDialogInfo)
            .SetOngoing(true)
            .SetPriority((int)NotificationPriority.Min)
            .Build();

        manager.Notify(notifId, notification);
    }

    /// <summary>Tampilkan notifikasi hasil analisis baterai.</summary>
    public static void ShowAnalysisNotification(Context context, BatteryAnalysisResult analysis)
    {
        var manager = (NotificationManager?)context.GetSystemService(Context.NotificationService);
        if (manager == null) return;

        // Intent untuk buka MainActivity saat notif di-tap
        var mainIntent = new Intent(context, typeof(Android.App.Activity));
        mainIntent.SetFlags(ActivityFlags.NewTask | ActivityFlags.ClearTop);
        var pendingIntent = PendingIntent.GetActivity(
            context, 0, mainIntent,
            PendingIntentFlags.UpdateCurrent | PendingIntentFlags.Immutable);

        var priority = analysis.IsUrgent
            ? (int)NotificationPriority.High
            : (int)NotificationPriority.Default;

        var builder = new Notification.Builder(context, ChannelId)
            .SetContentTitle($"{analysis.Emoji} {analysis.Summary}")
            .SetContentText(analysis.Detail)
            .SetStyle(new Notification.BigTextStyle()
                .BigText($"{analysis.Detail}\n\n💡 {analysis.Recommendation}"))
            .SetSmallIcon(Android.Resource.Drawable.IcDialogInfo)
            .SetContentIntent(pendingIntent)
            .SetAutoCancel(true)
            .SetPriority(priority);

        if (analysis.IsUrgent)
            builder.SetDefaults(NotificationDefaults.Vibrate);

        // ID unik per analisis agar tidak tumpuk
        var notifId = AnalysisNotifId + (int)(DateTime.Now.Ticks % 100);
        manager.Notify(notifId, builder.Build());

        Android.Util.Log.Info("VIRA_BatteryNotif", $"Notification shown: {analysis.Summary}");
    }
}
#endif
