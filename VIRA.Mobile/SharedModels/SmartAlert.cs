namespace VIRA.Mobile.SharedModels;

public enum AlertSeverity { Info, Warning, Critical }

public class SmartAlert
{
    public string Id { get; set; } = Guid.NewGuid().ToString();
    public AlertSeverity Severity { get; set; }
    public string Title { get; set; } = string.Empty;
    public string Message { get; set; } = string.Empty;
    public string Action { get; set; } = string.Empty;
    public DateTime CreatedAt { get; set; } = DateTime.Now;
    public bool IsDismissed { get; set; } = false;
    public bool AutoDismiss { get; set; } = false;
    public int AutoDismissSeconds { get; set; } = 5;
}
