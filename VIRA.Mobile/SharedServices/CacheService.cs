namespace VIRA.Mobile.SharedServices;

/// <summary>
/// In-memory response cache dengan TTL 5 menit.
/// Mengurangi API calls untuk query yang sama/mirip.
/// Target: 30% cache hit rate → hemat ~$1.5/bulan.
/// </summary>
public class CacheService
{
    private readonly Dictionary<string, CacheEntry> _cache = new();
    private readonly TimeSpan _defaultTtl;
    private readonly int _maxEntries;
    private readonly SemaphoreSlim _lock = new(1, 1);

    public CacheService(int ttlMinutes = 5, int maxEntries = 100)
    {
        _defaultTtl = TimeSpan.FromMinutes(ttlMinutes);
        _maxEntries = maxEntries;
    }

    public async Task<string?> GetAsync(string key)
    {
        await _lock.WaitAsync();
        try
        {
            if (_cache.TryGetValue(NormalizeKey(key), out var entry))
            {
                if (!entry.IsExpired)
                {
#if __ANDROID__
                    Android.Util.Log.Info("VIRA_Cache", $"Cache HIT: {key[..Math.Min(40, key.Length)]}");
#endif
                    return entry.Value;
                }
                _cache.Remove(NormalizeKey(key));
            }
            return null;
        }
        finally { _lock.Release(); }
    }

    public async Task SetAsync(string key, string value, TimeSpan? ttl = null)
    {
        await _lock.WaitAsync();
        try
        {
            EvictExpiredIfNeeded();
            _cache[NormalizeKey(key)] = new CacheEntry(value, ttl ?? _defaultTtl);
        }
        finally { _lock.Release(); }
    }

    public async Task<string> GetOrSetAsync(string key, Func<Task<string>> factory, TimeSpan? ttl = null)
    {
        var cached = await GetAsync(key);
        if (cached != null) return cached;

        var value = await factory();
        await SetAsync(key, value, ttl);
        return value;
    }

    public async Task InvalidateAsync(string key)
    {
        await _lock.WaitAsync();
        try { _cache.Remove(NormalizeKey(key)); }
        finally { _lock.Release(); }
    }

    public async Task ClearAsync()
    {
        await _lock.WaitAsync();
        try { _cache.Clear(); }
        finally { _lock.Release(); }
    }

    public int Count => _cache.Count;

    private void EvictExpiredIfNeeded()
    {
        // Remove expired entries
        var expired = _cache.Where(kv => kv.Value.IsExpired).Select(kv => kv.Key).ToList();
        foreach (var k in expired) _cache.Remove(k);

        // If still over limit, remove oldest
        if (_cache.Count >= _maxEntries)
        {
            var oldest = _cache.OrderBy(kv => kv.Value.CreatedAt).First().Key;
            _cache.Remove(oldest);
        }
    }

    // Normalize: lowercase, trim, collapse whitespace for better hit rate
    private static string NormalizeKey(string key)
        => System.Text.RegularExpressions.Regex.Replace(key.ToLower().Trim(), @"\s+", " ");

    private class CacheEntry
    {
        public string Value { get; }
        public DateTime CreatedAt { get; } = DateTime.Now;
        public DateTime ExpiresAt { get; }
        public bool IsExpired => DateTime.Now > ExpiresAt;

        public CacheEntry(string value, TimeSpan ttl)
        {
            Value = value;
            ExpiresAt = DateTime.Now.Add(ttl);
        }
    }
}
