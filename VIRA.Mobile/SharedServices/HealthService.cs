using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using VIRA.Mobile.SharedModels;

namespace VIRA.Mobile.SharedServices;

/// <summary>
/// Inti pemantauan kesehatan: menerima data band (BLE) / input manual, menyimpan,
/// menjawab pertanyaan, membuat laporan harian/mingguan, dan memberi peringatan.
/// BUKAN alat medis — semua ambang bersifat informatif.
/// </summary>
public sealed class HealthService
{
    public static HealthService Instance { get; } = new();

    public const int StepGoal = 8000;
    public const int HrHighBpm = 120;     // dipakai untuk peringatan berkelanjutan
    public const int HrLowBpm = 40;
    public const int SpO2LowPercent = 90;
    public static readonly TimeSpan StaleAfter = TimeSpan.FromMinutes(5);
    private static readonly TimeSpan AlertWindow = TimeSpan.FromMinutes(5);
    private static readonly TimeSpan AlertCooldown = TimeSpan.FromMinutes(30);

    public const string Disclaimer = "ℹ️ Informasi ini bukan diagnosis medis. Bila merasa tidak sehat, hubungi tenaga kesehatan.";

    private readonly HealthDataStore _store = new();
    private readonly Func<DateTime> _now;
    private readonly Dictionary<string, DateTime> _lastAlert = new();
    private readonly object _alertLock = new();

    public string? BandName { get; set; }
    public bool BandConnected { get; set; }

    /// <summary>Dipicu saat ada kondisi yang perlu perhatian (sudah dibatasi cooldown).</summary>
    public event Action<string>? OnAlert;

    public HealthService(Func<DateTime>? now = null) => _now = now ?? (() => DateTime.Now);

    public void UsePersistence(string path) => _store.UsePath(path);
    public void Flush() => _store.Flush(_now());

    // ─── Ingest ───────────────────────────────────────────────────────────────

    public void RecordHeartRate(int bpm, HealthSource src = HealthSource.Band)
    {
        if (bpm < 20 || bpm > 250) return; // pembacaan sensor tidak masuk akal
        Add(HealthMetric.HeartRate, bpm, src);
        CheckHeartRateAlert();
    }

    public void RecordSpO2(double percent, HealthSource src = HealthSource.Band)
    {
        if (percent < 50 || percent > 100) return;
        Add(HealthMetric.SpO2, percent, src);
        if (percent < SpO2LowPercent)
            RaiseAlert("spo2", $"⚠️ SpO2 terbaca {percent:0}% (di bawah {SpO2LowPercent}%). Duduk tenang dan ukur ulang; bila tetap rendah atau sesak, segera cari bantuan medis.");
    }

    public void RecordBandBattery(int percent) { if (percent is >= 0 and <= 100) Add(HealthMetric.BandBattery, percent, HealthSource.Band); }

    /// <summary>Total langkah hari ini (kumulatif, bukan tambahan).</summary>
    public void SetStepsToday(int steps, HealthSource src = HealthSource.Manual)
    {
        if (steps < 0 || steps > 200_000) return;
        Add(HealthMetric.Steps, steps, src);
    }

    /// <summary>Durasi tidur malam terakhir.</summary>
    public void SetSleep(TimeSpan duration, HealthSource src = HealthSource.Manual)
    {
        if (duration <= TimeSpan.Zero || duration > TimeSpan.FromHours(20)) return;
        Add(HealthMetric.SleepMinutes, Math.Round(duration.TotalMinutes), src);
    }

    private void Add(HealthMetric m, double v, HealthSource s)
        => _store.Add(new HealthSample { Time = _now(), Metric = m, Value = v, Source = s }, _now());

    // ─── Alerts ───────────────────────────────────────────────────────────────

    private void CheckHeartRateAlert()
    {
        var now = _now();
        var recent = _store.Range(HealthMetric.HeartRate, now - AlertWindow, now.AddSeconds(1));
        // Butuh data yang benar-benar mencakup hampir seluruh jendela 5 menit.
        if (recent.Count < 5 || recent[^1].Time - recent[0].Time < AlertWindow - TimeSpan.FromMinutes(1)) return;
        if (recent.All(s => s.Value > HrHighBpm))
            RaiseAlert("hr_high", $"⚠️ Detak jantung tinggi terus-menerus (>{HrHighBpm} BPM selama ±5 menit). Jika Anda sedang tidak berolahraga, istirahat dan atur napas. Bila disertai nyeri dada/pusing, segera cari bantuan medis.");
        else if (recent.All(s => s.Value < HrLowBpm))
            RaiseAlert("hr_low", $"⚠️ Detak jantung rendah terus-menerus (<{HrLowBpm} BPM selama ±5 menit). Jika disertai pusing atau lemas, segera cari bantuan medis.");
    }

    private void RaiseAlert(string key, string text)
    {
        lock (_alertLock)
        {
            var now = _now();
            if (_lastAlert.TryGetValue(key, out var last) && now - last < AlertCooldown) return;
            _lastAlert[key] = now;
        }
        OnAlert?.Invoke(text);
    }

    // ─── Queries ──────────────────────────────────────────────────────────────

    public bool HasAnyData => new[] { HealthMetric.HeartRate, HealthMetric.SpO2, HealthMetric.Steps, HealthMetric.SleepMinutes }
        .Any(m => _store.Latest(m) != null);

    private static string Ago(TimeSpan d) =>
        d < TimeSpan.FromMinutes(1) ? "baru saja" :
        d < TimeSpan.FromHours(1) ? $"{(int)d.TotalMinutes} menit lalu" :
        d < TimeSpan.FromDays(1) ? $"{(int)d.TotalHours} jam lalu" : $"{(int)d.TotalDays} hari lalu";

    private int? StepsOn(DateTime day)
    {
        var s = _store.Range(HealthMetric.Steps, day.Date, day.Date.AddDays(1));
        if (s.Count == 0) return null;
        // Entri manual adalah koreksi pengguna → menang atas angka band.
        var manual = s.FindLast(x => x.Source == HealthSource.Manual);
        if (manual != null) return (int)manual.Value;
        return (int)s.Max(x => x.Value); // band mengirim kumulatif → ambil yang terbesar
    }

    private TimeSpan? SleepFor(DateTime wakeDay)
    {
        var s = _store.Range(HealthMetric.SleepMinutes, wakeDay.Date, wakeDay.Date.AddDays(1));
        return s.Count == 0 ? null : TimeSpan.FromMinutes(s[^1].Value);
    }

    public string NoDataMessage() =>
        "Belum ada data kesehatan. Hubungkan band dengan perintah “hubungkan band”, " +
        "atau catat manual: “catat langkah 5000”, “catat tidur 7 jam”.";

    public string HeartRateReport()
    {
        var now = _now();
        var hr = _store.Latest(HealthMetric.HeartRate);
        if (hr == null) return BandConnected
            ? "Band terhubung tetapi belum ada pembacaan detak jantung. Pastikan band menempel di pergelangan dan fitur siaran detak jantung aktif."
            : NoDataMessage();

        var sb = new StringBuilder();
        var age = now - hr.Time;
        sb.AppendLine($"❤️ Detak jantung: {hr.Value:0} BPM ({Ago(age)})");
        if (age > StaleAfter) sb.AppendLine("⚠️ Data ini sudah lama, bukan kondisi saat ini.");
        else sb.AppendLine("• " + ClassifyHr(hr.Value));

        var today = _store.Range(HealthMetric.HeartRate, now.Date, now.AddSeconds(1));
        if (today.Count >= 3)
            sb.AppendLine($"• Hari ini: rata-rata {today.Average(x => x.Value):0}, min {today.Min(x => x.Value):0}, maks {today.Max(x => x.Value):0} BPM");

        var ox = _store.Latest(HealthMetric.SpO2);
        if (ox != null) sb.AppendLine($"• SpO2: {ox.Value:0}% ({Ago(now - ox.Time)}) — {(ox.Value >= 95 ? "normal" : ox.Value >= SpO2LowPercent ? "agak rendah, ukur ulang" : "rendah, perhatikan!")}");
        sb.Append(Disclaimer);
        return sb.ToString();
    }

    private static string ClassifyHr(double bpm) =>
        bpm < HrLowBpm ? "Sangat rendah — perhatikan bila ada pusing/lemas" :
        bpm < 60 ? "Rendah (wajar untuk orang yang rutin berolahraga atau saat tidur)" :
        bpm <= 100 ? "Dalam rentang normal istirahat (60–100)" :
        bpm <= HrHighBpm ? "Agak tinggi — normal bila baru beraktivitas" :
        "Tinggi — bila sedang istirahat, tenangkan diri dan atur napas";

    public string StepsReport()
    {
        var steps = StepsOn(_now());
        if (steps == null) return "Belum ada data langkah hari ini. Catat manual: “catat langkah 5000”.";
        var pct = steps.Value * 100 / StepGoal;
        // Estimasi kasar (stride ±0,75 m, ±0,04 kkal/langkah) — diberi label perkiraan.
        return $"🏃 Langkah hari ini: {steps:N0} / {StepGoal:N0} ({pct}%)\n• Perkiraan jarak: {steps.Value * 0.75 / 1000:0.0} km\n• Perkiraan kalori: ±{steps.Value * 0.04:0} kkal";
    }

    public string SleepReport()
    {
        var s = SleepFor(_now());
        if (s == null) return "Belum ada data tidur untuk hari ini. Catat manual: “catat tidur 7 jam”.";
        return $"😴 Tidur semalam: {(int)s.Value.TotalHours} jam {s.Value.Minutes} menit\n• {ClassifySleep(s.Value.TotalHours)}";
    }

    private static string ClassifySleep(double h) =>
        h < 6 ? "Kurang (dewasa disarankan 7–9 jam)" : h <= 9 ? "Cukup (7–9 jam ideal)" : "Lebih dari 9 jam";

    public string BandStatus()
    {
        var now = _now();
        var sb = new StringBuilder();
        sb.AppendLine($"⌚ Band: {(BandName ?? "belum dipasangkan")}");
        sb.AppendLine($"• Koneksi: {(BandConnected ? "terhubung (BLE)" : "tidak terhubung")}");
        var b = _store.Latest(HealthMetric.BandBattery);
        if (b != null) sb.AppendLine($"• Baterai band: {b.Value:0}% ({Ago(now - b.Time)})");
        var hr = _store.Latest(HealthMetric.HeartRate);
        if (hr != null) sb.Append($"• Data terakhir: {Ago(now - hr.Time)}");
        return sb.ToString().TrimEnd();
    }

    /// <summary>Laporan harian lengkap.</summary>
    public string DailyReport()
    {
        if (!HasAnyData) return NoDataMessage();
        var now = _now();
        var sb = new StringBuilder($"📋 Laporan kesehatan — {now.ToString("dddd, d MMMM yyyy", new CultureInfo("id-ID"))}\n");

        var hr = _store.Range(HealthMetric.HeartRate, now.Date, now.AddSeconds(1));
        sb.AppendLine(hr.Count >= 3
            ? $"❤️ Detak jantung: rata-rata {hr.Average(x => x.Value):0} BPM (min {hr.Min(x => x.Value):0}, maks {hr.Max(x => x.Value):0}), {hr.Count} sampel"
            : "❤️ Detak jantung: data belum cukup hari ini");
        var ox = _store.Range(HealthMetric.SpO2, now.Date, now.AddSeconds(1));
        if (ox.Count > 0) sb.AppendLine($"🫁 SpO2: rata-rata {ox.Average(x => x.Value):0}% (terendah {ox.Min(x => x.Value):0}%)");
        var steps = StepsOn(now);
        sb.AppendLine(steps == null ? "🏃 Langkah: belum dicatat" : $"🏃 Langkah: {steps:N0} / {StepGoal:N0} ({steps.Value * 100 / StepGoal}%)");
        var sleep = SleepFor(now);
        sb.AppendLine(sleep == null ? "😴 Tidur: belum dicatat" : $"😴 Tidur: {(int)sleep.Value.TotalHours} j {sleep.Value.Minutes} m — {ClassifySleep(sleep.Value.TotalHours)}");

        var tips = new List<string>();
        if (steps != null && steps < StepGoal / 2 && now.Hour >= 15) tips.Add("Langkah masih sedikit — coba jalan santai 15–20 menit.");
        if (sleep != null && sleep.Value.TotalHours < 6) tips.Add("Tidur kurang — usahakan tidur lebih awal malam ini.");
        if (ox.Count > 0 && ox.Min(x => x.Value) < SpO2LowPercent) tips.Add("Ada SpO2 di bawah 90% — ukur ulang dalam keadaan tenang.");
        if (tips.Count > 0) { sb.AppendLine("Saran:"); foreach (var t in tips) sb.AppendLine("• " + t); }
        sb.Append(Disclaimer);
        return sb.ToString();
    }

    /// <summary>Ringkasan 7 hari terakhir.</summary>
    public string WeeklyReport()
    {
        if (!HasAnyData) return NoDataMessage();
        var now = _now();
        var from = now.Date.AddDays(-6);
        var sb = new StringBuilder("📊 Laporan 7 hari terakhir\n");

        var hr = _store.Range(HealthMetric.HeartRate, from, now.AddSeconds(1));
        sb.AppendLine(hr.Count >= 3 ? $"❤️ Detak jantung rata-rata: {hr.Average(x => x.Value):0} BPM ({hr.Min(x => x.Value):0}–{hr.Max(x => x.Value):0})" : "❤️ Detak jantung: data belum cukup");

        var stepDays = Enumerable.Range(0, 7).Select(i => from.AddDays(i)).Select(d => (d, v: StepsOn(d))).Where(x => x.v != null).ToList();
        if (stepDays.Count > 0)
        {
            var avg = stepDays.Average(x => x.v!.Value);
            var best = stepDays.MaxBy(x => x.v!.Value);
            sb.AppendLine($"🏃 Langkah rata-rata: {avg:N0}/hari ({stepDays.Count} hari tercatat); tertinggi {best.v:N0} pada {best.d.ToString("dddd", new CultureInfo("id-ID"))}; target tercapai {stepDays.Count(x => x.v >= StepGoal)} hari");
        }
        else sb.AppendLine("🏃 Langkah: belum ada data");

        var sleepDays = Enumerable.Range(0, 7).Select(i => SleepFor(from.AddDays(i))).Where(x => x != null).Select(x => x!.Value).ToList();
        sb.AppendLine(sleepDays.Count > 0
            ? $"😴 Tidur rata-rata: {sleepDays.Average(x => x.TotalHours):0.0} jam ({sleepDays.Count} malam tercatat), {sleepDays.Count(x => x.TotalHours < 6)} malam <6 jam"
            : "😴 Tidur: belum ada data");

        var ox = _store.Range(HealthMetric.SpO2, from, now.AddSeconds(1));
        if (ox.Count > 0) sb.AppendLine($"🫁 SpO2 rata-rata: {ox.Average(x => x.Value):0}% (terendah {ox.Min(x => x.Value):0}%)");
        sb.Append(Disclaimer);
        return sb.ToString();
    }

    // ─── Kesiapan pilot (informatif, tidak memblokir perintah) ─────────────────

    /// <summary>Catatan singkat bila data band menunjukkan kondisi pilot kurang prima; null bila tidak ada tanda/ data.</summary>
    public string? PilotReadinessNote()
    {
        var now = _now();
        var notes = new List<string>();
        var hr = _store.Latest(HealthMetric.HeartRate);
        if (hr != null && now - hr.Time <= StaleAfter && hr.Value > 100) notes.Add($"detak jantung {hr.Value:0} BPM (tinggi)");
        var ox = _store.Latest(HealthMetric.SpO2);
        if (ox != null && now - ox.Time <= TimeSpan.FromMinutes(30) && ox.Value < 92) notes.Add($"SpO2 {ox.Value:0}% (rendah)");
        var sleep = SleepFor(now);
        if (sleep != null && sleep.Value.TotalHours < 5) notes.Add($"tidur semalam hanya {sleep.Value.TotalHours:0.0} jam");
        return notes.Count == 0 ? null : "kondisi pilot: " + string.Join(", ", notes);
    }

    public string PilotReadinessReport()
    {
        if (!HasAnyData) return "Belum ada data kesehatan untuk menilai kesiapan pilot. " + NoDataMessage();
        var n = PilotReadinessNote();
        return (n == null
            ? "✅ Tidak ada tanda kelelahan dari data yang tersedia."
            : "⚠️ Perhatian — " + n + ". Pertimbangkan istirahat sebelum menerbangkan drone.")
            + "\nℹ️ Penilaian hanya dari data band/catatan yang ada, bukan pemeriksaan medis.";
    }

    // ─── Konteks untuk AI (hanya bila pertanyaan menyangkut kesehatan) ────────

    private static readonly Regex HealthWords = new(
        @"\b(kesehatan|sehat|detak|jantung|nadi|bpm|spo2|oksigen|langkah|tidur|capek|lelah|pusing|stres|stress|olahraga|band|kondisi\s+(saya|tubuh|badan)|health|heart|sleep|steps)\b",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    /// <summary>
    /// Teks konteks untuk system prompt AI. Kosong bila pesan bukan soal kesehatan atau belum ada data,
    /// sehingga data kesehatan tidak dikirim ke penyedia AI tanpa perlu.
    /// </summary>
    public string ContextFor(string? userMessage)
    {
        if (string.IsNullOrWhiteSpace(userMessage) || !HealthWords.IsMatch(userMessage) || !HasAnyData) return string.Empty;
        var now = _now();
        var sb = new StringBuilder("\n\nDATA KESEHATAN PENGGUNA (dari band/catatan manual; gunakan untuk menjawab, jangan mengarang angka lain, bukan diagnosis medis):\n");
        var hr = _store.Latest(HealthMetric.HeartRate);
        if (hr != null) sb.AppendLine($"- Detak jantung terakhir: {hr.Value:0} BPM ({Ago(now - hr.Time)})");
        var ox = _store.Latest(HealthMetric.SpO2);
        if (ox != null) sb.AppendLine($"- SpO2 terakhir: {ox.Value:0}% ({Ago(now - ox.Time)})");
        var steps = StepsOn(now);
        if (steps != null) sb.AppendLine($"- Langkah hari ini: {steps} (target {StepGoal})");
        var sleep = SleepFor(now);
        if (sleep != null) sb.AppendLine($"- Tidur semalam: {sleep.Value.TotalHours:0.0} jam");
        sb.AppendLine("Jika ada angka yang mengkhawatirkan, sarankan istirahat/ke tenaga kesehatan, jangan mendiagnosis.");
        return sb.ToString();
    }
}
