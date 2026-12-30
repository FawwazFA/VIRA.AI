using VIRA.Lite.Services;
using VIRA.Server.Services;
using Xunit;

namespace VIRA.Mobile.Tests.Health;

public class DroneCommandPolicyTests
{
    [Theory]
    [InlineData("takeoff")] [InlineData("takeoff:15")] [InlineData("TAKEOFF:120")] [InlineData("takeoff:1")] [InlineData("takeoff:50.5")]
    [InlineData("arm")] [InlineData("rtl")] [InlineData("mode:LOITER")] [InlineData("start_mission")] [InlineData("telemetry")] [InlineData("sim")]
    public void Allows(string c) => Assert.Null(DroneCommandPolicy.Validate(c));

    [Theory]
    [InlineData("takeoff:121")] [InlineData("takeoff:500")] [InlineData("takeoff:0")] [InlineData("takeoff:-10")] [InlineData("takeoff:abc")]
    [InlineData("takeoff:")] [InlineData("takeoff:NaN")] [InlineData("takeoff:Infinity")] [InlineData("takeoff:1e9")]
    [InlineData("takeoffxyz")] [InlineData("takeoff 20")] [InlineData("")] [InlineData("   ")] [InlineData(null)]
    public void Rejects(string? c) => Assert.NotNull(DroneCommandPolicy.Validate(c));

    [Fact] public void Rejects_TooLong() => Assert.NotNull(DroneCommandPolicy.Validate(new string('a', 65)));
}

public class TokenPolicyTests
{
    [Fact] public void DefaultPlaceholder_Rejected_ByDefault()
    {
        Assert.False(TokenPolicy.Matches("VIRA-OWNER-CHANGE-ME", null, "VIRA-OWNER-CHANGE-ME", allowDefaults: false));
        Assert.False(TokenPolicy.Matches("VIRA-OWNER-CHANGE-ME", "VIRA-OWNER-CHANGE-ME", "x", allowDefaults: false));
    }
    [Fact] public void DefaultPlaceholder_Allowed_OnlyWhenExplicit()
        => Assert.True(TokenPolicy.Matches("VIRA-OWNER-CHANGE-ME", null, "VIRA-OWNER-CHANGE-ME", allowDefaults: true));
    [Fact] public void RealSecret_MatchesExactly()
    {
        Assert.True(TokenPolicy.Matches("s3cr3t-abc", "s3cr3t-abc", "d-CHANGE-ME", false));
        Assert.False(TokenPolicy.Matches("s3cr3t-abd", "s3cr3t-abc", "d-CHANGE-ME", false));
        Assert.False(TokenPolicy.Matches("S3CR3T-ABC", "s3cr3t-abc", "d-CHANGE-ME", false)); // case-sensitive
        Assert.False(TokenPolicy.Matches("s3cr3t", "s3cr3t-abc", "d-CHANGE-ME", false));
    }
    [Theory] [InlineData(null)] [InlineData("")] public void EmptyGiven_Rejected(string? g)
        => Assert.False(TokenPolicy.Matches(g, "real-secret", "d-CHANGE-ME", false));
}
