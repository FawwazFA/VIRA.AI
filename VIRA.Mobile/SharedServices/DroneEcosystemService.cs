using System;
using System.Diagnostics;
using System.IO;
using System.Net.Sockets;
using System.Text.Json;
using System.Threading.Tasks;

namespace VIRA.Mobile.SharedServices;

public record EagleGcsStatus(
    bool IsRunning,
    int? ProcessId,
    bool WebPortOpen,
    bool WsPortOpen,
    string WebUrl,
    string Message
);

public record MoonharvestStatus(
    bool IsRunning,
    int? ProcessId,
    string LastSummary,
    double? FieldHealthIndex,
    string Message
);

/// <summary>
/// Service penghubung VIRA dengan Eagle GCS (UAV Drone Ground Control Station) 
/// dan Moonharvest (AI Computer Vision Drone Pertanian).
/// Memberikan kontrol penuh: Start, Stop, Monitoring, dan Telemetri.
/// </summary>
public class DroneEcosystemService
{
    private static Process? _eagleProcess;
    private static Process? _moonharvestProcess;
    private static string _lastMoonharvestSummary = "Belum ada deteksi.";
    private static double? _lastFhi = null;

    private const string EAGLE_PATH = "/home/fawwazfa/Program/Multi-code";
    private const string MOONHARVEST_PATH = "/home/fawwazfa/Program/Harvestmoon";

    // ──────────────────────────────────────────────────────────────────────────
    // EAGLE GCS CONTROLLER
    // ──────────────────────────────────────────────────────────────────────────

    public async Task<EagleGcsStatus> GetEagleStatusAsync(int webPort = 5000, int wsPort = 9000)
    {
        bool isProcActive = _eagleProcess != null && !_eagleProcess.HasExited;
        bool webOpen = await CheckPortOpenAsync("127.0.0.1", webPort);
        bool wsOpen = await CheckPortOpenAsync("127.0.0.1", wsPort);
        bool running = isProcActive || webOpen;

        string msg = running
            ? "Eagle GCS aktif."
            : "Eagle GCS offline.";

        return new EagleGcsStatus(
            IsRunning: running,
            ProcessId: isProcActive ? _eagleProcess?.Id : null,
            WebPortOpen: webOpen,
            WsPortOpen: wsOpen,
            WebUrl: $"http://localhost:{webPort}",
            Message: msg
        );
    }

    public async Task<EagleGcsStatus> StartEagleGcsAsync(int webPort = 5000, int wsPort = 9000)
    {
        var status = await GetEagleStatusAsync(webPort, wsPort);
        if (status.IsRunning)
        {
            return status;
        }

        try
        {
            var serverScript = Path.Combine(EAGLE_PATH, "eagle_web_server.py");
            if (!File.Exists(serverScript))
            {
                return new EagleGcsStatus(false, null, false, false, "", $"File {serverScript} tidak ditemukan.");
            }

            var psi = new ProcessStartInfo
            {
                FileName = "python3",
                Arguments = $"\"{serverScript}\" --web-port {webPort} --ws-port {wsPort}",
                WorkingDirectory = EAGLE_PATH,
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true
            };

            _eagleProcess = Process.Start(psi);
            await Task.Delay(1500); // beri jeda untuk inisialisasi socket

            return await GetEagleStatusAsync(webPort, wsPort);
        }
        catch (Exception ex)
        {
            return new EagleGcsStatus(false, null, false, false, "", $"Gagal menjalankan Eagle GCS: {ex.Message}");
        }
    }

    public async Task<bool> StopEagleGcsAsync()
    {
        try
        {
            if (_eagleProcess != null && !_eagleProcess.HasExited)
            {
                _eagleProcess.Kill(entireProcessTree: true);
                _eagleProcess = null;
            }

            // Kill proses python yang mengikat port eagle jika masih tersisa
            var psi = new ProcessStartInfo
            {
                FileName = "/bin/bash",
                Arguments = "-c \"pkill -f eagle_web_server.py || true\"",
                CreateNoWindow = true,
                UseShellExecute = false
            };
            using var p = Process.Start(psi);
            if (p != null) await p.WaitForExitAsync();

            return true;
        }
        catch
        {
            return false;
        }
    }

    // ──────────────────────────────────────────────────────────────────────────
    // MOONHARVEST CONTROLLER
    // ──────────────────────────────────────────────────────────────────────────

    public async Task<MoonharvestStatus> GetMoonharvestStatusAsync()
    {
        bool isProcActive = _moonharvestProcess != null && !_moonharvestProcess.HasExited;
        
        // Cek juga lewat process list jika berjalan mandiri
        if (!isProcActive)
        {
            isProcActive = await CheckProcessRunningAsync("moonharvest");
        }

        string msg = isProcActive
            ? "Moonharvest aktif."
            : "Moonharvest offline.";

        return new MoonharvestStatus(
            IsRunning: isProcActive,
            ProcessId: isProcActive && _moonharvestProcess != null ? _moonharvestProcess.Id : null,
            LastSummary: _lastMoonharvestSummary,
            FieldHealthIndex: _lastFhi,
            Message: msg
        );
    }

    public async Task<MoonharvestStatus> StartMoonharvestDemoAsync()
    {
        var status = await GetMoonharvestStatusAsync();
        if (status.IsRunning)
        {
            return status;
        }

        try
        {
            var demoScript = Path.Combine(MOONHARVEST_PATH, "JALANKAN_DEMO.sh");
            var streamScript = Path.Combine(MOONHARVEST_PATH, "moonharvest_detect_stream.py");

            string scriptToRun = File.Exists(demoScript) ? demoScript : streamScript;
            if (!File.Exists(scriptToRun))
            {
                return new MoonharvestStatus(false, null, "File script tidak ditemukan", null, "Script Moonharvest tidak ditemukan.");
            }

            var psi = new ProcessStartInfo
            {
                FileName = "/bin/bash",
                Arguments = $"\"{scriptToRun}\"",
                WorkingDirectory = MOONHARVEST_PATH,
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true
            };

            _moonharvestProcess = new Process { StartInfo = psi };
            _moonharvestProcess.OutputDataReceived += (s, e) =>
            {
                if (string.IsNullOrEmpty(e.Data)) return;
                try
                {
                    if (e.Data.StartsWith("{") && e.Data.Contains("\"detection\""))
                    {
                        using var doc = JsonDocument.Parse(e.Data);
                        if (doc.RootElement.TryGetProperty("data", out var dataEl))
                        {
                            if (dataEl.TryGetProperty("summary", out var sumEl))
                                _lastMoonharvestSummary = sumEl.GetString() ?? _lastMoonharvestSummary;
                            if (dataEl.TryGetProperty("fhi", out var fhiEl))
                                _lastFhi = fhiEl.GetDouble();
                        }
                    }
                }
                catch { }
            };

            _moonharvestProcess.Start();
            _moonharvestProcess.BeginOutputReadLine();
            await Task.Delay(1000);

            return await GetMoonharvestStatusAsync();
        }
        catch (Exception ex)
        {
            return new MoonharvestStatus(false, null, "Error starting", null, $"Gagal menjalankan Moonharvest: {ex.Message}");
        }
    }

    public async Task<bool> StopMoonharvestAsync()
    {
        try
        {
            if (_moonharvestProcess != null && !_moonharvestProcess.HasExited)
            {
                _moonharvestProcess.Kill(entireProcessTree: true);
                _moonharvestProcess = null;
            }

            var psi = new ProcessStartInfo
            {
                FileName = "/bin/bash",
                Arguments = "-c \"pkill -f moonharvest || pkill -f HarvestmoonGCS || true\"",
                CreateNoWindow = true,
                UseShellExecute = false
            };
            using var p = Process.Start(psi);
            if (p != null) await p.WaitForExitAsync();

            return true;
        }
        catch
        {
            return false;
        }
    }

    // ──────────────────────────────────────────────────────────────────────────
    // HELPERS
    // ──────────────────────────────────────────────────────────────────────────

    private static async Task<bool> CheckPortOpenAsync(string host, int port)
    {
        try
        {
            using var client = new TcpClient();
            var connectTask = client.ConnectAsync(host, port);
            var delayTask = Task.Delay(400);
            var completed = await Task.WhenAny(connectTask, delayTask);
            return completed == connectTask && client.Connected;
        }
        catch
        {
            return false;
        }
    }

    private static async Task<bool> CheckProcessRunningAsync(string pattern)
    {
        try
        {
            var psi = new ProcessStartInfo
            {
                FileName = "/bin/bash",
                Arguments = $"-c \"pgrep -f {pattern}\"",
                RedirectStandardOutput = true,
                CreateNoWindow = true,
                UseShellExecute = false
            };
            using var p = Process.Start(psi);
            if (p == null) return false;
            string outText = await p.StandardOutput.ReadToEndAsync();
            await p.WaitForExitAsync();
            return !string.IsNullOrWhiteSpace(outText);
        }
        catch
        {
            return false;
        }
    }
}
