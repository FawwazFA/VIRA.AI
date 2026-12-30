#if __ANDROID__
using Android.App;
using Android.Content;
using Android.OS;
using VIRA.Mobile.SharedModels;
using VIRA.Mobile.SharedServices;

namespace VIRA.Mobile.Services;

/// <summary>Menjadwalkan pengingat tugas lewat AlarmManager dan menampilkan notifikasinya.</summary>
[BroadcastReceiver(Name = "com.vira.assistant.ReminderAlarmReceiver", Enabled = true, Exported = false)]
public class ReminderAlarmReceiver : BroadcastReceiver
{
    private const string Channel = "vira_reminders";
    private const string ExtraId = "task_id";
    private const string ExtraTitle = "task_title";

    public override void OnReceive(Context? context, Intent? intent)
    {
        if (context == null || intent == null) return;
        var id = intent.GetStringExtra(ExtraId) ?? "";
        var title = intent.GetStringExtra(ExtraTitle) ?? "Pengingat";
        // Jangan bunyi untuk tugas yang sudah selesai/dihapus sejak alarm dipasang.
        EnsureTasksLoaded(context);
        var task = TaskManager.Shared.GetAllTasks().FirstOrDefault(t => t.Id == id);
        if (task == null || task.IsCompleted) return;
        Show(context, id, task.Title);
    }

    public static void EnsureTasksLoaded(Context ctx)
        => TaskManager.Shared.UsePath(System.IO.Path.Combine((ctx.ApplicationContext ?? ctx).FilesDir!.AbsolutePath, "tasks.json"));

    private static PendingIntent? Pi(Context ctx, string id, string title, bool create)
    {
        var i = new Intent(ctx, typeof(ReminderAlarmReceiver)).PutExtra(ExtraId, id).PutExtra(ExtraTitle, title);
        i.SetAction("com.vira.assistant.REMINDER." + id); // unik per tugas agar bisa dibatalkan
        var flags = PendingIntentFlags.Immutable | (create ? PendingIntentFlags.UpdateCurrent : PendingIntentFlags.NoCreate);
        return PendingIntent.GetBroadcast(ctx, id.GetHashCode(), i, flags);
    }

    public static void Schedule(Context ctx, ViraTask t)
    {
        try
        {
            if (!t.DueDate.HasValue || t.IsCompleted || t.DueDate.Value <= DateTime.Now) return;
            var am = (AlarmManager?)ctx.GetSystemService(Context.AlarmService);
            if (am == null) return;
            var at = new DateTimeOffset(t.DueDate.Value).ToUnixTimeMilliseconds();
            var pi = Pi(ctx, t.Id, t.Title, true)!;
            var exact = Build.VERSION.SdkInt < BuildVersionCodes.S || am.CanScheduleExactAlarms();
            if (exact) am.SetExactAndAllowWhileIdle(AlarmType.RtcWakeup, at, pi);
            else am.SetAndAllowWhileIdle(AlarmType.RtcWakeup, at, pi); // tanpa izin alarm tepat: bisa tertunda beberapa menit
        }
        catch (Exception ex) { Android.Util.Log.Warn("VIRA_Reminder", $"Schedule gagal: {ex.Message}"); }
    }

    public static void Cancel(Context ctx, ViraTask t)
    {
        try
        {
            var am = (AlarmManager?)ctx.GetSystemService(Context.AlarmService);
            var pi = Pi(ctx, t.Id, t.Title, false);
            if (pi != null) { am?.Cancel(pi); pi.Cancel(); }
        }
        catch (Exception ex) { Android.Util.Log.Warn("VIRA_Reminder", $"Cancel gagal: {ex.Message}"); }
    }

    /// <summary>Pasang ulang semua alarm (setelah boot / app dibuka). Aman dipanggil berulang.</summary>
    public static void RescheduleAll(Context ctx)
    {
        EnsureTasksLoaded(ctx);
        foreach (var t in TaskManager.Shared.GetActiveTasks().Where(t => t.DueDate.HasValue)) Schedule(ctx, t);
    }

    /// <summary>Hubungkan TaskManager.Shared ke alarm. Idempoten.</summary>
    private static bool _wired;
    public static void Wire(Context ctx)
    {
        var app = ctx.ApplicationContext ?? ctx;
        EnsureTasksLoaded(app);
        if (_wired) return;
        _wired = true;
        TaskManager.Shared.Added += t => Schedule(app, t);
        TaskManager.Shared.Removed += t => Cancel(app, t);
    }

    private static void Show(Context ctx, string id, string title)
    {
        var m = (NotificationManager?)ctx.GetSystemService(Context.NotificationService);
        if (m == null) return;
        if (Build.VERSION.SdkInt >= BuildVersionCodes.O)
            m.CreateNotificationChannel(new NotificationChannel(Channel, "Pengingat", NotificationImportance.High));
        var open = PendingIntent.GetActivity(ctx, 0, new Intent(ctx, typeof(Activities.MainActivity)), PendingIntentFlags.UpdateCurrent | PendingIntentFlags.Immutable);
        var n = new Notification.Builder(ctx, Channel)
            .SetContentTitle("⏰ Pengingat VIRA").SetContentText(title)
            .SetSmallIcon(Android.Resource.Drawable.IcDialogInfo)
            .SetContentIntent(open).SetAutoCancel(true).Build();
        m.Notify(("rem" + id).GetHashCode(), n);
    }
}
#endif
