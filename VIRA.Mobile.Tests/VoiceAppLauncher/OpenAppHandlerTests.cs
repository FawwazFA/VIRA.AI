using System.Text.RegularExpressions;
using Xunit;
using VIRA.Mobile.SharedModels;
using VIRA.Mobile.SharedServices.Handlers;

namespace VIRA.Mobile.Tests.VoiceAppLauncher;

/// <summary>
/// Unit tests untuk OpenAppHandler dan OpenAppAction data invariants.
/// </summary>
public class OpenAppHandlerTests
{
    private static Match GetDummyMatch() => Regex.Match("buka whatsapp", "buka whatsapp");
    private static ConversationContext GetContext() => new ConversationContext();

    // Requirements: 1.2, 7.1
    [Fact]
    public async Task HandleAsync_WhatsApp_ReturnsCorrectResponseAndTarget()
    {
        var handler = new OpenAppHandler(OpenAppHandler.AppTarget.WhatsApp);
        var result = await handler.HandleAsync(GetDummyMatch(), GetContext());

        Assert.Equal("Oke, membuka WhatsApp...", result.Response);
        Assert.Equal(OpenAppHandler.AppTarget.WhatsApp, ((OpenAppAction)result.Action!).Target);
    }

    // Requirements: 2.2, 7.2
    [Fact]
    public async Task HandleAsync_Instagram_ReturnsCorrectResponseAndTarget()
    {
        var handler = new OpenAppHandler(OpenAppHandler.AppTarget.Instagram);
        var result = await handler.HandleAsync(GetDummyMatch(), GetContext());

        Assert.Equal("Oke, membuka Instagram...", result.Response);
        Assert.Equal(OpenAppHandler.AppTarget.Instagram, ((OpenAppAction)result.Action!).Target);
    }

    // Requirements: 3.2, 7.3
    [Fact]
    public async Task HandleAsync_Chrome_ReturnsCorrectResponseAndTarget()
    {
        var handler = new OpenAppHandler(OpenAppHandler.AppTarget.Chrome);
        var result = await handler.HandleAsync(GetDummyMatch(), GetContext());

        Assert.Equal("Oke, membuka Chrome...", result.Response);
        Assert.Equal(OpenAppHandler.AppTarget.Chrome, ((OpenAppAction)result.Action!).Target);
    }

    [Fact]
    public async Task HandleAsync_Firefox_ReturnsCorrectResponseAndTarget()
    {
        var handler = new OpenAppHandler(OpenAppHandler.AppTarget.Firefox);
        var result = await handler.HandleAsync(GetDummyMatch(), GetContext());

        Assert.Equal("Oke, membuka Firefox...", result.Response);
        Assert.Equal(OpenAppHandler.AppTarget.Firefox, ((OpenAppAction)result.Action!).Target);
    }

    // Requirements: 4.2, 7.4
    [Fact]
    public async Task HandleAsync_Camera_ReturnsCorrectResponseAndTarget()
    {
        var handler = new OpenAppHandler(OpenAppHandler.AppTarget.Camera);
        var result = await handler.HandleAsync(GetDummyMatch(), GetContext());

        Assert.Equal("Oke, membuka Kamera...", result.Response);
        Assert.Equal(OpenAppHandler.AppTarget.Camera, ((OpenAppAction)result.Action!).Target);
    }

    // Requirements: 7.5
    [Fact]
    public async Task HandleAsync_AllTargets_ConfidenceIsOneAndSpeakIsTrue()
    {
        foreach (OpenAppHandler.AppTarget target in Enum.GetValues<OpenAppHandler.AppTarget>())
        {
            var handler = new OpenAppHandler(target);
            var result = await handler.HandleAsync(GetDummyMatch(), GetContext());

            Assert.Equal(1.0f, result.Confidence);
            Assert.True(result.Speak);
        }
    }

    // Requirements: 1.3
    [Fact]
    public void OpenAppAction_WhatsApp_HasCorrectPackageAndFallback()
    {
        var action = new OpenAppAction { Target = OpenAppHandler.AppTarget.WhatsApp };

        Assert.Equal("com.whatsapp", action.Package);
        Assert.Equal("https://wa.me", action.FallbackUrl);
        Assert.Equal("WhatsApp", action.Label);
    }

    // Requirements: 2.3
    [Fact]
    public void OpenAppAction_Instagram_HasCorrectPackageAndFallback()
    {
        var action = new OpenAppAction { Target = OpenAppHandler.AppTarget.Instagram };

        Assert.Equal("com.instagram.android", action.Package);
        Assert.Equal("https://instagram.com", action.FallbackUrl);
        Assert.Equal("Instagram", action.Label);
    }

    // Requirements: 3.3
    [Fact]
    public void OpenAppAction_Chrome_HasCorrectPackageAndFallback()
    {
        var action = new OpenAppAction { Target = OpenAppHandler.AppTarget.Chrome };

        Assert.Equal("com.android.chrome", action.Package);
        Assert.Equal("https://google.com", action.FallbackUrl);
        Assert.Equal("Chrome", action.Label);
    }

    // Requirements: 4.3
    [Fact]
    public void OpenAppAction_Camera_HasEmptyPackageAndNoFallback()
    {
        var action = new OpenAppAction { Target = OpenAppHandler.AppTarget.Camera };

        Assert.Equal("", action.Package);
        Assert.Equal("", action.FallbackUrl);
        Assert.Equal("Kamera", action.Label);
    }

    [Fact]
    public void OpenAppAction_Firefox_HasCorrectPackageAndFallback()
    {
        var action = new OpenAppAction { Target = OpenAppHandler.AppTarget.Firefox };

        Assert.Equal("org.mozilla.firefox", action.Package);
        Assert.Equal("https://www.mozilla.org/firefox/new/", action.FallbackUrl);
        Assert.Equal("Firefox", action.Label);
    }
}
