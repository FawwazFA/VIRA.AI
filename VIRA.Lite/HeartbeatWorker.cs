using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using VIRA.Lite.Models;
using VIRA.Lite.Services;

namespace VIRA.Lite;

/// <summary>
/// Sends periodic heartbeat packets to VIRA Hub so the Hub knows
/// this device is still alive and can report its CPU/RAM/battery.
/// </summary>
public class HeartbeatWorker : BackgroundService
{
    private readonly ILogger<HeartbeatWorker> _logger;
    private readonly LiteConfig _config;
    private readonly HubConnectionService _hub;
    private readonly DeviceProfileService _profileService;

    public HeartbeatWorker(
        ILogger<HeartbeatWorker> logger,
        IOptions<LiteConfig> config,
        HubConnectionService hub,
        DeviceProfileService profileService)
    {
        _logger = logger;
        _config = config.Value;
        _hub = hub;
        _profileService = profileService;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        // Wait a bit for main agent to connect first
        await Task.Delay(5000, stoppingToken);

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                if (_hub.IsConnected)
                {
                    var heartbeat = await _profileService.BuildHeartbeatAsync();
                    await _hub.SendHeartbeatAsync(heartbeat);
                    _logger.LogDebug("[Heartbeat] Sent. CPU={Cpu:F1}% RAM={Ram:F0}MB", heartbeat.CpuPercent, heartbeat.RamUsedMb);
                }
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "[Heartbeat] Failed to send");
            }

            await Task.Delay(_config.HeartbeatIntervalMs, stoppingToken);
        }
    }
}
