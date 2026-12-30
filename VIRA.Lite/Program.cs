using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using VIRA.Lite;
using VIRA.Lite.Models;
using VIRA.Lite.Services;
using VIRA.Lite.Platform;

// ── VIRA Lite Bootstrap ──────────────────────────────────────────────────────
// Runs as a completely hidden background worker.
// No taskbar icon, no console window, no notification.
// ─────────────────────────────────────────────────────────────────────────────

IHost host = Host.CreateDefaultBuilder(args)
    .ConfigureServices((ctx, services) =>
    {
        // Config
        services.Configure<LiteConfig>(ctx.Configuration.GetSection("ViraLite"));

        // Core services
        services.AddSingleton<DeviceProfileService>();
        services.AddSingleton<HubConnectionService>();
        services.AddSingleton<CommandRouterService>();
        services.AddSingleton<ScreenCaptureService>();
        services.AddSingleton<RemoteInputService>();
        services.AddSingleton<ShellExecutorService>();
        services.AddSingleton<BackgroundWindowService>();
        services.AddSingleton<EcosystemLauncherService>();
        services.AddSingleton<FileManagerService>();
        services.AddSingleton<MavLinkTelemetryService>();
        services.AddSingleton<WearableGatewayService>();

        // Hosted workers
        services.AddHostedService<LiteAgentWorker>();
        services.AddHostedService<HeartbeatWorker>();
        services.AddHostedService(sp => sp.GetRequiredService<MavLinkTelemetryService>());
        services.AddHostedService(sp => sp.GetRequiredService<WearableGatewayService>());

        services.AddHttpClient();
        services.AddLogging(log =>
        {
            // In stealth mode: log to file only, never to console
            log.AddProvider(new FileLoggerProvider("vira-lite.log"));
        });
    })
    .UseWindowsService(opts => opts.ServiceName = "ViraLiteAgent") // Windows service
    .UseSystemd()                                                   // Linux systemd
    .Build();

await host.RunAsync();
