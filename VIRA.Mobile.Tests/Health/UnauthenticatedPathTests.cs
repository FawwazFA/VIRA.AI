using VIRA.Lite.Services;
using Xunit;

namespace VIRA.Mobile.Tests.Health;

/// <summary>Regresi T4: jalur tanpa autentikasi (UDP wearable / micro-JSON) hanya boleh perintah aman.</summary>
public class UnauthenticatedPathTests
{
    [Theory]
    [InlineData("rtl")] [InlineData("land")] [InlineData("pause_mission")] [InlineData("hold")]
    [InlineData("telemetry")] [InlineData("status")] [InlineData("mode:LOITER")] [InlineData("set_mode:RTL")]
    [InlineData("MODE: poshold")]
    public void SafeCommands_Allowed(string cmd)
        => Assert.Null(DroneCommandPolicy.ValidateUnauthenticated(cmd));

    [Theory]
    [InlineData("arm")] [InlineData("disarm")] [InlineData("force_arm")] [InlineData("emergency_disarm")]
    [InlineData("takeoff")] [InlineData("takeoff:15")] [InlineData("start_mission")] [InlineData("mission_start")]
    [InlineData("continue_mission")] [InlineData("reboot")] [InlineData("reboot_fcu")]
    [InlineData("mode:AUTO")] [InlineData("set_mode:GUIDED")] [InlineData("mode:stabilize")]
    [InlineData("shell:rm -rf /")] [InlineData("")] [InlineData(null)]
    public void DangerousCommands_Rejected(string? cmd)
        => Assert.NotNull(DroneCommandPolicy.ValidateUnauthenticated(cmd));

    [Fact]
    public void TakeoffOutOfRange_RejectedByBasicValidation()
        => Assert.Contains("1–120", DroneCommandPolicy.Validate("takeoff:500"));
}
