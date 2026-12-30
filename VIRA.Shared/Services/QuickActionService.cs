using VIRA.Shared.Models;

namespace VIRA.Shared.Services;

public class QuickActionService
{
    private readonly List<QuickAction> _defaultActions;
    private readonly string? _path;
    private readonly object _lock = new();

    /// <param name="storagePath">Berkas JSON untuk aksi kustom; null = hanya di memori.</param>
    public QuickActionService(string? storagePath = null)
    {
        _path = storagePath;
        _defaultActions = new List<QuickAction>
        {
            new QuickAction { Icon = "☀️", Label = "Weather" },
            new QuickAction { Icon = "📰", Label = "News" },
            new QuickAction { Icon = "📅", Label = "Reminders" },
            new QuickAction { Icon = "🚗", Label = "Traffic" },
            new QuickAction { Icon = "☕", Label = "Coffee" },
            new QuickAction { Icon = "🎵", Label = "Music" }
        };
    }

    public List<QuickAction> GetDefaultActions()
    {
        return _defaultActions;
    }

    public List<QuickAction> GetCustomActions()
    {
        lock (_lock)
        {
            try
            {
                if (_path != null && File.Exists(_path))
                    return System.Text.Json.JsonSerializer.Deserialize<List<QuickAction>>(File.ReadAllText(_path)) ?? new List<QuickAction>();
            }
            catch { /* berkas rusak → daftar kosong */ }
            return new List<QuickAction>();
        }
    }

    public void SaveCustomActions(List<QuickAction> actions)
    {
        if (_path == null) return;
        lock (_lock)
        {
            try
            {
                var dir = Path.GetDirectoryName(_path);
                if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
                var tmp = _path + ".tmp";
                File.WriteAllText(tmp, System.Text.Json.JsonSerializer.Serialize(actions ?? new List<QuickAction>()));
                File.Move(tmp, _path, overwrite: true);
            }
            catch { /* gagal simpan tidak boleh menjatuhkan UI */ }
        }
    }
}
