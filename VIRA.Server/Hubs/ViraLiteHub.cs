using Microsoft.AspNetCore.SignalR;
using VIRA.Server.Services;
using System.Collections.Concurrent;
using System.Text.Json;

namespace VIRA.Server.Hubs;

/// <summary>
/// SignalR Hub for VIRA Lite device agents.
/// Each VIRA Lite device connects here, registers itself,
/// and receives commands from the VIRA owner.
/// </summary>
public class ViraLiteHub : Hub
{
    private readonly ILogger<ViraLiteHub> _logger;
    private readonly DeviceRegistryService _registry;

    // connectionId → deviceId
    private static readonly ConcurrentDictionary<string, string> _connectionDeviceMap = new();

    public ViraLiteHub(ILogger<ViraLiteHub> logger, DeviceRegistryService registry)
    {
        _logger = logger;
        _registry = registry;
    }

    // ── Called by VIRA Lite on startup ───────────────────────────────────────
    public async Task RegisterDevice(string deviceProfileJson)
    {
        try
        {
            var profile = JsonSerializer.Deserialize<DeviceProfileDto>(deviceProfileJson);
            if (profile == null) return;

            // Validate token
            var token = Context.GetHttpContext()?.Request.Headers["X-Device-Token"].ToString();
            if (!_registry.ValidateToken(token ?? ""))
            {
                _logger.LogWarning("[LiteHub] Unauthorized device registration from {Id}", profile.DeviceId);
                Context.Abort();
                return;
            }

            // Register
            _connectionDeviceMap[Context.ConnectionId] = profile.DeviceId;
            _registry.Register(Context.ConnectionId, profile);

            _logger.LogInformation("[LiteHub] Device registered: {Alias} ({Id})", profile.Alias, profile.DeviceId);

            // Notify the owner
            await Clients.Group("owner").SendAsync("DeviceConnected", deviceProfileJson);

            // Add this connection to the device group
            await Groups.AddToGroupAsync(Context.ConnectionId, $"device:{profile.DeviceId}");
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "[LiteHub] Error registering device");
        }
    }

    // ── Called by VIRA Lite with heartbeat ───────────────────────────────────
    public async Task DeviceHeartbeat(string heartbeatJson)
    {
        if (_connectionDeviceMap.TryGetValue(Context.ConnectionId, out var deviceId))
        {
            _registry.UpdateHeartbeat(deviceId, heartbeatJson);
            // Forward heartbeat to the owner
            await Clients.Group("owner").SendAsync("DeviceHeartbeat", heartbeatJson);
        }
    }

    // ── Static tracker for shell-exec responses ───────────────────────────────
    public static readonly ConcurrentDictionary<string, TaskCompletionSource<string>> PendingShellExecs = new();

    // ── Called by VIRA Lite with command response ─────────────────────────────
    public async Task DeviceResponse(string responseJson)
    {
        _logger.LogDebug("[LiteHub] Response received from device");

        try
        {
            using var doc = JsonDocument.Parse(responseJson);
            if (doc.RootElement.TryGetProperty("CommandId", out var cmdIdElement) || 
                doc.RootElement.TryGetProperty("commandId", out cmdIdElement))
            {
                var commandId = cmdIdElement.GetString();
                if (!string.IsNullOrEmpty(commandId) && PendingShellExecs.TryGetValue(commandId, out var tcs))
                {
                    tcs.TrySetResult(responseJson);
                    PendingShellExecs.TryRemove(commandId, out _);
                    return;
                }
            }
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "[LiteHub] Error parsing DeviceResponse");
        }

        await Clients.Group("owner").SendAsync("CommandResponse", responseJson);
    }

    // ── Called by VIRA Lite with screen frame ─────────────────────────────────
    public async Task ScreenFrame(string frameJson)
    {
        // Forward screen frame to owner (could optimize with binary later)
        await Clients.Group("owner").SendAsync("ScreenFrame", frameJson);
    }

    // ── Called by VIRA (owner) to send a command to a device ─────────────────
    public async Task SendCommandToDevice(string deviceId, string commandJson)
    {
        await Clients.Group($"device:{deviceId}").SendAsync("ExecuteCommand", commandJson);
        _logger.LogInformation("[LiteHub] Command sent to device {Id}", deviceId);
    }

    // ── Called by VIRA owner to join the owner group ──────────────────────────
    public async Task JoinAsOwner(string ownerToken)
    {
        if (!_registry.ValidateOwnerToken(ownerToken))
        {
            _logger.LogWarning("[LiteHub] Invalid owner token");
            Context.Abort();
            return;
        }
        await Groups.AddToGroupAsync(Context.ConnectionId, "owner");
        _logger.LogInformation("[LiteHub] Owner connected: {Id}", Context.ConnectionId);

        // Send current device list to owner
        var devices = _registry.GetAllDevices();
        await Clients.Caller.SendAsync("DeviceList", JsonSerializer.Serialize(devices));
    }

    // ── Handle disconnect ─────────────────────────────────────────────────────
    public override async Task OnDisconnectedAsync(Exception? exception)
    {
        if (_connectionDeviceMap.TryRemove(Context.ConnectionId, out var deviceId))
        {
            _registry.Unregister(deviceId);
            await Clients.Group("owner").SendAsync("DeviceDisconnected", deviceId);
            _logger.LogInformation("[LiteHub] Device disconnected: {Id}", deviceId);
        }
        await base.OnDisconnectedAsync(exception);
    }
}

// DTO matching VIRA Lite DeviceProfile
public record DeviceProfileDto(
    string DeviceId,
    string Alias,
    string OS,
    string Architecture,
    string RuntimeVersion,
    bool SupportsScreen,
    bool SupportsShell,
    bool SupportsInput,
    DateTime RegisteredAt
);
