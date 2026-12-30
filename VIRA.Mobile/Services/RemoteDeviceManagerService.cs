using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;

namespace VIRA.Mobile.Services;

public class RemoteDeviceItem
{
    public string DeviceId { get; set; } = string.Empty;
    public string Alias { get; set; } = string.Empty;
    public string OS { get; set; } = string.Empty;
    public bool SupportsScreen { get; set; } = false;
    public bool SupportsShell { get; set; } = false;
    public bool SupportsInput { get; set; } = false;
    public DateTime LastSeen { get; set; } = DateTime.MinValue;
    public bool IsOnline { get; set; } = false;

    public RemoteDeviceItem() { }

    public RemoteDeviceItem(
        string deviceId,
        string alias,
        string os,
        bool supportsScreen,
        bool supportsShell,
        bool supportsInput,
        DateTime lastSeen,
        bool isOnline)
    {
        DeviceId = deviceId;
        Alias = alias;
        OS = os;
        SupportsScreen = supportsScreen;
        SupportsShell = supportsShell;
        SupportsInput = supportsInput;
        LastSeen = lastSeen;
        IsOnline = isOnline;
    }
}

public class RemoteDeviceManagerService
{
    private readonly HttpClient _httpClient;
    /// <summary>
    /// Konfigurasi bersama (diisi sekali dari SharedPreferences oleh HealthAndroidSetup.Init).
    /// Instance baru otomatis memakainya, sehingga jalur suara & tag AI tidak lagi jatuh ke token bawaan.
    /// </summary>
    public static string DefaultServerUrl { get; set; } = "http://103.142.21.178:5153";
    public static string DefaultOwnerToken { get; set; } = string.Empty;

    private string _serverBaseUrl = DefaultServerUrl;
    private string _ownerToken = DefaultOwnerToken;

    public RemoteDeviceManagerService(HttpClient? httpClient = null)
    {
        _httpClient = httpClient ?? new HttpClient();
        if (_httpClient.Timeout < TimeSpan.FromSeconds(40)) _httpClient.Timeout = TimeSpan.FromSeconds(40);
        _serverBaseUrl = (DefaultServerUrl ?? "").TrimEnd('/');
        _ownerToken = DefaultOwnerToken ?? string.Empty;
        ApplyAuthHeader();
    }

    public void Configure(string serverBaseUrl, string ownerToken)
    {
        _serverBaseUrl = serverBaseUrl.TrimEnd('/');
        _ownerToken = ownerToken;
        ApplyAuthHeader();
    }

    private void ApplyAuthHeader()
    {
        _httpClient.DefaultRequestHeaders.Remove("X-Owner-Token");
        if (!string.IsNullOrWhiteSpace(_ownerToken)) _httpClient.DefaultRequestHeaders.TryAddWithoutValidation("X-Owner-Token", _ownerToken);
    }

    public async Task<List<RemoteDeviceItem>> GetConnectedDevicesAsync()
    {
        try
        {
            #if __ANDROID__
            Android.Util.Log.Info("VIRA_Remote", $"[RemoteManager] Requesting devices from {_serverBaseUrl}/api/devices");
            #endif
            var res = await _httpClient.GetAsync($"{_serverBaseUrl}/api/devices");
            if (!res.IsSuccessStatusCode)
            {
                #if __ANDROID__
                Android.Util.Log.Warn("VIRA_Remote", $"[RemoteManager] Failed with status code: {res.StatusCode}");
                #endif
                return new List<RemoteDeviceItem>();
            }

            var json = await res.Content.ReadAsStringAsync();
            #if __ANDROID__
            Android.Util.Log.Info("VIRA_Remote", $"[RemoteManager] Received: {json}");
            #endif
            var options = new JsonSerializerOptions { PropertyNameCaseInsensitive = true };
            return JsonSerializer.Deserialize<List<RemoteDeviceItem>>(json, options) ?? new List<RemoteDeviceItem>();
        }
        catch (Exception ex)
        {
            #if __ANDROID__
            Android.Util.Log.Error("VIRA_Remote", $"[RemoteManager] GetConnectedDevicesAsync failed: {ex.Message} ({ex.GetType().Name})");
            #endif
            return new List<RemoteDeviceItem>();
        }
    }

    public async Task<bool> SendCommandAsync(string deviceId, string type, string payload)
    {
        try
        {
            var reqObj = new { Type = type, Payload = payload };
            var content = new StringContent(JsonSerializer.Serialize(reqObj), Encoding.UTF8, "application/json");
            var res = await _httpClient.PostAsync($"{_serverBaseUrl}/api/devices/{deviceId}/command", content);
            return res.IsSuccessStatusCode;
        }
        catch
        {
            return false;
        }
    }

    public class ShellExecResult
    {
        public bool Success { get; set; }
        public string Output { get; set; } = string.Empty;
        public string Error { get; set; } = string.Empty;
    }

    public async Task<ShellExecResult> ExecuteShellAsync(string deviceId, string command)
    {
        try
        {
            var reqObj = new { Type = "shell", Payload = command };
            var content = new StringContent(JsonSerializer.Serialize(reqObj), Encoding.UTF8, "application/json");
            
            // Allow up to 35s timeout here since server awaits 30s
            using var cts = new System.Threading.CancellationTokenSource(TimeSpan.FromSeconds(35));
            var res = await _httpClient.PostAsync($"{_serverBaseUrl}/api/devices/{deviceId}/shell-exec", content, cts.Token);
            
            if (res.IsSuccessStatusCode)
            {
                var json = await res.Content.ReadAsStringAsync();
                var options = new JsonSerializerOptions { PropertyNameCaseInsensitive = true };
                var result = JsonSerializer.Deserialize<ShellExecResult>(json, options);
                return result ?? new ShellExecResult { Success = false, Output = "Failed to parse response." };
            }
            return new ShellExecResult { Success = false, Output = $"HTTP Error: {res.StatusCode}" };
        }
        catch (TaskCanceledException)
        {
            return new ShellExecResult { Success = false, Output = "[TIMEOUT: Request timed out at 35s]" };
        }
        catch (Exception ex)
        {
            return new ShellExecResult { Success = false, Output = $"[ERROR: {ex.Message}]" };
        }
    }

    /// <param name="allowRetry">
    /// False untuk perintah yang TIDAK boleh terkirim dua kali (eagle_cmd, arm, takeoff, misi…).
    /// Timeout bukan berarti gagal: perintah bisa saja sudah dieksekusi, jadi jangan dikirim ulang.
    /// </param>
    public async Task<ShellExecResult> ExecuteDeviceCommandAsync(string deviceId, string type, string payload, bool allowRetry = true)
    {
        try
        {
            var reqObj = new { Type = type, Payload = payload };
            var content = new StringContent(JsonSerializer.Serialize(reqObj), Encoding.UTF8, "application/json");

            // 30s > timeout /exec server (25s) supaya jawaban asli device sempat diterima
            using var cts = new System.Threading.CancellationTokenSource(TimeSpan.FromSeconds(30));
            var res = await _httpClient.PostAsync($"{_serverBaseUrl}/api/devices/{deviceId}/exec", content, cts.Token);

            if (res.StatusCode == System.Net.HttpStatusCode.Unauthorized)
                return new ShellExecResult { Success = false, Output = "[GAGAL: server menolak token pemilik (401). Isi Owner Token di Pengaturan.]" };

            if (res.IsSuccessStatusCode)
            {
                var json = await res.Content.ReadAsStringAsync();
                var options = new JsonSerializerOptions { PropertyNameCaseInsensitive = true };
                var result = JsonSerializer.Deserialize<ShellExecResult>(json, options);
                if (result != null && !string.IsNullOrEmpty(result.Output))
                    return result;
                return new ShellExecResult { Success = false, Output = "[GAGAL: server tidak mengirim hasil dari perangkat]" };
            }

            if (!allowRetry)
                return new ShellExecResult { Success = false, Output = $"[GAGAL: server membalas {(int)res.StatusCode}. Perintah TIDAK dikirim ulang — periksa status wahana sebelum mencoba lagi.]" };

            bool ok = await SendCommandAsync(deviceId, type, payload);
            return new ShellExecResult { Success = ok, Output = ok ? $"Perintah '{type}' terkirim ke background agent." : "Gagal mengirim perintah." };
        }
        catch (Exception ex)
        {
            if (!allowRetry)
                return new ShellExecResult { Success = false, Output = $"[TIDAK PASTI: tidak ada jawaban dari perangkat ({ex.GetType().Name}). Perintah mungkin SUDAH dieksekusi — periksa status wahana, jangan ulangi membabi buta.]" };

            bool ok = await SendCommandAsync(deviceId, type, payload);
            return new ShellExecResult { Success = ok, Output = ok ? $"Perintah '{type}' terkirim ke background agent." : "Gagal mengirim perintah." };
        }
    }

    public async Task<string> LaunchRemoteEagleAsync(string? targetDeviceId = null)
    {
        var devices = await GetConnectedDevicesAsync();
        var online = devices.FindAll(d => d.IsOnline);
        if (online.Count == 0) return "Tidak ada device VIRA Lite yang online saat ini.";

        if (targetDeviceId != null && (targetDeviceId.Equals("all", StringComparison.OrdinalIgnoreCase) || targetDeviceId.Equals("semua", StringComparison.OrdinalIgnoreCase)))
        {
            var results = new List<string>();
            foreach (var dev in online)
            {
                var res = await ExecuteDeviceCommandAsync(dev.DeviceId, "eagle_start", "");
                results.Add($"• {dev.Alias}: {res.Output}");
            }
            return $"🦅 Menjalankan Eagle GCS di semua device online ({online.Count}):\n" + string.Join("\n", results);
        }

        var target = !string.IsNullOrEmpty(targetDeviceId)
            ? online.Find(d => d.DeviceId.Equals(targetDeviceId, StringComparison.OrdinalIgnoreCase) || d.Alias.Contains(targetDeviceId, StringComparison.OrdinalIgnoreCase))
            : online[0];

        if (target == null) return $"Device '{targetDeviceId}' tidak ditemukan di antara {online.Count} node online.";

        var execRes = await ExecuteDeviceCommandAsync(target.DeviceId, "eagle_start", "");
        return execRes.Output;
    }

    public async Task<string> StopRemoteEagleAsync(string? targetDeviceId = null)
    {
        var devices = await GetConnectedDevicesAsync();
        var online = devices.FindAll(d => d.IsOnline);
        if (online.Count == 0) return "Tidak ada device VIRA Lite yang online saat ini.";

        if (targetDeviceId != null && (targetDeviceId.Equals("all", StringComparison.OrdinalIgnoreCase) || targetDeviceId.Equals("semua", StringComparison.OrdinalIgnoreCase)))
        {
            var results = new List<string>();
            foreach (var dev in online)
            {
                var res = await ExecuteDeviceCommandAsync(dev.DeviceId, "eagle_stop", "");
                results.Add($"• {dev.Alias}: {res.Output}");
            }
            return $"🛑 Menghentikan Eagle GCS di semua device online:\n" + string.Join("\n", results);
        }

        var target = !string.IsNullOrEmpty(targetDeviceId)
            ? online.Find(d => d.DeviceId.Equals(targetDeviceId, StringComparison.OrdinalIgnoreCase) || d.Alias.Contains(targetDeviceId, StringComparison.OrdinalIgnoreCase))
            : online[0];

        if (target == null) return $"Device '{targetDeviceId}' tidak ditemukan.";

        var execRes = await ExecuteDeviceCommandAsync(target.DeviceId, "eagle_stop", "");
        return execRes.Output;
    }

    public async Task<string> GetRemoteEagleStatusAsync(string? targetDeviceId = null)
    {
        var devices = await GetConnectedDevicesAsync();
        var online = devices.FindAll(d => d.IsOnline);
        if (online.Count == 0) return "Tidak ada device VIRA Lite yang online saat ini.";

        if (targetDeviceId != null && (targetDeviceId.Equals("all", StringComparison.OrdinalIgnoreCase) || targetDeviceId.Equals("semua", StringComparison.OrdinalIgnoreCase)))
        {
            var results = new List<string>();
            foreach (var dev in online)
            {
                var res = await ExecuteDeviceCommandAsync(dev.DeviceId, "eagle_status", "");
                results.Add($"• {dev.Alias}: {res.Output}");
            }
            return $"🦅 Status Eagle GCS di semua node online:\n" + string.Join("\n", results);
        }

        var target = !string.IsNullOrEmpty(targetDeviceId)
            ? online.Find(d => d.DeviceId.Equals(targetDeviceId, StringComparison.OrdinalIgnoreCase) || d.Alias.Contains(targetDeviceId, StringComparison.OrdinalIgnoreCase))
            : online[0];

        if (target == null) return $"Device '{targetDeviceId}' tidak ditemukan.";

        var execRes = await ExecuteDeviceCommandAsync(target.DeviceId, "eagle_status", "");
        return execRes.Output;
    }

    public async Task<string> LaunchRemoteMoonharvestAsync(string? targetDeviceId = null)
    {
        var devices = await GetConnectedDevicesAsync();
        var online = devices.FindAll(d => d.IsOnline);
        if (online.Count == 0) return "Tidak ada device VIRA Lite yang online saat ini.";

        if (targetDeviceId != null && (targetDeviceId.Equals("all", StringComparison.OrdinalIgnoreCase) || targetDeviceId.Equals("semua", StringComparison.OrdinalIgnoreCase)))
        {
            var results = new List<string>();
            foreach (var dev in online)
            {
                var res = await ExecuteDeviceCommandAsync(dev.DeviceId, "moonharvest_start", "");
                results.Add($"• {dev.Alias}: {res.Output}");
            }
            return $"🌾 Menjalankan Moonharvest di semua device online ({online.Count}):\n" + string.Join("\n", results);
        }

        var target = !string.IsNullOrEmpty(targetDeviceId)
            ? online.Find(d => d.DeviceId.Equals(targetDeviceId, StringComparison.OrdinalIgnoreCase) || d.Alias.Contains(targetDeviceId, StringComparison.OrdinalIgnoreCase))
            : online[0];

        if (target == null) return $"Device '{targetDeviceId}' tidak ditemukan di antara {online.Count} node online.";

        var execRes = await ExecuteDeviceCommandAsync(target.DeviceId, "moonharvest_start", "");
        return execRes.Output;
    }

    public async Task<string> StopRemoteMoonharvestAsync(string? targetDeviceId = null)
    {
        var devices = await GetConnectedDevicesAsync();
        var online = devices.FindAll(d => d.IsOnline);
        if (online.Count == 0) return "Tidak ada device VIRA Lite yang online saat ini.";

        if (targetDeviceId != null && (targetDeviceId.Equals("all", StringComparison.OrdinalIgnoreCase) || targetDeviceId.Equals("semua", StringComparison.OrdinalIgnoreCase)))
        {
            var results = new List<string>();
            foreach (var dev in online)
            {
                var res = await ExecuteDeviceCommandAsync(dev.DeviceId, "moonharvest_stop", "");
                results.Add($"• {dev.Alias}: {res.Output}");
            }
            return $"🛑 Menghentikan Moonharvest di semua device online:\n" + string.Join("\n", results);
        }

        var target = !string.IsNullOrEmpty(targetDeviceId)
            ? online.Find(d => d.DeviceId.Equals(targetDeviceId, StringComparison.OrdinalIgnoreCase) || d.Alias.Contains(targetDeviceId, StringComparison.OrdinalIgnoreCase))
            : online[0];

        if (target == null) return $"Device '{targetDeviceId}' tidak ditemukan.";

        var execRes = await ExecuteDeviceCommandAsync(target.DeviceId, "moonharvest_stop", "");
        return execRes.Output;
    }

    public async Task<string> GetRemoteMoonharvestStatusAsync(string? targetDeviceId = null)
    {
        var devices = await GetConnectedDevicesAsync();
        var online = devices.FindAll(d => d.IsOnline);
        if (online.Count == 0) return "Tidak ada device VIRA Lite yang online saat ini.";

        if (targetDeviceId != null && (targetDeviceId.Equals("all", StringComparison.OrdinalIgnoreCase) || targetDeviceId.Equals("semua", StringComparison.OrdinalIgnoreCase)))
        {
            var results = new List<string>();
            foreach (var dev in online)
            {
                var res = await ExecuteDeviceCommandAsync(dev.DeviceId, "moonharvest_status", "");
                results.Add($"• {dev.Alias}: {res.Output}");
            }
            return $"🌾 Status Moonharvest di semua node online:\n" + string.Join("\n", results);
        }

        var target = !string.IsNullOrEmpty(targetDeviceId)
            ? online.Find(d => d.DeviceId.Equals(targetDeviceId, StringComparison.OrdinalIgnoreCase) || d.Alias.Contains(targetDeviceId, StringComparison.OrdinalIgnoreCase))
            : online[0];

        if (target == null) return $"Device '{targetDeviceId}' tidak ditemukan.";

        var execRes = await ExecuteDeviceCommandAsync(target.DeviceId, "moonharvest_status", "");
        return execRes.Output;
    }

    // ── Headless Remote File Manager Methods ───────────────────────────────────

    public async Task<RemoteFileListResult> GetRemoteDirectoryListingAsync(string? targetDeviceId = null, string? path = null)
    {
        try
        {
            var devices = await GetConnectedDevicesAsync();
            var online = devices.FindAll(d => d.IsOnline);
            if (online.Count == 0)
            {
                return new RemoteFileListResult
                {
                    Success = false,
                    Error = "Tidak ada perangkat VIRA Lite yang online."
                };
            }

            var target = !string.IsNullOrEmpty(targetDeviceId)
                ? online.Find(d => d.DeviceId.Equals(targetDeviceId, StringComparison.OrdinalIgnoreCase) || d.Alias.Contains(targetDeviceId, StringComparison.OrdinalIgnoreCase))
                : online[0];

            if (target == null)
            {
                return new RemoteFileListResult
                {
                    Success = false,
                    Error = $"Perangkat '{targetDeviceId}' tidak ditemukan di antara node online."
                };
            }

            // 1. Try dedicated fs_list command
            var cmdRes = await ExecuteDeviceCommandAsync(target.DeviceId, "fs_list", path ?? "");
            if (cmdRes.Success && !string.IsNullOrWhiteSpace(cmdRes.Output) && cmdRes.Output.TrimStart().StartsWith("{"))
            {
                var options = new JsonSerializerOptions { PropertyNameCaseInsensitive = true };
                var parsed = JsonSerializer.Deserialize<RemoteFileListResult>(cmdRes.Output, options);
                if (parsed != null && (parsed.Success || parsed.Items.Count > 0))
                {
                    if (string.IsNullOrWhiteSpace(parsed.OS))
                        parsed.OS = target.OS;
                    return parsed;
                }
            }

            // 2. Fallback: Parse via silent shell listing
            bool isWindows = target.OS.Contains("win", StringComparison.OrdinalIgnoreCase);
            var shellPath = string.IsNullOrWhiteSpace(path) ? (isWindows ? "C:\\" : "~") : path;
            var fallbackCmd = isWindows 
                ? $"dir /a /o:g \"{shellPath}\"" 
                : $"ls -la --time-style=+%Y-%m-%dT%H:%M:%S \"{shellPath}\" 2>/dev/null";
            var shellRes = await ExecuteShellAsync(target.DeviceId, fallbackCmd);
            if (shellRes.Success && !string.IsNullOrWhiteSpace(shellRes.Output))
            {
                var fallbackResult = new RemoteFileListResult
                {
                    Success = true,
                    CurrentPath = shellPath,
                    Separator = isWindows ? "\\" : "/",
                    OS = target.OS
                };

                if (isWindows)
                {
                    fallbackResult.ParentPath = shellPath.Contains('\\') && shellPath.LastIndexOf('\\') > 2
                        ? shellPath[..shellPath.LastIndexOf('\\')]
                        : "drives";

                    var lines = shellRes.Output.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
                    foreach (var line in lines)
                    {
                        var trimmed = line.Trim();
                        if (string.IsNullOrWhiteSpace(trimmed) || 
                            trimmed.StartsWith("Volume") || 
                            trimmed.StartsWith("Directory of") || 
                            trimmed.Contains("File(s)") || 
                            trimmed.Contains("Dir(s)"))
                            continue;

                        if (trimmed.Length > 36)
                        {
                            var datePart = trimmed[..10].Trim();
                            bool isDir = trimmed.Contains("<DIR>");
                            var name = trimmed[36..].Trim();
                            if (name == "." || name == "..") continue;

                            long size = 0;
                            if (!isDir)
                            {
                                var sizeStr = trimmed.Substring(20, 16).Replace(",", "").Replace(".", "").Trim();
                                long.TryParse(sizeStr, out size);
                            }

                            fallbackResult.Items.Add(new RemoteFileItem
                            {
                                Name = name,
                                Path = shellPath.TrimEnd('\\') + "\\" + name,
                                IsDirectory = isDir,
                                Size = size,
                                Modified = DateTime.TryParse(datePart, out var dt) ? dt : DateTime.Now,
                                Extension = isDir ? "" : System.IO.Path.GetExtension(name)
                            });
                        }
                    }
                }
                else
                {
                    fallbackResult.ParentPath = shellPath.Contains('/') && shellPath.LastIndexOf('/') > 0 
                        ? shellPath[..shellPath.LastIndexOf('/')] 
                        : "/";

                    var lines = shellRes.Output.Split('\n', StringSplitOptions.RemoveEmptyEntries);
                    foreach (var line in lines)
                    {
                        var trimmed = line.Trim();
                        if (trimmed.StartsWith("total") || string.IsNullOrWhiteSpace(trimmed)) continue;

                        var parts = trimmed.Split(' ', StringSplitOptions.RemoveEmptyEntries);
                        if (parts.Length >= 7 && (parts[0].StartsWith("d") || parts[0].StartsWith("-") || parts[0].StartsWith("l")))
                        {
                            bool isDir = parts[0].StartsWith("d");
                            long.TryParse(parts[4], out var size);
                            var name = string.Join(" ", parts.Skip(6));
                            if (name == "." || name == "..") continue;

                            fallbackResult.Items.Add(new RemoteFileItem
                            {
                                Name = name,
                                Path = shellPath.TrimEnd('/') + "/" + name,
                                IsDirectory = isDir,
                                Size = size,
                                Modified = DateTime.TryParse(parts[5], out var dt) ? dt : DateTime.Now,
                                Extension = isDir ? "" : System.IO.Path.GetExtension(name)
                            });
                        }
                    }
                }

                if (fallbackResult.Items.Count > 0)
                    return fallbackResult;
            }

            return new RemoteFileListResult
            {
                Success = false,
                Error = !string.IsNullOrWhiteSpace(cmdRes.Output) ? cmdRes.Output : "Gagal mengambil daftar berkas dari perangkat."
            };
        }
        catch (Exception ex)
        {
            return new RemoteFileListResult
            {
                Success = false,
                Error = $"Gagal membaca folder: {ex.Message}"
            };
        }
    }

    public async Task<RemoteFileReadResult> ReadRemoteFileAsync(string deviceId, string filePath)
    {
        try
        {
            var res = await ExecuteDeviceCommandAsync(deviceId, "fs_read", filePath);
            if (res.Success && !string.IsNullOrWhiteSpace(res.Output) && res.Output.TrimStart().StartsWith("{"))
            {
                var options = new JsonSerializerOptions { PropertyNameCaseInsensitive = true };
                var parsed = JsonSerializer.Deserialize<RemoteFileReadResult>(res.Output, options);
                if (parsed != null) return parsed;
            }

            // Fallback shell
            var devices = await GetConnectedDevicesAsync();
            var target = devices.FirstOrDefault(d => d.DeviceId == deviceId);
            bool isWin = target?.OS?.Contains("win", StringComparison.OrdinalIgnoreCase) == true;
            var fallbackCmd = isWin ? $"type \"{filePath}\"" : $"head -n 250 \"{filePath}\" 2>/dev/null";
            var shellRes = await ExecuteShellAsync(deviceId, fallbackCmd);
            return new RemoteFileReadResult
            {
                Success = shellRes.Success,
                Name = System.IO.Path.GetFileName(filePath),
                Path = filePath,
                Content = shellRes.Output,
                Error = shellRes.Success ? "" : shellRes.Output
            };
        }
        catch (Exception ex)
        {
            return new RemoteFileReadResult
            {
                Success = false,
                Path = filePath,
                Error = ex.Message
            };
        }
    }

    public async Task<bool> CreateRemoteDirectoryAsync(string deviceId, string folderPath)
    {
        try
        {
            var res = await ExecuteDeviceCommandAsync(deviceId, "fs_mkdir", folderPath);
            if (res.Success) return true;

            // Fallback shell
            var devices = await GetConnectedDevicesAsync();
            var target = devices.FirstOrDefault(d => d.DeviceId == deviceId);
            bool isWin = target?.OS?.Contains("win", StringComparison.OrdinalIgnoreCase) == true;
            var cmd = isWin ? $"mkdir \"{folderPath}\"" : $"mkdir -p \"{folderPath}\"";
            var shellRes = await ExecuteShellAsync(deviceId, cmd);
            return shellRes.Success;
        }
        catch { return false; }
    }

    public async Task<bool> DeleteRemoteItemAsync(string deviceId, string itemPath)
    {
        try
        {
            var res = await ExecuteDeviceCommandAsync(deviceId, "fs_delete", itemPath);
            if (res.Success) return true;

            // Fallback shell
            var devices = await GetConnectedDevicesAsync();
            var target = devices.FirstOrDefault(d => d.DeviceId == deviceId);
            bool isWin = target?.OS?.Contains("win", StringComparison.OrdinalIgnoreCase) == true;
            var cmd = isWin ? $"del /f /q \"{itemPath}\" || rmdir /s /q \"{itemPath}\"" : $"rm -rf \"{itemPath}\"";
            var shellRes = await ExecuteShellAsync(deviceId, cmd);
            return shellRes.Success;
        }
        catch { return false; }
    }

    public async Task<EagleTelemetryResult> GetEagleTelemetryAsync(string deviceId)
    {
        try
        {
            var res = await ExecuteDeviceCommandAsync(deviceId, "eagle_telemetry", "");
            if (res.Success && !string.IsNullOrWhiteSpace(res.Output) && res.Output.TrimStart().StartsWith("{"))
            {
                var options = new JsonSerializerOptions { PropertyNameCaseInsensitive = true };
                var parsed = JsonSerializer.Deserialize<EagleTelemetryResult>(res.Output, options);
                if (parsed != null)
                {
                    parsed.Success = true;
                    return parsed;
                }
            }

            return new EagleTelemetryResult
            {
                Success = false,
                Error = !string.IsNullOrWhiteSpace(res.Output) ? res.Output : "Gagal mengambil data telemetri Eagle."
            };
        }
        catch (Exception ex)
        {
            return new EagleTelemetryResult
            {
                Success = false,
                Error = ex.Message
            };
        }
    }

    /// <summary>
    /// Petakan nama/alias/DeviceId ke DeviceId perangkat ONLINE. Null bila tidak ketemu atau ambigu,
    /// sehingga perintah berbahaya tidak pernah dikirim ke group kosong lalu dilaporkan "terkirim".
    /// </summary>
    public async Task<(string? DeviceId, string Message)> ResolveOnlineDeviceAsync(string? nameOrId)
    {
        var online = (await GetConnectedDevicesAsync()).FindAll(d => d.IsOnline);
        if (online.Count == 0) return (null, "Tidak ada perangkat VIRA Lite yang online.");

        if (string.IsNullOrWhiteSpace(nameOrId) || nameOrId.Equals("all", StringComparison.OrdinalIgnoreCase) || nameOrId.Equals("semua", StringComparison.OrdinalIgnoreCase))
            return online.Count == 1
                ? (online[0].DeviceId, online[0].Alias ?? online[0].DeviceId)
                : (null, $"Ada {online.Count} perangkat online. Sebutkan nama perangkatnya.");

        var q = nameOrId.Trim();
        var exact = online.Find(d => d.DeviceId.Equals(q, StringComparison.OrdinalIgnoreCase)
                                  || (d.Alias ?? "").Equals(q, StringComparison.OrdinalIgnoreCase));
        if (exact != null) return (exact.DeviceId, exact.Alias ?? exact.DeviceId);

        var partial = online.FindAll(d => (d.Alias ?? "").Contains(q, StringComparison.OrdinalIgnoreCase)
                                       || d.DeviceId.Contains(q, StringComparison.OrdinalIgnoreCase));
        if (partial.Count == 1) return (partial[0].DeviceId, partial[0].Alias ?? partial[0].DeviceId);
        if (partial.Count > 1) return (null, $"Nama '{q}' cocok dengan {partial.Count} perangkat. Sebutkan lebih spesifik.");
        return (null, $"Perangkat '{q}' tidak ditemukan di antara {online.Count} node online.");
    }

    public async Task<string> SendEagleCommandAsync(string deviceId, string command)
    {
        try
        {
            // Perintah wahana tidak idempoten → jangan pernah dikirim ulang otomatis.
            var res = await ExecuteDeviceCommandAsync(deviceId, "eagle_cmd", command, allowRetry: false);
            if (res.Success && !string.IsNullOrWhiteSpace(res.Output)) return res.Output;
            if (!string.IsNullOrWhiteSpace(res.Output)) return res.Output;   // pesan [GAGAL:...] / [TIDAK PASTI:...]
            if (!string.IsNullOrWhiteSpace(res.Error)) return res.Error;
            return "[GAGAL: tidak ada konfirmasi dari wahana — status perintah tidak diketahui.]";
        }
        catch (Exception ex)
        {
            return $"Error: {ex.Message}";
        }
    }

    public async Task<string> GetWearableGatewayStatusAsync(string deviceId)
    {
        try
        {
            var res = await ExecuteDeviceCommandAsync(deviceId, "wearable_status", "");
            return res.Success && !string.IsNullOrWhiteSpace(res.Output) ? res.Output : "Gagal mengambil status Wearable Gateway.";
        }
        catch (Exception ex)
        {
            return $"Error: {ex.Message}";
        }
    }

    public async Task<string> SendWearableCommandAsync(string deviceId, string payload)
    {
        try
        {
            var res = await ExecuteDeviceCommandAsync(deviceId, "wearable_cmd", payload);
            return res.Success && !string.IsNullOrWhiteSpace(res.Output) ? res.Output : "Gagal mengirim aksi wearable.";
        }
        catch (Exception ex)
        {
            return $"Error: {ex.Message}";
        }
    }
}

public class RemoteFileItem
{
    public string Name { get; set; } = string.Empty;
    public string Path { get; set; } = string.Empty;
    public bool IsDirectory { get; set; }
    public long Size { get; set; }
    public DateTime Modified { get; set; } = DateTime.MinValue;
    public string Extension { get; set; } = string.Empty;
}

public class RemoteFileListResult
{
    public bool Success { get; set; } = true;
    public string CurrentPath { get; set; } = string.Empty;
    public string ParentPath { get; set; } = string.Empty;
    public string Separator { get; set; } = "/";
    public string OS { get; set; } = string.Empty;
    public string Error { get; set; } = string.Empty;
    public List<RemoteFileItem> Items { get; set; } = new();
}

public class RemoteFileReadResult
{
    public bool Success { get; set; }
    public string Name { get; set; } = string.Empty;
    public string Path { get; set; } = string.Empty;
    public long Size { get; set; }
    public string Content { get; set; } = string.Empty;
    public bool IsTruncated { get; set; }
    public string Error { get; set; } = string.Empty;
}

public class EagleTelemetryResult
{
    public bool Success { get; set; } = true;
    public bool IsConnected { get; set; }
    public bool Armed { get; set; }
    public string FlightMode { get; set; } = "STANDBY";
    public string VehicleType { get; set; } = "Fixed Wing / VTOL";
    public int BatteryPercent { get; set; } = -1;
    public float BatteryVoltage { get; set; }
    public float BatteryCurrent { get; set; }
    public float AltitudeRelative { get; set; }
    public float AltitudeMsl { get; set; }
    public float GroundSpeed { get; set; }
    public float AirSpeed { get; set; }
    public float ClimbRate { get; set; }
    public int ThrottlePercent { get; set; }
    public float Heading { get; set; }
    public float Roll { get; set; }
    public float Pitch { get; set; }
    public string GpsFixType { get; set; } = "No GPS";
    public int SatellitesVisible { get; set; }
    public float Hdop { get; set; }
    public double Latitude { get; set; }
    public double Longitude { get; set; }
    public int CurrentWaypoint { get; set; }
    public int SignalStrength { get; set; } = 100;
    public string LastStatusText { get; set; } = "Standby";
    public DateTime LastHeartbeatUtc { get; set; } = DateTime.MinValue;
    public DateTime LastUpdateUtc { get; set; } = DateTime.UtcNow;
    public string Error { get; set; } = string.Empty;
}
