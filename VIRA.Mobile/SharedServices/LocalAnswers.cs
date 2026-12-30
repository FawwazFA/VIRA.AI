using System.Globalization;
using System.Text;
using VIRA.Mobile.SharedModels;

namespace VIRA.Mobile.SharedServices;

/// <summary>Jawaban dari data lokal nyata (tugas, baterai, kalender) — tanpa AI, tanpa data karangan.</summary>
public static class LocalAnswers
{
    private static readonly CultureInfo Id = new("id-ID");

    /// <summary>Provider baterai & kalender diisi oleh lapisan Android; null = tidak tersedia.</summary>
    public static Func<(int Percent, bool Charging)?> BatteryProvider { get; set; } = () => null;
    public static Func<DateTime, DateTime, List<CalendarEntry>?> CalendarProvider { get; set; } = (_, _) => null;

    public sealed record CalendarEntry(DateTime Start, DateTime End, string Title, string? Location, bool AllDay);

    public static string Battery()
    {
        var b = BatteryProvider();
        if (b == null) return "Saya tidak bisa membaca status baterai saat ini.";
        var st = b.Value.Charging ? "sedang mengisi daya ⚡" : b.Value.Percent <= 15 ? "rendah, segera isi daya 🪫" : "tidak sedang diisi";
        return $"🔋 Baterai {b.Value.Percent}% — {st}.";
    }

    public static string Tasks(TaskManager tm, DateTime now)
    {
        var active = tm.GetActiveTasks();
        if (active.Count == 0) return "Tidak ada tugas aktif. 🎉";
        var sb = new StringBuilder($"📝 {active.Count} tugas aktif:\n");
        foreach (var t in active.Take(8))
        {
            var due = t.DueDate.HasValue ? $" — {FormatDue(t.DueDate.Value, now)}" : "";
            sb.AppendLine($"• {t.Title}{due}");
        }
        if (active.Count > 8) sb.AppendLine($"… dan {active.Count - 8} lainnya.");
        return sb.ToString().TrimEnd();
    }

    public static string FormatDue(DateTime due, DateTime now)
    {
        if (due < now) return "⚠️ lewat tenggat";
        if (due.Date == now.Date) return $"hari ini {due:HH:mm}";
        if (due.Date == now.Date.AddDays(1)) return $"besok {due:HH:mm}";
        return $"{due.ToString("d MMM", Id)} {due:HH:mm}";
    }

    public static string Schedule(DateTime now, TaskManager tm)
    {
        var cal = CalendarProvider(now.Date, now.Date.AddDays(1));
        var sb = new StringBuilder($"📅 Jadwal {now.ToString("dddd, d MMMM", Id)}\n");
        if (cal == null) sb.AppendLine("• Kalender: tidak dapat dibaca (izin kalender belum diberikan).");
        else if (cal.Count == 0) sb.AppendLine("• Kalender: tidak ada acara hari ini.");
        else foreach (var e in cal.OrderBy(x => x.Start).Take(10))
            sb.AppendLine($"• {(e.AllDay ? "Seharian" : e.Start.ToString("HH:mm", CultureInfo.InvariantCulture))} — {e.Title}" + (string.IsNullOrWhiteSpace(e.Location) ? "" : $" ({e.Location})"));
        var due = tm.GetActiveTasks().Where(t => t.DueDate.HasValue && t.DueDate.Value.Date <= now.Date).ToList();
        if (due.Count > 0)
        {
            sb.AppendLine("Tugas jatuh tempo:");
            foreach (var t in due.Take(8)) sb.AppendLine($"• {t.Title} — {FormatDue(t.DueDate!.Value, now)}");
        }
        return sb.ToString().TrimEnd();
    }

    public static string DailySummary(DateTime now, TaskManager tm)
    {
        var sb = new StringBuilder($"🗓 Ringkasan {now.ToString("dddd, d MMMM yyyy", Id)}\n");
        var active = tm.GetActiveTasks();
        var done = tm.GetCompletedTasks().Count(t => t.CompletedAt?.Date == now.Date);
        sb.AppendLine($"• Tugas: {active.Count} aktif, {done} selesai hari ini");
        var cal = CalendarProvider(now.Date, now.Date.AddDays(1));
        if (cal != null) sb.AppendLine($"• Acara hari ini: {cal.Count}" + (cal.Count > 0 ? $" (berikutnya: {cal.Where(e => e.End > now).OrderBy(e => e.Start).Select(e => $"{e.Start:HH:mm} {e.Title}").FirstOrDefault() ?? "tidak ada"})" : ""));
        var b = BatteryProvider();
        if (b != null) sb.AppendLine($"• Baterai HP: {b.Value.Percent}%");
        var h = HealthService.Instance;
        if (h.HasAnyData) sb.AppendLine("• Kesehatan: katakan “laporan kesehatan” untuk detail");
        return sb.ToString().TrimEnd();
    }
}
