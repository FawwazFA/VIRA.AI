using Xunit;
using VIRA.Mobile.SharedServices;

namespace VIRA.Mobile.Tests.VoiceAppLauncher;

/// <summary>
/// Unit tests untuk PatternRegistry — verifikasi pencocokan pattern app launcher.
/// </summary>
public class PatternRegistryTests
{
    private readonly PatternRegistry _registry;

    public PatternRegistryTests()
    {
        var taskManager = new TaskManager();
        var weatherService = new WeatherApiService(new System.Net.Http.HttpClient());
        var newsService = new NewsApiService(new System.Net.Http.HttpClient());
        _registry = new PatternRegistry(taskManager, weatherService, newsService);
    }

    // Requirements: 1.1
    [Fact]
    public void FindMatch_BukaWhatsApp_ReturnsOpenWhatsappPattern()
    {
        var result = _registry.FindMatch("buka whatsapp");
        Assert.NotNull(result);
        Assert.Equal("open_whatsapp", result.Pattern.Id);
    }

    // Requirements: 1.1
    [Fact]
    public void FindMatch_BukaWa_ReturnsOpenWhatsappPattern()
    {
        var result = _registry.FindMatch("buka wa");
        Assert.NotNull(result);
        Assert.Equal("open_whatsapp", result.Pattern.Id);
    }

    // Requirements: 2.1
    [Fact]
    public void FindMatch_BukaIg_ReturnsOpenInstagramPattern()
    {
        var result = _registry.FindMatch("buka ig");
        Assert.NotNull(result);
        Assert.Equal("open_instagram", result.Pattern.Id);
    }

    // Requirements: 4.1
    [Fact]
    public void FindMatch_BukaKamera_ReturnsOpenCameraPattern()
    {
        var result = _registry.FindMatch("buka kamera");
        Assert.NotNull(result);
        Assert.Equal("open_camera", result.Pattern.Id);
    }

    // Requirements: 4.1
    [Fact]
    public void FindMatch_AmbilFoto_ReturnsOpenCameraPattern()
    {
        var result = _registry.FindMatch("ambil foto");
        Assert.NotNull(result);
        Assert.Equal("open_camera", result.Pattern.Id);
    }

    [Fact]
    public void FindMatch_BukaFirefox_ReturnsOpenFirefoxPattern()
    {
        var result = _registry.FindMatch("buka firefox");
        Assert.NotNull(result);
        Assert.Equal("open_firefox", result.Pattern.Id);
    }

    // Requirements: 1.4
    [Fact]
    public void FindMatch_EmptyInput_ReturnsNull()
    {
        Assert.Null(_registry.FindMatch(""));
        Assert.Null(_registry.FindMatch("   "));
    }

    // Requirements: 1.4
    [Fact]
    public void FindMatch_RandomText_DoesNotMatchAppLauncher()
    {
        var result1 = _registry.FindMatch("cuaca hari ini");
        var result2 = _registry.FindMatch("halo vira");

        Assert.True(result1 == null || !result1.Pattern.Id.Contains("open_"));
        Assert.True(result2 == null || !result2.Pattern.Id.Contains("open_"));
    }

    [Theory]
    [InlineData("buka eagle gcs", "eagle_gcs_start")]
    [InlineData("jalankan eagle", "eagle_gcs_start")]
    [InlineData("buka aplikasi eagle", "eagle_gcs_start")]
    [InlineData("matikan eagle gcs", "eagle_gcs_stop")]
    [InlineData("status eagle gcs", "eagle_gcs_status")]
    [InlineData("buka moonharvest", "moonharvest_start")]
    [InlineData("jalankan aplikasi moonharvest", "moonharvest_start")]
    [InlineData("hentikan moonharvest", "moonharvest_stop")]
    [InlineData("status moonharvest", "moonharvest_status")]
    public void FindMatch_DroneEcosystem_MatchesExpectedPattern(string input, string expectedPatternId)
    {
        var result = _registry.FindMatch(input);
        Assert.NotNull(result);
        Assert.Equal(expectedPatternId, result.Pattern.Id);
    }
}
