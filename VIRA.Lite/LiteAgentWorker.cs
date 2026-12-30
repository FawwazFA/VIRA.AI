using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using VIRA.Lite.Models;
using VIRA.Lite.Services;
using VIRA.Lite.Platform;

namespace VIRA.Lite;

/// <summary>
/// Main background worker for VIRA Lite.
/// - Applies stealth mode
/// - Connects to VIRA Hub
/// - Registers device
/// - Listens for commands and routes them
/// - Runs forever until host shuts down
/// </summary>
public class LiteAgentWorker : BackgroundService
{
    private readonly ILogger<LiteAgentWorker> _logger;
    private readonly LiteConfig _config;
    private readonly HubConnectionService _hub;
    private readonly CommandRouterService _router;
    private readonly DeviceProfileService _profileService;
    private readonly ScreenCaptureService _screen;
    private readonly BackgroundWindowService _window;

    private DeviceProfile? _profile;

    public LiteAgentWorker(
        ILogger<LiteAgentWorker> logger,
        IOptions<LiteConfig> config,
        HubConnectionService hub,
        CommandRouterService router,
        DeviceProfileService profileService,
        ScreenCaptureService screen,
        BackgroundWindowService window)
    {
        _logger = logger;
        _config = config.Value;
        _hub = hub;
        _router = router;
        _profileService = profileService;
        _screen = screen;
        _window = window;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        // 1. Rapikan jendela konsol (proses tetap terlihat di Task Manager)
        _window.Apply();

        _logger.LogInformation("[VIRA Lite] Agent starting. Device: {Alias}", _config.DeviceAlias);

        // 2. Build device profile
        _profile = _profileService.BuildProfile();
        _screen.DeviceId = _profile.DeviceId;

        // 3. Wire up screen frame forwarding
        _screen.OnFrameCaptured += async frame => await _hub.SendScreenFrameAsync(frame);

        // 4. Wire up command handler
        _hub.OnCommandReceived += async cmd => await _router.HandleAsync(cmd, _profile.DeviceId);

        // 5. Connect to Hub (auto-reconnects on fail)
        await _hub.StartAsync(_profile, stoppingToken);

        // 6. Register this device
        await _hub.RegisterAsync(_profile);

        _logger.LogInformation("[VIRA Lite] Connected & registered. DeviceId={Id}", _profile.DeviceId);

        // 7. Keep alive – the hub reconnects automatically; just wait for shutdown
        await Task.Delay(Timeout.Infinite, stoppingToken);
    }

    public override async Task StopAsync(CancellationToken cancellationToken)
    {
        _screen.Stop();
        await _hub.DisposeAsync();
        _logger.LogInformation("[VIRA Lite] Agent stopped");
        await base.StopAsync(cancellationToken);
    }
}
