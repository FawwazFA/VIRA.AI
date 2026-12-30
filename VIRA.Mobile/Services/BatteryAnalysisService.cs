#if __ANDROID__
using Android.App;
using Android.Content;
using Android.OS;
using Android.Content.PM;
using Java.Lang;
using VIRA.Mobile.Utils;

namespace VIRA.Mobile.Services;

/// <summary>
/// Foreground Service yang berjalan di background setiap 30–60 menit,
/// menganalisis penggunaan baterai dan menampilkan notifikasi.
/// Adaptasi dari analisis telemetri PIA — mengganti sensor drone
/// dengan data baterai Android.
/// </summary>
[Service(Name = "com.vira.assistant.BatteryAnalysisService",
         ForegroundServiceType = ForegroundService.TypeDataSync)]
public class BatteryAnalysisService : Service
{
    private const string TAG = "VIRA_BatteryService";
    private const int NotificationId = 2001;
    private const int AnalysisIntervalMs = 30 * 60 * 1000; // 30 menit default

    private Handler? _handler;
    private Runnable? _analysisRunnable;
    private BatteryHistory _history = new();
    private bool _isRunning;

    public override IBinder? OnBind(Intent? intent) => null;

    public override StartCommandResult OnStartCommand(Intent? intent, StartCommandFlags flags, int startId)
    {
        Android.Util.Log.Info(TAG, "BatteryAnalysisService started");

        // Buat notification channel dan mulai sebagai foreground service
        BatteryNotificationHelper.CreateChannel(this);
        var notification = BatteryNotificationHelper.BuildSilentNotification(
            this, "VIRA Battery Monitor", "Memantau penggunaan baterai...");
        StartForeground(NotificationId, notification);

        StartPeriodicAnalysis();
        return StartCommandResult.Sticky;
    }

    public override void OnDestroy()
    {
        _isRunning = false;
        _handler?.RemoveCallbacks(_analysisRunnable!);
        StopForeground(StopForegroundFlags.Remove);
        base.OnDestroy();
    }

    // ─── Periodic Analysis ────────────────────────────────────────────────────

    private void StartPeriodicAnalysis()
    {
        _isRunning = true;
        _handler = new Handler(Looper.MainLooper!);

        _analysisRunnable = new Runnable(() =>
        {
            if (!_isRunning) return;
            RunAnalysis();
            // Interval acak 30–60 menit agar tidak terlalu predictable
            var interval = new Random().Next(AnalysisIntervalMs, AnalysisIntervalMs * 2);
            _handler?.PostDelayed(_analysisRunnable!, interval);
        });

        // Jalankan pertama kali setelah 30 menit
        _handler.PostDelayed(_analysisRunnable, AnalysisIntervalMs);

        // Langsung analisis saat service start (untuk feedback awal)
        _handler.PostDelayed(new Runnable(RunAnalysis), 5000);
    }

    private void RunAnalysis()
    {
        try
        {
            var snapshot = BatterySnapshot.Capture(this);
            _history.Add(snapshot);

            var analysis = BatteryAnalyzer.Analyze(snapshot, _history);
            Android.Util.Log.Info(TAG, $"Battery analysis: {analysis.Summary}");

            // Tampilkan notifikasi hanya jika ada insight penting
            if (analysis.ShouldNotify)
            {
                BatteryNotificationHelper.ShowAnalysisNotification(this, analysis);
            }

            // Update foreground notification dengan status terkini
            BatteryNotificationHelper.UpdateStatusNotification(
                this, NotificationId, snapshot.LevelPercent, snapshot.IsCharging);
        }
        catch (System.Exception ex)
        {
            Android.Util.Log.Error(TAG, $"Analysis error: {ex.Message}");
        }
    }
}

// ─── Data Models ──────────────────────────────────────────────────────────────

public class BatterySnapshot
{
    public DateTime CapturedAt { get; set; } = DateTime.Now;
    public int LevelPercent { get; set; }
    public bool IsCharging { get; set; }
    public bool IsUsbCharging { get; set; }
    public float Temperature { get; set; } // Celsius
    public int Voltage { get; set; }       // mV
    public string Health { get; set; } = "Good";

    public static BatterySnapshot Capture(Context context)
    {
        var filter = new IntentFilter(Intent.ActionBatteryChanged);
        var intent = context.RegisterReceiver(null, filter);

        var level = intent?.GetIntExtra(BatteryManager.ExtraLevel, -1) ?? -1;
        var scale = intent?.GetIntExtra(BatteryManager.ExtraScale, 100) ?? 100;
        var status = intent?.GetIntExtra(BatteryManager.ExtraStatus, -1) ?? -1;
        var plugged = intent?.GetIntExtra(BatteryManager.ExtraPlugged, -1) ?? -1;
        var temp = intent?.GetIntExtra(BatteryManager.ExtraTemperature, 0) ?? 0;
        var voltage = intent?.GetIntExtra(BatteryManager.ExtraVoltage, 0) ?? 0;
        var health = intent?.GetIntExtra(BatteryManager.ExtraHealth, 0) ?? 0;

        return new BatterySnapshot
        {
            LevelPercent = scale > 0 ? (int)((level / (float)scale) * 100) : level,
            IsCharging = status == (int)BatteryStatus.Charging || status == (int)BatteryStatus.Full,
            IsUsbCharging = plugged == (int)BatteryPlugged.Usb,
            Temperature = temp / 10f,
            Voltage = voltage,
            Health = health switch
            {
                (int)BatteryHealth.Good => "Baik",
                (int)BatteryHealth.Overheat => "Terlalu Panas",
                (int)BatteryHealth.Dead => "Rusak",
                (int)BatteryHealth.OverVoltage => "Tegangan Berlebih",
                _ => "Normal"
            }
        };
    }
}

public class BatteryHistory
{
    private readonly List<BatterySnapshot> _snapshots = new();
    private const int MaxSize = 48; // 24 jam × 30 menit

    public void Add(BatterySnapshot snap)
    {
        _snapshots.Add(snap);
        if (_snapshots.Count > MaxSize) _snapshots.RemoveAt(0);
    }

    public List<BatterySnapshot> GetRecent(int count) =>
        _snapshots.TakeLast(count).ToList();

    public double? DrainRatePerHour()
    {
        var discharging = _snapshots.Where(s => !s.IsCharging).ToList();
        if (discharging.Count < 2) return null;
        var first = discharging.First();
        var last = discharging.Last();
        var hours = (last.CapturedAt - first.CapturedAt).TotalHours;
        if (hours < 0.1) return null;
        return (first.LevelPercent - last.LevelPercent) / hours;
    }

    public int Count => _snapshots.Count;
}

public class BatteryAnalysisResult
{
    public string Summary { get; set; } = string.Empty;
    public string Detail { get; set; } = string.Empty;
    public string Recommendation { get; set; } = string.Empty;
    public string Emoji { get; set; } = "🔋";
    public bool ShouldNotify { get; set; }
    public bool IsUrgent { get; set; }
}

public static class BatteryAnalyzer
{
    public static BatteryAnalysisResult Analyze(BatterySnapshot snap, BatteryHistory history)
    {
        var result = new BatteryAnalysisResult();
        var drainRate = history.DrainRatePerHour();

        // ─── Critical: baterai sangat rendah ──────────────────────────────────
        if (snap.LevelPercent <= 10 && !snap.IsCharging)
        {
            result.Emoji = "🔴";
            result.Summary = $"Baterai Kritis: {snap.LevelPercent}%";
            result.Detail = "Baterai hampir habis! Segera charge.";
            result.Recommendation = "Hubungkan charger sekarang untuk menghindari HP mati mendadak.";
            result.ShouldNotify = true;
            result.IsUrgent = true;
            return result;
        }

        // ─── Warning: baterai rendah ──────────────────────────────────────────
        if (snap.LevelPercent <= 20 && !snap.IsCharging)
        {
            result.Emoji = "🟡";
            result.Summary = $"Baterai Rendah: {snap.LevelPercent}%";
            var etaText = drainRate.HasValue && drainRate > 0
                ? $" (~{snap.LevelPercent / drainRate.Value:F0} jam lagi)"
                : "";
            result.Detail = $"Baterai {snap.LevelPercent}%{etaText}.";
            result.Recommendation = "Pertimbangkan untuk charge atau kurangi penggunaan layar.";
            result.ShouldNotify = true;
            return result;
        }

        // ─── Overheat ─────────────────────────────────────────────────────────
        if (snap.Temperature > 45f)
        {
            result.Emoji = "🌡️";
            result.Summary = $"Baterai Terlalu Panas: {snap.Temperature:F1}°C";
            result.Detail = $"Suhu baterai {snap.Temperature:F1}°C — di atas normal (< 45°C).";
            result.Recommendation = "Lepas casing, hindari sinar matahari langsung, hentikan charging sementara.";
            result.ShouldNotify = true;
            result.IsUrgent = true;
            return result;
        }

        // ─── Drain rate tinggi ────────────────────────────────────────────────
        if (drainRate.HasValue && drainRate > 25 && !snap.IsCharging)
        {
            result.Emoji = "⚡";
            result.Summary = $"Konsumsi Baterai Tinggi: {drainRate:F0}%/jam";
            result.Detail = $"Baterai terkuras {drainRate:F0}% per jam — lebih cepat dari normal.";
            result.Recommendation = "Cek aplikasi yang berjalan di background, kurangi kecerahan layar.";
            result.ShouldNotify = true;
            return result;
        }

        // ─── Charging complete ────────────────────────────────────────────────
        if (snap.IsCharging && snap.LevelPercent >= 100)
        {
            result.Emoji = "✅";
            result.Summary = "Baterai Penuh";
            result.Detail = "Baterai sudah 100%. Cabut charger untuk menjaga kesehatan baterai.";
            result.Recommendation = "Disarankan tidak mengisi daya melebihi 100% terlalu lama.";
            result.ShouldNotify = true;
            return result;
        }

        // ─── Periodic info (setiap 1 jam, tidak urgent) ───────────────────────
        if (history.Count % 2 == 0) // setiap 2 snapshot = ~1 jam
        {
            var statusText = snap.IsCharging ? "sedang charging ⚡" : $"{snap.LevelPercent}%";
            var drainText = drainRate.HasValue
                ? $" | Drain: {drainRate:F1}%/jam"
                : "";
            result.Emoji = "🔋";
            result.Summary = $"Laporan Baterai: {statusText}";
            result.Detail = $"Level: {snap.LevelPercent}% | Suhu: {snap.Temperature:F1}°C{drainText} | Kondisi: {snap.Health}";
            result.Recommendation = snap.LevelPercent < 50 && !snap.IsCharging
                ? "Pertimbangkan charge sebelum aktivitas berat."
                : "Baterai dalam kondisi baik.";
            result.ShouldNotify = true;
        }

        return result;
    }
}
#endif
