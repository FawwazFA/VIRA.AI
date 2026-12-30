using VIRA.Mobile.SharedModels;
using VIRA.Mobile.SharedServices;
using Xunit;

namespace VIRA.Mobile.Tests.Health;

[Collection("global-state")]
public class HonestDataTests
{
    private static PatternRegistry Reg() => new(new TaskManager(), new WeatherApiService(new HttpClient()), new NewsApiService(new HttpClient()));

    [Theory]
    [InlineData("bagaimana lalu lintas hari ini")]
    [InlineData("ceritakan lelucon")]
    public async Task NoDataHandlers_DeferToAi_NotFakeText(string input)
    {
        var m = Reg().FindMatch(input);
        Assert.NotNull(m);
        var r = await m!.Pattern.Handler.HandleAsync(m.Match, new ConversationContext());
        Assert.True(r.DeferToAi, $"{m.Pattern.Id} harus menyerahkan ke AI");
        Assert.Equal("", r.Response);
        Assert.False(r.Final);
    }

    [Fact] public async Task Weather_WithoutKey_DefersToAi_NeverMockNumbers()
    {
        WeatherApiService.DefaultKey = "";
        var m = Reg().FindMatch("cuaca hari ini");
        var r = await m!.Pattern.Handler.HandleAsync(m.Match, new ConversationContext());
        Assert.True(r.DeferToAi);
        Assert.DoesNotContain("28", r.Response);
    }

    [Fact] public async Task News_WithoutKey_DefersToAi()
    {
        NewsApiService.DefaultKey = "";
        var m = Reg().FindMatch("berita terbaru");
        var r = await m!.Pattern.Handler.HandleAsync(m.Match, new ConversationContext());
        Assert.True(r.DeferToAi);
    }

    [Theory]
    [InlineData("laporan kesehatan")] [InlineData("cek detak jantung")] [InlineData("status drone eagle")] [InlineData("kesiapan pilot")]
    [InlineData("masuk mode sehat")] [InlineData("konfirmasi")] [InlineData("batal")]
    public async Task RealResults_AreMarkedFinal(string input)
    {
        var m = Reg().FindMatch(input);
        Assert.NotNull(m);
        if (m!.Pattern.Id.StartsWith("eagle_gcs_status")) return; // butuh jaringan ke Lite; cukup diuji lewat kategori lain
        var r = await m.Pattern.Handler.HandleAsync(m.Match, new ConversationContext());
        Assert.True(r.Final, m.Pattern.Id);
    }

    [Fact] public void ConnectBand_NotFinal_BecauseNeedsUi()
    {
        var m = Reg().FindMatch("hubungkan band");
        var r = m!.Pattern.Handler.HandleAsync(m.Match, new ConversationContext()).Result;
        Assert.False(r.Final); Assert.Equal("health_connect_band", r.Action);
    }

    [Fact] public void Snapshot_UnknownWeather_IsNotInventedNumbers()
    {
        var snap = new UserContextSnapshot { WeatherKnown = false, TemperatureCelsius = 28, WeatherCondition = "" };
        Assert.Equal("tidak diketahui", snap.WeatherSummary);
        Assert.DoesNotContain("28", snap.WeatherSummary);
        snap.WeatherKnown = true; snap.WeatherCondition = "Hujan"; snap.TemperatureCelsius = 26;
        Assert.Equal("Hujan, 26°C", snap.WeatherSummary);
    }

    [Fact] public async Task Collector_WithoutWeatherKey_ReportsUnknown()
    {
        WeatherApiService.DefaultKey = "";
        var c = new UserContextCollector(new TaskManager(), new WeatherApiService(new HttpClient()));
        var snap = await c.CollectAsync();
        Assert.False(snap.WeatherKnown);
    }

    [Fact] public void AiPrompt_ForbidsInventingRealtimeData()
    {
        Assert.Contains("TIDAK punya akses data real-time", ViraModeService.Instance.PromptAddon());
        Assert.Contains("Jangan mengarang", ViraModeService.Instance.PromptAddon());
    }
}
