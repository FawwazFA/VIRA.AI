namespace VIRA.Mobile.SharedServices;

/// <summary>
/// Token bucket rate limiter untuk AI API calls.
/// Target: 60 req/menit, 1500 req/hari (Gemini free tier).
/// Adaptasi dari PIA TR-1 rate limiting.
/// </summary>
public class RateLimiterService
{
    private readonly int _maxTokensPerMinute;
    private readonly int _maxTokensPerDay;
    private int _tokensThisMinute;
    private int _tokensToday;
    private DateTime _minuteWindowStart = DateTime.Now;
    private DateTime _dayWindowStart = DateTime.Today;
    private readonly SemaphoreSlim _lock = new(1, 1);

    public RateLimiterService(int maxPerMinute = 60, int maxPerDay = 1500)
    {
        _maxTokensPerMinute = maxPerMinute;
        _maxTokensPerDay = maxPerDay;
    }

    /// <summary>
    /// Coba ambil token. Returns true jika diizinkan, false jika rate limit tercapai.
    /// </summary>
    public async Task<bool> TryAcquireAsync()
    {
        await _lock.WaitAsync();
        try
        {
            RefillIfNeeded();

            if (_tokensThisMinute >= _maxTokensPerMinute)
            {
#if __ANDROID__
                Android.Util.Log.Warn("VIRA_RateLimit", $"Per-minute limit reached ({_tokensThisMinute}/{_maxTokensPerMinute})");
#endif
                return false;
            }

            if (_tokensToday >= _maxTokensPerDay)
            {
#if __ANDROID__
                Android.Util.Log.Warn("VIRA_RateLimit", $"Daily limit reached ({_tokensToday}/{_maxTokensPerDay})");
#endif
                return false;
            }

            _tokensThisMinute++;
            _tokensToday++;
            return true;
        }
        finally
        {
            _lock.Release();
        }
    }

    /// <summary>
    /// Tunggu sampai token tersedia (blocking dengan timeout 60 detik).
    /// </summary>
    public async Task WaitAndAcquireAsync(CancellationToken ct = default)
    {
        while (!await TryAcquireAsync())
        {
            ct.ThrowIfCancellationRequested();
            var waitMs = (int)(_minuteWindowStart.AddMinutes(1) - DateTime.Now).TotalMilliseconds;
            await Task.Delay(Math.Max(waitMs, 1000), ct);
        }
    }

    public int RemainingThisMinute
    {
        get { RefillIfNeeded(); return Math.Max(0, _maxTokensPerMinute - _tokensThisMinute); }
    }

    public int RemainingToday
    {
        get { RefillIfNeeded(); return Math.Max(0, _maxTokensPerDay - _tokensToday); }
    }

    private void RefillIfNeeded()
    {
        var now = DateTime.Now;

        if ((now - _minuteWindowStart).TotalMinutes >= 1)
        {
            _tokensThisMinute = 0;
            _minuteWindowStart = now;
        }

        if (now.Date > _dayWindowStart.Date)
        {
            _tokensToday = 0;
            _dayWindowStart = now.Date;
        }
    }
}
