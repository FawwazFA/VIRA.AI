using System.Text.RegularExpressions;
using VIRA.Mobile.SharedModels;

namespace VIRA.Mobile.SharedServices.Handlers;

/// <summary>
/// Handler untuk membuka aplikasi Android via voice command.
/// </summary>
public class OpenAppHandler : ICommandHandler
{
    public enum AppTarget { WhatsApp, Instagram, Chrome, Firefox, Camera }

    private readonly AppTarget _target;

    public OpenAppHandler(AppTarget target)
    {
        _target = target;
    }

    public Task<CommandResult> HandleAsync(Match match, ConversationContext context)
    {
        var label = _target switch
        {
            AppTarget.WhatsApp  => "WhatsApp",
            AppTarget.Instagram => "Instagram",
            AppTarget.Chrome    => "Chrome",
            AppTarget.Firefox   => "Firefox",
            AppTarget.Camera    => "Kamera",
            _                   => "Aplikasi"
        };

        var action = new OpenAppAction { Target = _target };

        return Task.FromResult(new CommandResult(
            response:   $"Oke, membuka {label}...",
            action:     action,
            confidence: 1.0f,
            speak:      true
        ));
    }
}

/// <summary>
/// Data payload yang dibawa CommandResult.Action untuk membuka app.
/// Dieksekusi oleh MainActivity.ExecuteOpenAppAction().
/// </summary>
public class OpenAppAction
{
    public OpenAppHandler.AppTarget Target { get; set; }

    /// <summary>Package name Android app yang akan dibuka.</summary>
    public string Package => Target switch
    {
        OpenAppHandler.AppTarget.WhatsApp  => "com.whatsapp",
        OpenAppHandler.AppTarget.Instagram => "com.instagram.android",
        OpenAppHandler.AppTarget.Chrome    => "com.android.chrome",
        OpenAppHandler.AppTarget.Firefox   => "org.mozilla.firefox",
        OpenAppHandler.AppTarget.Camera    => "",   // pakai MediaStore intent
        _                                  => ""
    };

    /// <summary>Label untuk ditampilkan ke user.</summary>
    public string Label => Target switch
    {
        OpenAppHandler.AppTarget.WhatsApp  => "WhatsApp",
        OpenAppHandler.AppTarget.Instagram => "Instagram",
        OpenAppHandler.AppTarget.Chrome    => "Chrome",
        OpenAppHandler.AppTarget.Firefox   => "Firefox",
        OpenAppHandler.AppTarget.Camera    => "Kamera",
        _                                  => "Aplikasi"
    };

    /// <summary>URL fallback jika app tidak terinstall.</summary>
    public string FallbackUrl => Target switch
    {
        OpenAppHandler.AppTarget.WhatsApp  => "https://wa.me",
        OpenAppHandler.AppTarget.Instagram => "https://instagram.com",
        OpenAppHandler.AppTarget.Chrome    => "https://google.com",
        OpenAppHandler.AppTarget.Firefox   => "https://www.mozilla.org/firefox/new/",
        _                                  => ""
    };
}
