using System;
using System.Collections.Generic;
using System.IO;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using VIRA.Mobile.SharedModels;

namespace VIRA.Mobile.SharedServices;

/// <summary>
/// Layanan Otomatisasi Terpadu VIRA:
/// 1. Auto-Login WiFi Captive Portal (Aruba, MikroTik, Cisco, dll).
/// 2. Auto-Absen / Presensi Karyawan & Mahasiswa (Portal Web, REST API).
/// 3. Kustomisasi akun, sandi, SSID, dan URL target per user.
/// </summary>
public class UserAutomationService
{
    private readonly HttpClient _httpClient;
    private readonly string _configFilePath;
    private UserAutomationProfile _currentProfile;
    private readonly object _lockObj = new();

    public UserAutomationService(HttpClient? httpClient = null)
    {
        _httpClient = httpClient ?? new HttpClient(new HttpClientHandler
        {
            AllowAutoRedirect = true,
            ServerCertificateCustomValidationCallback = (sender, cert, chain, sslPolicyErrors) => true
        })
        {
            Timeout = TimeSpan.FromSeconds(15)
        };

        var appData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        var viraFolder = Path.Combine(appData, "VIRA");
        if (!Directory.Exists(viraFolder))
        {
            Directory.CreateDirectory(viraFolder);
        }

        _configFilePath = Path.Combine(viraFolder, "automation_profiles.json");
        _currentProfile = LoadProfileInternal();
    }

    private UserAutomationProfile LoadProfileInternal()
    {
        lock (_lockObj)
        {
            try
            {
                if (File.Exists(_configFilePath))
                {
                    var json = File.ReadAllText(_configFilePath);
                    var profile = JsonSerializer.Deserialize<UserAutomationProfile>(json);
                    if (profile != null) return profile;
                }
            }
            catch
            {
                // Fallback jika file rusak
            }

            var defaultProfile = new UserAutomationProfile();
            SaveProfileInternal(defaultProfile);
            return defaultProfile;
        }
    }

    private void SaveProfileInternal(UserAutomationProfile profile)
    {
        lock (_lockObj)
        {
            try
            {
                var options = new JsonSerializerOptions { WriteIndented = true };
                var json = JsonSerializer.Serialize(profile, options);
                File.WriteAllText(_configFilePath, json);
                _currentProfile = profile;
            }
            catch (Exception ex)
            {
                Console.WriteLine($"[UserAutomationService] Gagal menyimpan profil: {ex.Message}");
            }
        }
    }

    public Task<UserAutomationProfile> GetProfileAsync()
    {
        return Task.FromResult(_currentProfile);
    }

    public Task SaveProfileAsync(UserAutomationProfile profile)
    {
        SaveProfileInternal(profile);
        return Task.CompletedTask;
    }

    /// <summary>
    /// Kustomisasi Akun dan Sandi WiFi
    /// </summary>
    public async Task<bool> ConfigureWifiAsync(string username, string password, string? ssid = null, string? loginUrl = null)
    {
        var profile = await GetProfileAsync();
        profile.Wifi.Username = username;
        profile.Wifi.Password = password;
        if (!string.IsNullOrWhiteSpace(ssid)) profile.Wifi.TargetSsid = ssid;
        if (!string.IsNullOrWhiteSpace(loginUrl)) profile.Wifi.LoginUrl = loginUrl;
        profile.Wifi.Enabled = true;

        await SaveProfileAsync(profile);
        return true;
    }

    /// <summary>
    /// Kustomisasi Akun dan Sandi/Token Presensi Absen
    /// </summary>
    public async Task<bool> ConfigureAttendanceAsync(string usernameOrId, string passwordOrToken, string? attendanceUrl = null)
    {
        var profile = await GetProfileAsync();
        profile.Attendance.UsernameOrId = usernameOrId;
        profile.Attendance.PasswordOrToken = passwordOrToken;
        if (!string.IsNullOrWhiteSpace(attendanceUrl)) profile.Attendance.AttendanceUrl = attendanceUrl;
        profile.Attendance.Enabled = true;

        await SaveProfileAsync(profile);
        return true;
    }

    /// <summary>
    /// Eksekusi Auto-Login WiFi Captive Portal
    /// </summary>
    public async Task<AutomationExecutionResult> LoginWifiAsync(string? specificSsid = null)
    {
        var profile = await GetProfileAsync();
        var wifi = profile.Wifi;

        if (string.IsNullOrWhiteSpace(wifi.Username) || string.IsNullOrWhiteSpace(wifi.Password))
        {
            return new AutomationExecutionResult
            {
                Success = false,
                ActionType = "WifiLogin",
                Message = "Akun atau password WiFi belum diatur. Silakan atur akun terlebih dahulu."
            };
        }

        if (string.IsNullOrWhiteSpace(wifi.LoginUrl))
        {
            return new AutomationExecutionResult
            {
                Success = false,
                ActionType = "WifiLogin",
                Message = "URL portal login WiFi belum ditentukan."
            };
        }

        try
        {
            wifi.LastLoginAttempt = DateTime.Now;

            // Siapkan payload form login
            var formFields = new Dictionary<string, string>
            {
                { wifi.UsernameField, wifi.Username },
                { wifi.PasswordField, wifi.Password }
            };

            foreach (var kvp in wifi.ExtraParams)
            {
                formFields[kvp.Key] = kvp.Value;
            }

            HttpResponseMessage response;
            if (wifi.HttpMethod.Equals("GET", StringComparison.OrdinalIgnoreCase))
            {
                var queryParams = new List<string>();
                foreach (var f in formFields)
                {
                    queryParams.Add($"{Uri.EscapeDataString(f.Key)}={Uri.EscapeDataString(f.Value)}");
                }
                var separator = wifi.LoginUrl.Contains("?") ? "&" : "?";
                var fullUrl = $"{wifi.LoginUrl}{separator}{string.Join("&", queryParams)}";
                response = await _httpClient.GetAsync(fullUrl);
            }
            else
            {
                var content = new FormUrlEncodedContent(formFields);
                response = await _httpClient.PostAsync(wifi.LoginUrl, content);
            }

            var isSuccess = response.IsSuccessStatusCode;
            var statusCode = (int)response.StatusCode;
            var responseBody = await response.Content.ReadAsStringAsync();

            // Beberapa captive portal mengembalikan 200 dengan tulisan sukses atau redirect
            wifi.LastLoginSuccess = isSuccess;
            wifi.LastStatusMessage = isSuccess 
                ? $"Login WiFi berhasil ({wifi.TargetSsid}) - Status {statusCode}" 
                : $"Login WiFi gagal ({wifi.TargetSsid}) - Status {statusCode}";

            await SaveProfileAsync(profile);

            return new AutomationExecutionResult
            {
                Success = isSuccess,
                ActionType = "WifiLogin",
                StatusCode = statusCode,
                Message = wifi.LastStatusMessage
            };
        }
        catch (Exception ex)
        {
            wifi.LastLoginSuccess = false;
            wifi.LastStatusMessage = $"Koneksi ke portal WiFi gagal: {ex.Message}";
            await SaveProfileAsync(profile);

            return new AutomationExecutionResult
            {
                Success = false,
                ActionType = "WifiLogin",
                Message = wifi.LastStatusMessage
            };
        }
    }

    /// <summary>
    /// Eksekusi Presensi / Absen Otomatis (Masuk / Pulang)
    /// </summary>
    public async Task<AutomationExecutionResult> CheckInAttendanceAsync(string type = "Masuk")
    {
        var profile = await GetProfileAsync();
        var att = profile.Attendance;

        if (string.IsNullOrWhiteSpace(att.UsernameOrId))
        {
            return new AutomationExecutionResult
            {
                Success = false,
                ActionType = $"Absen{type}",
                Message = "Akun/NIP/NIM absensi belum diatur. Silakan atur akun terlebih dahulu."
            };
        }

        if (string.IsNullOrWhiteSpace(att.AttendanceUrl))
        {
            return new AutomationExecutionResult
            {
                Success = false,
                ActionType = $"Absen{type}",
                Message = "URL portal absensi belum ditentukan."
            };
        }

        // Cek proteksi duplikasi absen pada hari yang sama
        if (att.LastAbsenTimestamp.HasValue &&
            att.LastAbsenTimestamp.Value.Date == DateTime.Today &&
            att.LastAbsenType.Equals(type, StringComparison.OrdinalIgnoreCase) &&
            att.LastAbsenSuccess)
        {
            return new AutomationExecutionResult
            {
                Success = true,
                ActionType = $"Absen{type}",
                Message = $"Anda sudah melakukan Absen {type} hari ini pada pukul {att.LastAbsenTimestamp.Value:HH:mm} WIB."
            };
        }

        try
        {
            att.LastAbsenTimestamp = DateTime.Now;
            att.LastAbsenType = type;

            var payload = new Dictionary<string, string>
            {
                { att.UsernameField, att.UsernameOrId },
                { att.PasswordField, att.PasswordOrToken },
                { "type", type.ToLowerInvariant() },
                { "timestamp", DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") }
            };

            foreach (var kvp in att.ExtraPayload)
            {
                payload[kvp.Key] = kvp.Value;
            }

            var jsonContent = new StringContent(
                JsonSerializer.Serialize(payload),
                Encoding.UTF8,
                "application/json"
            );

            // Kirim request ke portal absensi
            var response = await _httpClient.PostAsync(att.AttendanceUrl, jsonContent);
            var isSuccess = response.IsSuccessStatusCode;
            var statusCode = (int)response.StatusCode;

            att.LastAbsenSuccess = isSuccess;
            att.LastStatusMessage = isSuccess
                ? $"Absen {type} berhasil dicatat untuk {att.UsernameOrId} pada pukul {DateTime.Now:HH:mm} WIB."
                : $"Gagal mencatat Absen {type}. Server merespons kode {statusCode}.";

            await SaveProfileAsync(profile);

            return new AutomationExecutionResult
            {
                Success = isSuccess,
                ActionType = $"Absen{type}",
                StatusCode = statusCode,
                Message = att.LastStatusMessage
            };
        }
        catch (Exception ex)
        {
            att.LastAbsenSuccess = false;
            att.LastStatusMessage = $"Koneksi ke portal absen gagal: {ex.Message}";
            await SaveProfileAsync(profile);

            return new AutomationExecutionResult
            {
                Success = false,
                ActionType = $"Absen{type}",
                Message = att.LastStatusMessage
            };
        }
    }

    /// <summary>
    /// Eksekusi Otomatis Berantai saat Terhubung ke WiFi Kantor
    /// </summary>
    public async Task<List<AutomationExecutionResult>> TriggerWifiConnectedRoutineAsync(string connectedSsid)
    {
        var results = new List<AutomationExecutionResult>();
        var profile = await GetProfileAsync();

        // 1. Auto Login WiFi
        if (profile.Wifi.Enabled && 
            (string.IsNullOrWhiteSpace(profile.Wifi.TargetSsid) || 
             connectedSsid.Contains(profile.Wifi.TargetSsid, StringComparison.OrdinalIgnoreCase)))
        {
            var wifiResult = await LoginWifiAsync(connectedSsid);
            results.Add(wifiResult);
        }

        // 2. Auto Absen (jika terhubung WiFi kantor dan fitur aktif)
        if (profile.Attendance.Enabled && profile.Attendance.TriggerOnWifiConnected)
        {
            var targetOfficeSsid = profile.Attendance.TargetOfficeWifiSsid;
            if (string.IsNullOrWhiteSpace(targetOfficeSsid) || 
                connectedSsid.Contains(targetOfficeSsid, StringComparison.OrdinalIgnoreCase))
            {
                var absenResult = await CheckInAttendanceAsync("Masuk");
                results.Add(absenResult);
            }
        }

        return results;
    }

    /// <summary>
    /// Ringkasan Status untuk Suara VIRA
    /// </summary>
    public async Task<string> GetStatusSummaryAsync()
    {
        var profile = await GetProfileAsync();
        var sb = new StringBuilder();

        sb.AppendLine("📋 Status Otomatisasi VIRA:");
        sb.AppendLine($"• WiFi Target: {(string.IsNullOrEmpty(profile.Wifi.TargetSsid) ? "Semua" : profile.Wifi.TargetSsid)}");
        sb.AppendLine($"  Akun: {(string.IsNullOrEmpty(profile.Wifi.Username) ? "Belum diatur" : profile.Wifi.Username)}");
        sb.AppendLine($"  Status Terakhir: {profile.Wifi.LastStatusMessage}");

        sb.AppendLine($"• Presensi Absen: {(profile.Attendance.Enabled ? "Aktif" : "Nonaktif")}");
        sb.AppendLine($"  Akun/NIP: {(string.IsNullOrEmpty(profile.Attendance.UsernameOrId) ? "Belum diatur" : profile.Attendance.UsernameOrId)}");
        sb.AppendLine($"  Status Terakhir: {profile.Attendance.LastStatusMessage}");

        return sb.ToString().TrimEnd();
    }
}
