namespace VIRA.Mobile.SharedServices;

/// <summary>
/// Logika murni untuk kontrol perangkat: mencocokkan nama aplikasi yang diucapkan
/// ke daftar aplikasi terpasang, dan menormalkan nomor telepon untuk WhatsApp.
/// Dipisah dari lapisan Android agar bisa diuji tanpa emulator.
/// </summary>
public static class AppMatcher
{
    /// <summary>Alias ucapan → package name. Dipakai sebelum pencocokan label agar "wa" tidak salah sasaran.</summary>
    public static readonly IReadOnlyDictionary<string, string> Aliases = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["wa"] = "com.whatsapp", ["whatsapp"] = "com.whatsapp", ["whatsapps"] = "com.whatsapp",
        ["ig"] = "com.instagram.android", ["insta"] = "com.instagram.android", ["instagram"] = "com.instagram.android",
        ["tg"] = "org.telegram.messenger", ["telegram"] = "org.telegram.messenger",
        ["chrome"] = "com.android.chrome", ["browser"] = "com.android.chrome",
        ["gmail"] = "com.google.android.gm", ["email"] = "com.google.android.gm",
        ["maps"] = "com.google.android.apps.maps", ["peta"] = "com.google.android.apps.maps",
        ["youtube"] = "com.google.android.youtube", ["yt"] = "com.google.android.youtube",
        ["spotify"] = "com.spotify.music",
        ["tiktok"] = "com.zhiliaoapp.musically",
        ["tokopedia"] = "com.tokopedia.tkpd", ["shopee"] = "com.shopee.id",
        ["gojek"] = "com.gojek.app", ["grab"] = "com.grabtaxi.passenger",
    };

    /// <summary>Buang spasi, tanda baca, dan huruf besar agar "Whats App" == "whatsapp".</summary>
    public static string Normalize(string? s)
        => new((s ?? "").ToLowerInvariant().Where(char.IsLetterOrDigit).ToArray());

    /// <summary>
    /// Pilih indeks aplikasi yang paling cocok dengan <paramref name="query"/>, atau -1.
    /// Urutan: alias → label persis → label berawalan → label mengandung → package mengandung.
    /// </summary>
    public static int IndexOfBestMatch(IReadOnlyList<(string Label, string Package)> apps, string? query)
    {
        var q = Normalize(query);
        if (q.Length == 0 || apps.Count == 0) return -1;

        if (Aliases.TryGetValue(q, out var aliasPkg))
        {
            var i = IndexWhere(apps, a => a.Package == aliasPkg);
            if (i >= 0) return i;
        }

        return FirstOf(apps,
            a => Normalize(a.Label) == q,
            a => Normalize(a.Label).StartsWith(q, StringComparison.Ordinal),
            a => Normalize(a.Label).Contains(q, StringComparison.Ordinal),
            a => Normalize(a.Package).Contains(q, StringComparison.Ordinal));
    }

    private static int FirstOf(IReadOnlyList<(string Label, string Package)> apps,
                               params Func<(string Label, string Package), bool>[] tests)
    {
        foreach (var t in tests)
        {
            var i = IndexWhere(apps, t);
            if (i >= 0) return i;
        }
        return -1;
    }

    private static int IndexWhere(IReadOnlyList<(string Label, string Package)> apps,
                                  Func<(string Label, string Package), bool> test)
    {
        for (int i = 0; i < apps.Count; i++) if (test(apps[i])) return i;
        return -1;
    }

    /// <summary>Ubah nomor lokal jadi format internasional tanpa "+" yang diterima wa.me.</summary>
    public static string ToWaNumber(string? raw, string countryCode = "62")
    {
        var digits = new string((raw ?? "").Where(char.IsDigit).ToArray());
        if (digits.Length == 0) return "";
        if (digits.StartsWith("00", StringComparison.Ordinal)) return digits[2..];
        if (digits.StartsWith("0", StringComparison.Ordinal)) return countryCode + digits[1..];
        return digits;
    }
}
