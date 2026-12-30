#if __ANDROID__
using Android.App;
using Android.Content;
using Android.OS;
using VIRA.Mobile.SharedServices;
using VIRA.Mobile.SharedServices.Handlers;

namespace VIRA.Mobile.Services;

/// <summary>
/// Android Foreground Service that keeps VIRA's clap detector running
/// even when the app is in the background or screen is off.
///
/// Shows a persistent notification "VIRA sedang mendengarkan..." so Android
/// doesn't kill the process (required for foreground services).
///
/// Start: call ViraListenerService.Start(context)
/// Stop:  call ViraListenerService.Stop(context)
/// </summary>
[Service(ForegroundServiceType = Android.Content.PM.ForegroundService.TypeMicrophone)]
public class ViraListenerService : Service
{
    private const string ChannelId      = "vira_listener";
    private const string ChannelName    = "VIRA Listener";
    private const int    NotificationId = 1001;

    // Static orchestrator shared with MainActivity
    public static ViraAssistantOrchestrator? Orchestrator { get; private set; }

    // Events forwarded to MainActivity / any subscriber
    public static event Action<string>? OnWakeUp;
    public static event Action<string>? OnSpeechRecognized;
    public static event Action<string>? OnResponseReady;

    private ViraAssistantOrchestrator? _orchestrator;

    // ─── Service lifecycle ────────────────────────────────────────────────────

    public override void OnCreate()
    {
        base.OnCreate();
        try { HealthAndroidSetup.Init(this); } catch (Exception ex) { Android.Util.Log.Warn("VIRA_Service", $"Health init: {ex.Message}"); }
        CreateNotificationChannel();
    }

    public override StartCommandResult OnStartCommand(Intent? intent, StartCommandFlags flags, int startId)
    {
        // Start as foreground with persistent notification
        var notification = BuildNotification("VIRA sedang mendengarkan... 👂");
        StartForeground(NotificationId, notification);

        // Initialize orchestrator if not already running
        if (_orchestrator == null)
            InitOrchestrator();

        Android.Util.Log.Info("VIRA_Service", "✅ ViraListenerService started");

        // Restart if killed by system
        return StartCommandResult.Sticky;
    }

    public override IBinder? OnBind(Intent? intent) => null;

    public override void OnDestroy()
    {
        if (_orchestrator != null)
            _orchestrator.OnActionRequested -= ExecuteAction;

        _orchestrator?.Disable();
        _orchestrator?.Dispose();
        _orchestrator = null;
        Orchestrator  = null;
        Android.Util.Log.Info("VIRA_Service", "⏹️ ViraListenerService stopped");
        base.OnDestroy();
    }

    // ─── Orchestrator setup ───────────────────────────────────────────────────

    private void InitOrchestrator()
    {
        try
        {
            var prefs = GetSharedPreferences("vira_settings", FileCreationMode.Private);

            // Voice service (Gemini TTS + STT)
            var geminiKey   = prefs?.GetString("gemini_api_key", null) ?? string.Empty;
            var geminiVoice = prefs?.GetString("gemini_tts_voice", "Sulafat") ?? "Sulafat";
            var recorder    = new AndroidAudioRecorder();
            var voice       = new UnifiedVoiceService(new System.Net.Http.HttpClient(), recorder);
            voice.SetApiKey(geminiKey);
            voice.SetVoice(geminiVoice);
            voice.SetLanguage("id-ID");

            // Chat service
            var provider = prefs?.GetString("ai_provider", "groq") ?? "groq";
            var httpClient = new System.Net.Http.HttpClient();
            IGeminiService chat = provider switch
            {
                "openai" => new OpenAIChatbotService(httpClient),
                "gemini" => new GeminiChatbotService(httpClient),
                _        => new GroqChatbotService(httpClient)
            };
            var apiKey = prefs?.GetString(
                provider == "openai" ? "openai_api_key" :
                provider == "gemini" ? "gemini_api_key" : "groq_api_key",
                null) ?? string.Empty;
            chat.SetApiKey(apiKey);

            // Clap detector
            var clapSource   = new AndroidClapAudioSource();
            var clapDetector = new ClapDetectorService(clapSource);

            // Orchestrator
            _orchestrator = new ViraAssistantOrchestrator(clapDetector, voice, chat);
            Orchestrator  = _orchestrator;

            // Forward events to static subscribers (MainActivity listens here)
            _orchestrator.OnWakeUp           += g  => OnWakeUp?.Invoke(g);
            _orchestrator.OnSpeechRecognized  += t  => OnSpeechRecognized?.Invoke(t);
            _orchestrator.OnResponseReady     += r  => OnResponseReady?.Invoke(r);
            _orchestrator.OnActionRequested   += ExecuteAction;
            _orchestrator.OnListeningStateChanged += active =>
                UpdateNotification(active
                    ? "🎙️ VIRA sedang mendengarkan..."
                    : "VIRA siap — tepuk 2x untuk aktifkan 👏");

            _orchestrator.Enable();
            Android.Util.Log.Info("VIRA_Service", "✅ Orchestrator initialized in background service");
        }
        catch (Exception ex)
        {
            Android.Util.Log.Error("VIRA_Service", $"❌ InitOrchestrator error: {ex.Message}");
        }
    }

    private void ExecuteAction(object action)
    {
        try
        {
            if (action is OpenAppAction openAppAction)
            {
                ExecuteOpenAppAction(openAppAction);
                return;
            }

            if (action is string stringAction)
            {
                ExecuteStringAction(stringAction);
            }
        }
        catch (Exception ex)
        {
            Android.Util.Log.Error("VIRA_Service", $"❌ ExecuteAction error: {ex.Message}");
        }
    }

    private void ExecuteOpenAppAction(OpenAppAction action)
    {
        if (action.Target == OpenAppHandler.AppTarget.Camera)
        {
            var mediaIntent = new Intent(Android.Provider.MediaStore.ActionImageCapture);
            mediaIntent.AddFlags(ActivityFlags.NewTask);
            TryStartActivity(mediaIntent);
            return;
        }

        if (!string.IsNullOrWhiteSpace(action.Package))
        {
            var launchIntent = PackageManager?.GetLaunchIntentForPackage(action.Package);
            if (launchIntent != null)
            {
                launchIntent.AddFlags(ActivityFlags.NewTask | ActivityFlags.ClearTop | ActivityFlags.SingleTop);
                StartActivity(launchIntent);
                return;
            }
        }

        if (!string.IsNullOrWhiteSpace(action.FallbackUrl))
        {
            var urlIntent = new Intent(Intent.ActionView, Android.Net.Uri.Parse(action.FallbackUrl));
            urlIntent.AddFlags(ActivityFlags.NewTask);
            TryStartActivity(urlIntent);
        }
    }

    private void ExecuteStringAction(string action)
    {
        if (action.StartsWith("whatsapp:", StringComparison.OrdinalIgnoreCase))
        {
            var waIntent = PackageManager?.GetLaunchIntentForPackage("com.whatsapp");
            if (waIntent != null)
            {
                waIntent.AddFlags(ActivityFlags.NewTask | ActivityFlags.ClearTop | ActivityFlags.SingleTop);
                StartActivity(waIntent);
                return;
            }

            var urlIntent = new Intent(Intent.ActionView, Android.Net.Uri.Parse("https://wa.me"));
            urlIntent.AddFlags(ActivityFlags.NewTask);
            TryStartActivity(urlIntent);
        }
    }

    private bool TryStartActivity(Intent intent)
    {
        try
        {
            StartActivity(intent);
            return true;
        }
        catch
        {
            return false;
        }
    }

    // ─── Notification ─────────────────────────────────────────────────────────

    private void CreateNotificationChannel()
    {
        if (Build.VERSION.SdkInt < BuildVersionCodes.O) return;

        var channel = new NotificationChannel(ChannelId, ChannelName, NotificationImportance.Low)
        {
            Description = "VIRA always-on listener"
        };
        channel.SetShowBadge(false);
        channel.EnableVibration(false);
        channel.SetSound(null, null);

        var manager = (NotificationManager?)GetSystemService(NotificationService);
        manager?.CreateNotificationChannel(channel);
    }

    private Notification BuildNotification(string text)
    {
        // Tap notification → open MainActivity
        var intent     = new Intent(this, typeof(Activities.MainActivity));
        var pendingIntent = PendingIntent.GetActivity(
            this, 0, intent,
            PendingIntentFlags.UpdateCurrent | PendingIntentFlags.Immutable);

        return new Notification.Builder(this, ChannelId)
            .SetContentTitle("VIRA")
            .SetContentText(text)
            .SetSmallIcon(Android.Resource.Drawable.IcDialogInfo)
            .SetContentIntent(pendingIntent)
            .SetOngoing(true)
            .Build();
    }

    private void UpdateNotification(string text)
    {
        var manager = (NotificationManager?)GetSystemService(NotificationService);
        manager?.Notify(NotificationId, BuildNotification(text));
    }

    // ─── Static helpers ───────────────────────────────────────────────────────

    /// <summary>Start the foreground service from any Activity.</summary>
    public static void Start(Context context)
    {
        var intent = new Intent(context, typeof(ViraListenerService));
        if (Build.VERSION.SdkInt >= BuildVersionCodes.O)
            context.StartForegroundService(intent);
        else
            context.StartService(intent);
    }

    /// <summary>Stop the foreground service.</summary>
    public static void Stop(Context context)
    {
        var intent = new Intent(context, typeof(ViraListenerService));
        context.StopService(intent);
    }
}
#endif
