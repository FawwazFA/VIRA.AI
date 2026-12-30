using VIRA.Mobile.SharedModels;

namespace VIRA.Mobile.SharedServices;

/// <summary>
/// Menghitung skor produktivitas harian user.
/// Adaptasi dari PerformanceScoringService PIA (skor pilot 0–100).
/// Formula: Produktivitas (30%) + Konsistensi (25%) + Keseimbangan (25%) + Pencapaian (20%)
/// </summary>
public class ProductivityScoringService
{
    private readonly IGeminiService _geminiService;
    private readonly List<DailyScore> _history = new();

    public ProductivityScoringService(IGeminiService geminiService)
    {
        _geminiService = geminiService;
    }

    public IReadOnlyList<DailyScore> History => _history.AsReadOnly();

    // ─── Scoring ──────────────────────────────────────────────────────────────

    /// <summary>
    /// Hitung skor hari ini dari snapshot konteks user.
    /// </summary>
    public async Task<DailyScore> CalculateTodayScoreAsync(UserContextSnapshot snap)
    {
        var score = new DailyScore { Date = DateTime.Today };

        score.ProductivityScore = CalculateProductivity(snap);
        score.ConsistencyScore  = CalculateConsistency(snap);
        score.BalanceScore      = CalculateBalance(snap);
        score.AchievementScore  = CalculateAchievement(snap);

        // AI feedback (best-effort)
        try
        {
            score.AiFeedback = await GenerateAiFeedbackAsync(snap, score);
        }
        catch
        {
            score.AiFeedback = score.GradeMessage;
        }

        // Simpan ke history (replace jika sudah ada hari ini)
        _history.RemoveAll(s => s.Date == DateTime.Today);
        _history.Add(score);

        return score;
    }

    // ─── Komponen ─────────────────────────────────────────────────────────────

    /// <summary>Produktivitas (30%) — task selesai, fokus, kecepatan.</summary>
    private double CalculateProductivity(UserContextSnapshot snap)
    {
        double score = 0;

        // Task completion rate (0–50 poin)
        score += snap.TaskCompletionRateToday * 50;

        // Focus time (0–30 poin, target 120 menit)
        score += Math.Min(snap.FocusMinutesToday / 120.0 * 30, 30);

        // Bonus: tidak ada task overdue (20 poin)
        if (snap.TodayDeadlinesPending == 0) score += 20;

        return Math.Min(score, 100);
    }

    /// <summary>Konsistensi (25%) — streak, rutinitas tidur, kebiasaan harian.</summary>
    private double CalculateConsistency(UserContextSnapshot snap)
    {
        double score = 0;

        // Streak produktif (0–50 poin, target 7 hari)
        score += Math.Min(snap.ProductivityStreakDays / 7.0 * 50, 50);

        // Minum air rutin (0–30 poin, target 8 gelas)
        score += Math.Min(snap.WaterGlassesToday / 8.0 * 30, 30);

        // Aktif bergerak (0–20 poin)
        if (!snap.IsInactive) score += 20;

        return Math.Min(score, 100);
    }

    /// <summary>Keseimbangan (25%) — kerja vs istirahat, kesehatan.</summary>
    private double CalculateBalance(UserContextSnapshot snap)
    {
        double score = 50; // baseline

        // Langkah kaki (0–25 poin, target 8000)
        score += Math.Min(snap.StepsToday / 8000.0 * 25, 25);

        // Tidak overload task (0–25 poin)
        if (snap.PendingTasksToday <= 3) score += 25;
        else if (snap.PendingTasksToday <= 6) score += 10;

        // Penalti: baterai kritis (tanda lupa charge = tidak teratur)
        if (snap.BatteryLevel <= 10) score -= 10;

        return Math.Clamp(score, 0, 100);
    }

    /// <summary>Pencapaian (20%) — goal progress, habit tracking.</summary>
    private double CalculateAchievement(UserContextSnapshot snap)
    {
        double score = 0;

        // Task selesai hari ini (0–60 poin)
        var completed = snap.TotalTasksToday - snap.PendingTasksToday;
        score += Math.Min(completed * 10, 60);

        // Streak bonus (0–40 poin)
        score += Math.Min(snap.ProductivityStreakDays * 5, 40);

        return Math.Min(score, 100);
    }

    // ─── AI Feedback ──────────────────────────────────────────────────────────

    private async Task<string> GenerateAiFeedbackAsync(UserContextSnapshot snap, DailyScore score)
    {
        var completed = snap.TotalTasksToday - snap.PendingTasksToday;
        var prompt = $@"Berikan feedback produktivitas singkat (2-3 kalimat) untuk user ini:
- Skor hari ini: {score.TotalScore:F0}/100 (Grade {score.Grade})
- Task selesai: {completed} dari {snap.TotalTasksToday}
- Fokus: {snap.FocusMinutesToday} menit
- Langkah: {snap.StepsToday:N0}
- Streak: {snap.ProductivityStreakDays} hari
Format: [Pujian/empati]. [Kekuatan hari ini]. [1 saran konkret untuk besok].
Jawab dalam Bahasa Indonesia.";

        var response = await _geminiService.SendMessageAsync(prompt, new List<ChatMessage>());
        return response.Content.Length < 400 ? response.Content : score.GradeMessage;
    }

    // ─── History & Trend ──────────────────────────────────────────────────────

    /// <summary>Ambil skor 7 hari terakhir untuk trend chart.</summary>
    public List<DailyScore> GetWeeklyTrend()
        => _history
            .Where(s => s.Date >= DateTime.Today.AddDays(-6))
            .OrderBy(s => s.Date)
            .ToList();

    public DailyScore? GetTodayScore()
        => _history.FirstOrDefault(s => s.Date == DateTime.Today);

    public double GetAverageScore(int days = 7)
    {
        var recent = _history
            .Where(s => s.Date >= DateTime.Today.AddDays(-days + 1))
            .ToList();
        return recent.Count > 0 ? recent.Average(s => s.TotalScore) : 0;
    }
}
