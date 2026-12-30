using VIRA.Mobile.SharedModels;

namespace VIRA.Mobile.SharedServices;

/// <summary>
/// Service for managing tasks (CRUD operations)
/// </summary>
public class TaskManager
{
    /// <summary>Satu daftar tugas bersama untuk seluruh app (chat, suara, service latar belakang).</summary>
    public static TaskManager Shared { get; } = new();

    private readonly List<ViraTask> _tasks;
    private readonly object _lock = new();
    private string? _path;

    /// <summary>Dipicu setelah tugas ditambah (untuk menjadwalkan pengingat).</summary>
    public event Action<ViraTask>? Added;
    /// <summary>Dipicu setelah tugas selesai/dihapus (untuk membatalkan pengingat).</summary>
    public event Action<ViraTask>? Removed;

    public TaskManager()
    {
        _tasks = new List<ViraTask>();
    }

    /// <summary>Muat dari berkas dan simpan otomatis setiap perubahan. Idempoten.</summary>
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
                    var loaded = System.Text.Json.JsonSerializer.Deserialize<List<ViraTask>>(File.ReadAllText(path));
                    if (loaded != null) { _tasks.Clear(); _tasks.AddRange(loaded.Where(t => !string.IsNullOrWhiteSpace(t.Title))); }
                }
            }
            catch { /* berkas rusak: mulai kosong, jangan crash */ }
        }
    }

    private void Save()
    {
        if (_path == null) return;
        try
        {
            var tmp = _path + ".tmp";
            File.WriteAllText(tmp, System.Text.Json.JsonSerializer.Serialize(_tasks));
            File.Move(tmp, _path, overwrite: true);
        }
        catch { /* gagal simpan tidak boleh mematikan perintah pengguna */ }
    }

    /// <summary>
    /// Add a new task
    /// </summary>
    public ViraTask AddTask(string title, TaskPriority priority = TaskPriority.MEDIUM, DateTime? dueDate = null)
    {
        var task = new ViraTask(title, priority, dueDate);
        lock (_lock) { _tasks.Add(task); Save(); }
        try { Added?.Invoke(task); } catch { }
        return task;
    }

    /// <summary>
    /// Get all tasks
    /// </summary>
    public List<ViraTask> GetAllTasks()
    {
        return Snapshot().OrderByDescending(t => t.Priority)
                     .ThenBy(t => t.DueDate)
                     .ThenByDescending(t => t.CreatedAt)
                     .ToList();
    }

    /// <summary>
    /// Get active (incomplete) tasks
    /// </summary>
    public List<ViraTask> GetActiveTasks()
    {
        return Snapshot().Where(t => !t.IsCompleted)
                     .OrderByDescending(t => t.Priority)
                     .ThenBy(t => t.DueDate)
                     .ThenByDescending(t => t.CreatedAt)
                     .ToList();
    }

    /// <summary>
    /// Get completed tasks
    /// </summary>
    public List<ViraTask> GetCompletedTasks()
    {
        return Snapshot().Where(t => t.IsCompleted)
                     .OrderByDescending(t => t.CompletedAt)
                     .ToList();
    }

    /// <summary>
    /// Mark a task as completed
    /// </summary>
    public bool CompleteTask(string taskId)
    {
        ViraTask? task;
        lock (_lock)
        {
            task = _tasks.FirstOrDefault(t => t.Id == taskId);
            if (task == null || task.IsCompleted) return false;
            task.IsCompleted = true;
            task.CompletedAt = DateTime.Now;
            Save();
        }
        try { Removed?.Invoke(task); } catch { }
        return true;
    }

    /// <summary>
    /// Complete task by title (fuzzy match)
    /// </summary>
    public ViraTask? CompleteTaskByTitle(string title)
    {
        ViraTask? task;
        lock (_lock)
        {
            task = _tasks.FirstOrDefault(t =>
                !t.IsCompleted &&
                t.Title.Contains(title, StringComparison.OrdinalIgnoreCase));
            if (task == null) return null;
            task.IsCompleted = true;
            task.CompletedAt = DateTime.Now;
            Save();
        }
        try { Removed?.Invoke(task); } catch { }
        return task;
    }

    /// <summary>
    /// Delete a task
    /// </summary>
    public bool DeleteTask(string taskId)
    {
        ViraTask? task;
        lock (_lock)
        {
            task = _tasks.FirstOrDefault(t => t.Id == taskId);
            if (task == null) return false;
            _tasks.Remove(task);
            Save();
        }
        try { Removed?.Invoke(task); } catch { }
        return true;
    }

    /// <summary>
    /// Delete task by title (fuzzy match)
    /// </summary>
    public ViraTask? DeleteTaskByTitle(string title)
    {
        ViraTask? task;
        lock (_lock)
        {
            task = _tasks.FirstOrDefault(t =>
                t.Title.Contains(title, StringComparison.OrdinalIgnoreCase));
            if (task == null) return null;
            _tasks.Remove(task);
            Save();
        }
        try { Removed?.Invoke(task); } catch { }
        return task;
    }

    /// <summary>
    /// Get task count
    /// </summary>
    public int GetTaskCount()
    {
        lock (_lock) return _tasks.Count;
    }

    /// <summary>
    /// Get active task count
    /// </summary>
    public int GetActiveTaskCount()
    {
        lock (_lock) return _tasks.Count(t => !t.IsCompleted);
    }

    /// <summary>
    /// Clear all tasks (useful for testing)
    /// </summary>
    public void ClearAllTasks()
    {
        List<ViraTask> old;
        lock (_lock) { old = _tasks.ToList(); _tasks.Clear(); Save(); }
        foreach (var t in old) { try { Removed?.Invoke(t); } catch { } }
    }

    private List<ViraTask> Snapshot() { lock (_lock) return _tasks.ToList(); }
}
