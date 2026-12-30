using VIRA.Mobile.SharedModels;
using VIRA.Mobile.SharedServices;
using Xunit;

namespace VIRA.Mobile.Tests.Health;

/// <summary>Regresi temuan review T2/T7/T8: alias perintah berbahaya & regex drone yang menangkap kalimat biasa.</summary>
[Collection("global-state")]
public class GateAliasRegressionTests
{
    // T2: gate harus berbasis daftar putih, jadi semua alias/varian spasi tetap minta konfirmasi.
    [Theory]
    [InlineData("emergency_disarm")] [InlineData("mission_start")] [InlineData("mission_continue")]
    [InlineData("reboot_fcu")] [InlineData("set_mode:AUTO")] [InlineData("mode: auto")]
    [InlineData("MODE:AUTO")] [InlineData("  arm  ")] [InlineData("set_mode:GUIDED")]
    [InlineData("perintah_tak_dikenal")] [InlineData("shell:rm")]
    public void UnknownOrAliasCommands_RequireConfirmation(string cmd)
        => Assert.True(DangerousCommandGate.RequiresConfirmation(cmd), cmd);

    [Theory]
    [InlineData("rtl")] [InlineData("return_to_launch")] [InlineData("land")] [InlineData("pause_mission")]
    [InlineData("telemetry")] [InlineData("status")] [InlineData("mode:LOITER")] [InlineData("mode: rtl")]
    [InlineData("set_mode:QLAND")] [InlineData("MODE:POSHOLD")]
    public void SafeCommands_DoNotRequireConfirmation(string cmd)
        => Assert.False(DangerousCommandGate.RequiresConfirmation(cmd), cmd);
}

[Collection("global-state")]
public class DroneRegexRegressionTests
{
    private static PatternRegistry Reg() => new(new TaskManager(), new WeatherApiService(new HttpClient()), new NewsApiService(new HttpClient()));

    // T7/T8: kalimat harian tidak boleh memicu perintah drone apa pun.
    [Theory]
    [InlineData("turunkan volume")] [InlineData("pause musik")] [InlineData("jeda lagu")]
    [InlineData("terbang ke bali minggu depan")] [InlineData("lanjutkan percakapan")]
    [InlineData("tahan dulu ya")] [InlineData("cek di rumah ada siapa")]
    [InlineData("mendarat di jakarta jam 5")] [InlineData("turunkan kecerahan layar")]
    public void EverydaySentences_DoNotTriggerDroneCommands(string input)
    {
        var m = Reg().FindMatch(input);
        Assert.True(m == null || !m.Pattern.Id.StartsWith("eagle_", StringComparison.Ordinal),
            $"“{input}” → {m?.Pattern.Id}");
    }

    // Perintah drone yang eksplisit tetap harus dikenali.
    [Theory]
    [InlineData("turunkan drone", "eagle_land")] [InlineData("daratkan wahana", "eagle_land")]
    [InlineData("pause misi", "eagle_pause_mission")] [InlineData("jeda drone", "eagle_pause_mission")]
    [InlineData("terbangkan drone 20 meter", "eagle_takeoff")] [InlineData("take off drone", "eagle_takeoff")]
    [InlineData("lanjutkan misi", "eagle_continue_mission")]
    [InlineData("ubah mode terbang drone ke auto", "eagle_set_flight_mode")]
    public void ExplicitDroneCommands_StillRecognized(string input, string id)
    {
        var m = Reg().FindMatch(input);
        Assert.NotNull(m);
        Assert.Equal(id, m!.Pattern.Id);
    }

    // Mode VIRA (harian/sehat/gcs) tidak boleh tertukar dengan flight mode autopilot.
    [Theory]
    [InlineData("masuk mode gcs", "vira_set_mode")] [InlineData("mode sehat", "vira_set_mode")]
    [InlineData("ganti mode drone ke rtl", "eagle_set_flight_mode")]
    [InlineData("set mode terbang ke loiter", "eagle_set_flight_mode")]
    public void ViraMode_VsFlightMode(string input, string id)
    {
        var m = Reg().FindMatch(input);
        Assert.NotNull(m);
        Assert.Equal(id, m!.Pattern.Id);
    }
}
