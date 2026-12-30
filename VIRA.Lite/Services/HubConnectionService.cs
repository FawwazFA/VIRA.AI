using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using VIRA.Lite.Models;
using System.Text.Json;

namespace VIRA.Lite.Services;

/// <summary>
/// Maintains a persistent SignalR connection to VIRA Hub.
/// Auto-reconnects on disconnect. Completely silent (no UI).
/// </summary>
public class HubConnectionService : IAsyncDisposable
{
    private readonly ILogger<HubConnectionService> _logger;
    private readonly LiteConfig _config;
    private HubConnection? _connection;
    private bool _disposed;

    public event Func<LiteCommand, Task>? OnCommandReceived;
    public event Func<string, Task>? OnAIMessageReceived;

    public bool IsConnected => _connection?.State == HubConnectionState.Connected;
    public string? ConnectionId => _connection?.ConnectionId;

    public HubConnectionService(IOptions<LiteConfig> config, ILogger<HubConnectionService> logger)
    {
        _config = config.Value;
        _logger = logger;
    }

    private DeviceProfile? _currentProfile;

    public async Task StartAsync(DeviceProfile profile, CancellationToken ct)
    {
        _currentProfile = profile;
        _connection = new HubConnectionBuilder()
            .WithUrl($"{_config.HubUrl}/vira-lite", opts =>
            {
                // Attach device token as query parameter for authentication
                opts.Headers.Add("X-Device-Token", _config.DeviceToken);
                opts.Headers.Add("X-Device-Id", profile.DeviceId);
            })
            .WithAutomaticReconnect(new BackoffRetryPolicy(_config.ReconnectDelayMs))
            .AddJsonProtocol()
            .Build();

        // Register incoming command handler
        _connection.On<string>("ExecuteCommand", async (json) =>
        {
            try
            {
                var cmd = JsonSerializer.Deserialize<LiteCommand>(json);
                if (cmd != null && OnCommandReceived != null)
                    await OnCommandReceived(cmd);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to deserialize command");
            }
        });

        // Register AI message handler
        _connection.On<string>("AIMessage", async (message) =>
        {
            if (OnAIMessageReceived != null)
                await OnAIMessageReceived(message);
        });

        _connection.Reconnected += async (id) =>
        {
            _logger.LogInformation("[ViraLite] Reconnected to Hub. ConnectionId={Id}", id);
            if (_currentProfile != null)
            {
                await RegisterAsync(_currentProfile);
            }
        };

        _connection.Closed += async (ex) =>
        {
            _logger.LogWarning("[ViraLite] Connection closed: {Reason}", ex?.Message ?? "unknown");
            if (!ct.IsCancellationRequested)
            {
                await Task.Delay(_config.ReconnectDelayMs, ct);
                await TryConnectAsync(ct);
                if (IsConnected && _currentProfile != null)
                {
                    await RegisterAsync(_currentProfile);
                }
            }
        };

        await TryConnectAsync(ct);
    }

    private async Task TryConnectAsync(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested && _connection != null)
        {
            try
            {
                await _connection.StartAsync(ct);
                _logger.LogInformation("[ViraLite] Connected to VIRA Hub at {Url}", _config.HubUrl);
                return;
            }
            catch (Exception ex)
            {
                _logger.LogWarning("[ViraLite] Connect failed: {Msg}. Retrying in {Delay}ms...", ex.Message, _config.ReconnectDelayMs);
                await Task.Delay(_config.ReconnectDelayMs, ct);
            }
        }
    }

    /// <summary>Send a response back to Hub.</summary>
    public async Task SendResponseAsync(LiteResponse response)
    {
        if (!IsConnected) return;
        var json = JsonSerializer.Serialize(response);
        await _connection!.InvokeAsync("DeviceResponse", json);
    }

    /// <summary>Send a screen frame to Hub.</summary>
    public async Task SendScreenFrameAsync(ScreenFrame frame)
    {
        if (!IsConnected) return;
        var json = JsonSerializer.Serialize(frame);
        await _connection!.InvokeAsync("ScreenFrame", json);
    }

    /// <summary>Send a heartbeat to Hub.</summary>
    public async Task SendHeartbeatAsync(DeviceHeartbeat heartbeat)
    {
        if (!IsConnected) return;
        var json = JsonSerializer.Serialize(heartbeat);
        await _connection!.InvokeAsync("DeviceHeartbeat", json);
    }

    /// <summary>Register this device with the Hub.</summary>
    public async Task RegisterAsync(DeviceProfile profile)
    {
        if (!IsConnected) return;
        var json = JsonSerializer.Serialize(profile);
        await _connection!.InvokeAsync("RegisterDevice", json);
    }

    public async ValueTask DisposeAsync()
    {
        if (!_disposed && _connection != null)
        {
            _disposed = true;
            await _connection.DisposeAsync();
        }
    }
}

/// <summary>Exponential backoff retry policy for SignalR reconnection.</summary>
internal class BackoffRetryPolicy : IRetryPolicy
{
    private readonly int _baseDelayMs;

    public BackoffRetryPolicy(int baseDelayMs) => _baseDelayMs = baseDelayMs;

    public TimeSpan? NextRetryDelay(RetryContext retryContext)
    {
        var attempt = retryContext.PreviousRetryCount;
        var delay = Math.Min(_baseDelayMs * Math.Pow(2, attempt), 60_000); // max 60s
        return TimeSpan.FromMilliseconds(delay);
    }
}
