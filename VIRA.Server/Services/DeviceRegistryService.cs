using System.Collections.Concurrent;
using System.Text.Json;
using VIRA.Server.Hubs;

namespace VIRA.Server.Services;

/// <summary>
/// In-memory registry of all connected VIRA Lite devices.
/// Tracks connection IDs, device profiles, and last heartbeat.
/// </summary>
public class DeviceRegistryService
{
    private readonly ILogger<DeviceRegistryService> _logger;
    private readonly IConfiguration _config;

    // deviceId → DeviceRecord
    private readonly ConcurrentDictionary<string, DeviceRecord> _devices = new();
    // connectionId → deviceId
    private readonly ConcurrentDictionary<string, string> _connections = new();

    public DeviceRegistryService(ILogger<DeviceRegistryService> logger, IConfiguration config)
    {
        _logger = logger;
        _config = config;
    }

    private bool AllowDefaults =>
        _config.GetValue<bool>("ViraHub:AllowDefaultTokens") ||
        Environment.GetEnvironmentVariable("VIRA_ALLOW_DEFAULT_TOKENS") == "1";

    private bool _warned;

    private bool Check(string? given, string key, string fallback)
    {
        var configured = _config[key];
        var ok = TokenPolicy.Matches(given, configured, fallback, AllowDefaults);
        if (!ok && !_warned && TokenPolicy.IsPlaceholder(string.IsNullOrWhiteSpace(configured) ? fallback : configured) && !AllowDefaults)
        {
            _warned = true;
            _logger.LogError("[Security] {Key} masih nilai bawaan (CHANGE-ME) — semua koneksi ditolak. " +
                             "Isi nilai rahasia sendiri (lihat scripts/generate-secrets.sh) atau set VIRA_ALLOW_DEFAULT_TOKENS=1 hanya untuk uji lokal.", key);
        }
        return ok;
    }

    public bool ValidateToken(string token) => Check(token, "ViraHub:DeviceSharedSecret", "VIRA-SECRET-CHANGE-ME");

    public bool ValidateOwnerToken(string token) => Check(token, "ViraHub:OwnerToken", "VIRA-OWNER-CHANGE-ME");

    public void Register(string connectionId, DeviceProfileDto profile)
    {
        var record = new DeviceRecord
        {
            ConnectionId = connectionId,
            Profile = profile,
            LastSeen = DateTime.UtcNow,
        };
        _devices[profile.DeviceId] = record;
        _connections[connectionId] = profile.DeviceId;
        _logger.LogInformation("[Registry] Registered: {Alias} ({Id})", profile.Alias, profile.DeviceId);
    }

    public void Unregister(string deviceId)
    {
        if (_devices.TryRemove(deviceId, out var record))
            _connections.TryRemove(record.ConnectionId, out _);
    }

    public void UpdateHeartbeat(string deviceId, string heartbeatJson)
    {
        if (_devices.TryGetValue(deviceId, out var record))
        {
            record.LastSeen = DateTime.UtcNow;
            record.LastHeartbeatJson = heartbeatJson;
        }
    }

    public IEnumerable<DeviceRecord> GetAllDevices() => _devices.Values;

    public DeviceRecord? GetDevice(string deviceId)
        => _devices.TryGetValue(deviceId, out var r) ? r : null;

    public bool IsOnline(string deviceId)
    {
        if (!_devices.TryGetValue(deviceId, out var r)) return false;
        return (DateTime.UtcNow - r.LastSeen).TotalSeconds < 30;
    }
}

public class DeviceRecord
{
    public string ConnectionId { get; set; } = string.Empty;
    public DeviceProfileDto Profile { get; set; } = null!;
    public DateTime LastSeen { get; set; }
    public string? LastHeartbeatJson { get; set; }
}
