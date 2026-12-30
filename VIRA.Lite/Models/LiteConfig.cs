namespace VIRA.Lite.Models;

/// <summary>
/// Runtime configuration for VIRA Lite agent.
/// Loaded from appsettings.json on device startup.
/// </summary>
public class LiteConfig
{
    /// <summary>VIRA Hub WebSocket URL, e.g. "https://your-vira-server.com"</summary>
    public string HubUrl { get; set; } = "https://vira-hub.example.com";

    /// <summary>Secret token issued by VIRA Hub for this device.</summary>
    public string DeviceToken { get; set; } = string.Empty;

    /// <summary>Human-readable name for this device.</summary>
    public string DeviceAlias { get; set; } = Environment.MachineName;

    /// <summary>Capture resolution scale (0.5 = half-resolution, faster).</summary>
    public float ScreenCaptureScale { get; set; } = 0.5f;

    /// <summary>Frames per second for screen streaming.</summary>
    public int ScreenCaptureFps { get; set; } = 10;

    /// <summary>How often (ms) to send heartbeat pings to Hub.</summary>
    public int HeartbeatIntervalMs { get; set; } = 5000;

    /// <summary>Reconnect delay (ms) on connection loss.</summary>
    public int ReconnectDelayMs { get; set; } = 3000;

    /// <summary>Enable screen capture feature.</summary>
    public bool EnableScreen { get; set; } = true;

    /// <summary>Enable remote shell/command execution.</summary>
    public bool EnableShell { get; set; } = true;

    /// <summary>Enable remote keyboard/mouse input injection.</summary>
    public bool EnableRemoteInput { get; set; } = true;

    /// <summary>
    /// Nyalakan gateway UDP wearable (port 14555). Mati secara bawaan: jalur ini tidak punya
    /// autentikasi, jadi hanya perintah aman (RTL/LAND/HOLD/telemetri) yang pernah dijalankan.
    /// </summary>
    public bool EnableWearableGateway { get; set; } = false;

    /// <summary>
    /// Sembunyikan jendela konsol agar agen rapi di latar belakang (hanya Windows).
    /// Nama proses tetap terlihat di Task Manager — agen tidak pernah menyamar.
    /// </summary>
    public bool HideConsoleWindow { get; set; } = false;
}
