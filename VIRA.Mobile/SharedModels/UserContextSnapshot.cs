namespace VIRA.Mobile.SharedModels;

/// <summary>
/// Snapshot konteks user pada satu titik waktu.
/// Adaptasi dari TelemetrySnapshot PIA — mengganti 50+ parameter drone
/// dengan parameter kehidupan harian user.
/// </summary>
public class UserContextSnapshot
{
    public DateTime CapturedAt { get; set; } = DateTime.Now;

    // ─── Waktu & Jadwal ───────────────────────────────────────────────────────
    public int HourOfDay { get; set; }
    public DayOfWeek DayOfWeek { get; set; }
    public int TotalTasksToday { get; set; }
    public int PendingTasksToday { get; set; }
    public int? MinutesToNextMeeting { get; set; }
    public string? NextMeetingTitle { get; set; }
    public int TodayDeadlinesPending { get; set; }

    // ─── Cuaca & Lingkungan ───────────────────────────────────────────────────
    public double TemperatureCelsius { get; set; }
    public string WeatherCondition { get; set; } = string.Empty;
    public int HumidityPercent { get; set; }
    public bool IsRainyToday { get; set; }
    /// <summary>False bila data cuaca nyata tidak tersedia (tidak ada kunci/jaringan) — jangan tampilkan angka bawaan.</summary>
    public bool WeatherKnown { get; set; }
    public string WeatherSummary => WeatherKnown ? $"{WeatherCondition}, {TemperatureCelsius:F0}°C" : "tidak diketahui";
    public bool IsExtremeHeat { get; set; }

    // ─── Produktivitas ────────────────────────────────────────────────────────
    public int UnreadNotifications { get; set; }
    public int ProductivityStreakDays { get; set; }
    public double TaskCompletionRateToday { get; set; } // 0.0 – 1.0
    public int FocusMinutesToday { get; set; }

    // ─── Kesehatan ────────────────────────────────────────────────────────────
    public int StepsToday { get; set; }
    public int WaterGlassesToday { get; set; }
    public double HoursSinceLastWater { get; set; }
    public int MinutesSinceLastActivity { get; set; }
    public int BatteryLevel { get; set; }

    // ─── Computed helpers ─────────────────────────────────────────────────────
    public bool IsMorning => HourOfDay is >= 5 and < 11;
    public bool IsAfternoon => HourOfDay is >= 11 and < 18;
    public bool IsEvening => HourOfDay >= 18;
    public bool IsWeekend => DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday;
    public bool HasUrgentMeeting => MinutesToNextMeeting.HasValue && MinutesToNextMeeting <= 15;
    public bool IsLowBattery => BatteryLevel <= 20;
    public bool NeedsWater => HoursSinceLastWater >= 3;
    public bool IsInactive => MinutesSinceLastActivity >= 120;
}
