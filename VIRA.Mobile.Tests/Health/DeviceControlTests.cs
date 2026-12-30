using VIRA.Mobile.SharedModels;
using VIRA.Mobile.SharedServices;
using Xunit;

namespace VIRA.Mobile.Tests.Health;

public class AppMatcherTests
{
    private static readonly List<(string Label, string Package)> Apps = new()
    {
        ("WhatsApp", "com.whatsapp"),
        ("WhatsApp Business", "com.whatsapp.w4b"),
        ("Instagram", "com.instagram.android"),
        ("Google Chrome", "com.android.chrome"),
        ("Gmail", "com.google.android.gm"),
        ("Kamera", "com.android.camera"),
        ("Wallet", "com.google.android.apps.walletnfcrel"),
        ("Tokopedia", "com.tokopedia.tkpd"),
    };

    [Theory]
    [InlineData("wa", "com.whatsapp")]            // alias menang atas "Wallet" yang juga memuat "wa"
    [InlineData("whatsapp", "com.whatsapp")]
    [InlineData("Whats App", "com.whatsapp")]
    [InlineData("ig", "com.instagram.android")]
    [InlineData("instagram", "com.instagram.android")]
    [InlineData("chrome", "com.android.chrome")]
    [InlineData("gmail", "com.google.android.gm")]
    [InlineData("kamera", "com.android.camera")]
    [InlineData("tokopedia", "com.tokopedia.tkpd")]
    [InlineData("wallet", "com.google.android.apps.walletnfcrel")]
    public void MatchesSpokenNames(string query, string expectedPackage)
    {
        var i = AppMatcher.IndexOfBestMatch(Apps, query);
        Assert.True(i >= 0, query);
        Assert.Equal(expectedPackage, Apps[i].Package);
    }

    [Theory] [InlineData("")] [InlineData(null)] [InlineData("   ")] [InlineData("aplikasixyz123")]
    public void UnknownQuery_ReturnsMinusOne(string? query)
        => Assert.Equal(-1, AppMatcher.IndexOfBestMatch(Apps, query));

    [Fact]
    public void EmptyAppList_ReturnsMinusOne()
        => Assert.Equal(-1, AppMatcher.IndexOfBestMatch(new List<(string, string)>(), "whatsapp"));

    [Theory]
    [InlineData("081234567890", "6281234567890")]
    [InlineData("+62 812-3456-7890", "6281234567890")]
    [InlineData("0062 81234567890", "6281234567890")]
    [InlineData("6281234567890", "6281234567890")]
    [InlineData("(0812) 3456 7890", "6281234567890")]
    public void NormalizesPhoneNumbers(string raw, string expected)
        => Assert.Equal(expected, AppMatcher.ToWaNumber(raw));

    [Theory] [InlineData("")] [InlineData(null)] [InlineData("abc")]
    public void EmptyNumber_ReturnsEmpty(string? raw)
        => Assert.Equal("", AppMatcher.ToWaNumber(raw));
}

[Collection("global-state")]
public class DeviceControlPatternTests
{
    private static PatternRegistry Reg() => new(new TaskManager(), new WeatherApiService(new HttpClient()), new NewsApiService(new HttpClient()));

    [Theory]
    [InlineData("buka tokopedia", "device_open_app")]
    [InlineData("buka aplikasi gojek", "device_open_app")]
    [InlineData("jalankan spotify", "device_open_app")]
    [InlineData("selfie", "device_take_photo")]
    [InlineData("kamera depan", "device_take_photo")]
    [InlineData("ambil foto", "open_camera")]
    [InlineData("cari kontak budi", "device_find_contact")]
    [InlineData("nomor hp andi", "device_find_contact")]
    [InlineData("daftar aplikasi", "device_list_apps")]
    [InlineData("aplikasi apa saja yang terpasang", "device_list_apps")]
    [InlineData("aktifkan bantuan ketuk", "device_a11y_setup")]
    public void RecognizesDeviceCommands(string input, string id)
    {
        var m = Reg().FindMatch(input);
        Assert.NotNull(m);
        Assert.Equal(id, m!.Pattern.Id);
    }

    [Theory]
    [InlineData("kirim wa ke budi bilang aku telat")]
    [InlineData("wa andi: tolong kirim filenya")]
    [InlineData("kirim pesan ke mama bilang sudah sampai")]
    public async Task WhatsAppWithText_CarriesNameAndMessage(string input)
    {
        var m = Reg().FindMatch(input);
        Assert.NotNull(m);
        Assert.Equal("device_whatsapp_text", m!.Pattern.Id);
        var r = await m.Pattern.Handler.HandleAsync(m.Match, new ConversationContext());
        var action = Assert.IsType<string>(r.Action);
        Assert.StartsWith("wa_send:", action);
        // Harus ada nama DAN isi pesan setelah "wa_send:".
        var rest = action["wa_send:".Length..];
        var sep = rest.IndexOf(':');
        Assert.True(sep > 0, action);
        Assert.NotEmpty(rest[..sep].Trim());
        Assert.NotEmpty(rest[(sep + 1)..].Trim());
    }

    // Pola aplikasi spesifik (prioritas 100) harus menang atas fallback (prioritas 70).
    [Theory]
    [InlineData("buka whatsapp", "open_whatsapp")]
    [InlineData("buka instagram", "open_instagram")]
    [InlineData("buka chrome", "open_chrome")]
    public void SpecificAppPatterns_WinOverFallback(string input, string id)
    {
        var m = Reg().FindMatch(input);
        Assert.NotNull(m);
        Assert.Equal(id, m!.Pattern.Id);
    }

    // Kalimat non-perintah tidak boleh tersangkut "buka <apa pun>".
    [Theory]
    [InlineData("buka puasa jam berapa hari ini")]
    [InlineData("jalankan misi drone sekarang juga")]
    public void DoesNotHijackUnrelatedSentences(string input)
    {
        var m = Reg().FindMatch(input);
        Assert.True(m == null || m.Pattern.Id != "device_open_app", $"{input} → {m?.Pattern.Id}");
    }

    // Kata benda sehari-hari jangan dianggap nama aplikasi.
    [Theory]
    [InlineData("buka pintu")] [InlineData("buka mata")] [InlineData("buka puasa")]
    [InlineData("buka rekening baru")] [InlineData("jalankan misi")] [InlineData("buka file laporan")]
    [InlineData("buka dokumen kontrak")] [InlineData("buka rapat sekarang")]
    public void EverydayNouns_AreNotTreatedAsApps(string input)
    {
        var m = Reg().FindMatch(input);
        Assert.True(m == null || m.Pattern.Id != "device_open_app", $"{input} → {m?.Pattern.Id}");
    }

    // Kalimat yang kebetulan memuat "bilang"/"wa" bukan perintah kirim pesan.
    [Theory]
    [InlineData("kemarin dia bilang mau datang")]
    [InlineData("saya mau bilang terima kasih")]
    [InlineData("wa saja ya nanti")]
    public void CasualSentences_AreNotWhatsAppCommands(string input)
    {
        var m = Reg().FindMatch(input);
        Assert.True(m == null || m.Pattern.Id != "device_whatsapp_text", $"{input} → {m?.Pattern.Id}");
    }
}

public class ActionTagExtractionTests
{
    [Theory]
    [InlineData("Baik, saya buka. [ACTION:OPEN_APP:gojek]", "Baik, saya buka.", "OPEN_APP:gojek")]
    [InlineData("[ACTION:LIST_APPS]Ini daftarnya.", "Ini daftarnya.", "LIST_APPS")]
    [InlineData("Mengirim. [ACTION:WA_SEND:budi:aku telat]", "Mengirim.", "WA_SEND:budi:aku telat")]
    public void ExtractsTagAndCleansText(string content, string expectedText, string expectedAction)
    {
        var (text, action) = HybridMessageProcessor.ExtractActionTag(content);
        Assert.Equal(expectedText, text);
        Assert.Equal(expectedAction, action);
    }

    [Theory] [InlineData("Halo, apa kabar?")] [InlineData("")] [InlineData(null)]
    public void NoTag_ReturnsContentUnchanged(string? content)
    {
        var (text, action) = HybridMessageProcessor.ExtractActionTag(content);
        Assert.Null(action);
        Assert.Equal(content ?? "", text);
    }

    [Fact]
    public void EmptyTag_YieldsNullAction()
    {
        var (text, action) = HybridMessageProcessor.ExtractActionTag("Siap. [ACTION: ]");
        Assert.Null(action);
        Assert.Equal("Siap.", text);
    }

    [Fact]
    public void MultipleTags_AllRemovedFirstKept()
    {
        var (text, action) = HybridMessageProcessor.ExtractActionTag("A [ACTION:ONE] B [ACTION:TWO] C");
        Assert.Equal("ONE", action);
        Assert.Equal("A B C", text);
    }
}
