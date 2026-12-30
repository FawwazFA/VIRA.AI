using VIRA.Mobile.SharedModels;

namespace VIRA.Mobile.SharedServices;

/// <summary>
/// Smart Alert 3-Layer — Rule-based + Statistical + AI.
/// Adaptasi dari PIA AnomalyDetectionService.
/// Layer 1: threshold deterministik (&lt;1ms)
/// Layer 2: deteksi pola statistik dari history
/// Layer 3: AI contextual analysis via Gemini
/// </summary>
public class SmartAlertService
{
    private readonly List<SmartAlert> _activeAlerts = new();
    private readonly int _maxActiveAlerts = 5;

    // Layer 2: statistical history
    private readonly List<UserContextSnapshot> _snapshotHistory = new();
    private const int MaxHistorySize = 48; // 48 × 30 menit = 24 jam

    // Layer 3: AI service (optional, injected after construction)
    private IGeminiService? _geminiService;

    public void SetAiService(IGeminiService geminiService) => _geminiService = geminiService;

    // Thresholds
    private const int BatteryCriticalThreshold = 10;
    private const int BatteryWarningThreshold = 20;
    private const int MeetingWarningMinutes = 15;
    private const int InactivityWarningMinutes = 120;
    private const int WaterReminderHours = 3;

    public event Action<SmartAlert>? OnAlertTriggered;
    public event Action<string>? OnAlertDismissed;

    public IReadOnlyList<SmartAlert> ActiveAlerts => _activeAlerts.AsReadOnly();

    // ─── Layer 1: Rule-Based Detection ────────────────────────────────────────

    /// <summary>
    /// Evaluate all rule-based conditions and trigger alerts as needed.
    /// Call this periodically (e.g., every 30 minutes) or on app resume.
    /// </summary>
    public List<SmartAlert> EvaluateRules(SmartAlertContext context)
    {
        var triggered = new List<SmartAlert>();

        triggered.AddRange(CheckBattery(context.BatteryLevel));
        triggered.AddRange(CheckMeeting(context.NextMeetingMinutes));
        triggered.AddRange(CheckDeadlines(context.TodayDeadlinesPending));
        triggered.AddRange(CheckWater(context.HoursSinceLastWater));
        triggered.AddRange(CheckInactivity(context.MinutesSinceLastActivity));
        triggered.AddRange(CheckWeather(context.IsRainyToday, context.TemperatureCelsius));

        foreach (var alert in triggered)
            AddAlert(alert);

        return triggered;
    }
    private IEnumerable<SmartAlert> CheckBattery(int batteryLevel)
    {
        if (batteryLevel <= BatteryCriticalThreshold && !HasActiveAlert("battery_critical"))
            yield return new SmartAlert
            {
                Id = "battery_critical",
                Severity = AlertSeverity.Critical,
                Title = "Baterai Kritis",
                Message = $"Baterai {batteryLevel}% — segera charge HP Anda!",
                Action = "open_settings",
                AutoDismiss = false
            };
        else if (batteryLevel <= BatteryWarningThreshold && !HasActiveAlert("battery_warning"))
            yield return new SmartAlert
            {
                Id = "battery_warning",
                Severity = AlertSeverity.Warning,
                Title = "Baterai Rendah",
                Message = $"Baterai {batteryLevel}% — pertimbangkan untuk charge sekarang.",
                Action = "open_settings",
                AutoDismiss = true,
                AutoDismissSeconds = 10
            };
    }

    private IEnumerable<SmartAlert> CheckMeeting(int? nextMeetingMinutes)
    {
        if (nextMeetingMinutes.HasValue && nextMeetingMinutes <= MeetingWarningMinutes
            && !HasActiveAlert("meeting_soon"))
            yield return new SmartAlert
            {
                Id = "meeting_soon",
                Severity = AlertSeverity.Warning,
                Title = "Meeting Segera",
                Message = $"Meeting dimulai dalam {nextMeetingMinutes} menit!",
                Action = "open_calendar",
                AutoDismiss = true,
                AutoDismissSeconds = 30
            };
    }

    private IEnumerable<SmartAlert> CheckDeadlines(int pendingDeadlines)
    {
        if (pendingDeadlines > 0 && !HasActiveAlert("deadline_today"))
            yield return new SmartAlert
            {
                Id = "deadline_today",
                Severity = AlertSeverity.Warning,
                Title = "Deadline Hari Ini",
                Message = $"Ada {pendingDeadlines} deadline hari ini yang belum selesai.",
                Action = "open_tasks",
                AutoDismiss = true,
                AutoDismissSeconds = 15
            };
    }

    private IEnumerable<SmartAlert> CheckWater(double hoursSinceLastWater)
    {
        if (hoursSinceLastWater >= WaterReminderHours && !HasActiveAlert("water_reminder"))
            yield return new SmartAlert
            {
                Id = "water_reminder",
                Severity = AlertSeverity.Info,
                Title = "Waktunya Minum Air",
                Message = $"Sudah {(int)hoursSinceLastWater} jam sejak terakhir minum. Tetap terhidrasi! 💧",
                Action = "log_water",
                AutoDismiss = true,
                AutoDismissSeconds = 5
            };
    }

    private IEnumerable<SmartAlert> CheckInactivity(int minutesSinceLastActivity)
    {
        if (minutesSinceLastActivity >= InactivityWarningMinutes && !HasActiveAlert("inactivity"))
            yield return new SmartAlert
            {
                Id = "inactivity",
                Severity = AlertSeverity.Info,
                Title = "Waktunya Istirahat",
                Message = "Anda sudah bekerja cukup lama. Istirahat sejenak yuk! 🧘",
                Action = "health_breathe",
                AutoDismiss = true,
                AutoDismissSeconds = 5
            };
    }

    private IEnumerable<SmartAlert> CheckWeather(bool isRainyToday, double temperatureCelsius)
    {
        if (isRainyToday && !HasActiveAlert("weather_rain"))
            yield return new SmartAlert
            {
                Id = "weather_rain",
                Severity = AlertSeverity.Info,
                Title = "Bawa Payung",
                Message = "Diprediksi hujan hari ini. Jangan lupa bawa payung! ☂️",
                Action = "open_weather",
                AutoDismiss = true,
                AutoDismissSeconds = 5
            };

        if (temperatureCelsius > 38 && !HasActiveAlert("weather_extreme_heat"))
            yield return new SmartAlert
            {
                Id = "weather_extreme_heat",
                Severity = AlertSeverity.Warning,
                Title = "Cuaca Sangat Panas",
                Message = $"Suhu {temperatureCelsius:F0}°C — hindari aktivitas luar ruangan siang hari.",
                Action = "open_weather",
                AutoDismiss = true,
                AutoDismissSeconds = 10
            };
    }

    // ─── Layer 2: Statistical Detection ──────────────────────────────────────

    /// <summary>
    /// Deteksi pola tidak biasa dibanding history user.
    /// Panggil setelah EvaluateRules() dengan snapshot terkini.
    /// </summary>
    public List<SmartAlert> EvaluateStatistical(UserContextSnapshot current)
    {
        _snapshotHistory.Add(current);
        if (_snapshotHistory.Count > MaxHistorySize)
            _snapshotHistory.RemoveAt(0);

        var triggered = new List<SmartAlert>();
        if (_snapshotHistory.Count < 5) return triggered; // butuh minimal 5 data

        triggered.AddRange(CheckProductivityDrop(current));
        triggered.AddRange(CheckTaskOverload(current));

        foreach (var alert in triggered)
            AddAlert(alert);

        return triggered;
    }

    private IEnumerable<SmartAlert> CheckProductivityDrop(UserContextSnapshot current)
    {
        var avgCompletion = _snapshotHistory
            .Where(s => s.DayOfWeek == current.DayOfWeek)
            .Average(s => s.TaskCompletionRateToday);

        var drop = avgCompletion - current.TaskCompletionRateToday;
        if (drop > 0.3 && !HasActiveAlert("productivity_drop"))
            yield return new SmartAlert
            {
                Id = "productivity_drop",
                Severity = AlertSeverity.Info,
                Title = "Produktivitas di Bawah Rata-rata",
                Message = $"Produktivitas hari ini {(int)(current.TaskCompletionRateToday * 100)}% — " +
                          $"biasanya {(int)(avgCompletion * 100)}% di hari {current.DayOfWeek}.",
                Action = "focus:25",
                AutoDismiss = true,
                AutoDismissSeconds = 5
            };
    }

    private IEnumerable<SmartAlert> CheckTaskOverload(UserContextSnapshot current)
    {
        var avgPending = _snapshotHistory.Average(s => s.PendingTasksToday);
        if (current.PendingTasksToday > avgPending * 1.5 && current.PendingTasksToday > 5
            && !HasActiveAlert("task_overload"))
            yield return new SmartAlert
            {
                Id = "task_overload",
                Severity = AlertSeverity.Warning,
                Title = "Beban Task Tidak Biasa",
                Message = $"Anda punya {current.PendingTasksToday} task pending — lebih banyak dari biasanya ({(int)avgPending}).",
                Action = "task_list",
                AutoDismiss = true,
                AutoDismissSeconds = 10
            };
    }

    // ─── Layer 3: AI-Powered Detection ────────────────────────────────────────

    /// <summary>
    /// Analisis kontekstual via Gemini — deteksi pola yang tidak bisa ditangkap rule/statistik.
    /// Panggil lebih jarang (misal 1x per hari atau saat status Stressed).
    /// </summary>
    public async Task<List<SmartAlert>> EvaluateAiAsync(UserContextSnapshot snap)
    {
        var triggered = new List<SmartAlert>();
        if (_geminiService == null) return triggered;

        try
        {
            var prompt = $@"Analisis kondisi user ini dan tentukan apakah ada situasi yang perlu perhatian:
- Status: task {snap.PendingTasksToday} pending, completion {snap.TaskCompletionRateToday:P0}
- Kesehatan: {snap.StepsToday} langkah, {snap.WaterGlassesToday} gelas air
- Cuaca: {snap.WeatherSummary}
- Waktu: {snap.HourOfDay}:00, {snap.DayOfWeek}
- Streak: {snap.ProductivityStreakDays} hari

Jika ada situasi yang perlu perhatian, balas dengan format:
ALERT: [pesan singkat max 100 karakter]
Jika tidak ada, balas: OK";

            var response = await _geminiService.SendMessageAsync(prompt, new List<ChatMessage>());

            if (response.Content.StartsWith("ALERT:") && !HasActiveAlert("ai_insight"))
            {
                var message = response.Content.Replace("ALERT:", "").Trim();
                var alert = new SmartAlert
                {
                    Id = "ai_insight",
                    Severity = AlertSeverity.Info,
                    Title = "Insight dari Vira",
                    Message = message,
                    Action = "daily_summary",
                    AutoDismiss = true,
                    AutoDismissSeconds = 8
                };
                triggered.Add(alert);
                AddAlert(alert);
            }
        }
        catch { /* AI optional */ }

        return triggered;
    }

    // ─── Alert Management ─────────────────────────────────────────────────────

    private void AddAlert(SmartAlert alert)
    {
        if (_activeAlerts.Count >= _maxActiveAlerts)
        {
            // Remove oldest info alert to make room
            var oldest = _activeAlerts.FirstOrDefault(a => a.Severity == AlertSeverity.Info);
            if (oldest != null) _activeAlerts.Remove(oldest);
            else return; // No room, skip
        }

        _activeAlerts.Add(alert);
        OnAlertTriggered?.Invoke(alert);
    }

    public void DismissAlert(string alertId)
    {
        var alert = _activeAlerts.FirstOrDefault(a => a.Id == alertId);
        if (alert != null)
        {
            alert.IsDismissed = true;
            _activeAlerts.Remove(alert);
            OnAlertDismissed?.Invoke(alertId);
        }
    }

    public void DismissAll() => _activeAlerts.Clear();

    private bool HasActiveAlert(string id) => _activeAlerts.Any(a => a.Id == id);

    public List<SmartAlert> GetAlertsBySeverity(AlertSeverity severity)
        => _activeAlerts.Where(a => a.Severity == severity).ToList();
}

/// <summary>
/// Context data passed to EvaluateRules().
/// Populate from Android APIs before calling.
/// </summary>
public class SmartAlertContext
{
    public int BatteryLevel { get; set; } = 100;
    public int? NextMeetingMinutes { get; set; } = null;
    public int TodayDeadlinesPending { get; set; } = 0;
    public double HoursSinceLastWater { get; set; } = 0;
    public int MinutesSinceLastActivity { get; set; } = 0;
    public bool IsRainyToday { get; set; } = false;
    public double TemperatureCelsius { get; set; } = 28;
}
