using VIRA.Mobile.SharedModels;

namespace VIRA.Mobile.SharedServices;

/// <summary>
/// Prediksi kebutuhan harian user berdasarkan pola historis.
/// Adaptasi dari MaintenancePredictionService PIA — mengganti prediksi
/// kerusakan komponen drone dengan prediksi kebutuhan rutinitas user.
/// </summary>
public class DailyPlanningService
{
    private readonly IGeminiService _geminiService;
    private readonly ProductivityScoringService _scoringService;

    // History sederhana untuk deteksi pola
    private readonly List<DailyPattern> _patterns = new();

    public DailyPlanningService(
        IGeminiService geminiService,
        ProductivityScoringService scoringService)
    {
        _geminiService = geminiService;
        _scoringService = scoringService;
    }

    // ─── Daily Plan Generation ────────────────────────────────────────────────

    /// <summary>
    /// Generate rencana harian prediktif berdasarkan snapshot + history.
    /// </summary>
    public async Task<DailyPlan> GeneratePlanAsync(UserContextSnapshot snap)
    {
        var plan = new DailyPlan { Date = DateTime.Today };

        // Rule-based predictions
        plan.Predictions = BuildPredictions(snap);
        plan.OptimalFocusHours = PredictOptimalFocusHours(snap);
        plan.RecommendedBreakMinutes = PredictBreakNeeds(snap);
        plan.PriorityTaskCount = Math.Min(snap.PendingTasksToday, 3);

        // Record today's pattern for future predictions
        RecordPattern(snap);

        // AI-enhanced plan (best-effort)
        try
        {
            plan.AiSuggestion = await GenerateAiPlanAsync(snap, plan);
        }
        catch
        {
            plan.AiSuggestion = BuildFallbackSuggestion(snap);
        }

        return plan;
    }

    // ─── Rule-Based Predictions ───────────────────────────────────────────────

    private List<DailyPrediction> BuildPredictions(UserContextSnapshot snap)
    {
        var predictions = new List<DailyPrediction>();

        // Prediksi produktivitas berdasarkan hari & waktu
        var dayPattern = GetDayPattern(snap.DayOfWeek);
        if (dayPattern != null)
        {
            predictions.Add(new DailyPrediction
            {
                Component = "Produktivitas",
                CurrentCondition = (int)(snap.TaskCompletionRateToday * 100),
                Prediction = dayPattern.ProductivityNote,
                Severity = dayPattern.AvgScore < 60 ? "warning" : "info",
                Recommendation = dayPattern.Recommendation
            });
        }

        // Prediksi kebutuhan charge
        if (snap.BatteryLevel < 40 && snap.IsAfternoon)
            predictions.Add(new DailyPrediction
            {
                Component = "Baterai",
                CurrentCondition = snap.BatteryLevel,
                Prediction = "Baterai mungkin habis sebelum malam",
                Severity = snap.BatteryLevel < 20 ? "critical" : "warning",
                Recommendation = "Charge HP sekarang atau bawa power bank"
            });

        // Prediksi keseimbangan kerja
        if (snap.PendingTasksToday > 5)
            predictions.Add(new DailyPrediction
            {
                Component = "Keseimbangan",
                CurrentCondition = snap.PendingTasksToday,
                Prediction = "Beban task hari ini cukup berat",
                Severity = "warning",
                Recommendation = "Prioritaskan 3 task terpenting, delegasikan atau tunda sisanya"
            });

        // Prediksi kesehatan
        if (snap.StepsToday < 2000 && snap.IsAfternoon)
            predictions.Add(new DailyPrediction
            {
                Component = "Aktivitas Fisik",
                CurrentCondition = snap.StepsToday,
                Prediction = "Aktivitas fisik hari ini masih rendah",
                Severity = "info",
                Recommendation = "Coba jalan kaki 10 menit setelah makan siang"
            });

        return predictions;
    }

    private List<int> PredictOptimalFocusHours(UserContextSnapshot snap)
    {
        // Default: pagi (9-11) dan sore (14-16) adalah waktu fokus terbaik
        // Sesuaikan berdasarkan pola historis jika ada
        var pattern = GetDayPattern(snap.DayOfWeek);
        return pattern?.OptimalHours ?? new List<int> { 9, 10, 14, 15 };
    }

    private int PredictBreakNeeds(UserContextSnapshot snap)
    {
        // Semakin banyak task pending, semakin perlu istirahat teratur
        return snap.PendingTasksToday switch
        {
            > 7 => 15,  // 15 menit per jam
            > 4 => 10,  // 10 menit per jam
            _   => 5    // 5 menit per jam
        };
    }

    private string BuildFallbackSuggestion(UserContextSnapshot snap)
    {
        if (snap.IsMorning)
            return $"Mulai hari dengan {Math.Min(snap.PendingTasksToday, 3)} task prioritas. " +
                   "Waktu fokus terbaik biasanya pagi hari.";

        if (snap.IsAfternoon)
            return "Sore adalah waktu yang baik untuk review progress dan persiapan besok.";

        return "Akhiri hari dengan mencatat pencapaian dan rencana besok.";
    }

    // ─── Pattern Learning ─────────────────────────────────────────────────────

    private void RecordPattern(UserContextSnapshot snap)
    {
        var existing = _patterns.FirstOrDefault(p => p.DayOfWeek == snap.DayOfWeek);
        if (existing == null)
        {
            _patterns.Add(new DailyPattern
            {
                DayOfWeek = snap.DayOfWeek,
                SampleCount = 1,
                AvgScore = snap.TaskCompletionRateToday * 100,
                AvgSteps = snap.StepsToday,
                OptimalHours = new List<int> { 9, 10, 14, 15 }
            });
        }
        else
        {
            // Running average
            existing.SampleCount++;
            existing.AvgScore = (existing.AvgScore * (existing.SampleCount - 1) + snap.TaskCompletionRateToday * 100) / existing.SampleCount;
            existing.AvgSteps = (int)((existing.AvgSteps * (existing.SampleCount - 1) + snap.StepsToday) / existing.SampleCount);
        }
    }

    private DailyPattern? GetDayPattern(DayOfWeek day)
    {
        var pattern = _patterns.FirstOrDefault(p => p.DayOfWeek == day);
        if (pattern == null) return null;

        pattern.ProductivityNote = pattern.AvgScore < 60
            ? $"Berdasarkan pola Anda, {day} biasanya produktivitas lebih rendah"
            : $"Berdasarkan pola Anda, {day} biasanya hari yang produktif";

        pattern.Recommendation = pattern.AvgScore < 60
            ? "Jadwalkan task berat di hari lain, gunakan hari ini untuk task ringan"
            : "Manfaatkan momentum — jadwalkan task terpenting hari ini";

        return pattern;
    }

    // ─── AI Plan ──────────────────────────────────────────────────────────────

    private async Task<string> GenerateAiPlanAsync(UserContextSnapshot snap, DailyPlan plan)
    {
        var prompt = $@"Buat saran rencana harian singkat (2-3 kalimat) untuk user ini:
- Waktu: {snap.HourOfDay}:00, {snap.DayOfWeek}
- Task pending: {snap.PendingTasksToday}
- Cuaca: {snap.WeatherSummary}
- Energi (langkah): {snap.StepsToday:N0}
- Waktu fokus optimal: jam {string.Join(", ", plan.OptimalFocusHours)}
Jawab dalam Bahasa Indonesia, praktis dan actionable.";

        var response = await _geminiService.SendMessageAsync(prompt, new List<ChatMessage>());
        return response.Content.Length < 400 ? response.Content : BuildFallbackSuggestion(snap);
    }
}

// ─── Supporting models ─────────────────────────────────────────────────────

public class DailyPlan
{
    public DateTime Date { get; set; } = DateTime.Today;
    public List<DailyPrediction> Predictions { get; set; } = new();
    public List<int> OptimalFocusHours { get; set; } = new();
    public int RecommendedBreakMinutes { get; set; }
    public int PriorityTaskCount { get; set; }
    public string AiSuggestion { get; set; } = string.Empty;
}

public class DailyPrediction
{
    public string Component { get; set; } = string.Empty;
    public int CurrentCondition { get; set; }
    public string Prediction { get; set; } = string.Empty;
    public string Severity { get; set; } = "info"; // info | warning | critical
    public string Recommendation { get; set; } = string.Empty;
}

public class DailyPattern
{
    public DayOfWeek DayOfWeek { get; set; }
    public int SampleCount { get; set; }
    public double AvgScore { get; set; }
    public int AvgSteps { get; set; }
    public List<int> OptimalHours { get; set; } = new();
    public string ProductivityNote { get; set; } = string.Empty;
    public string Recommendation { get; set; } = string.Empty;
}
