using VIRA.Mobile.SharedModels;

namespace VIRA.Mobile.SharedServices;

/// <summary>
/// Circular buffer untuk menyimpan snapshot konteks user.
/// TR-3: Buffer 24 jam (48 snapshot × 30 menit), thread-safe.
/// Adaptasi dari TelemetryBuffer PIA.
/// </summary>
public class UserContextBuffer
{
    private readonly UserContextSnapshot[] _buffer;
    private int _head; // next write position
    private int _count;
    private readonly int _capacity;
    private readonly SemaphoreSlim _lock = new(1, 1);

    public UserContextBuffer(int capacityHours = 24, int intervalMinutes = 30)
    {
        _capacity = (capacityHours * 60) / intervalMinutes; // default: 48 slots
        _buffer = new UserContextSnapshot[_capacity];
    }

    public async Task AddAsync(UserContextSnapshot snapshot)
    {
        await _lock.WaitAsync();
        try
        {
            _buffer[_head] = snapshot;
            _head = (_head + 1) % _capacity;
            if (_count < _capacity) _count++;
        }
        finally { _lock.Release(); }
    }

    /// <summary>Get all snapshots ordered oldest → newest.</summary>
    public async Task<List<UserContextSnapshot>> GetAllAsync()
    {
        await _lock.WaitAsync();
        try
        {
            var result = new List<UserContextSnapshot>(_count);
            if (_count == 0) return result;

            int start = _count < _capacity ? 0 : _head;
            for (int i = 0; i < _count; i++)
                result.Add(_buffer[(start + i) % _capacity]);

            return result;
        }
        finally { _lock.Release(); }
    }

    /// <summary>Get snapshots from the last N hours.</summary>
    public async Task<List<UserContextSnapshot>> GetRecentAsync(int hours = 1)
    {
        var all = await GetAllAsync();
        var cutoff = DateTime.Now.AddHours(-hours);
        return all.Where(s => s.CapturedAt >= cutoff).ToList();
    }

    /// <summary>Get the most recent snapshot.</summary>
    public async Task<UserContextSnapshot?> GetLatestAsync()
    {
        await _lock.WaitAsync();
        try
        {
            if (_count == 0) return null;
            int latest = (_head - 1 + _capacity) % _capacity;
            return _buffer[latest];
        }
        finally { _lock.Release(); }
    }

    public int Count => _count;
    public int Capacity => _capacity;

    public async Task ClearAsync()
    {
        await _lock.WaitAsync();
        try { _head = 0; _count = 0; }
        finally { _lock.Release(); }
    }
}
