using System.Text.Json;
using VIRA.Mobile.SharedModels;

namespace VIRA.Mobile.SharedServices;

/// <summary>Penyimpanan sampel kesehatan: thread-safe, persisten JSON, otomatis dipangkas.</summary>
public sealed class HealthDataStore
{
    private const int MaxSamples = 50_000;
    private static readonly TimeSpan Retention = TimeSpan.FromDays(35);
    private static readonly TimeSpan MinHeartRateGap = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan SaveInterval = TimeSpan.FromSeconds(30);

    private readonly object _lock = new();
    private readonly List<HealthSample> _samples = new();
    private string? _path;
    private DateTime _lastSave = DateTime.MinValue;
    private bool _dirty;

    public void UsePath(string path)
    {
        lock (_lock)
        {
            if (_path == path) return;
            _path = path;
            try
            {
                if (File.Exists(path))
                {
                    var loaded = JsonSerializer.Deserialize<List<HealthSample>>(File.ReadAllText(path));
                    if (loaded != null)
                    {
                        _samples.AddRange(loaded);
                        _samples.Sort((a, b) => a.Time.CompareTo(b.Time));
                    }
                }
            }
            catch { /* file rusak: mulai kosong, jangan crash */ }
        }
    }

    public void Add(HealthSample s, DateTime now)
    {
        lock (_lock)
        {
            // Detak jantung datang ~1/detik: simpan maksimal 1 per 10 detik.
            if (s.Metric == HealthMetric.HeartRate)
            {
                var last = LastOf(HealthMetric.HeartRate);
                if (last != null && s.Time - last.Time < MinHeartRateGap) return;
            }
            _samples.Add(s);
            Prune(now);
            _dirty = true;
            if (now - _lastSave >= SaveInterval) SaveAsync(now);
        }
    }

    /// <summary>Tulis di thread latar: pemanggil Add() adalah callback BLE di main thread.</summary>
    private readonly object _fileLock = new();

    private void SaveAsync(DateTime now)
    {
        _lastSave = now;
        _dirty = false;
        if (_path == null) return;
        var snapshot = JsonSerializer.Serialize(_samples);
        System.Threading.Tasks.Task.Run(() => WriteFile(snapshot));
    }

    /// <summary>Tulis sekarang juga (sinkron). Dipakai saat service berhenti atau sebelum proses ditutup.</summary>
    public void Flush(DateTime now) { lock (_lock) SaveLocked(now); }

    public HealthSample? Latest(HealthMetric m) { lock (_lock) return LastOf(m); }

    public List<HealthSample> Range(HealthMetric m, DateTime from, DateTime to)
    {
        lock (_lock) return _samples.Where(x => x.Metric == m && x.Time >= from && x.Time < to).ToList();
    }

    private HealthSample? LastOf(HealthMetric m)
    {
        for (int i = _samples.Count - 1; i >= 0; i--)
            if (_samples[i].Metric == m) return _samples[i];
        return null;
    }

    private void Prune(DateTime now)
    {
        if (_samples.Count <= MaxSamples && (_samples.Count == 0 || now - _samples[0].Time <= Retention)) return;
        _samples.RemoveAll(x => now - x.Time > Retention);
        if (_samples.Count > MaxSamples) _samples.RemoveRange(0, _samples.Count - MaxSamples);
    }

    private void SaveLocked(DateTime now)
    {
        _lastSave = now;
        _dirty = false;
        if (_path == null) return;
        WriteFile(JsonSerializer.Serialize(_samples));
    }

    private void WriteFile(string json)
    {
        var path = _path;
        if (path == null) return;
        lock (_fileLock)
        {
            try
            {
                var tmp = path + ".tmp";
                File.WriteAllText(tmp, json);
                File.Move(tmp, path, overwrite: true);
            }
            catch { lock (_lock) _dirty = true; }
        }
    }
}
