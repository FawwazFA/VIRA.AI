using VIRA.Mobile.SharedModels;
using VIRA.Mobile.SharedServices;
using Xunit;

namespace VIRA.Mobile.Tests.Health;

public class BleParserTests
{
    [Fact] public void HeartRate_8bit() => Assert.Equal(72, BleHealthParsers.ParseHeartRate(new byte[] { 0x00, 72 }));
    [Fact] public void HeartRate_16bit() => Assert.Equal(300, BleHealthParsers.ParseHeartRate(new byte[] { 0x01, 0x2C, 0x01 }));
    [Fact] public void HeartRate_ContactLost_IsNull() => Assert.Null(BleHealthParsers.ParseHeartRate(new byte[] { 0x04, 80 }));
    [Fact] public void HeartRate_ContactOk() => Assert.Equal(80, BleHealthParsers.ParseHeartRate(new byte[] { 0x06, 80 }));
    [Fact] public void HeartRate_Zero_IsNull() => Assert.Null(BleHealthParsers.ParseHeartRate(new byte[] { 0x00, 0 }));
    [Fact] public void HeartRate_Truncated_IsNull()
    {
        Assert.Null(BleHealthParsers.ParseHeartRate(null));
        Assert.Null(BleHealthParsers.ParseHeartRate(new byte[] { 0x00 }));
        Assert.Null(BleHealthParsers.ParseHeartRate(new byte[] { 0x01, 0x10 }));
    }
    [Fact] public void SFloat_98() => Assert.Equal(98.0, BleHealthParsers.ParseSFloat(98, 0x00));
    [Fact] public void SFloat_NaN_IsNull() => Assert.Null(BleHealthParsers.ParseSFloat(0xFF, 0x07));
    [Fact] public void SFloat_Negative_Exponent() => Assert.Equal(97.5, BleHealthParsers.ParseSFloat(0xCF, 0xF3)!.Value, 3); // mantissa 975, exp -1
    [Fact] public void Plx_Parses()
    {
        var (spo2, pr) = BleHealthParsers.ParsePlx(new byte[] { 0x00, 97, 0x00, 70, 0x00 });
        Assert.Equal(97, spo2); Assert.Equal(70, pr);
    }
    [Fact] public void Plx_Short_IsNull() => Assert.Equal((null, null), BleHealthParsers.ParsePlx(new byte[] { 0, 1 }));
    [Fact] public void Battery() { Assert.Equal(84, BleHealthParsers.ParseBattery(new byte[] { 84 })); Assert.Null(BleHealthParsers.ParseBattery(new byte[] { 200 })); Assert.Null(BleHealthParsers.ParseBattery(Array.Empty<byte>())); }
}

public class HealthServiceTests
{
    private static (HealthService svc, Func<DateTime> now, Action<TimeSpan> advance) Make(DateTime? start = null)
    {
        var t = start ?? new DateTime(2026, 12, 29, 20, 0, 0);
        var svc = new HealthService(() => t);
        return (svc, () => t, d => t += d);
    }

    // HealthService menerima clock via ctor; helper agar waktu bisa maju
    private sealed class Clock { public DateTime T; }
    private static (HealthService svc, Clock c) WithClock(DateTime? start = null)
    {
        var c = new Clock { T = start ?? new DateTime(2026, 12, 29, 20, 0, 0) };
        return (new HealthService(() => c.T), c);
    }

    [Fact] public void NoData_ShowsHelp_NotFakeNumbers()
    {
        var (s, _) = WithClock();
        Assert.Contains("Belum ada data", s.DailyReport());
        Assert.DoesNotContain("72 BPM", s.HeartRateReport());
        Assert.Contains("Belum ada data langkah", s.StepsReport());
        Assert.Contains("Belum ada data tidur", s.SleepReport());
    }

    [Fact] public void HeartRate_Report_ShowsLatest_AndClassifies()
    {
        var (s, _) = WithClock();
        s.RecordHeartRate(72);
        var r = s.HeartRateReport();
        Assert.Contains("72 BPM", r); Assert.Contains("normal", r); Assert.Contains("bukan diagnosis", r);
    }

    [Fact] public void HeartRate_Stale_IsFlagged()
    {
        var (s, c) = WithClock();
        s.RecordHeartRate(72);
        c.T += TimeSpan.FromMinutes(20);
        Assert.Contains("sudah lama", s.HeartRateReport());
    }

    [Theory] [InlineData(10)] [InlineData(300)] public void HeartRate_Implausible_Ignored(int bpm)
    {
        var (s, _) = WithClock(); s.RecordHeartRate(bpm);
        Assert.False(s.HasAnyData);
    }

    [Fact] public void Steps_Report_Percent_AndNoCrashOnZeroGoalMath()
    {
        var (s, _) = WithClock(); s.SetStepsToday(4000);
        var r = s.StepsReport();
        Assert.Contains("4.000", r.Replace(",", ".")); Assert.Contains("50%", r);
    }

    [Fact] public void Steps_UsesMaxOfDay_NotLast()
    {
        var (s, c) = WithClock();
        // Band mengirim angka kumulatif yang kadang turun saat sinkron ulang → ambil yang terbesar.
        s.SetStepsToday(6000, HealthSource.Band); c.T += TimeSpan.FromMinutes(1); s.SetStepsToday(5000, HealthSource.Band);
        Assert.Contains("75%", s.StepsReport());
    }

    [Fact] public void Steps_ManualEntry_OverridesBand()
    {
        var (s, c) = WithClock();
        s.SetStepsToday(6000, HealthSource.Band); c.T += TimeSpan.FromMinutes(1);
        s.SetStepsToday(4000); // koreksi manual pengguna menang walau lebih kecil
        Assert.Contains("50%", s.StepsReport());
    }

    [Fact] public void Sleep_Report()
    {
        var (s, _) = WithClock(); s.SetSleep(TimeSpan.FromHours(5.5));
        var r = s.SleepReport();
        Assert.Contains("5 jam 30 menit", r); Assert.Contains("Kurang", r);
    }

    [Fact] public void Alert_SustainedHighHr_FiresOnce_ThenCooldown()
    {
        var (s, c) = WithClock(); var alerts = new List<string>(); s.OnAlert += alerts.Add;
        for (int i = 0; i < 40; i++) { s.RecordHeartRate(150); c.T += TimeSpan.FromSeconds(10); }
        Assert.Single(alerts);
        Assert.Contains("tinggi", alerts[0]);
    }

    [Fact] public void Alert_BriefSpike_DoesNotFire()
    {
        var (s, c) = WithClock(); var alerts = new List<string>(); s.OnAlert += alerts.Add;
        for (int i = 0; i < 10; i++) { s.RecordHeartRate(150); c.T += TimeSpan.FromSeconds(10); }
        for (int i = 0; i < 40; i++) { s.RecordHeartRate(80); c.T += TimeSpan.FromSeconds(10); }
        Assert.Empty(alerts);
    }

    [Fact] public void Alert_LowSpO2_Fires()
    {
        var (s, _) = WithClock(); var alerts = new List<string>(); s.OnAlert += alerts.Add;
        s.RecordSpO2(88);
        Assert.Single(alerts); Assert.Contains("88%", alerts[0]);
    }

    [Fact] public void Alert_NormalSpO2_Silent()
    {
        var (s, _) = WithClock(); var alerts = new List<string>(); s.OnAlert += alerts.Add;
        s.RecordSpO2(97); Assert.Empty(alerts);
    }

    [Fact] public void Daily_Report_HasSections_AndTips()
    {
        var (s, c) = WithClock(new DateTime(2026, 12, 29, 16, 0, 0));
        for (int i = 0; i < 5; i++) { s.RecordHeartRate(70 + i); c.T += TimeSpan.FromSeconds(11); }
        s.SetStepsToday(1200); s.SetSleep(TimeSpan.FromHours(5));
        var r = s.DailyReport();
        Assert.Contains("Detak jantung", r); Assert.Contains("1.200", r.Replace(",", ".")); Assert.Contains("Saran", r);
    }

    [Fact] public void Weekly_Report_Aggregates()
    {
        var (s, c) = WithClock(new DateTime(2026, 12, 23, 20, 0, 0));
        for (int d = 0; d < 7; d++) { s.SetStepsToday(8000 + d * 1000); s.SetSleep(TimeSpan.FromHours(7)); c.T += TimeSpan.FromDays(1); }
        c.T -= TimeSpan.FromDays(1);
        var r = s.WeeklyReport();
        Assert.Contains("7 hari", r); Assert.Contains("target tercapai 7 hari", r); Assert.Contains("7,0 jam", r.Replace('.', ','));
    }

    [Fact] public void AiContext_OnlyForHealthQuestions_AndWithData()
    {
        var (s, _) = WithClock();
        Assert.Equal("", s.ContextFor("detak jantung saya berapa"));  // belum ada data
        s.RecordHeartRate(75);
        Assert.Contains("75 BPM", s.ContextFor("bagaimana detak jantung saya?"));
        Assert.Equal("", s.ContextFor("cuaca hari ini bagaimana"));   // bukan soal kesehatan → tidak bocor ke AI
        Assert.Equal("", s.ContextFor(null));
    }
}

public class HealthStoreTests
{
    [Fact] public void Persists_AndReloads()
    {
        var path = Path.Combine(Path.GetTempPath(), $"vira-health-{Guid.NewGuid():N}.json");
        try
        {
            var now = new DateTime(2026, 12, 29, 12, 0, 0);
            var a = new HealthDataStore(); a.UsePath(path);
            a.Add(new HealthSample { Time = now, Metric = HealthMetric.Steps, Value = 4321 }, now);
            a.Flush(now);
            var b = new HealthDataStore(); b.UsePath(path);
            Assert.Equal(4321, b.Latest(HealthMetric.Steps)!.Value);
        }
        finally { File.Delete(path); }
    }

    [Fact] public void CorruptFile_DoesNotCrash()
    {
        var path = Path.Combine(Path.GetTempPath(), $"vira-health-{Guid.NewGuid():N}.json");
        File.WriteAllText(path, "{{ not json");
        try { var s = new HealthDataStore(); s.UsePath(path); Assert.Null(s.Latest(HealthMetric.Steps)); }
        finally { File.Delete(path); }
    }

    [Fact] public void HeartRate_Throttled_To_OnePer10s_AndOldPruned()
    {
        var s = new HealthDataStore(); var t = new DateTime(2026, 12, 29, 12, 0, 0);
        for (int i = 0; i < 30; i++) s.Add(new HealthSample { Time = t.AddSeconds(i), Metric = HealthMetric.HeartRate, Value = 70 }, t.AddSeconds(i));
        Assert.Equal(3, s.Range(HealthMetric.HeartRate, t, t.AddMinutes(1)).Count);
        var later = t.AddDays(40);
        s.Add(new HealthSample { Time = later, Metric = HealthMetric.Steps, Value = 1 }, later);
        Assert.Empty(s.Range(HealthMetric.HeartRate, t, t.AddMinutes(1)));
    }
}

public class HealthPatternTests
{
    private static PatternRegistry Reg() => new(new TaskManager(), new WeatherApiService(new HttpClient()), new NewsApiService(new HttpClient()));

    [Theory]
    [InlineData("cek detak jantung saya", "health_heart_rate")]
    [InlineData("berapa langkah hari ini", "health_steps")]
    [InlineData("kualitas tidur saya", "health_sleep")]
    [InlineData("status smartband", "smartband_status")]
    [InlineData("laporan kesehatan", "health_report_daily")]
    [InlineData("laporan kesehatan mingguan", "health_report_weekly")]
    [InlineData("catat langkah 5000", "health_log_steps")]
    [InlineData("catat tidur 7 jam", "health_log_sleep")]
    [InlineData("hubungkan band", "health_connect_band")]
    public void Routes(string input, string id)
    {
        var m = Reg().FindMatch(input);
        Assert.NotNull(m); Assert.Equal(id, m!.Pattern.Id);
    }

    [Fact] public async Task LogSteps_Handler_StoresValue()
    {
        var m = Reg().FindMatch("catat langkah 5.200");
        var r = await m!.Pattern.Handler.HandleAsync(m.Match, new ConversationContext());
        Assert.Contains("5.200", r.Response.Replace(",", "."));
        Assert.Contains("5.200", HealthService.Instance.StepsReport().Replace(",", "."));
    }

    [Fact] public async Task LogSleep_Invalid_Rejected()
    {
        var m = Reg().FindMatch("catat tidur 30 jam");
        var r = await m!.Pattern.Handler.HandleAsync(m.Match, new ConversationContext());
        Assert.Contains("tidak valid", r.Response);
    }
}
