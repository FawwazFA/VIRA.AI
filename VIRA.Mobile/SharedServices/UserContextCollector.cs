using VIRA.Mobile.SharedModels;

namespace VIRA.Mobile.SharedServices;

/// <summary>
/// Mengumpulkan parameter konteks user dari berbagai sumber.
/// Adaptasi dari TelemetryBuffer PIA — mengganti sensor drone
/// dengan data kehidupan harian (task, cuaca, kesehatan, device).
/// </summary>
public class UserContextCollector
{
    private readonly TaskManager _taskManager;
    private readonly WeatherApiService _weatherService;

    // Health state (diupdate via metode publik dari Activity)
    private int _stepsToday;
    private int _waterGlassesToday;
    private DateTime _lastWaterTime = DateTime.Now;
    private DateTime _lastActivityTime = DateTime.Now;
    private int _batteryLevel = 100;
    private int _unreadNotifications;
    private int _productivityStreakDays;
    private int _focusMinutesToday;

    // Meeting state (diupdate dari kalender / Activity)
    private DateTime? _nextMeetingTime;
    private string? _nextMeetingTitle;

    public UserContextCollector(TaskManager taskManager, WeatherApiService weatherService)
    {
        _taskManager = taskManager;
        _weatherService = weatherService;
    }

    // ─── Update methods (dipanggil dari Activity / BroadcastReceiver) ─────────

    public void UpdateBattery(int level)
    {
        if (level <= 0 || level > 100) return; // abaikan nilai invalid
        _batteryLevel = level;
    }
    public void UpdateSteps(int steps) => _stepsToday = steps;
    public void LogWater() { _waterGlassesToday++; _lastWaterTime = DateTime.Now; }
    public void UpdateActivity() => _lastActivityTime = DateTime.Now;
    public void UpdateUnreadNotifications(int count) => _unreadNotifications = count;
    public void UpdateProductivityStreak(int days) => _productivityStreakDays = days;
    public void AddFocusMinutes(int minutes) => _focusMinutesToday += minutes;
    public void UpdateNextMeeting(DateTime? time, string? title)
    {
        _nextMeetingTime = time;
        _nextMeetingTitle = title;
    }

    // ─── Snapshot collection ──────────────────────────────────────────────────

    /// <summary>
    /// Kumpulkan semua parameter dan buat snapshot terkini.
    /// Panggil setiap 30 menit atau saat trigger event.
    /// </summary>
    public async Task<UserContextSnapshot> CollectAsync(string city = "Surabaya")
    {
        var now = DateTime.Now;
        var tasks = _taskManager.GetAllTasks();
        var todayTasks = tasks.Where(t => t.DueDate?.Date == now.Date || t.CreatedAt.Date == now.Date).ToList();
        var pendingToday = todayTasks.Count(t => !t.IsCompleted);
        var completedToday = todayTasks.Count(t => t.IsCompleted);
        var completionRate = todayTasks.Count > 0 ? (double)completedToday / todayTasks.Count : 0;

        var deadlinesPending = tasks.Count(t =>
            !t.IsCompleted && t.DueDate.HasValue && t.DueDate.Value.Date == now.Date);

        int? minutesToMeeting = null;
        if (_nextMeetingTime.HasValue && _nextMeetingTime.Value > now)
            minutesToMeeting = (int)(_nextMeetingTime.Value - now).TotalMinutes;

        // Weather (best-effort, non-blocking)
        double temp = 28;
        string condition = string.Empty;
        bool weatherKnown = false;
        int humidity = 70;
        bool isRainy = false;

        try
        {
            var weather = await _weatherService.GetWeatherAsync(city);
            if (weather != null)
            {
                weatherKnown = true;
                if (double.TryParse(weather.Temp.Replace("°C", "").Trim(), out var t)) temp = t;
                condition = weather.Condition;
                if (int.TryParse(weather.Humidity.Replace("%", "").Trim(), out var h)) humidity = h;
                isRainy = weather.Condition.Contains("Hujan") || weather.Condition.Contains("Gerimis") ||
                          weather.Condition.Contains("Badai");
            }
        }
        catch { /* weather optional */ }

        return new UserContextSnapshot
        {
            CapturedAt = now,
            HourOfDay = now.Hour,
            DayOfWeek = now.DayOfWeek,
            TotalTasksToday = todayTasks.Count,
            PendingTasksToday = pendingToday,
            MinutesToNextMeeting = minutesToMeeting,
            NextMeetingTitle = _nextMeetingTitle,
            TodayDeadlinesPending = deadlinesPending,
            TemperatureCelsius = temp,
            WeatherCondition = condition,
            WeatherKnown = weatherKnown,
            HumidityPercent = humidity,
            IsRainyToday = isRainy,
            IsExtremeHeat = temp > 38,
            UnreadNotifications = _unreadNotifications,
            ProductivityStreakDays = _productivityStreakDays,
            TaskCompletionRateToday = completionRate,
            FocusMinutesToday = _focusMinutesToday,
            StepsToday = _stepsToday,
            WaterGlassesToday = _waterGlassesToday,
            HoursSinceLastWater = (now - _lastWaterTime).TotalHours,
            MinutesSinceLastActivity = (int)(now - _lastActivityTime).TotalMinutes,
            BatteryLevel = _batteryLevel
        };
    }
}
