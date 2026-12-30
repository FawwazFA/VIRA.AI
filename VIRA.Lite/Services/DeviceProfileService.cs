using System.Diagnostics;
using System.Runtime.InteropServices;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using VIRA.Lite.Models;

namespace VIRA.Lite.Services;

/// <summary>
/// Collects device stats (CPU, RAM, Battery) for heartbeat packets.
/// </summary>
public class DeviceProfileService
{
    private readonly ILogger<DeviceProfileService> _logger;
    private readonly LiteConfig _config;
    private readonly string _deviceId;

    public DeviceProfileService(IOptions<LiteConfig> config, ILogger<DeviceProfileService> logger)
    {
        _config = config.Value;
        _logger = logger;

        // Generate a stable device ID based on machine name + OS
        _deviceId = GenerateStableId();
    }

    public DeviceProfile BuildProfile() => new DeviceProfile
    {
        DeviceId = _deviceId,
        Alias = _config.DeviceAlias,
        OS = DetectOS(),
        Architecture = RuntimeInformation.OSArchitecture.ToString(),
        RuntimeVersion = Environment.Version.ToString(),
        SupportsScreen = _config.EnableScreen,
        SupportsShell = _config.EnableShell,
        SupportsInput = _config.EnableRemoteInput,
    };

    public static string DetectOS()
    {
        if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
            return $"Windows ({Environment.OSVersion.Version.Major}.{Environment.OSVersion.Version.Minor})";
        if (System.IO.File.Exists("/system/build.prop") || System.IO.Directory.Exists("/storage/emulated") || System.IO.Directory.Exists("/sdcard"))
            return "Android";
        if (RuntimeInformation.IsOSPlatform(OSPlatform.OSX))
            return $"macOS ({Environment.OSVersion.VersionString})";
        return $"Linux ({Environment.OSVersion.VersionString})";
    }

    public async Task<DeviceHeartbeat> BuildHeartbeatAsync()
    {
        var (cpu, ram) = await GetResourceUsageAsync();
        var (battery, charging) = GetBatteryInfo();

        return new DeviceHeartbeat
        {
            DeviceId = _deviceId,
            CpuPercent = cpu,
            RamUsedMb = ram,
            BatteryPercent = battery,
            IsCharging = charging,
        };
    }

    private static async Task<(float cpu, float ram)> GetResourceUsageAsync()
    {
        try
        {
            float ram = GC.GetTotalMemory(false) / (1024f * 1024f);
            // CPU: use a 100ms sample
            var proc = Process.GetCurrentProcess();
            var start = proc.TotalProcessorTime;
            await Task.Delay(100);
            var end = proc.TotalProcessorTime;
            float cpu = (float)((end - start).TotalMilliseconds / (Environment.ProcessorCount * 100.0) * 100);
            return (Math.Min(cpu, 100f), ram);
        }
        catch { return (0f, 0f); }
    }

    private static (float? battery, bool charging) GetBatteryInfo()
    {
        try
        {
            // SystemInformation.PowerStatus works on Windows
            if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
            {
                var status = GetSystemPowerStatus();
                if (status.BatteryFlag != 128) // 128 = no battery
                    return (status.BatteryLifePercent == 255 ? null : (float)status.BatteryLifePercent, status.ACLineStatus == 1);
            }
        }
        catch { }
        return (null, false);
    }

    private static string GenerateStableId()
    {
        var seed = $"{Environment.MachineName}|{Environment.OSVersion.Platform}";
        return new Guid(System.Security.Cryptography.MD5.HashData(
            System.Text.Encoding.UTF8.GetBytes(seed))).ToString();
    }

    [DllImport("kernel32.dll")]
    private static extern bool GetSystemPowerStatus(out SystemPowerStatus lpSystemPowerStatus);

    private static SystemPowerStatus GetSystemPowerStatus()
    {
        GetSystemPowerStatus(out var s);
        return s;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct SystemPowerStatus
    {
        public byte ACLineStatus;
        public byte BatteryFlag;
        public byte BatteryLifePercent;
        public byte Reserved1;
        public int BatteryLifeTime;
        public int BatteryFullLifeTime;
    }
}
