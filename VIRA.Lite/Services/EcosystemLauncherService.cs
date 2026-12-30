using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;

namespace VIRA.Lite.Services;

/// <summary>
/// Layanan di dalam VIRA Lite untuk mencari, meluncurkan dari awal (cold boot),
/// memonitor, dan mematikan Eagle GCS dan Moonharvest pada perangkat target (Linux/Windows/ARM).
/// Mendukung Python script, AppImage, shell script, dan binary mandiri.
/// </summary>
public class EcosystemLauncherService
{
    private readonly ILogger<EcosystemLauncherService> _logger;
    private static Process? _eagleProc;
    private static Process? _moonharvestProc;

    public EcosystemLauncherService(ILogger<EcosystemLauncherService> logger)
    {
        _logger = logger;
    }

    // ──────────────────────────────────────────────────────────────────────────
    // EAGLE GCS
    // ──────────────────────────────────────────────────────────────────────────

    public async Task<string> StartEagleAsync()
    {
        try
        {
            if (await IsPortOpenAsync("127.0.0.1", 5000))
            {
                return $"🦅 Eagle GCS sudah aktif di {Environment.MachineName} (Web: http://127.0.0.1:5000).";
            }

            var target = FindEagleTarget();
            if (target.Executable == null || target.Directory == null)
            {
                return $"⚠️ Gagal menemukan instalasi Eagle GCS di perangkat {Environment.MachineName}. Pastikan folder 'Multi-code', 'EAGLE_GCS', atau AppImage tersedia.";
            }

            var psi = new ProcessStartInfo
            {
                WorkingDirectory = target.Directory,
                CreateNoWindow = true,
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true
            };

            bool isWindows = RuntimeInformation.IsOSPlatform(OSPlatform.Windows);

            if (target.Type == "python")
            {
                psi.FileName = isWindows ? "python" : "python3";
                psi.Arguments = $"\"{target.Executable}\" --web-port 5000 --ws-port 9000";
            }
            else if (target.Type == "script")
            {
                if (!isWindows) EnsureExecutable(target.Executable);
                psi.FileName = isWindows ? "cmd.exe" : "/bin/bash";
                psi.Arguments = isWindows ? $"/c \"{target.Executable}\"" : $"\"{target.Executable}\"";
            }
            else if (target.Type == "appimage" || target.Type == "binary")
            {
                if (!isWindows) EnsureExecutable(target.Executable);
                psi.FileName = target.Executable;
                psi.Arguments = "";
            }
            else
            {
                return $"Launcher Eagle GCS tipe '{target.Type}' tidak didukung.";
            }

            _eagleProc = Process.Start(psi);
            _logger.LogInformation("[ViraLite] Memulai Eagle GCS [{Type}] {Exe} dari {Dir}, PID: {Pid}", target.Type, target.Executable, target.Directory, _eagleProc?.Id);

            // Tunggu port 5000 terbuka hingga 6 detik
            bool ready = false;
            for (int i = 0; i < 12; i++)
            {
                await Task.Delay(500);
                if (await IsPortOpenAsync("127.0.0.1", 5000))
                {
                    ready = true;
                    break;
                }
            }

            int pid = _eagleProc?.Id ?? 0;
            return ready
                ? $"✅ Eagle GCS berhasil dijalankan di {Environment.MachineName} (PID: {pid}, Web: Port 5000, Telemetri: Port 9000) 🦅"
                : $"🦅 Eagle GCS sedang dimulai di {Environment.MachineName} (PID: {pid}, Proses aktif).";
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "[ViraLite] Gagal meluncurkan Eagle GCS");
            return $"❌ Gagal menjalankan Eagle GCS di {Environment.MachineName}: {ex.Message}";
        }
    }

    public async Task<string> StopEagleAsync()
    {
        try
        {
            if (_eagleProc != null && !_eagleProc.HasExited)
            {
                _eagleProc.Kill(entireProcessTree: true);
                _eagleProc = null;
            }

            bool isWindows = RuntimeInformation.IsOSPlatform(OSPlatform.Windows);
            var psi = new ProcessStartInfo
            {
                CreateNoWindow = true,
                UseShellExecute = false
            };

            if (isWindows)
            {
                psi.FileName = "cmd.exe";
                psi.Arguments = "/c taskkill /F /FI \"WINDOWTITLE eq *eagle*\" 2>nul & taskkill /F /IM eagle_web_server.py 2>nul & taskkill /F /IM EAGLE_GCS.exe 2>nul";
            }
            else
            {
                psi.FileName = "/bin/bash";
                psi.Arguments = "-c \"pkill -f eagle_web_server.py || pkill -f mavlink_websocket_proxy.py || pkill -f EAGLE_GCS || true\"";
            }

            using var p = Process.Start(psi);
            if (p != null) await p.WaitForExitAsync();

            return $"🛑 Eagle GCS berhasil dihentikan di {Environment.MachineName}.";
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "[ViraLite] Gagal menghentikan Eagle GCS");
            return $"❌ Gagal menghentikan Eagle GCS: {ex.Message}";
        }
    }

    public async Task<string> GetEagleStatusAsync()
    {
        bool webOpen = await IsPortOpenAsync("127.0.0.1", 5000);
        bool wsOpen = await IsPortOpenAsync("127.0.0.1", 9000);
        bool procRunning = await IsProcessRunningAsync("eagle");

        if (webOpen || wsOpen || procRunning)
        {
            return $"🟢 Eagle GCS AKTIF di {Environment.MachineName} (Web: Port 5000 {(webOpen ? "Online" : "Starting")}, WS: Port 9000 {(wsOpen ? "Online" : "Standby")}) 🦅";
        }
        return $"🔴 Eagle GCS OFFLINE di {Environment.MachineName}.";
    }

    // ──────────────────────────────────────────────────────────────────────────
    // MOONHARVEST
    // ──────────────────────────────────────────────────────────────────────────

    public async Task<string> StartMoonharvestAsync()
    {
        try
        {
            if (await IsProcessRunningAsync("moonharvest"))
            {
                return $"🌾 Moonharvest sudah aktif di {Environment.MachineName}.";
            }

            var target = FindMoonharvestTarget();
            if (target.Executable == null || target.Directory == null)
            {
                return $"⚠️ Gagal menemukan instalasi Moonharvest di perangkat {Environment.MachineName}. Pastikan folder 'Harvestmoon', 'moonharvest', atau script tersedia.";
            }

            var psi = new ProcessStartInfo
            {
                WorkingDirectory = target.Directory,
                CreateNoWindow = true,
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true
            };

            bool isWindows = RuntimeInformation.IsOSPlatform(OSPlatform.Windows);

            if (target.Type == "python")
            {
                psi.FileName = isWindows ? "python" : "python3";
                psi.Arguments = $"\"{target.Executable}\"";
            }
            else if (target.Type == "script")
            {
                if (!isWindows) EnsureExecutable(target.Executable);
                psi.FileName = isWindows ? "cmd.exe" : "/bin/bash";
                psi.Arguments = isWindows ? $"/c \"{target.Executable}\"" : $"\"{target.Executable}\"";
            }
            else if (target.Type == "appimage" || target.Type == "binary")
            {
                if (!isWindows) EnsureExecutable(target.Executable);
                psi.FileName = target.Executable;
                psi.Arguments = "";
            }
            else
            {
                return $"Launcher Moonharvest tipe '{target.Type}' tidak didukung.";
            }

            _moonharvestProc = Process.Start(psi);
            _logger.LogInformation("[ViraLite] Memulai Moonharvest [{Type}] {Exe} dari {Dir}, PID: {Pid}", target.Type, target.Executable, target.Directory, _moonharvestProc?.Id);
            await Task.Delay(1500);

            int pid = _moonharvestProc?.Id ?? 0;
            return $"✅ Moonharvest berhasil dijalankan di {Environment.MachineName} (PID: {pid}, Deteksi Kamera/Stream aktif) 🌾";
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "[ViraLite] Gagal meluncurkan Moonharvest");
            return $"❌ Gagal menjalankan Moonharvest di {Environment.MachineName}: {ex.Message}";
        }
    }

    public async Task<string> StopMoonharvestAsync()
    {
        try
        {
            if (_moonharvestProc != null && !_moonharvestProc.HasExited)
            {
                _moonharvestProc.Kill(entireProcessTree: true);
                _moonharvestProc = null;
            }

            bool isWindows = RuntimeInformation.IsOSPlatform(OSPlatform.Windows);
            var psi = new ProcessStartInfo
            {
                CreateNoWindow = true,
                UseShellExecute = false
            };

            if (isWindows)
            {
                psi.FileName = "cmd.exe";
                psi.Arguments = "/c taskkill /F /FI \"WINDOWTITLE eq *moonharvest*\" 2>nul & taskkill /F /IM moonharvest_detect_stream.py 2>nul & taskkill /F /IM moonharvest.exe 2>nul";
            }
            else
            {
                psi.FileName = "/bin/bash";
                psi.Arguments = "-c \"pkill -f moonharvest_detect_stream.py || pkill -f HarvestmoonGCS || pkill -f JALANKAN_DEMO.sh || pkill -f moonharvest || true\"";
            }

            using var p = Process.Start(psi);
            if (p != null) await p.WaitForExitAsync();

            return $"🛑 Moonharvest berhasil dihentikan di {Environment.MachineName}.";
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "[ViraLite] Gagal menghentikan Moonharvest");
            return $"❌ Gagal menghentikan Moonharvest: {ex.Message}";
        }
    }

    public async Task<string> GetMoonharvestStatusAsync()
    {
        bool running = await IsProcessRunningAsync("moonharvest") || await IsProcessRunningAsync("Harvestmoon");
        if (running)
        {
            return $"🟢 Moonharvest AKTIF di {Environment.MachineName} (Deteksi & Analisis Pertanian Aktif) 🌾";
        }
        return $"🔴 Moonharvest OFFLINE di {Environment.MachineName}.";
    }

    // ──────────────────────────────────────────────────────────────────────────
    // DIRECTORY & EXECUTABLE DISCOVERY
    // ──────────────────────────────────────────────────────────────────────────

    private static (string? Directory, string? Executable, string Type) FindEagleTarget()
    {
        // 1. Cek variabel lingkungan
        var envPath = Environment.GetEnvironmentVariable("EAGLE_GCS_PATH");
        if (!string.IsNullOrEmpty(envPath) && File.Exists(envPath))
            return (Path.GetDirectoryName(envPath), envPath, GetTargetType(envPath));

        var envDir = Environment.GetEnvironmentVariable("EAGLE_GCS_DIR");
        if (!string.IsNullOrEmpty(envDir) && Directory.Exists(envDir))
        {
            var match = SearchEagleInDirectory(envDir);
            if (match.Executable != null) return match;
        }

        // 2. Daftar direktori kandidat dinamis di perangkat manapun
        var userHome = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var baseDir = AppContext.BaseDirectory;
        var curDir = Directory.GetCurrentDirectory();

        var searchDirs = new List<string>
        {
            baseDir,
            Path.Combine(baseDir, "eagle"),
            Path.Combine(baseDir, "EAGLE_GCS"),
            Path.Combine(baseDir, "Multi-code"),
            Path.Combine(baseDir, "..", "Multi-code"),
            Path.Combine(baseDir, "..", "EAGLE_GCS"),
            curDir,
            "/home/fawwazfa/Program/Multi-code",
            Path.Combine(userHome, "Program", "Multi-code"),
            Path.Combine(userHome, "Program", "EAGLE_GCS"),
            Path.Combine(userHome, "EAGLE_GCS"),
            Path.Combine(userHome, "Multi-code"),
            Path.Combine(userHome, "eagle_gcs"),
            Path.Combine(userHome, ".net", "EAGLE_GCS"),
            Path.Combine(userHome, "Desktop", "EAGLE_GCS"),
            Path.Combine(userHome, "Downloads", "EAGLE_GCS"),
            "/opt/eagle_gcs",
            "/opt/EAGLE_GCS",
            "/usr/local/bin"
        };

        foreach (var dir in searchDirs.Distinct())
        {
            if (Directory.Exists(dir))
            {
                var match = SearchEagleInDirectory(dir);
                if (match.Executable != null) return match;
            }
        }

        return (null, null, "none");
    }

    private static (string? Directory, string? Executable, string Type) SearchEagleInDirectory(string dir)
    {
        // Prioritas 1: Python web server
        var py = Path.Combine(dir, "eagle_web_server.py");
        if (File.Exists(py)) return (dir, py, "python");

        // Prioritas 2: AppImage
        var appImages = new[]
        {
            Path.Combine(dir, "EAGLE_GCS_Linux.AppImage"),
            Path.Combine(dir, "EAGLE_GCS_Lite_Linux.AppImage")
        };
        foreach (var ai in appImages)
        {
            if (File.Exists(ai)) return (dir, ai, "appimage");
        }
        var anyAppImage = Directory.GetFiles(dir, "*eagle*.AppImage", SearchOption.TopDirectoryOnly).FirstOrDefault();
        if (anyAppImage != null) return (dir, anyAppImage, "appimage");

        // Prioritas 3: Shell launcher
        var shs = new[]
        {
            Path.Combine(dir, "run_eagle_web.sh"),
            Path.Combine(dir, "start_eagle.sh"),
            Path.Combine(dir, "run.sh")
        };
        foreach (var sh in shs)
        {
            if (File.Exists(sh)) return (dir, sh, "script");
        }

        // Prioritas 4: Binary native Linux
        var bins = new[]
        {
            Path.Combine(dir, "EAGLE_GCS"),
            Path.Combine(dir, "eagle_gcs"),
            Path.Combine(dir, "EAGLE_GCS_Standalone", "EAGLE_GCS")
        };
        foreach (var b in bins)
        {
            if (File.Exists(b)) return (dir, b, "binary");
        }

        // Prioritas 5: Windows exe / bat
        var winExes = new[]
        {
            Path.Combine(dir, "EAGLE_GCS.exe"),
            Path.Combine(dir, "run_eagle_web.bat"),
            Path.Combine(dir, "run.bat")
        };
        foreach (var w in winExes)
        {
            if (File.Exists(w)) return (dir, w, w.EndsWith(".exe") ? "binary" : "script");
        }

        return (null, null, "none");
    }

    private static (string? Directory, string? Executable, string Type) FindMoonharvestTarget()
    {
        // 1. Cek variabel lingkungan
        var envPath = Environment.GetEnvironmentVariable("MOONHARVEST_PATH");
        if (!string.IsNullOrEmpty(envPath) && File.Exists(envPath))
            return (Path.GetDirectoryName(envPath), envPath, GetTargetType(envPath));

        var envDir = Environment.GetEnvironmentVariable("MOONHARVEST_DIR");
        if (!string.IsNullOrEmpty(envDir) && Directory.Exists(envDir))
        {
            var match = SearchMoonharvestInDirectory(envDir);
            if (match.Executable != null) return match;
        }

        // 2. Daftar direktori kandidat dinamis
        var userHome = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var baseDir = AppContext.BaseDirectory;
        var curDir = Directory.GetCurrentDirectory();

        var searchDirs = new List<string>
        {
            baseDir,
            Path.Combine(baseDir, "moonharvest"),
            Path.Combine(baseDir, "Harvestmoon"),
            Path.Combine(baseDir, "..", "Harvestmoon"),
            curDir,
            "/home/fawwazfa/Program/Harvestmoon",
            Path.Combine(userHome, "Program", "Harvestmoon"),
            Path.Combine(userHome, "Program", "moonharvest"),
            Path.Combine(userHome, "Harvestmoon"),
            Path.Combine(userHome, "moonharvest"),
            Path.Combine(userHome, "Projects", "Teknofest", "PAKET_LENGKAP_TURKI_MOONHARVEST"),
            Path.Combine(userHome, "Desktop", "Moonharvest"),
            Path.Combine(userHome, "Downloads", "Moonharvest"),
            "/opt/moonharvest",
            "/opt/Harvestmoon"
        };

        foreach (var dir in searchDirs.Distinct())
        {
            if (Directory.Exists(dir))
            {
                var match = SearchMoonharvestInDirectory(dir);
                if (match.Executable != null) return match;
            }
        }

        return (null, null, "none");
    }

    private static (string? Directory, string? Executable, string Type) SearchMoonharvestInDirectory(string dir)
    {
        // Prioritas 1: Python detection script
        var py = Path.Combine(dir, "moonharvest_detect_stream.py");
        if (File.Exists(py)) return (dir, py, "python");

        // Prioritas 2: Shell script launcher
        var shs = new[]
        {
            Path.Combine(dir, "JALANKAN_DEMO.sh"),
            Path.Combine(dir, "FULL_TINGGAL_TIDUR.sh"),
            Path.Combine(dir, "KERJA_SENDIRI.sh"),
            Path.Combine(dir, "run_moonharvest.sh"),
            Path.Combine(dir, "run.sh")
        };
        foreach (var sh in shs)
        {
            if (File.Exists(sh)) return (dir, sh, "script");
        }

        // Prioritas 3: AppImage
        var anyAppImage = Directory.GetFiles(dir, "*moonharvest*.AppImage", SearchOption.TopDirectoryOnly).FirstOrDefault();
        if (anyAppImage != null) return (dir, anyAppImage, "appimage");

        // Prioritas 4: Binary
        var bins = new[]
        {
            Path.Combine(dir, "MoonharvestGCS"),
            Path.Combine(dir, "moonharvest"),
            Path.Combine(dir, "dist", "moonharvest")
        };
        foreach (var b in bins)
        {
            if (File.Exists(b)) return (dir, b, "binary");
        }

        // Prioritas 5: Windows batch / exe
        var winFiles = new[]
        {
            Path.Combine(dir, "JALANKAN_DEMO.bat"),
            Path.Combine(dir, "moonharvest.exe")
        };
        foreach (var w in winFiles)
        {
            if (File.Exists(w)) return (dir, w, w.EndsWith(".exe") ? "binary" : "script");
        }

        return (null, null, "none");
    }

    private static string GetTargetType(string filePath)
    {
        if (filePath.EndsWith(".py", StringComparison.OrdinalIgnoreCase)) return "python";
        if (filePath.EndsWith(".AppImage", StringComparison.OrdinalIgnoreCase)) return "appimage";
        if (filePath.EndsWith(".sh", StringComparison.OrdinalIgnoreCase)) return "script";
        if (filePath.EndsWith(".bat", StringComparison.OrdinalIgnoreCase) || filePath.EndsWith(".cmd", StringComparison.OrdinalIgnoreCase)) return "script";
        return "binary";
    }

    private static void EnsureExecutable(string filePath)
    {
        try
        {
            if (RuntimeInformation.IsOSPlatform(OSPlatform.Linux) || RuntimeInformation.IsOSPlatform(OSPlatform.OSX))
            {
                using var p = Process.Start("chmod", $"+x \"{filePath}\"");
                p?.WaitForExit(1000);
            }
        }
        catch { }
    }

    private static async Task<bool> IsPortOpenAsync(string host, int port)
    {
        try
        {
            using var client = new TcpClient();
            var connect = client.ConnectAsync(host, port);
            var delay = Task.Delay(350);
            var completed = await Task.WhenAny(connect, delay);
            return completed == connect && client.Connected;
        }
        catch { return false; }
    }

    private static async Task<bool> IsProcessRunningAsync(string pattern)
    {
        try
        {
            bool isWindows = RuntimeInformation.IsOSPlatform(OSPlatform.Windows);
            var psi = new ProcessStartInfo
            {
                RedirectStandardOutput = true,
                CreateNoWindow = true,
                UseShellExecute = false
            };

            if (isWindows)
            {
                psi.FileName = "cmd.exe";
                psi.Arguments = $"/c tasklist | findstr /i \"{pattern}\"";
            }
            else
            {
                psi.FileName = "/bin/bash";
                psi.Arguments = $"-c \"pgrep -f {pattern}\"";
            }

            using var p = Process.Start(psi);
            if (p == null) return false;
            string outStr = await p.StandardOutput.ReadToEndAsync();
            await p.WaitForExitAsync();
            return !string.IsNullOrWhiteSpace(outStr);
        }
        catch { return false; }
    }
}

