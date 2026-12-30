using System.Text.RegularExpressions;
using VIRA.Shared.Models;

namespace VIRA.Shared.Services.Handlers;

/// <summary>
/// Handler membuka aplikasi: "buka|open|jalankan [aplikasi] &lt;nama&gt;".
///
/// Lapisan ini bebas platform — ia hanya memetakan nama yang diucapkan ke package name
/// dan mengembalikan aksi <c>open_app</c>. Peluncuran sebenarnya dilakukan lapisan
/// Android (<c>DeviceControlService</c>), yang juga mencari aplikasi di luar daftar ini.
/// </summary>
public class OpenAppHandler : ICommandHandler
{
    /// <summary>Nama umum/singkatan → package name Android.</summary>
    private static readonly Dictionary<string, string> Packages = new(StringComparer.OrdinalIgnoreCase)
    {
        ["whatsapp"] = "com.whatsapp", ["wa"] = "com.whatsapp", ["whats app"] = "com.whatsapp",
        ["instagram"] = "com.instagram.android", ["ig"] = "com.instagram.android", ["insta"] = "com.instagram.android",
        ["chrome"] = "com.android.chrome", ["browser"] = "com.android.chrome",
        ["firefox"] = "org.mozilla.firefox",
        ["gmail"] = "com.google.android.gm", ["email"] = "com.google.android.gm",
        ["maps"] = "com.google.android.apps.maps", ["peta"] = "com.google.android.apps.maps",
        ["youtube"] = "com.google.android.youtube", ["yt"] = "com.google.android.youtube",
        ["telegram"] = "org.telegram.messenger", ["tg"] = "org.telegram.messenger",
        ["spotify"] = "com.spotify.music",
        ["tiktok"] = "com.zhiliaoapp.musically",
        ["kamera"] = "", ["camera"] = "",   // ditangani lewat intent MediaStore
    };

    /// <summary>
    /// Package name untuk nama aplikasi yang diucapkan, atau <c>null</c> bila tidak dikenal
    /// — lapisan Android lalu mencarinya di antara aplikasi yang benar-benar terpasang.
    /// </summary>
    public string? GetPackageNameForApp(string appName)
    {
        if (string.IsNullOrWhiteSpace(appName)) return null;
        return Packages.TryGetValue(appName.Trim(), out var pkg) ? pkg : null;
    }

    public Task<CommandResult> HandleAsync(Match match, ConversationContext context)
    {
        var appName = match.Groups.Count > 3 ? match.Groups[3].Value.Trim() : string.Empty;

        if (string.IsNullOrWhiteSpace(appName))
        {
            return Task.FromResult(new CommandResult(
                response: "Aplikasi mana yang ingin dibuka? Coba: “buka WhatsApp”.",
                confidence: 0.5f,
                speak: true));
        }

        var package = GetPackageNameForApp(appName);

        return Task.FromResult(new CommandResult(
            response: $"📱 Membuka {appName}…",
            // Package boleh null/kosong: lapisan Android mencari sendiri di aplikasi terpasang.
            action: new { Type = "open_app", AppName = appName, Package = package },
            confidence: 1.0f,
            speak: true));
    }
}
