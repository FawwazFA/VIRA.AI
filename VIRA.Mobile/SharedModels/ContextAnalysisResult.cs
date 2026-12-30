namespace VIRA.Mobile.SharedModels;

public enum UserStatus { Productive, Busy, Relaxed, Stressed }

/// <summary>
/// Output analisis konteks user — adaptasi dari TelemetryAnalysisResult PIA.
/// </summary>
public class ContextAnalysisResult
{
    public UserStatus OverallStatus { get; set; }
    public string StatusLabel => OverallStatus switch
    {
        UserStatus.Productive => "PRODUKTIF",
        UserStatus.Busy => "SIBUK",
        UserStatus.Relaxed => "SANTAI",
        UserStatus.Stressed => "STRES",
        _ => "NORMAL"
    };
    public string KeyInsights { get; set; } = string.Empty;
    public List<string> Suggestions { get; set; } = new();
    public List<string> ProactiveAlerts { get; set; } = new();
    public double Confidence { get; set; }
    public DateTime AnalyzedAt { get; set; } = DateTime.Now;
}
