using System.Text.RegularExpressions;
using FsCheck;
using FsCheck.Xunit;
using Moq;
using VIRA.Mobile.SharedModels;
using VIRA.Mobile.SharedServices;
using VIRA.Mobile.SharedServices.Handlers;

namespace VIRA.Mobile.Tests.VoiceAppLauncher;

/// <summary>
/// Property-based tests (FsCheck) untuk Voice App Launcher — Properties 1–8.
/// </summary>
public class AppLauncherPropertyTests
{
    private readonly PatternRegistry _registry;

    public AppLauncherPropertyTests()
    {
        var taskManager = new TaskManager();
        var weatherService = new WeatherApiService(new System.Net.Http.HttpClient());
        var newsService = new NewsApiService(new System.Net.Http.HttpClient());
        _registry = new PatternRegistry(taskManager, weatherService, newsService);
    }

    // Feature: voice-app-launcher, Property 1: Completeness
    /// <summary>
    /// Validates: Requirements 1.1, 2.1, 3.1, 4.1
    /// </summary>
    [Property(MaxTest = 200)]
    public Property AllValidInputsMatchPattern()
    {
        // Valid verb-app combinations as defined in Requirements 1.1, 2.1, 3.1, 4.1
        // Note: "ambil" is only valid for camera-related apps (Req 4.1)
        var validCombinations = new[]
        {
            // WhatsApp (Req 1.1): buka|open|launch|jalankan|nyalakan × whatsapp|wa
            ("buka", "whatsapp"), ("buka", "wa"),
            ("open", "whatsapp"), ("open", "wa"),
            ("launch", "whatsapp"), ("launch", "wa"),
            ("jalankan", "whatsapp"), ("jalankan", "wa"),
            ("nyalakan", "whatsapp"), ("nyalakan", "wa"),
            // Instagram (Req 2.1): buka|open|launch|jalankan × instagram|ig|insta
            ("buka", "instagram"), ("buka", "ig"), ("buka", "insta"),
            ("open", "instagram"), ("open", "ig"), ("open", "insta"),
            ("launch", "instagram"), ("launch", "ig"), ("launch", "insta"),
            ("jalankan", "instagram"), ("jalankan", "ig"), ("jalankan", "insta"),
            // Chrome (Req 3.1): buka|open|launch|jalankan × chrome|browser|internet
            ("buka", "chrome"), ("buka", "browser"), ("buka", "internet"),
            ("open", "chrome"), ("open", "browser"), ("open", "internet"),
            ("launch", "chrome"), ("launch", "browser"), ("launch", "internet"),
            ("jalankan", "chrome"), ("jalankan", "browser"), ("jalankan", "internet"),
            ("buka", "firefox"),
            ("open", "firefox"),
            ("launch", "firefox"),
            ("jalankan", "firefox"),
            // Camera (Req 4.1): buka|open|launch|jalankan|ambil|nyalakan × kamera|camera|foto|selfie
            ("buka", "kamera"), ("buka", "camera"),
            ("open", "kamera"), ("open", "camera"),
            ("launch", "kamera"), ("launch", "camera"),
            ("jalankan", "kamera"), ("jalankan", "camera"),
            ("ambil", "foto"), ("ambil", "selfie"), ("ambil", "kamera"), ("ambil", "camera"),
            ("nyalakan", "kamera"), ("nyalakan", "camera"),
        };

        return Prop.ForAll(
            Gen.Elements(validCombinations).ToArbitrary(),
            combo => _registry.FindMatch($"{combo.Item1} {combo.Item2}") != null
        );
    }

    // Feature: voice-app-launcher, Property 2: Target Consistency
    /// <summary>
    /// Validates: Requirements 1.2, 2.2, 3.2, 4.2
    /// </summary>
    [Property(MaxTest = 100)]
    public Property HandlerAlwaysProducesCorrectTarget()
    {
        var allTargets = Enum.GetValues<OpenAppHandler.AppTarget>();
        var dummyMatch = Regex.Match("buka whatsapp", "buka whatsapp");
        var ctx = new ConversationContext();

        return Prop.ForAll(
            Gen.Elements(allTargets).ToArbitrary(),
            target =>
            {
                var handler = new OpenAppHandler(target);
                var result = handler.HandleAsync(dummyMatch, ctx).Result;
                var action = result.Action as OpenAppAction;
                return action != null && action.Target == target;
            }
        );
    }

    // Feature: voice-app-launcher, Property 3: Data Invariant
    /// <summary>
    /// Validates: Requirements 1.3, 2.3, 3.3, 4.3
    /// </summary>
    [Property(MaxTest = 100)]
    public Property AppTargetDataInvariant()
    {
        var allTargets = Enum.GetValues<OpenAppHandler.AppTarget>();

        return Prop.ForAll(
            Gen.Elements(allTargets).ToArbitrary(),
            target =>
            {
                var action = new OpenAppAction { Target = target };

                // Label tidak boleh null atau kosong untuk semua target
                bool labelValid = !string.IsNullOrEmpty(action.Label);

                // Package tidak boleh kosong kecuali Camera (yang pakai MediaStore intent)
                bool packageValid = target == OpenAppHandler.AppTarget.Camera
                    ? action.Package == ""
                    : !string.IsNullOrEmpty(action.Package);

                // FallbackUrl tidak boleh kosong untuk WhatsApp, Instagram, Chrome
                bool fallbackValid = target switch
                {
                    OpenAppHandler.AppTarget.WhatsApp  => !string.IsNullOrEmpty(action.FallbackUrl),
                    OpenAppHandler.AppTarget.Instagram => !string.IsNullOrEmpty(action.FallbackUrl),
                    OpenAppHandler.AppTarget.Chrome    => !string.IsNullOrEmpty(action.FallbackUrl),
                    OpenAppHandler.AppTarget.Firefox   => !string.IsNullOrEmpty(action.FallbackUrl),
                    OpenAppHandler.AppTarget.Camera    => true, // Camera memang tidak punya FallbackUrl
                    _                                  => true
                };

                return labelValid && packageValid && fallbackValid;
            }
        );
    }

    // Feature: voice-app-launcher, Property 4: TTS Response Contains Label
    /// <summary>
    /// Validates: Requirements 7.1, 7.2, 7.3, 7.4, 5.3
    /// </summary>
    [Property(MaxTest = 100)]
    public Property TtsResponseAlwaysContainsAppLabel()
    {
        var allTargets = Enum.GetValues<OpenAppHandler.AppTarget>();
        var dummyMatch = Regex.Match("buka whatsapp", "buka whatsapp");
        var ctx = new ConversationContext();

        return Prop.ForAll(
            Gen.Elements(allTargets).ToArbitrary(),
            target =>
            {
                var handler = new OpenAppHandler(target);
                var result = handler.HandleAsync(dummyMatch, ctx).Result;
                var action = new OpenAppAction { Target = target };
                return result.Response.Contains(action.Label);
            }
        );
    }

    // Feature: voice-app-launcher, Property 5: Confidence and Speak Invariant
    /// <summary>
    /// Validates: Requirements 7.5
    /// </summary>
    [Property(MaxTest = 100)]
    public Property ConfidenceAndSpeakAlwaysInvariant()
    {
        var allTargets = Enum.GetValues<OpenAppHandler.AppTarget>();
        var dummyMatch = Regex.Match("buka whatsapp", "buka whatsapp");
        var ctx = new ConversationContext();

        return Prop.ForAll(
            Gen.Elements(allTargets).ToArbitrary(),
            target =>
            {
                var handler = new OpenAppHandler(target);
                var result = handler.HandleAsync(dummyMatch, ctx).Result;
                return result.Confidence == 1.0f && result.Speak == true;
            }
        );
    }

    // Feature: voice-app-launcher, Property 6: Rule-Based Full Confidence
    /// <summary>
    /// Validates: Requirements 9.1
    /// </summary>
    [Property(MaxTest = 200)]
    public Property AppLauncherAlwaysRuleBasedWithFullConfidence()
    {
        var taskManager = new TaskManager();
        var weatherService = new WeatherApiService(new System.Net.Http.HttpClient());
        var newsService = new NewsApiService(new System.Net.Http.HttpClient());
        var registry = new PatternRegistry(taskManager, weatherService, newsService);
        var processor = new RuleBasedProcessor(registry);
        var ctx = new ConversationContext();

        // Same valid combinations as Property 1 (verb × app name)
        var validCombinations = new[]
        {
            // WhatsApp (Req 1.1)
            ("buka", "whatsapp"), ("buka", "wa"),
            ("open", "whatsapp"), ("open", "wa"),
            ("launch", "whatsapp"), ("launch", "wa"),
            ("jalankan", "whatsapp"), ("jalankan", "wa"),
            ("nyalakan", "whatsapp"), ("nyalakan", "wa"),
            // Instagram (Req 2.1)
            ("buka", "instagram"), ("buka", "ig"), ("buka", "insta"),
            ("open", "instagram"), ("open", "ig"), ("open", "insta"),
            ("launch", "instagram"), ("launch", "ig"), ("launch", "insta"),
            ("jalankan", "instagram"), ("jalankan", "ig"), ("jalankan", "insta"),
            // Chrome (Req 3.1)
            ("buka", "chrome"), ("buka", "browser"), ("buka", "internet"),
            ("open", "chrome"), ("open", "browser"), ("open", "internet"),
            ("launch", "chrome"), ("launch", "browser"), ("launch", "internet"),
            ("jalankan", "chrome"), ("jalankan", "browser"), ("jalankan", "internet"),
            ("buka", "firefox"),
            ("open", "firefox"),
            ("launch", "firefox"),
            ("jalankan", "firefox"),
            // Camera (Req 4.1)
            ("buka", "kamera"), ("buka", "camera"),
            ("open", "kamera"), ("open", "camera"),
            ("launch", "kamera"), ("launch", "camera"),
            ("jalankan", "kamera"), ("jalankan", "camera"),
            ("ambil", "foto"), ("ambil", "selfie"), ("ambil", "kamera"), ("ambil", "camera"),
            ("nyalakan", "kamera"), ("nyalakan", "camera"),
        };

        return Prop.ForAll(
            Gen.Elements(validCombinations).ToArbitrary(),
            combo =>
            {
                var input = $"{combo.Item1} {combo.Item2}";
                var result = processor.ProcessMessageAsync(input, ctx).Result;
                return result is RuleBasedResult ruleResult && ruleResult.Confidence == 1.0f;
            }
        );
    }

    // Feature: voice-app-launcher, Property 8: No False Positive
    /// <summary>
    /// Validates: Requirements 1.4
    ///
    /// For any input that does NOT contain a valid verb+app-name combination,
    /// FindMatch must not return a pattern whose ID contains "open_".
    /// Uses a curated list of non-app-launcher inputs to avoid accidental matches.
    /// </summary>
    [Property(MaxTest = 100)]
    public Property NoFalsePositiveForNonCommandInputs()
    {
        // Curated non-app-launcher inputs — none contain a valid verb+app-name pair
        var nonCommandInputs = new[]
        {
            "cuaca hari ini",
            "halo vira",
            "jam berapa sekarang",
            "matikan alarm",
            "putar musik",
            "set timer 5 menit",
            "apa kabar",
            "siapa kamu",
            "tolong bantu saya",
            "ingatkan saya besok",
            "cari restoran terdekat",
            "terjemahkan kata ini",
            "berapa suhu sekarang",
            "nyalakan lampu",
            "matikan wifi",
            "tambahkan ke kalender",
            "baca berita terbaru",
            "hubungi mama",
            "kirim pesan ke ayah",
            "navigasi ke rumah",
        };

        return Prop.ForAll(
            Gen.Elements(nonCommandInputs).ToArbitrary(),
            input =>
            {
                var match = _registry.FindMatch(input);
                // Either no match at all, or the matched pattern is not an app launcher pattern
                return match == null || !match.Pattern.Id.Contains("open_");
            }
        );
    }

    // Feature: voice-app-launcher, Property 7: No AI Call for App Launcher
    /// <summary>
    /// Validates: Requirements 9.2
    ///
    /// HybridMessageProcessor returns early when RuleBasedResult.Confidence >= 0.8.
    /// App launcher inputs always produce Confidence == 1.0, so the AI service
    /// (IGeminiService.SendMessageAsync) must never be invoked.
    /// </summary>
    [Property(MaxTest = 200)]
    public Property HybridProcessorNeverCallsAIForAppLauncher()
    {
        var taskManager = new TaskManager();
        var weatherService = new WeatherApiService(new System.Net.Http.HttpClient());
        var newsService = new NewsApiService(new System.Net.Http.HttpClient());
        var registry = new PatternRegistry(taskManager, weatherService, newsService);
        var ruleBasedProcessor = new RuleBasedProcessor(registry);

        // Mock all three IGeminiService slots — track whether SendMessageAsync is ever called
        var mockGemini = new Mock<IGeminiService>(MockBehavior.Strict);
        var mockGroq   = new Mock<IGeminiService>(MockBehavior.Strict);
        var mockOpenAI = new Mock<IGeminiService>(MockBehavior.Strict);
        // MockBehavior.Strict will throw if any method is called unexpectedly

        var mockPrefs = new Mock<IPreferencesService>();

        var hybridProcessor = new HybridMessageProcessor(
            ruleBasedProcessor,
            mockGemini.Object,
            mockGroq.Object,
            mockOpenAI.Object,
            mockPrefs.Object);

        var ctx = new ConversationContext();

        var validCombinations = new[]
        {
            // WhatsApp (Req 1.1)
            ("buka", "whatsapp"), ("buka", "wa"),
            ("open", "whatsapp"), ("open", "wa"),
            ("launch", "whatsapp"), ("launch", "wa"),
            ("jalankan", "whatsapp"), ("jalankan", "wa"),
            ("nyalakan", "whatsapp"), ("nyalakan", "wa"),
            // Instagram (Req 2.1)
            ("buka", "instagram"), ("buka", "ig"), ("buka", "insta"),
            ("open", "instagram"), ("open", "ig"), ("open", "insta"),
            ("launch", "instagram"), ("launch", "ig"), ("launch", "insta"),
            ("jalankan", "instagram"), ("jalankan", "ig"), ("jalankan", "insta"),
            // Chrome (Req 3.1)
            ("buka", "chrome"), ("buka", "browser"), ("buka", "internet"),
            ("open", "chrome"), ("open", "browser"), ("open", "internet"),
            ("launch", "chrome"), ("launch", "browser"), ("launch", "internet"),
            ("jalankan", "chrome"), ("jalankan", "browser"), ("jalankan", "internet"),
            ("buka", "firefox"),
            ("open", "firefox"),
            ("launch", "firefox"),
            ("jalankan", "firefox"),
            // Camera (Req 4.1)
            ("buka", "kamera"), ("buka", "camera"),
            ("open", "kamera"), ("open", "camera"),
            ("launch", "kamera"), ("launch", "camera"),
            ("jalankan", "kamera"), ("jalankan", "camera"),
            ("ambil", "foto"), ("ambil", "selfie"), ("ambil", "kamera"), ("ambil", "camera"),
            ("nyalakan", "kamera"), ("nyalakan", "camera"),
        };

        return Prop.ForAll(
            Gen.Elements(validCombinations).ToArbitrary(),
            combo =>
            {
                var input = $"{combo.Item1} {combo.Item2}";

                // Should not throw — MockBehavior.Strict ensures any AI call would throw
                var result = hybridProcessor.ProcessMessageAsync(input, ctx).Result;

                // Verify no AI service method was ever invoked
                mockGemini.Verify(s => s.SendMessageAsync(It.IsAny<string>(), It.IsAny<List<ChatMessage>>()), Times.Never);
                mockGroq.Verify(s => s.SendMessageAsync(It.IsAny<string>(), It.IsAny<List<ChatMessage>>()), Times.Never);
                mockOpenAI.Verify(s => s.SendMessageAsync(It.IsAny<string>(), It.IsAny<List<ChatMessage>>()), Times.Never);

                return result is RuleBasedResult;
            }
        );
    }
}
