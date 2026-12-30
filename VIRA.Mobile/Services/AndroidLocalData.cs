#if __ANDROID__
using Android.Content;
using Android.OS;
using Android.Provider;
using VIRA.Mobile.SharedServices;

namespace VIRA.Mobile.Services;

/// <summary>Menyambungkan baterai & kalender perangkat ke LocalAnswers. Tanpa izin/ data → null (jujur, bukan angka karangan).</summary>
public static class AndroidLocalData
{
    private static bool _done;

    public static void Init(Context ctx)
    {
        if (_done) return;
        _done = true;
        var app = ctx.ApplicationContext ?? ctx;

        LocalAnswers.BatteryProvider = () =>
        {
            try
            {
                var bm = (BatteryManager?)app.GetSystemService(Context.BatteryService);
                if (bm == null) return null;
                var pct = bm.GetIntProperty((int)BatteryProperty.Capacity);
                if (pct <= 0 || pct > 100) return null;
                var status = bm.GetIntProperty((int)BatteryProperty.Status);
                var charging = status == (int)BatteryStatus.Charging || status == (int)BatteryStatus.Full;
                return (pct, charging);
            }
            catch { return null; }
        };

        LocalAnswers.CalendarProvider = (from, to) =>
        {
            try
            {
                if (app.CheckSelfPermission(Android.Manifest.Permission.ReadCalendar) != Android.Content.PM.Permission.Granted) return null;
                long f = new DateTimeOffset(from).ToUnixTimeMilliseconds(), t = new DateTimeOffset(to).ToUnixTimeMilliseconds();
                var uri = CalendarContract.Instances.ContentUri!.BuildUpon()!;
                ContentUris.AppendId(uri, f); ContentUris.AppendId(uri, t);
                var list = new List<LocalAnswers.CalendarEntry>();
                using var c = app.ContentResolver!.Query(uri.Build()!,
                    new[] { "begin", "end",
                            "title", "eventLocation",
                            "allDay" }, null, null, "begin ASC");
                if (c == null) return null;
                while (c.MoveToNext())
                {
                    var allDay = c.GetInt(4) == 1;
                    // acara seharian disimpan dalam UTC; jangan konversi zona agar tidak mundur sehari
                    var s = allDay ? DateTimeOffset.FromUnixTimeMilliseconds(c.GetLong(0)).UtcDateTime.Date : DateTimeOffset.FromUnixTimeMilliseconds(c.GetLong(0)).LocalDateTime;
                    var e = allDay ? DateTimeOffset.FromUnixTimeMilliseconds(c.GetLong(1)).UtcDateTime.Date : DateTimeOffset.FromUnixTimeMilliseconds(c.GetLong(1)).LocalDateTime;
                    list.Add(new LocalAnswers.CalendarEntry(s, e, c.GetString(2) ?? "(tanpa judul)", c.GetString(3), allDay));
                    if (list.Count >= 50) break;
                }
                return list;
            }
            catch (Exception ex) { Android.Util.Log.Warn("VIRA_Cal", ex.Message); return null; }
        };
    }
}
#endif
