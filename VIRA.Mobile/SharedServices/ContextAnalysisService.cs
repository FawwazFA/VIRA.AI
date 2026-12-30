using VIRA.Mobile.SharedModels;

namespace VIRA.Mobile.SharedServices;

/// <summary>
/// Menganalisis konteks user dan menghasilkan insights + saran proaktif.
/// Adaptasi dari TelemetryAnalysisService PIA — mengganti analisis drone
/// dengan analisis rutinitas harian user.
/// Interval: setiap 30 menit, atau trigger manual.
/// </summary>
public class ContextAnalysisService
{
    private readonly UserContextCollector _collector;
    private readonly IGeminiService _geminiService;
    private readonly SmartAlertService _alertService;

    private UserContextSnapshot? _lastSnapshot;
    private ContextAnalysisResult? _lastResult;
    private DateTime _lastAnalyzedAt = DateTime.MinValue;
    private const int AnalysisIntervalMinutes = 30;

    public event Action<ContextAnalysisResult>? OnAnalysisComplete;

    public ContextAnalysisResult? LastResult => _lastResult;
    public UserContextSnapshot? LastSnapshot => _lastSnapshot;

    public ContextAnalysisService(
        UserContextCollector collector,
        IGeminiService geminiService,
        SmartAlertService alertService)
    {
        _collector = collector;
        _geminiService = geminiService;
        _alertService = alertService;
    }

    // ─── Public API ───────────────────────────────────────────────────────────

    /// <summary>
    /// Jalankan analisis jika sudah waktunya (interval 30 menit).
    /// </summary>
    public async Task<ContextAnalysisResult?> AnalyzeIfDueAsync(string city = "Surabaya")
    {
        if ((DateTime.Now - _lastAnalyzedAt).TotalMinutes < AnalysisIntervalMinutes)
            return _lastResult;

        return await AnalyzeNowAsync(city);
    }

    /// <summary>
    /// Paksa jalankan analisis sekarang (trigger manual: buka app, setelah voice command, pagi hari).
    /// </summary>
    public async Task<ContextAnalysisResult> AnalyzeNowAsync(string city = "Surabaya")
    {
        _lastSnapshot = await _collector.CollectAsync(city);
        _lastResult = await RunAnalysisAsync(_lastSnapshot);
        _lastAnalyzedAt = DateTime.Now;

        // Feed ke SmartAlertService
        _alertService.EvaluateRules(new SmartAlertContext
        {
            BatteryLevel = _lastSnapshot.BatteryLevel,
            NextMeetingMinutes = _lastSnapshot.MinutesToNextMeeting,
            TodayDeadlinesPending = _lastSnapshot.TodayDeadlinesPending,
            HoursSinceLastWater = _lastSnapshot.HoursSinceLastWater,
            MinutesSinceLastActivity = _lastSnapshot.MinutesSinceLastActivity,
            IsRainyToday = _lastSnapshot.IsRainyToday,
            TemperatureCelsius = _lastSnapshot.TemperatureCelsius
        });

        OnAnalysisComplete?.Invoke(_lastResult);
        return _lastResult;
    }

    // ─── Analysis Logic ───────────────────────────────────────────────────────

    private async Task<ContextAnalysisResult> RunAnalysisAsync(UserContextSnapshot snap)
    {
        // Layer 1: Rule-based status determination
        var status = DetermineStatus(snap);
        var insights = BuildInsights(snap);
        var suggestions = BuildSuggestions(snap, status);
        var alerts = BuildProactiveAlerts(snap);

        var result = new ContextAnalysisResult
        {
            OverallStatus = status,
            KeyInsights = insights,
            Suggestions = suggestions,
            ProactiveAlerts = alerts,
            Confidence = 0.85,
            AnalyzedAt = DateTime.Now
        };

        // Layer 2: AI enhancement (best-effort, non-blocking)
        try
        {
            var aiInsight = await GetAIInsightAsync(snap, result);
            if (!string.IsNullOrEmpty(aiInsight))
            {
                result.KeyInsights = aiInsight;
                result.Confidence = 0.92;
            }
        }
        catch { /* AI optional, rule-based result tetap valid */ }

        return result;
    }

    private UserStatus DetermineStatus(UserContextSnapshot snap)
    {
        var score = 0;

        // Positive signals
        if (snap.TaskCompletionRateToday > 0.6) score += 2;
        if (snap.FocusMinutesToday > 60) score += 1;
        if (snap.ProductivityStreakDays > 2) score += 1;
        if (snap.StepsToday > 5000) score += 1;
        if (snap.WaterGlassesToday >= 4) score += 1;

        // Negative signals
        if (snap.TodayDeadlinesPending > 2) score -= 2;
        if (snap.HasUrgentMeeting) score -= 1;
        if (snap.IsLowBattery) score -= 1;
        if (snap.IsInactive) score -= 1;
        if (snap.NeedsWater) score -= 1;
        if (snap.PendingTasksToday > 5) score -= 1;

        return score switch
        {
            >= 4 => UserStatus.Productive,
            >= 1 => UserStatus.Relaxed,
            >= -1 => UserStatus.Busy,
            _ => UserStatus.Stressed
        };
    }

    private string BuildInsights(UserContextSnapshot snap)
    {
        var parts = new List<string>();

        if (snap.TotalTasksToday > 0)
            parts.Add($"Anda punya {snap.PendingTasksToday} dari {snap.TotalTasksToday} task yang belum selesai");

        if (snap.MinutesToNextMeeting.HasValue)
            parts.Add($"meeting berikutnya dalam {snap.MinutesToNextMeeting} menit");

        if (!string.IsNullOrEmpty(snap.WeatherCondition))
            parts.Add($"cuaca {snap.WeatherCondition.ToLower().Replace("☀️","").Replace("☁️","").Trim()}");

        if (snap.StepsToday > 0)
            parts.Add($"{snap.StepsToday:N0} langkah hari ini");

        return parts.Count > 0
            ? string.Join(", ", parts) + "."
            : "Semua terlihat baik hari ini.";
    }

    private List<string> BuildSuggestions(UserContextSnapshot snap, UserStatus status)
    {
        var suggestions = new List<string>();

        if (snap.HasUrgentMeeting)
            suggestions.Add($"Persiapkan diri untuk meeting \"{snap.NextMeetingTitle}\" dalam {snap.MinutesToNextMeeting} menit");

        if (snap.NeedsWater)
            suggestions.Add("Waktunya minum air — tetap terhidrasi untuk produktivitas optimal 💧");

        if (snap.IsInactive)
            suggestions.Add("Coba istirahat 5-10 menit dan lakukan peregangan ringan 🧘");

        if (snap.IsRainyToday && snap.IsAfternoon)
            suggestions.Add("Hujan diprediksi sore ini — selesaikan urusan luar ruangan lebih awal ☂️");

        if (snap.IsExtremeHeat)
            suggestions.Add("Cuaca sangat panas — hindari aktivitas berat di luar ruangan siang hari");

        if (status == UserStatus.Stressed && snap.TodayDeadlinesPending > 0)
            suggestions.Add("Fokus pada 1-2 task terpenting dulu, sisanya bisa dilanjutkan besok");

        if (snap.IsMorning && snap.TotalTasksToday == 0)
            suggestions.Add("Mulai hari dengan membuat daftar task — coba ucapkan \"tambah task...\"");

        if (snap.ProductivityStreakDays > 3)
            suggestions.Add($"Streak produktif {snap.ProductivityStreakDays} hari berturut-turut! Pertahankan 🔥");

        return suggestions;
    }

    private List<string> BuildProactiveAlerts(UserContextSnapshot snap)
    {
        var alerts = new List<string>();

        if (snap.BatteryLevel <= 15)
            alerts.Add($"Baterai {snap.BatteryLevel}% — segera charge HP Anda 🔋");

        if (snap.HasUrgentMeeting)
            alerts.Add($"Meeting dalam {snap.MinutesToNextMeeting} menit! ⏰");

        if (snap.TodayDeadlinesPending > 0)
            alerts.Add($"{snap.TodayDeadlinesPending} deadline hari ini belum selesai ⚠️");

        return alerts;
    }

    private async Task<string> GetAIInsightAsync(UserContextSnapshot snap, ContextAnalysisResult ruleResult)
    {
        var prompt = $@"Berikan insight singkat (1-2 kalimat) tentang kondisi user ini:
- Status: {ruleResult.StatusLabel}
- Task: {snap.PendingTasksToday} pending dari {snap.TotalTasksToday} total
- Cuaca: {snap.WeatherSummary}
- Langkah: {snap.StepsToday}, Air: {snap.WaterGlassesToday} gelas
- Waktu: {snap.HourOfDay}:00, {snap.DayOfWeek}
Jawab dalam Bahasa Indonesia, singkat dan actionable.";

        var response = await _geminiService.SendMessageAsync(prompt, new List<SharedModels.ChatMessage>());
        return response.Content.Length < 300 ? response.Content : string.Empty;
    }
}
