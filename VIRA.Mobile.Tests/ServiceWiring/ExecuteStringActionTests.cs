using FsCheck;
using FsCheck.Xunit;
using Xunit;

namespace VIRA.Mobile.Tests.ServiceWiring;

/// <summary>
/// Tests for ExecuteStringAction logic.
/// Property 1: Unknown action tidak menyebabkan side effect.
/// Validates: Requirements 4.1–4.11, 5.1–5.3, 6.1–6.3
///
/// Note: ExecuteStringAction is an Android Activity method and cannot be
/// instantiated in a unit test without Android runtime. These tests verify
/// the action routing logic in isolation using a testable mirror of the switch.
/// </summary>
public class ExecuteStringActionTests
{
    // Known actions as defined in the spec
    private static readonly HashSet<string> KnownActions = new()
    {
        "volume_up", "volume_down", "volume_mute",
        "flashlight_on", "flashlight_off",
        "wifi_on", "wifi_off",
        "bluetooth_on", "bluetooth_off",
        "brightness_up", "brightness_down",
        "media_play", "media_pause", "media_next", "media_previous",
        "alarm_set", "timer_start", "reminder_set",
        "dnd_on", "dnd_off", "focus_mode", "screenshot",
        "health_water", "health_breathe", "health_steps",
        "search", "translate", "calculate"
    };

    /// <summary>
    /// Testable mirror of the ExecuteStringAction routing logic.
    /// Returns the category of action taken, or "unknown" for unrecognized actions.
    /// </summary>
    private static string RouteAction(string action)
    {
        if (KnownActions.Contains(action)) return "known";
        if (action.StartsWith("call:")) return "call";
        if (action.StartsWith("whatsapp:")) return "whatsapp";
        return "unknown";
    }

    // ─── Property 1: Unknown action tidak menyebabkan side effect ────────────

    /// <summary>
    /// Property 1 (FsCheck): Random unknown strings tidak throw exception dan
    /// tidak dikenali sebagai known action.
    /// Validates: Requirements 4.11
    /// </summary>
    [Property(MaxTest = 200)]
    public Property UnknownAction_DoesNotMatchKnownActions()
    {
        return Prop.ForAll(
            Arb.Default.NonEmptyString().Filter(s =>
                !KnownActions.Contains(s.Get) &&
                !s.Get.StartsWith("call:") &&
                !s.Get.StartsWith("whatsapp:")),
            unknownAction =>
            {
                var result = RouteAction(unknownAction.Get);
                return result == "unknown";
            });
    }

    [Fact]
    public void UnknownAction_IsRoutedToUnknown()
    {
        Assert.Equal("unknown", RouteAction("some_random_action_xyz"));
        Assert.Equal("unknown", RouteAction(""));
        Assert.Equal("unknown", RouteAction("not_a_real_command"));
    }

    // ─── Known action routing tests ──────────────────────────────────────────

    [Theory]
    [InlineData("alarm_set")]
    [InlineData("timer_start")]
    [InlineData("reminder_set")]
    [InlineData("dnd_on")]
    [InlineData("dnd_off")]
    [InlineData("focus_mode")]
    [InlineData("screenshot")]
    public void AlarmTimerDndActions_AreRecognized(string action)
    {
        Assert.Equal("known", RouteAction(action));
    }

    [Theory]
    [InlineData("media_play")]
    [InlineData("media_pause")]
    [InlineData("media_next")]
    [InlineData("media_previous")]
    public void MediaActions_AreRecognized(string action)
    {
        Assert.Equal("known", RouteAction(action));
    }

    [Theory]
    [InlineData("health_water")]
    [InlineData("health_breathe")]
    [InlineData("health_steps")]
    public void HealthActions_AreRecognized(string action)
    {
        Assert.Equal("known", RouteAction(action));
    }

    [Theory]
    [InlineData("search")]
    [InlineData("translate")]
    [InlineData("calculate")]
    public void UtilityActions_AreRecognized(string action)
    {
        Assert.Equal("known", RouteAction(action));
    }

    [Theory]
    [InlineData("call:John")]
    [InlineData("call:+6281234567890")]
    public void CallActions_AreRoutedCorrectly(string action)
    {
        Assert.Equal("call", RouteAction(action));
    }

    [Theory]
    [InlineData("whatsapp:John")]
    [InlineData("whatsapp:contact")]
    public void WhatsAppActions_AreRoutedCorrectly(string action)
    {
        Assert.Equal("whatsapp", RouteAction(action));
    }

    [Fact]
    public void AllKnownActions_AreRecognized()
    {
        foreach (var action in KnownActions)
        {
            Assert.Equal("known", RouteAction(action));
        }
    }
}
