using System;
using System.Collections.Generic;

namespace VIRA.Mobile.SharedModels;

/// <summary>
/// Konfigurasi Otomatisasi Login WiFi Captive Portal.
/// Mendukung custom kredensial, form field, SSID target, dan payload per user.
/// </summary>
public class WifiAutoLoginConfig
{
    public bool Enabled { get; set; } = true;
    public string TargetSsid { get; set; } = "OFFICE-WIFI";
    public string LoginUrl { get; set; } = "http://10.10.10.1/login";
    public string Username { get; set; } = "";
    public string Password { get; set; } = "";
    public string UsernameField { get; set; } = "username";
    public string PasswordField { get; set; } = "password";
    public string HttpMethod { get; set; } = "POST"; // POST / GET
    public Dictionary<string, string> ExtraParams { get; set; } = new();
    public DateTime? LastLoginAttempt { get; set; }
    public bool LastLoginSuccess { get; set; }
    public string LastStatusMessage { get; set; } = "Belum dijalankan";
}

/// <summary>
/// Konfigurasi Otomatisasi Presensi / Absen Kerja atau Kampus.
/// Mendukung custom NIP/NIM/username, password/token, jadwal, dan trigger WiFi.
/// </summary>
public class AutoAbsenConfig
{
    public bool Enabled { get; set; } = true;
    public string AttendanceUrl { get; set; } = "https://absen.kantor.id/api/checkin";
    public string UsernameOrId { get; set; } = ""; // NIP, NIM, atau Username
    public string PasswordOrToken { get; set; } = ""; // Sandi atau Bearer Token
    public string UsernameField { get; set; } = "username";
    public string PasswordField { get; set; } = "password";
    public string HttpMethod { get; set; } = "POST";
    public Dictionary<string, string> ExtraPayload { get; set; } = new()
    {
        { "action", "checkin" },
        { "device", "VIRA-Assistant" }
    };
    public string ScheduledCheckInTime { get; set; } = "08:00"; // Format "HH:mm"
    public string ScheduledCheckOutTime { get; set; } = "17:00"; // Format "HH:mm"
    public bool TriggerOnWifiConnected { get; set; } = true; // Auto-absen begitu konek WiFi kantor
    public string TargetOfficeWifiSsid { get; set; } = "OFFICE-WIFI";
    public DateTime? LastAbsenTimestamp { get; set; }
    public string LastAbsenType { get; set; } = ""; // "Masuk" / "Pulang"
    public bool LastAbsenSuccess { get; set; }
    public string LastStatusMessage { get; set; } = "Belum pernah absen";
}

/// <summary>
/// Profil Otomatisasi User (Mendukung custom akun & sandi per user).
/// </summary>
public class UserAutomationProfile
{
    public string ProfileId { get; set; } = "user_default";
    public string DisplayName { get; set; } = "Pengguna VIRA";
    public WifiAutoLoginConfig Wifi { get; set; } = new();
    public AutoAbsenConfig Attendance { get; set; } = new();
}

/// <summary>
/// Hasil eksekusi otomatisasi WiFi / Absen.
/// </summary>
public class AutomationExecutionResult
{
    public bool Success { get; set; }
    public string ActionType { get; set; } = ""; // "WifiLogin", "AbsenMasuk", "AbsenPulang"
    public string Message { get; set; } = "";
    public int StatusCode { get; set; }
    public DateTime Timestamp { get; set; } = DateTime.Now;
}
