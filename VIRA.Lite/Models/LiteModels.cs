namespace VIRA.Lite.Models;

/// <summary>Device information sent to VIRA Hub on registration.</summary>
public class DeviceProfile
{
    public string DeviceId { get; set; } = Guid.NewGuid().ToString();
    public string Alias { get; set; } = Environment.MachineName;
    public string OS { get; set; } = Environment.OSVersion.ToString();
    public string Architecture { get; set; } = System.Runtime.InteropServices.RuntimeInformation.OSArchitecture.ToString();
    public string RuntimeVersion { get; set; } = Environment.Version.ToString();
    public DateTime RegisteredAt { get; set; } = DateTime.UtcNow;
    public bool SupportsScreen { get; set; }
    public bool SupportsShell { get; set; }
    public bool SupportsInput { get; set; }
}

/// <summary>A command packet sent from VIRA Hub to this device.</summary>
public class LiteCommand
{
    /// <summary>Unique command ID for acknowledgement.</summary>
    public string CommandId { get; set; } = Guid.NewGuid().ToString();

    /// <summary>Command type: Shell | InputMouse | InputKeyboard | StartScreen | StopScreen | Ping | AIMessage</summary>
    public string Type { get; set; } = string.Empty;

    /// <summary>JSON payload specific to the command type.</summary>
    public string Payload { get; set; } = string.Empty;

    /// <summary>Priority: 0 = normal, 1 = high.</summary>
    public int Priority { get; set; } = 0;
}

/// <summary>Response from the device back to the Hub.</summary>
public class LiteResponse
{
    public string CommandId { get; set; } = string.Empty;
    public string DeviceId { get; set; } = string.Empty;
    public bool Success { get; set; }
    public string Output { get; set; } = string.Empty;
    public string Error { get; set; } = string.Empty;
    public DateTime Timestamp { get; set; } = DateTime.UtcNow;
}

/// <summary>Screen frame payload.</summary>
public class ScreenFrame
{
    public string DeviceId { get; set; } = string.Empty;
    public string Base64Jpeg { get; set; } = string.Empty;
    public int Width { get; set; }
    public int Height { get; set; }
    public long FrameIndex { get; set; }
    public DateTime CapturedAt { get; set; } = DateTime.UtcNow;
}

/// <summary>Heartbeat payload.</summary>
public class DeviceHeartbeat
{
    public string DeviceId { get; set; } = string.Empty;
    public float CpuPercent { get; set; }
    public float RamUsedMb { get; set; }
    public float? BatteryPercent { get; set; }
    public bool IsCharging { get; set; }
    public DateTime Timestamp { get; set; } = DateTime.UtcNow;
}
