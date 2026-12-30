using System.Threading.Tasks;
using Xunit;
using VIRA.Mobile.SharedModels;
using VIRA.Mobile.SharedServices;

namespace VIRA.Mobile.Tests;

public class UserAutomationTests
{
    [Fact]
    public async Task CanSaveAndRetrieveUserWifiCredentials()
    {
        var service = new UserAutomationService();
        await service.ConfigureWifiAsync("test_user_wifi", "secure_pass_123", "KANTOR-WIFI", "http://login.kantor.id");

        var profile = await service.GetProfileAsync();
        Assert.Equal("test_user_wifi", profile.Wifi.Username);
        Assert.Equal("secure_pass_123", profile.Wifi.Password);
        Assert.Equal("KANTOR-WIFI", profile.Wifi.TargetSsid);
        Assert.Equal("http://login.kantor.id", profile.Wifi.LoginUrl);
    }

    [Fact]
    public async Task CanSaveAndRetrieveUserAttendanceCredentials()
    {
        var service = new UserAutomationService();
        await service.ConfigureAttendanceAsync("NIP19950101", "token_rahasia_absen", "https://absen.kantor.id/api/masuk");

        var profile = await service.GetProfileAsync();
        Assert.Equal("NIP19950101", profile.Attendance.UsernameOrId);
        Assert.Equal("token_rahasia_absen", profile.Attendance.PasswordOrToken);
        Assert.Equal("https://absen.kantor.id/api/masuk", profile.Attendance.AttendanceUrl);
    }

    [Fact]
    public void PatternRegistryMatchesWifiAndAbsenCommands()
    {
        var taskManager = new TaskManager();
        var weather = new WeatherApiService(new System.Net.Http.HttpClient());
        var news = new NewsApiService(new System.Net.Http.HttpClient());
        var registry = new PatternRegistry(taskManager, weather, news);

        // 1. Wifi Login
        var matchWifi = registry.FindMatch("login wifi");
        Assert.NotNull(matchWifi);
        Assert.Equal("wifi_auto_login", matchWifi.Pattern.Id);

        // 2. Set Akun Wifi
        var matchSetWifi = registry.FindMatch("setel akun wifi user fawwaz password rahasia123");
        Assert.NotNull(matchSetWifi);
        Assert.Equal("wifi_set_credentials", matchSetWifi.Pattern.Id);

        // 3. Absen Sekarang / Masuk
        var matchAbsenMasuk = registry.FindMatch("absen sekarang");
        Assert.NotNull(matchAbsenMasuk);
        Assert.Equal("absen_checkin", matchAbsenMasuk.Pattern.Id);

        // 4. Absen Pulang
        var matchAbsenPulang = registry.FindMatch("absen pulang");
        Assert.NotNull(matchAbsenPulang);
        Assert.Equal("absen_checkout", matchAbsenPulang.Pattern.Id);

        // 5. Set Akun Absen
        var matchSetAbsen = registry.FindMatch("setel akun absen user 19950101 password token99");
        Assert.NotNull(matchSetAbsen);
        Assert.Equal("absen_set_credentials", matchSetAbsen.Pattern.Id);

        // 6. Status Otomatisasi
        var matchStatus = registry.FindMatch("status absen");
        Assert.NotNull(matchStatus);
        Assert.Equal("automation_status_check", matchStatus.Pattern.Id);
    }
}
