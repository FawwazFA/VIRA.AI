using VIRA.Mobile.SharedModels;

namespace VIRA.Mobile.SharedServices;

/// <summary>
/// Vira inisiatif memberi saran berdasarkan konteks user.
/// Adaptasi dari PIA proactive suggestions — mengganti "baterai drone 25%"
/// dengan situasi kehidupan harian.
/// </summary>
public class ProactiveSuggestionService
{
    private readonly ContextAnalysisService _contextAnalysis;
    private readonly IGeminiService _geminiService;

    private DateTime _lastSuggestionAt = DateTime.MinValue;
    private const int MinSuggestionIntervalMinutes = 30;

    public event Action<ProactiveSuggestion>? OnSuggestionReady;

    public ProactiveSuggestionService(
        ContextAnalysisService contextAnalysis,
        IGeminiService geminiService)
    {
        _contextAnalysis = contextAnalysis;
        _geminiService = geminiService;
    }

    // ─── Trigger points ───────────────────────────────────────────────────────

    /// <summary>Dipanggil saat app dibuka.</summary>
    public async Task OnAppOpenedAsync()
    {
        var snap = _contextAnalysis.LastSnapshot;
        if (snap == null) return;

        if (snap.IsMorning)
            await TriggerAsync(BuildMorningSuggestion(snap));
        else if (snap.IsEvening)
            await TriggerAsync(BuildEveningSuggestion(snap));
    }

    /// <summary>Dipanggil setelah voice command selesai dieksekusi.</summary>
    public async Task OnVoiceCommandCompletedAsync(string command)
    {
        if (!ShouldSuggest()) return;

        var snap = _contextAnalysis.LastSnapshot;
        if (snap == null) return;

        // Proactive follow-up setelah command tertentu
        if (command.Contains("cuaca") && snap.IsRainyToday)
            await TriggerAsync(new ProactiveSuggestion
            {
                Message = "Karena hujan hari ini, mau saya ingatkan untuk bawa payung sebelum keluar?",
                ActionLabel = "Set Reminder",
                ActionCommand = "reminder:bawa payung:sebelum keluar"
            });
        else if (command.Contains("task") && snap.PendingTasksToday > 3)
            await TriggerAsync(new ProactiveSuggestion
            {
                Message = $"Anda punya {snap.PendingTasksToday} task pending. Mau mulai mode fokus 25 menit?",
                ActionLabel = "Mulai Fokus",
                ActionCommand = "focus:25"
            });
    }

    /// <summary>Dipanggil dari timer periodik (setiap 30 menit).</summary>
    public async Task OnPeriodicCheckAsync()
    {
        if (!ShouldSuggest()) return;

        var result = await _contextAnalysis.AnalyzeIfDueAsync();
        if (result == null) return;

        var snap = _contextAnalysis.LastSnapshot;
        if (snap == null) return;

        var suggestion = BuildContextualSuggestion(snap, result);
        if (suggestion != null)
            await TriggerAsync(suggestion);
    }

    // ─── Suggestion builders ──────────────────────────────────────────────────

    private ProactiveSuggestion BuildMorningSuggestion(UserContextSnapshot snap)
    {
        var msg = snap.TotalTasksToday > 0
            ? $"Selamat pagi! Anda punya {snap.TotalTasksToday} task hari ini. Mau saya bacakan daftarnya?"
            : "Selamat pagi! Hari baru, semangat baru. Mau mulai dengan membuat daftar task hari ini?";

        return new ProactiveSuggestion
        {
            Message = msg,
            ActionLabel = snap.TotalTasksToday > 0 ? "Lihat Task" : "Tambah Task",
            ActionCommand = snap.TotalTasksToday > 0 ? "task_list" : "task_add"
        };
    }

    private ProactiveSuggestion BuildEveningSuggestion(UserContextSnapshot snap)
    {
        var completionRate = (int)(snap.TaskCompletionRateToday * 100);
        return new ProactiveSuggestion
        {
            Message = $"Selamat malam! Hari ini Anda menyelesaikan {completionRate}% task. " +
                      (completionRate >= 70 ? "Kerja bagus! 🌟" : "Besok pasti lebih baik 💪"),
            ActionLabel = "Lihat Ringkasan",
            ActionCommand = "daily_summary"
        };
    }

    private ProactiveSuggestion? BuildContextualSuggestion(UserContextSnapshot snap, ContextAnalysisResult result)
    {
        // Prioritas: urgent meeting > deadline > kesehatan > produktivitas
        if (snap.HasUrgentMeeting)
            return new ProactiveSuggestion
            {
                Message = $"Meeting \"{snap.NextMeetingTitle}\" dimulai dalam {snap.MinutesToNextMeeting} menit. Sudah siap?",
                ActionLabel = "Buka Kalender",
                ActionCommand = "schedule_today"
            };

        if (snap.NeedsWater)
            return new ProactiveSuggestion
            {
                Message = "Sudah lama tidak minum air. Yuk minum sekarang! 💧",
                ActionLabel = "Catat Minum",
                ActionCommand = "health_water"
            };

        if (snap.IsInactive)
            return new ProactiveSuggestion
            {
                Message = "Anda sudah duduk cukup lama. Istirahat sejenak dan lakukan peregangan? 🧘",
                ActionLabel = "Latihan Napas",
                ActionCommand = "health_breathe"
            };

        if (result.Suggestions.Count > 0)
            return new ProactiveSuggestion
            {
                Message = result.Suggestions[0],
                ActionLabel = "OK",
                ActionCommand = "dismiss"
            };

        return null;
    }

    // ─── AI-powered complex suggestion ────────────────────────────────────────

    /// <summary>
    /// Contoh command chaining: "Set alarm jam 7, ingatkan bawa payung, dan pesan kopi jam 8"
    /// Parse dan eksekusi berantai.
    /// </summary>
    public List<string> ParseChainedCommands(string input)
    {
        // Split by common chaining words
        var separators = new[] { ", dan ", ", lalu ", ", kemudian ", ", terus ", " dan ", " lalu " };
        var parts = input.Split(separators, StringSplitOptions.RemoveEmptyEntries);
        return parts.Select(p => p.Trim()).Where(p => p.Length > 2).ToList();
    }

    // ─── Helpers ──────────────────────────────────────────────────────────────

    private bool ShouldSuggest()
    {
        return (DateTime.Now - _lastSuggestionAt).TotalMinutes >= MinSuggestionIntervalMinutes;
    }

    private async Task TriggerAsync(ProactiveSuggestion suggestion)
    {
        _lastSuggestionAt = DateTime.Now;
        OnSuggestionReady?.Invoke(suggestion);
        await Task.CompletedTask;
    }
}

public class ProactiveSuggestion
{
    public string Message { get; set; } = string.Empty;
    public string ActionLabel { get; set; } = string.Empty;
    public string ActionCommand { get; set; } = string.Empty;
    public DateTime CreatedAt { get; set; } = DateTime.Now;
}
