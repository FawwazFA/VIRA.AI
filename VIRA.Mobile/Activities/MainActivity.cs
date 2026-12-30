using Android.App;
using Android.Content;
using Android.Content.PM;
using Android.OS;
using Android.Views;
using Android.Widget;
using Android.Graphics.Drawables;
using Microsoft.Extensions.DependencyInjection;
using VIRA.Mobile.SharedServices;
using VIRA.Mobile.Services;
using VIRA.Mobile.SharedServices.Handlers;
using VIRA.Mobile.ViewModels;
using VIRA.Mobile.SharedModels;
using VIRA.Mobile.Utils;
using VIRA.Mobile.Models;
using VIRA.Mobile.Views;
using System.Threading.Tasks;
using System.Collections.Generic;
using System.Linq;

namespace VIRA.Mobile.Activities;

[Activity(
    MainLauncher = true,
    ConfigurationChanges = ConfigChanges.Orientation | ConfigChanges.ScreenSize | ConfigChanges.KeyboardHidden,
    WindowSoftInputMode = SoftInput.AdjustResize,
    Theme = "@style/AppTheme",
    Label = "VIRA")]
public class MainActivity : Activity
{
    // Static shared instances for cross-Activity access
    public static ContextAnalysisService? SharedContextAnalysis { get; private set; }
    public static SmartAlertService? SharedSmartAlert { get; private set; }
    public static ProductivityScoringService? SharedProductivityScoring { get; private set; }
    public static UserContextCollector? SharedContextCollector { get; private set; }

    private const string TAG = "VIRA_MainActivity";
    private LinearLayout? _chatLayout;
    private ScrollView? _scrollView;
    private EditText? _inputBox;
    private Button? _sendButton;
    private Button? _voiceButton;
    private Button? _plusButton;
    private TextView? _greetingText;
    private TextView? _statusText;
    private HorizontalScrollView? _quickActionsScroll;
    private MainChatViewModel? _viewModel;
    private UnifiedVoiceService? _voiceService;
    private bool _isTyping = false;
    private bool _voiceOutputEnabled = true;
    
    // Native Android TTS (Offline, Zero-Config, 100% Free Indonesian Voice)
    private Android.Speech.Tts.TextToSpeech? _nativeTts;
    private bool _nativeTtsReady = false;
    private Button? _voiceToggleButton;

    // Segmented Navigation Decks (Commercial UI like PIA Eagle GCS)
    private int _currentTabIndex = 0;
    private Button? _tabChatBtn;
    private Button? _tabPiaBtn;
    private Button? _tabDroneBtn;
    private LinearLayout? _chatDeck;
    private ScrollView? _piaDeck;
    private ScrollView? _droneDeck;

    // PIA Views & Services
    private DailyInsightsPanel? _dailyInsightsPanel;
    private ProductivityDashboard? _productivityDashboard;
    private DailyPlanView? _dailyPlanView;
    private ProductivityScoringService? _productivityScoring;
    private DailyPlanningService? _dailyPlanningService;

    // Drone & Wearable Hub Views
    private TextView? _eagleDeckStatusText;
    private TextView? _moonharvestDeckStatusText;
    private TextView? _wearableDeckStatusText;
    private readonly DroneEcosystemService _droneService = new();
    private readonly VIRA.Mobile.Services.RemoteDeviceManagerService _remoteDeviceManager = new();

    private const byte CMD_ARM = 1;
    private const byte CMD_DISARM = 2;
    private const byte CMD_RTL = 3;
    private const byte CMD_TAKEOFF = 4;
    
    // Context service fields
    private UserContextCollector? _contextCollector;
    private ContextAnalysisService? _contextAnalysis;
    private SmartAlertService? _smartAlertService;
    private ProactiveSuggestionService? _proactiveSuggestion;
    private SmartAlertDisplay? _smartAlertDisplay;
    private System.Threading.Timer? _periodicTimer;
    private bool _isInBackground = false;
    private Services.BatteryUpdateReceiver? _batteryReceiver;
    private ViraAssistantOrchestrator? _orchestrator;
    
    // Theme colors
    private string _bgPrimary = "#101622";
    private string _bgSecondary = "#1E293B";
    private string _bgCard = "#0DFFFFFF";
    private string _borderColor = "#1AFFFFFF";
    private string _textPrimary = "#FFFFFF";
    private string _textSecondary = "#94A3B8";
    private string _textTertiary = "#64748B";
    private string _statusBarColor = "#0A1628";
    
    // Sidebar and conversation management
    private ChatHistorySidebar? _sidebar;
    private ConversationManager? _conversationManager;
    private ConversationStorageService? _storageService;
    private FrameLayout? _rootLayout;
    
    // Pintasan tersembunyi ke Command Center: ketuk logo beberapa kali (hanya pintasan UI, bukan mode tersembunyi)
    private int _secretTapCount = 0;
    private long _lastTapTimestamp = 0;
    
    private List<VIRA.Mobile.Models.QuickAction> _quickActions = new()
    {
        new VIRA.Mobile.Models.QuickAction("👋", "Sapa Vira", "greet_me"),
        new VIRA.Mobile.Models.QuickAction("💻", "Node Center", "nodes"),
        new VIRA.Mobile.Models.QuickAction("🛡️", "Cek PC", "check_pc"),
        new VIRA.Mobile.Models.QuickAction("☀️", "Weather", "weather"),
        new VIRA.Mobile.Models.QuickAction("📰", "News", "news"),
        new VIRA.Mobile.Models.QuickAction("❤️", "Band & Sehat", "health_band"),
        new VIRA.Mobile.Models.QuickAction("🔔", "Reminders", "reminder"),
        new VIRA.Mobile.Models.QuickAction("🚗", "Traffic", "traffic"),
        new VIRA.Mobile.Models.QuickAction("☕", "Coffee", "coffee"),
        new VIRA.Mobile.Models.QuickAction("🎵", "Music", "music")
    };
    
    protected override void OnResume()
    {
        base.OnResume();
        
        Android.Util.Log.Info(TAG, "========================================");
        Android.Util.Log.Info(TAG, "OnResume - Reloading API Key and Theme");
        Android.Util.Log.Info(TAG, "========================================");
        
        // Reload theme colors
        LoadThemeColors();
        if (_voiceToggleButton != null)
        {
            _voiceToggleButton.Text = _voiceOutputEnabled ? "🔊" : "🔇";
            _voiceToggleButton.SetTextColor(Android.Graphics.Color.ParseColor(_voiceOutputEnabled ? "#8B5CF6" : _textSecondary));
        }
        
        // Reload API key when returning from Settings
        // This ensures new API key is always loaded
        ReloadApiKey();
        
        // Rebuild UI to apply theme changes
        if (_rootLayout != null)
        {
            _rootLayout.RemoveAllViews();
            BuildUI();
            
            // Reload current conversation messages after UI rebuild
            var currentConversation = _conversationManager?.GetCurrentConversation();
            if (currentConversation != null && currentConversation.Messages.Count > 0)
            {
                Android.Util.Log.Info(TAG, $"🔄 Reloading {currentConversation.Messages.Count} messages from current conversation");
                
                // Display all messages from current conversation
                foreach (var msg in currentConversation.Messages)
                {
                    if (msg.Role == ChatMessageRole.User)
                    {
                        AddUserMessage(msg.Content);
                    }
                    else
                    {
                        AddBotMessage(msg.Content);
                    }
                }
                
                ScrollToBottom();
                Android.Util.Log.Info(TAG, "✅ Messages reloaded successfully");
            }
            else
            {
                // No messages - show welcome message
                Android.Util.Log.Info(TAG, "📝 No messages in conversation - showing welcome message");
                TriggerGreeting(speakVoice: false);
            }
        }

        // Resume context services
        _isInBackground = false;
        _smartAlertDisplay?.Refresh();
        _ = Task.Run(async () =>
        {
            try { if (_contextAnalysis != null) await _contextAnalysis.AnalyzeIfDueAsync(); }
            catch { }
        });
    }
    
    private void LoadThemeColors()
    {
        var prefs = GetSharedPreferences("vira_settings", FileCreationMode.Private);
        var theme = prefs?.GetString("theme_preference", "dark") ?? "dark";
        
        Android.Util.Log.Info(TAG, $"🎨 Loading theme: {theme}");
        
        if (theme == "light")
        {
            // Light theme colors
            _bgPrimary = "#F8FAFC";
            _bgSecondary = "#E2E8F0";
            _bgCard = "#FFFFFF";
            _borderColor = "#CBD5E1";
            _textPrimary = "#0F172A";
            _textSecondary = "#475569";
            _textTertiary = "#94A3B8";
            _statusBarColor = "#E2E8F0";
            
            Android.Util.Log.Info(TAG, "✅ Light theme colors loaded");
        }
        else if (theme == "system")
        {
            // Check system theme
            var uiMode = Resources?.Configuration?.UiMode;
            var isSystemDark = (uiMode & Android.Content.Res.UiMode.NightMask) == Android.Content.Res.UiMode.NightYes;
            
            if (isSystemDark)
            {
                // Dark theme colors (default)
                _bgPrimary = "#101622";
                _bgSecondary = "#1E293B";
                _bgCard = "#0DFFFFFF";
                _borderColor = "#1AFFFFFF";
                _textPrimary = "#FFFFFF";
                _textSecondary = "#94A3B8";
                _textTertiary = "#64748B";
                _statusBarColor = "#0A1628";
                
                Android.Util.Log.Info(TAG, "✅ System theme (dark) colors loaded");
            }
            else
            {
                // Light theme colors
                _bgPrimary = "#F8FAFC";
                _bgSecondary = "#E2E8F0";
                _bgCard = "#FFFFFF";
                _borderColor = "#CBD5E1";
                _textPrimary = "#0F172A";
                _textSecondary = "#475569";
                _textTertiary = "#94A3B8";
                _statusBarColor = "#E2E8F0";
                
                Android.Util.Log.Info(TAG, "✅ System theme (light) colors loaded");
            }
        }
        else
        {
            // Dark theme colors (default)
            _bgPrimary = "#101622";
            _bgSecondary = "#1E293B";
            _bgCard = "#0DFFFFFF";
            _borderColor = "#1AFFFFFF";
            _textPrimary = "#FFFFFF";
            _textSecondary = "#94A3B8";
            _textTertiary = "#64748B";
            _statusBarColor = "#0A1628";
            
            Android.Util.Log.Info(TAG, "✅ Dark theme colors loaded");
        }
    }
    
    protected override void OnPause()
    {
        base.OnPause();
        _isInBackground = true;
    }

    protected override void OnDestroy()
    {
        _periodicTimer?.Dispose();
        _periodicTimer = null;
        _orchestrator?.Dispose();
        _orchestrator = null;
        if (_nativeTts != null)
        {
            try { _nativeTts.Stop(); _nativeTts.Shutdown(); }
            catch { }
            _nativeTts = null;
        }
        // Note: ViraListenerService keeps running after MainActivity is destroyed
        // Call ViraListenerService.Stop(this) only if user explicitly disables it
        if (_batteryReceiver != null)
        {
            try { UnregisterReceiver(_batteryReceiver); }
            catch { }
            _batteryReceiver = null;
        }
        base.OnDestroy();
    }
    
    private void ReloadApiKey()
    {
        try
        {
            var prefs = GetSharedPreferences("vira_settings", FileCreationMode.Private);
            var provider = prefs?.GetString("ai_provider", "gemini");
            
            Android.Util.Log.Info(TAG, $"📖 Reading configuration from SharedPreferences...");
            Android.Util.Log.Info(TAG, $"   Provider: {provider}");
            
            // Get API key based on provider
            string? apiKey = null;
            if (provider == "groq")
            {
                apiKey = prefs?.GetString("groq_api_key", null);
            }
            else if (provider == "openai")
            {
                apiKey = prefs?.GetString("openai_api_key", null);
            }
            else
            {
                apiKey = prefs?.GetString("gemini_api_key", null);
            }
            
            if (!string.IsNullOrEmpty(apiKey))
            {
                Android.Util.Log.Info(TAG, $"✅ Found API Key (length: {apiKey.Length})");
                Android.Util.Log.Info(TAG, $"   First 10 chars: {apiKey.Substring(0, Math.Min(10, apiKey.Length))}...");
                
                // Recreate ViewModel with new API key and provider
                var httpClient = new HttpClient();
                IGeminiService chatService;
                
                if (provider == "groq")
                {
                    Android.Util.Log.Info(TAG, "🚀 Using Groq API (openai/gpt-oss-120b)");
                    var groq = new GroqChatbotService(httpClient);
                    var savedGroqModel = prefs?.GetString("groq_model", null);
                    if (!string.IsNullOrEmpty(savedGroqModel))
                    {
                        if (savedGroqModel.Contains("20B")) groq.SetModel("openai/gpt-oss-20b");
                        else if (savedGroqModel.Contains("Qwen")) groq.SetModel("qwen/qwen3.8-27b");
                        else groq.SetModel("openai/gpt-oss-120b");
                    }
                    chatService = groq;
                }
                else if (provider == "openai")
                {
                    Android.Util.Log.Info(TAG, "🤖 Using OpenAI API (gpt-4o-mini)");
                    chatService = new OpenAIChatbotService(httpClient);
                }
                else
                {
                    Android.Util.Log.Info(TAG, "🤖 Using Gemini API (gemini-2.0-flash)");
                    chatService = new GeminiChatbotService(httpClient);
                }
                
                chatService.SetApiKey(apiKey);
                
                // Reload Gemini key for TTS + STT
                var geminiKeyForVoice = prefs?.GetString("gemini_api_key", null);
                if (_voiceService != null)
                {
                    _voiceService.SetGeminiApiKey(geminiKeyForVoice ?? string.Empty);
                    var geminiVoice = prefs?.GetString("gemini_tts_voice", "Sulafat");
                    _voiceService.SetGeminiVoice(geminiVoice ?? "Sulafat");
                    Android.Util.Log.Info(TAG, $"✅ Gemini voice key reloaded — key: {(string.IsNullOrEmpty(geminiKeyForVoice) ? "not set" : "set")}, voice: {geminiVoice}");
                }
                
                if (_voiceService == null)
                {
                    _voiceService = CreateVoiceService(prefs);
                }
                
                var messageProcessor = CreateMessageProcessor(chatService);
                _viewModel = new MainChatViewModel(messageProcessor, chatService, _voiceService, null);
                
                Android.Util.Log.Info(TAG, $"✅ ViewModel recreated with {provider} provider");
                
                // Update status text
                if (_statusText != null)
                {
                    _statusText.Text = "Vira AI";
                }
            }
            else
            {
                Android.Util.Log.Warn(TAG, $"⚠️ No API Key found for provider: {provider}");
            }
        }
        catch (System.Exception ex)
        {
            Android.Util.Log.Error(TAG, $"❌ Error reloading API Key: {ex.Message}");
            Android.Util.Log.Error(TAG, $"   Stack trace: {ex.StackTrace}");
        }
    }
    
    protected override void OnCreate(Bundle? savedInstanceState)
    {
        base.OnCreate(savedInstanceState);
        
        Android.Util.Log.Info(TAG, "========================================");
        Android.Util.Log.Info(TAG, "OnCreate started - VIRA MainActivity");
        Android.Util.Log.Info(TAG, "========================================");
        
        // Initialize ViewModel directly without relying on Shared.App
        try
        {
            Android.Util.Log.Info(TAG, "Step 1: Creating HttpClient...");
            var httpClient = new HttpClient();
            
            Android.Util.Log.Info(TAG, "Step 2: Loading settings from SharedPreferences...");
            var prefs = GetSharedPreferences("vira_settings", FileCreationMode.Private);
            var provider = prefs?.GetString("ai_provider", "gemini");
            
            // Load voice output setting (default: TRUE for first time)
            // Check if this is first launch (no preference set yet)
            if (!prefs.Contains("voice_output_enabled"))
            {
                // First launch - enable voice by default
                _voiceOutputEnabled = true;
                var editor = prefs?.Edit();
                editor?.PutBoolean("voice_output_enabled", true);
                editor?.Apply();
                Android.Util.Log.Info(TAG, "✅ First launch - Voice output enabled by default");
            }
            else
            {
                // Load saved preference - respect user's choice
                _voiceOutputEnabled = prefs.GetBoolean("voice_output_enabled", true);
                Android.Util.Log.Info(TAG, $"✅ Loaded voice preference from storage: {_voiceOutputEnabled}");
            }
            Android.Util.Log.Info(TAG, $"🔊 Voice output current state: {_voiceOutputEnabled}");
            
            Android.Util.Log.Info(TAG, $"Step 3: Creating ChatService ({provider})...");
            
            // Get API key based on provider
            // Fallback: use Groq if no key is set for current provider
            string? apiKey = null;
            if (provider == "groq")
            {
                apiKey = prefs?.GetString("groq_api_key", null);
            }
            else if (provider == "openai")
            {
                apiKey = prefs?.GetString("openai_api_key", null);
            }
            else
            {
                apiKey = prefs?.GetString("gemini_api_key", null);
            }

            // No key configured: do NOT fall back to any bundled key. User must set it in Settings.
            if (string.IsNullOrEmpty(apiKey))
            {
                apiKey = string.Empty;
                Android.Util.Log.Warn(TAG, $"⚠️ No API key configured for provider '{provider}'. Set it in Settings.");
            }
            
            // Create ChatService based on provider
            IGeminiService chatService;
            
            if (provider == "groq")
            {
                Android.Util.Log.Info(TAG, "🚀 Using Groq API (openai/gpt-oss-120b)");
                var groq = new GroqChatbotService(httpClient);
                var savedGroqModel = prefs?.GetString("groq_model", null);
                if (!string.IsNullOrEmpty(savedGroqModel))
                {
                    if (savedGroqModel.Contains("20B")) groq.SetModel("openai/gpt-oss-20b");
                    else if (savedGroqModel.Contains("Qwen")) groq.SetModel("qwen/qwen3.8-27b");
                    else groq.SetModel("openai/gpt-oss-120b");
                }
                chatService = groq;
            }
            else if (provider == "openai")
            {
                Android.Util.Log.Info(TAG, "🤖 Using OpenAI API (gpt-4o-mini)");
                chatService = new OpenAIChatbotService(httpClient);
            }
            else
            {
                Android.Util.Log.Info(TAG, "🤖 Using Gemini API (gemini-2.0-flash)");
                chatService = new GeminiChatbotService(httpClient);
            }
            
            if (!string.IsNullOrEmpty(apiKey))
            {
                chatService.SetApiKey(apiKey);
                Android.Util.Log.Info(TAG, $"✅ API Key loaded successfully (length: {apiKey.Length})");
            }
            else
            {
                Android.Util.Log.Warn(TAG, $"⚠️ No API Key found for {provider} - user needs to set it in Settings");
            }
            
            Android.Util.Log.Info(TAG, "Step 4: Creating UnifiedVoiceService...");
            _voiceService = CreateVoiceService(prefs);
            
            Android.Util.Log.Info(TAG, "Step 6: Creating ViewModel...");
            var messageProcessor = CreateMessageProcessor(chatService);
            _viewModel = new MainChatViewModel(messageProcessor, chatService, _voiceService, null);
            
            Android.Util.Log.Info(TAG, $"✅ ViewModel initialized successfully with {provider} provider");
        }
        catch (System.Exception ex)
        {
            Android.Util.Log.Error(TAG, $"❌ Error initializing ViewModel: {ex.Message}");
            Android.Util.Log.Error(TAG, $"Stack trace: {ex.StackTrace}");
        }
        
        // Initialize conversation management
        Android.Util.Log.Info(TAG, "Step 7: Initializing conversation management...");
        _storageService = new ConversationStorageService(this);
        _conversationManager = new ConversationManager(_storageService, this);
        
        // Step 8: Run migration if needed
        Android.Util.Log.Info(TAG, "Step 8: Checking for migration...");
        var migrationManager = new MigrationManager(this, _storageService);
        
        // Check if onboarding should be shown
        if (migrationManager.ShouldShowOnboarding())
        {
            Android.Util.Log.Info(TAG, "🎉 First launch - showing onboarding");
            var onboardingIntent = new Intent(this, typeof(OnboardingActivity));
            StartActivity(onboardingIntent);
        }
        
        if (migrationManager.IsFirstLaunch())
        {
            Android.Util.Log.Info(TAG, "🎉 First launch detected - running migration");
            migrationManager.PerformMigration();
        }
        else if (migrationManager.NeedsMigration())
        {
            Android.Util.Log.Info(TAG, $"🔄 Version change detected - running migration from {migrationManager.GetSavedVersion()} to {migrationManager.GetCurrentVersion()}");
            migrationManager.PerformMigration();
        }
        else
        {
            Android.Util.Log.Info(TAG, $"✅ No migration needed - version {migrationManager.GetCurrentVersion()}");
        }
        
        // Load existing conversations (after migration)
        _conversationManager.LoadAllConversations();
        
        // Create or load default conversation
        var currentConversation = _conversationManager.GetCurrentConversation();
        if (currentConversation == null)
        {
            _conversationManager.CreateNewConversation();
            Android.Util.Log.Info(TAG, "✅ Created new default conversation");
        }
        else
        {
            Android.Util.Log.Info(TAG, $"✅ Loaded existing conversation: {currentConversation.Id}");
        }
        
        // Request permissions
        if (Build.VERSION.SdkInt >= BuildVersionCodes.M)
        {
            var wanted = new List<string>
            {
                Android.Manifest.Permission.RecordAudio,
                Android.Manifest.Permission.ReadCalendar,
                Android.Manifest.Permission.ReadContacts,
            };
            if (Build.VERSION.SdkInt >= BuildVersionCodes.Tiramisu) wanted.Add(Android.Manifest.Permission.PostNotifications);
            RequestPermissions(wanted.Where(p => CheckSelfPermission(p) != Android.Content.PM.Permission.Granted).ToArray(), 1);
        }

        // Set status bar color based on theme
        if (Build.VERSION.SdkInt >= BuildVersionCodes.Lollipop)
        {
            Window?.SetStatusBarColor(Android.Graphics.Color.ParseColor(_statusBarColor));
        }
        
        // Step 9: Initialize context services
        Android.Util.Log.Info(TAG, "Step 9: Initializing context services...");
        try
        {
            var weatherHttpClient = new HttpClient();
            var weatherService = new WeatherApiService(weatherHttpClient);
            weatherService.SetApiKey(GetSharedPreferences("vira_settings", FileCreationMode.Private)?.GetString("weather_api_key", "") ?? "");
            var taskManager = TaskManager.Shared;
            _contextCollector = new UserContextCollector(taskManager, weatherService);

            _smartAlertService = new SmartAlertService();

            // chatService is the IGeminiService created in Step 3 above — we need to get it from _viewModel
            // Use the chatService local variable captured in the try block above via CreateMessageProcessor
            // We'll re-read the provider and create a minimal reference via the ViewModel's processor
            // Since chatService is local to the try block, we pass null and set it after
            // ContextAnalysisService accepts IGeminiService — use the one from _viewModel if available
            IGeminiService? contextChatService = null;
            try
            {
                var prefs2 = GetSharedPreferences("vira_settings", FileCreationMode.Private);
                var provider2 = prefs2?.GetString("ai_provider", "groq");
                var httpClient2 = new HttpClient();
                if (provider2 == "groq")
                    contextChatService = new GroqChatbotService(httpClient2);
                else if (provider2 == "openai")
                    contextChatService = new OpenAIChatbotService(httpClient2);
                else
                    contextChatService = new GeminiChatbotService(httpClient2);
                var apiKey2 = prefs2?.GetString(provider2 == "groq" ? "groq_api_key" : provider2 == "openai" ? "openai_api_key" : "gemini_api_key", null);
                apiKey2 ??= string.Empty;
                contextChatService.SetApiKey(apiKey2);
            }
            catch (Exception ex)
            {
                Android.Util.Log.Warn(TAG, $"Context chat service init warning: {ex.Message}");
            }

            _contextAnalysis = new ContextAnalysisService(_contextCollector, contextChatService ?? new GeminiChatbotService(new HttpClient()), _smartAlertService);
            _proactiveSuggestion = new ProactiveSuggestionService(_contextAnalysis, contextChatService ?? new GeminiChatbotService(new HttpClient()));

            // ProductivityScoringService
            var productivityScoring = new ProductivityScoringService(contextChatService ?? new GeminiChatbotService(new HttpClient()));
            _productivityScoring = productivityScoring;
            _dailyPlanningService = new DailyPlanningService(contextChatService ?? new GeminiChatbotService(new HttpClient()), productivityScoring);

            // Expose as static shared instances
            SharedContextAnalysis = _contextAnalysis;
            SharedSmartAlert = _smartAlertService;
            SharedContextCollector = _contextCollector;
            SharedProductivityScoring = productivityScoring;

            // Subscribe to proactive suggestion event
            _proactiveSuggestion.OnSuggestionReady += OnProactiveSuggestionReady;

            Android.Util.Log.Info(TAG, "✅ Context services initialized");
        }
        catch (Exception ex)
        {
            Android.Util.Log.Error(TAG, $"❌ Context services init error: {ex.Message}");
        }

        // Step 10: Start VIRA always-on listener as foreground service
        // (runs even when app is in background / screen off)
        try { Services.HealthAndroidSetup.Init(this); } catch (Exception ex) { Android.Util.Log.Warn(TAG, $"Health init: {ex.Message}"); }

        // Sambung ulang band yang pernah dipasangkan (hanya bila izin Bluetooth sudah ada)
        try
        {
            if (Services.BandConnectionService.HasSavedBand(this) &&
                (Build.VERSION.SdkInt < BuildVersionCodes.S ||
                 CheckSelfPermission(Android.Manifest.Permission.BluetoothConnect) == Android.Content.PM.Permission.Granted))
                Services.BandConnectionService.Start(this);
        }
        catch (Exception ex) { Android.Util.Log.Warn(TAG, $"Band auto-connect: {ex.Message}"); }

        Android.Util.Log.Info(TAG, "Step 10: Starting ViraListenerService...");
        try
        {
            // Subscribe to events from the background service → update UI
            Services.ViraListenerService.OnWakeUp           += greeting =>
                RunOnUiThread(() => AddBotMessage($"👂 {greeting}"));
            Services.ViraListenerService.OnSpeechRecognized += text =>
                RunOnUiThread(() => AddUserMessage(text));
            Services.ViraListenerService.OnResponseReady    += text =>
                RunOnUiThread(() => AddBotMessage(text));

            Services.ViraListenerService.Start(this);
            Android.Util.Log.Info(TAG, "✅ ViraListenerService started — tepuk 2x untuk aktifkan VIRA");
        }
        catch (Exception ex)
        {
            Android.Util.Log.Error(TAG, $"❌ ViraListenerService start error: {ex.Message}");
        }

        // Fire-and-forget: initial context analysis + proactive suggestion on app open
        _ = Task.Run(async () =>
        {
            try
            {
                if (_contextAnalysis != null)
                    await _contextAnalysis.AnalyzeNowAsync();
                if (_proactiveSuggestion != null)
                    await _proactiveSuggestion.OnAppOpenedAsync();
                if (_contextCollector != null && _productivityScoring != null)
                {
                    var snap = await _contextCollector.CollectAsync();
                    await _productivityScoring.CalculateTodayScoreAsync(snap);
                }
            }
            catch (Exception ex)
            {
                Android.Util.Log.Error(TAG, $"Initial analysis error: {ex.Message}");
            }
        });

        // Initialize Native Android TTS fallback (Indonesian)
        InitNativeTts();

        BuildUI();
        
        // Start battery analysis background service
        StartBatteryAnalysisService();

        // Start periodic context analysis timer
        StartPeriodicTimer();

        // Register battery broadcast receiver
        RegisterBatteryReceiver();

        // Fire-and-forget: data retention cleanup (delete conversations older than 30 days)
        _ = Task.Run(() =>
        {
            try { _storageService?.DeleteOldConversations(30); }
            catch (Exception ex) { Android.Util.Log.Error(TAG, $"Data retention cleanup error: {ex.Message}"); }
        });
        
        // Add welcome message on launch with full capabilities
        TriggerGreeting(speakVoice: _voiceOutputEnabled);
        
        Android.Util.Log.Info(TAG, "OnCreate completed");
    }
    
    private void BuildUI()
    {
        try
        {
            // Root layout - FrameLayout to hold main UI and sidebar overlay
            _rootLayout = new FrameLayout(this)
            {
                LayoutParameters = new ViewGroup.LayoutParams(
                    ViewGroup.LayoutParams.MatchParent,
                    ViewGroup.LayoutParams.MatchParent)
            };
            
            // Main layout
            var mainLayout = new LinearLayout(this)
            {
                Orientation = Orientation.Vertical,
                LayoutParameters = new ViewGroup.LayoutParams(
                    ViewGroup.LayoutParams.MatchParent,
                    ViewGroup.LayoutParams.MatchParent)
            };
            mainLayout.SetBackgroundColor(Android.Graphics.Color.ParseColor(_bgPrimary));
            
            // Header
            var header = CreateHeader();
            mainLayout.AddView(header);

            // ── Segmented Navigation Deck (Signature PIA / Eagle GCS Switcher) ──
            var segmentedBar = CreateSegmentedBar();
            mainLayout.AddView(segmentedBar);

            // Deck Container (FrameLayout holds the 3 decks)
            var deckContainer = new FrameLayout(this)
            {
                LayoutParameters = new LinearLayout.LayoutParams(
                    ViewGroup.LayoutParams.MatchParent, 0)
                {
                    Weight = 1
                }
            };

            // 1. Chat Deck
            _chatDeck = CreateChatDeck();
            deckContainer.AddView(_chatDeck);

            // 2. PIA Intelligence & Pilot Score Deck
            _piaDeck = CreatePiaDeck();
            deckContainer.AddView(_piaDeck);

            // 3. Drone & Wearable Hub Deck
            _droneDeck = CreateDroneDeck();
            deckContainer.AddView(_droneDeck);

            mainLayout.AddView(deckContainer);
            SelectTab(0);
            
            // Add main layout to root
            _rootLayout.AddView(mainLayout);
            
            // Initialize and add sidebar
            if (_conversationManager != null)
            {
                _sidebar = new ChatHistorySidebar(this, _conversationManager);
                _sidebar.SetListener(new SidebarListener(this));
                _rootLayout.AddView(_sidebar);
                Android.Util.Log.Info(TAG, "✅ Sidebar initialized and added to layout");
            }
            
            SetContentView(_rootLayout);
        }
        catch (System.Exception ex)
        {
            Android.Util.Log.Error(TAG, $"Error creating UI: {ex.Message}");
        }
    }
    
    private LinearLayout CreateHeader()
    {
        var header = new LinearLayout(this)
        {
            Orientation = Orientation.Vertical,
            LayoutParameters = new LinearLayout.LayoutParams(
                ViewGroup.LayoutParams.MatchParent,
                ViewGroup.LayoutParams.WrapContent)
        };
        
        var headerDrawable = new GradientDrawable();
        headerDrawable.SetColor(Android.Graphics.Color.ParseColor(_bgSecondary));
        header.Background = headerDrawable;
        header.SetPadding(24, 16, 24, 24); // Reduced top padding from 48 to 16
        
        // Top row with menu and settings
        var topRow = new LinearLayout(this)
        {
            Orientation = Orientation.Horizontal,
            LayoutParameters = new LinearLayout.LayoutParams(
                ViewGroup.LayoutParams.MatchParent,
                ViewGroup.LayoutParams.WrapContent)
        };
        topRow.SetGravity(GravityFlags.CenterVertical);
        
        // Menu button - smaller size
        var menuButton = new Button(this)
        {
            Text = "≡",
            LayoutParameters = new LinearLayout.LayoutParams(
                80,  // Reduced from 100
                80)  // Reduced from 100
        };
        menuButton.SetBackgroundColor(Android.Graphics.Color.Transparent);
        menuButton.SetTextColor(Android.Graphics.Color.ParseColor(_textSecondary));
        menuButton.TextSize = 24; // Reduced from 28
        menuButton.SetPadding(0, 0, 0, 0);
        menuButton.Click += OnMenuClick;
        topRow.AddView(menuButton);
        
        // Spacer
        var spacer = new View(this)
        {
            LayoutParameters = new LinearLayout.LayoutParams(0, 0) { Weight = 1 }
        };
        topRow.AddView(spacer);

        // Voice Output Quick Toggle button (1-tap 🔊 / 🔇)
        _voiceToggleButton = new Button(this)
        {
            Text = _voiceOutputEnabled ? "🔊" : "🔇",
            LayoutParameters = new LinearLayout.LayoutParams(80, 80)
            {
                RightMargin = 8
            }
        };
        _voiceToggleButton.SetBackgroundColor(Android.Graphics.Color.Transparent);
        _voiceToggleButton.SetTextColor(Android.Graphics.Color.ParseColor(_voiceOutputEnabled ? "#8B5CF6" : _textSecondary));
        _voiceToggleButton.TextSize = 20;
        _voiceToggleButton.SetPadding(0, 0, 0, 0);
        _voiceToggleButton.Click += OnVoiceToggleClick;
        topRow.AddView(_voiceToggleButton);
        
        // Settings button - smaller size
        var settingsButton = new Button(this)
        {
            Text = "⚙",
            LayoutParameters = new LinearLayout.LayoutParams(
                80,  // Reduced from 100
                80)  // Reduced from 100
        };
        settingsButton.SetBackgroundColor(Android.Graphics.Color.Transparent);
        settingsButton.SetTextColor(Android.Graphics.Color.ParseColor(_textSecondary));
        settingsButton.TextSize = 20; // Reduced from 24
        settingsButton.SetPadding(0, 0, 0, 0);
        settingsButton.Click += OnSettingsClick;
        topRow.AddView(settingsButton);
        
        header.AddView(topRow);
        
        // Greeting text (Secret Multi-Tap Target)
        _greetingText = new TextView(this)
        {
            Text = TimeGreeting.GetGreeting(),
            TextSize = 28, // Slightly smaller
            LayoutParameters = new LinearLayout.LayoutParams(
                ViewGroup.LayoutParams.MatchParent,
                ViewGroup.LayoutParams.WrapContent)
            {
                TopMargin = 12
            }
        };
        _greetingText.SetTextColor(Android.Graphics.Color.ParseColor(_textPrimary));
        _greetingText.SetTypeface(null, Android.Graphics.TypefaceStyle.Bold);
        _greetingText.Clickable = true;
        _greetingText.Click += OnSecretTitleClicked;
        header.AddView(_greetingText);
        
        // Status row - simplified without voice toggle
        var statusRow = new LinearLayout(this)
        {
            Orientation = Orientation.Horizontal,
            LayoutParameters = new LinearLayout.LayoutParams(
                ViewGroup.LayoutParams.MatchParent,
                ViewGroup.LayoutParams.WrapContent)
            {
                TopMargin = 12
            }
        };
        statusRow.SetGravity(GravityFlags.CenterVertical);
        
        // Status indicator (purple dot)
        var statusDot = new View(this)
        {
            LayoutParameters = new LinearLayout.LayoutParams(12, 12) // Slightly smaller
            {
                RightMargin = 12
            }
        };
        var dotDrawable = new GradientDrawable();
        dotDrawable.SetShape(ShapeType.Oval);
        dotDrawable.SetColor(Android.Graphics.Color.ParseColor("#8B5CF6"));
        statusDot.Background = dotDrawable;
        statusRow.AddView(statusDot);
        
        _statusText = new TextView(this)
        {
            Text = "Vira AI",
            TextSize = 13,
            LayoutParameters = new LinearLayout.LayoutParams(
                ViewGroup.LayoutParams.WrapContent,
                ViewGroup.LayoutParams.WrapContent)
        };
        _statusText.SetTextColor(Android.Graphics.Color.ParseColor(_textSecondary));
        _statusText.Clickable = true;
        _statusText.Click += OnSecretTitleClicked;
        statusRow.AddView(_statusText);
        
        header.AddView(statusRow);
        
        return header;
    }

    private LinearLayout CreateSegmentedBar()
    {
        var bar = new LinearLayout(this)
        {
            Orientation = Orientation.Horizontal,
            LayoutParameters = new LinearLayout.LayoutParams(
                ViewGroup.LayoutParams.MatchParent,
                ViewGroup.LayoutParams.WrapContent)
            {
                LeftMargin = 20,
                RightMargin = 20,
                TopMargin = 8,
                BottomMargin = 8
            }
        };

        var barBg = new GradientDrawable();
        barBg.SetColor(Android.Graphics.Color.ParseColor("#0F172A"));
        barBg.SetCornerRadius(30);
        barBg.SetStroke(2, Android.Graphics.Color.ParseColor("#1E293B"));
        bar.Background = barBg;
        bar.SetPadding(8, 8, 8, 8);

        _tabChatBtn = CreateTabButton("💬 Obrolan AI", 0);
        _tabPiaBtn = CreateTabButton("📊 PIA Intelijen", 1);
        _tabDroneBtn = CreateTabButton("🛸 Drone & Hub", 2);

        bar.AddView(_tabChatBtn, new LinearLayout.LayoutParams(0, 76) { Weight = 1 });
        bar.AddView(_tabPiaBtn, new LinearLayout.LayoutParams(0, 76) { Weight = 1, LeftMargin = 4, RightMargin = 4 });
        bar.AddView(_tabDroneBtn, new LinearLayout.LayoutParams(0, 76) { Weight = 1 });

        UpdateTabStyles();
        return bar;
    }

    private Button CreateTabButton(string label, int index)
    {
        var btn = new Button(this)
        {
            Text = label,
            TextSize = 13,
            LayoutParameters = new LinearLayout.LayoutParams(0, 76) { Weight = 1 }
        };
        btn.SetAllCaps(false);
        btn.SetPadding(0, 0, 0, 0);
        btn.Click += (s, e) => SelectTab(index);
        return btn;
    }

    public void SelectTab(int index)
    {
        _currentTabIndex = index;
        RunOnUiThread(() =>
        {
            UpdateTabStyles();
            if (_chatDeck != null) _chatDeck.Visibility = index == 0 ? ViewStates.Visible : ViewStates.Gone;
            if (_piaDeck != null) _piaDeck.Visibility = index == 1 ? ViewStates.Visible : ViewStates.Gone;
            if (_droneDeck != null) _droneDeck.Visibility = index == 2 ? ViewStates.Visible : ViewStates.Gone;

            if (index == 1)
            {
                _ = Task.Run(async () =>
                {
                    try
                    {
                        if (_contextCollector != null && _productivityScoring != null)
                        {
                            var snap = await _contextCollector.CollectAsync();
                            await _productivityScoring.CalculateTodayScoreAsync(snap);
                            RunOnUiThread(() => _productivityDashboard?.RefreshUI());

                            if (_dailyPlanningService != null)
                            {
                                var plan = await _dailyPlanningService.GeneratePlanAsync(snap);
                                RunOnUiThread(() => _dailyPlanView?.UpdatePlan(plan));
                            }
                        }
                    }
                    catch (Exception ex)
                    {
                        Android.Util.Log.Warn(TAG, $"PIA Tab auto-refresh: {ex.Message}");
                    }
                });
            }
            else if (index == 2)
            {
                _ = Task.Run(async () =>
                {
                    try
                    {
                        var eagle = await _droneService.GetEagleStatusAsync();
                        var moon = await _droneService.GetMoonharvestStatusAsync();
                        RunOnUiThread(() =>
                        {
                            if (_eagleDeckStatusText != null)
                            {
                                _eagleDeckStatusText.Text = eagle.IsRunning ? "🟢 RUNNING (Port 5000)" : "⚪ OFFLINE (Siap dijalankan)";
                                _eagleDeckStatusText.SetTextColor(Android.Graphics.Color.ParseColor(eagle.IsRunning ? "#22C55E" : "#94A3B8"));
                            }
                            if (_moonharvestDeckStatusText != null)
                            {
                                string fhi = moon.FieldHealthIndex.HasValue ? $" (FHI: {moon.FieldHealthIndex.Value:F1}%)" : "";
                                _moonharvestDeckStatusText.Text = moon.IsRunning ? $"🟢 RUNNING{fhi}" : "⚪ STANDBY";
                                _moonharvestDeckStatusText.SetTextColor(Android.Graphics.Color.ParseColor(moon.IsRunning ? "#22C55E" : "#94A3B8"));
                            }
                        });
                    }
                    catch { }
                });
            }
        });
    }

    private void UpdateTabStyles()
    {
        SetTabStyle(_tabChatBtn, _currentTabIndex == 0);
        SetTabStyle(_tabPiaBtn, _currentTabIndex == 1);
        SetTabStyle(_tabDroneBtn, _currentTabIndex == 2);
    }

    private void SetTabStyle(Button? btn, bool isSelected)
    {
        if (btn == null) return;
        var bg = new GradientDrawable();
        if (isSelected)
        {
            bg.SetOrientation(GradientDrawable.Orientation.LeftRight);
            bg.SetColors(new int[] { Android.Graphics.Color.ParseColor("#8B5CF6"), Android.Graphics.Color.ParseColor("#6366F1") });
            bg.SetCornerRadius(24);
            btn.Background = bg;
            btn.SetTextColor(Android.Graphics.Color.White);
            btn.SetTypeface(null, Android.Graphics.TypefaceStyle.Bold);
        }
        else
        {
            bg.SetColor(Android.Graphics.Color.Transparent);
            bg.SetCornerRadius(24);
            btn.Background = bg;
            btn.SetTextColor(Android.Graphics.Color.ParseColor("#94A3B8"));
            btn.SetTypeface(null, Android.Graphics.TypefaceStyle.Normal);
        }
    }

    private LinearLayout CreateChatDeck()
    {
        var deck = new LinearLayout(this)
        {
            Orientation = Orientation.Vertical,
            LayoutParameters = new FrameLayout.LayoutParams(
                ViewGroup.LayoutParams.MatchParent,
                ViewGroup.LayoutParams.MatchParent)
        };

        // SmartAlertDisplay — between header and chat area
        if (_smartAlertService != null)
        {
            _smartAlertDisplay = new SmartAlertDisplay(this, _smartAlertService);
            _smartAlertDisplay.LayoutParameters = new LinearLayout.LayoutParams(
                ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.WrapContent);
            deck.AddView(_smartAlertDisplay);
        }

        // Chat area
        _scrollView = new ScrollView(this)
        {
            LayoutParameters = new LinearLayout.LayoutParams(
                ViewGroup.LayoutParams.MatchParent,
                0)
            {
                Weight = 1
            }
        };

        _chatLayout = new LinearLayout(this)
        {
            Orientation = Orientation.Vertical,
            LayoutParameters = new ViewGroup.LayoutParams(
                ViewGroup.LayoutParams.MatchParent,
                ViewGroup.LayoutParams.WrapContent)
        };
        _chatLayout.SetPadding(32, 24, 32, 24);

        _scrollView.AddView(_chatLayout);
        deck.AddView(_scrollView);

        // Quick Actions
        var quickActions = CreateQuickActions();
        deck.AddView(quickActions);

        // Input area
        var inputLayout = CreateInputArea();
        deck.AddView(inputLayout);

        return deck;
    }

    private ScrollView CreatePiaDeck()
    {
        var scroll = new ScrollView(this)
        {
            LayoutParameters = new FrameLayout.LayoutParams(
                ViewGroup.LayoutParams.MatchParent,
                ViewGroup.LayoutParams.MatchParent),
            Visibility = ViewStates.Gone
        };

        var content = new LinearLayout(this)
        {
            Orientation = Orientation.Vertical,
            LayoutParameters = new ViewGroup.LayoutParams(
                ViewGroup.LayoutParams.MatchParent,
                ViewGroup.LayoutParams.WrapContent)
        };
        content.SetPadding(24, 20, 24, 40);

        // Header Banner Card
        var bannerCard = new LinearLayout(this)
        {
            Orientation = Orientation.Vertical,
            LayoutParameters = new LinearLayout.LayoutParams(
                ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.WrapContent)
            {
                BottomMargin = 20
            }
        };
        var bannerBg = new GradientDrawable();
        bannerBg.SetColor(Android.Graphics.Color.ParseColor("#1E1B4B")); // Deep indigo
        bannerBg.SetCornerRadius(24);
        bannerBg.SetStroke(2, Android.Graphics.Color.ParseColor("#6366F1"));
        bannerCard.Background = bannerBg;
        bannerCard.SetPadding(24, 20, 24, 20);

        var bannerTitleRow = new LinearLayout(this) { Orientation = Orientation.Horizontal };
        bannerTitleRow.SetGravity(GravityFlags.CenterVertical);

        var bannerIcon = new TextView(this) { Text = "📊", TextSize = 22 };
        bannerTitleRow.AddView(bannerIcon);

        var bannerTitle = new TextView(this)
        {
            Text = "PIA Intelijen & Pilot Score",
            TextSize = 18,
            LayoutParameters = new LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WrapContent) { Weight = 1, LeftMargin = 16 }
        };
        bannerTitle.SetTextColor(Android.Graphics.Color.ParseColor("#FFFFFF"));
        bannerTitle.SetTypeface(null, Android.Graphics.TypefaceStyle.Bold);
        bannerTitleRow.AddView(bannerTitle);

        var analyzeBtn = new Button(this)
        {
            Text = "⚡ Analisis",
            TextSize = 12,
            LayoutParameters = new LinearLayout.LayoutParams(ViewGroup.LayoutParams.WrapContent, 72)
        };
        var btnBg = new GradientDrawable();
        btnBg.SetColor(Android.Graphics.Color.ParseColor("#6366F1"));
        btnBg.SetCornerRadius(36);
        analyzeBtn.Background = btnBg;
        analyzeBtn.SetTextColor(Android.Graphics.Color.White);
        analyzeBtn.SetPadding(24, 0, 24, 0);
        analyzeBtn.Click += async (s, e) =>
        {
            Toast.MakeText(this, "🔄 Menjalankan analisis intelijen...", ToastLength.Short)?.Show();
            if (_contextAnalysis != null) await _contextAnalysis.AnalyzeNowAsync();
            if (_contextCollector != null && _productivityScoring != null)
            {
                var snap = await _contextCollector.CollectAsync();
                await _productivityScoring.CalculateTodayScoreAsync(snap);
                _productivityDashboard?.RefreshUI();
                if (_dailyPlanningService != null)
                {
                    var plan = await _dailyPlanningService.GeneratePlanAsync(snap);
                    _dailyPlanView?.UpdatePlan(plan);
                }
            }
            Toast.MakeText(this, "✅ Analisis selesai & skor diperbarui!", ToastLength.Short)?.Show();
        };
        bannerTitleRow.AddView(analyzeBtn);
        bannerCard.AddView(bannerTitleRow);

        var bannerDesc = new TextView(this)
        {
            Text = "Sistem adaptasi penuh dari Eagle GCS PIA: Memantau status psikofisik, anomali aktivitas, skor pilot 0-100 (A+), dan rekomendasi fokus harian.",
            TextSize = 12,
            LayoutParameters = new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.WrapContent) { TopMargin = 10 }
        };
        bannerDesc.SetTextColor(Android.Graphics.Color.ParseColor("#C7D2FE"));
        bannerCard.AddView(bannerDesc);

        content.AddView(bannerCard);

        // 1. DailyInsightsPanel
        if (_contextAnalysis != null)
        {
            var insightCard = new LinearLayout(this)
            {
                Orientation = Orientation.Vertical,
                LayoutParameters = new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.WrapContent) { BottomMargin = 20 }
            };
            var icBg = new GradientDrawable();
            icBg.SetColor(Android.Graphics.Color.ParseColor("#16213E"));
            icBg.SetCornerRadius(24);
            icBg.SetStroke(2, Android.Graphics.Color.ParseColor("#256AF4"));
            insightCard.Background = icBg;
            insightCard.SetPadding(16, 16, 16, 16);

            _dailyInsightsPanel = new DailyInsightsPanel(this, _contextAnalysis);
            insightCard.AddView(_dailyInsightsPanel);
            content.AddView(insightCard);
        }

        // 2. ProductivityDashboard
        if (_productivityScoring != null)
        {
            var scoreCard = new LinearLayout(this)
            {
                Orientation = Orientation.Vertical,
                LayoutParameters = new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.WrapContent) { BottomMargin = 20 }
            };
            var scBg = new GradientDrawable();
            scBg.SetColor(Android.Graphics.Color.ParseColor("#0F3460"));
            scBg.SetCornerRadius(24);
            scBg.SetStroke(2, Android.Graphics.Color.ParseColor("#00ADB5"));
            scoreCard.Background = scBg;
            scoreCard.SetPadding(16, 16, 16, 16);

            _productivityDashboard = new ProductivityDashboard(this, _productivityScoring);
            scoreCard.AddView(_productivityDashboard);
            content.AddView(scoreCard);
        }

        // 3. DailyPlanView
        if (_dailyPlanningService != null)
        {
            var planCard = new LinearLayout(this)
            {
                Orientation = Orientation.Vertical,
                LayoutParameters = new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.WrapContent) { BottomMargin = 20 }
            };
            var pcBg = new GradientDrawable();
            pcBg.SetColor(Android.Graphics.Color.ParseColor("#1A1A2E"));
            pcBg.SetCornerRadius(24);
            pcBg.SetStroke(2, Android.Graphics.Color.ParseColor("#E94560"));
            planCard.Background = pcBg;
            planCard.SetPadding(16, 16, 16, 16);

            _dailyPlanView = new DailyPlanView(this, _dailyPlanningService);
            planCard.AddView(_dailyPlanView);
            content.AddView(planCard);
        }

        scroll.AddView(content);
        return scroll;
    }

    private ScrollView CreateDroneDeck()
    {
        var scroll = new ScrollView(this)
        {
            LayoutParameters = new FrameLayout.LayoutParams(
                ViewGroup.LayoutParams.MatchParent,
                ViewGroup.LayoutParams.MatchParent),
            Visibility = ViewStates.Gone
        };

        var content = new LinearLayout(this)
        {
            Orientation = Orientation.Vertical,
            LayoutParameters = new ViewGroup.LayoutParams(
                ViewGroup.LayoutParams.MatchParent,
                ViewGroup.LayoutParams.WrapContent)
        };
        content.SetPadding(24, 20, 24, 40);

        // Header Banner Card
        var banner = CreateDeckCard("#1E293B", "#38BDF8");
        var bTitle = new TextView(this) { Text = "🛸 UAV Mission & Hardware Hub", TextSize = 18 };
        bTitle.SetTextColor(Android.Graphics.Color.White);
        bTitle.SetTypeface(null, Android.Graphics.TypefaceStyle.Bold);
        var bDesc = new TextView(this) { Text = "Pusat kendali ekosistem drone Eagle GCS, wearable LilyGO T3 LoRa, Moonharvest AI vision, dan remote desktop node.", TextSize = 12 };
        bDesc.SetTextColor(Android.Graphics.Color.ParseColor("#94A3B8"));
        bDesc.LayoutParameters = new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.WrapContent) { TopMargin = 8 };
        banner.AddView(bTitle);
        banner.AddView(bDesc);
        content.AddView(banner);

        // Card 1: Eagle GCS
        var eagleCard = CreateDeckCard("#111827", "#3B82F6");
        var eHeader = new TextView(this) { Text = "🦅 Eagle Ground Control Station", TextSize = 16 };
        eHeader.SetTextColor(Android.Graphics.Color.White);
        eHeader.SetTypeface(null, Android.Graphics.TypefaceStyle.Bold);
        eagleCard.AddView(eHeader);

        _eagleDeckStatusText = new TextView(this) { Text = "Memeriksa status...", TextSize = 12 };
        _eagleDeckStatusText.SetTextColor(Android.Graphics.Color.ParseColor("#94A3B8"));
        _eagleDeckStatusText.LayoutParameters = new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.WrapContent) { TopMargin = 6, BottomMargin = 12 };
        eagleCard.AddView(_eagleDeckStatusText);

        var eBtnRow = new LinearLayout(this) { Orientation = Orientation.Horizontal };
        var btnHud = CreateDeckButton("🚀 Buka Telemetry HUD", "#3B82F6");
        btnHud.Click += (s, e) => LaunchEagleDashboard(null);
        var btnQuick = CreateDeckButton("⚡ Quick Actions", "#6366F1");
        btnQuick.Click += (s, e) => ShowEagleQuickActionsDialog(null);
        eBtnRow.AddView(btnHud, new LinearLayout.LayoutParams(0, 80) { Weight = 1, RightMargin = 8 });
        eBtnRow.AddView(btnQuick, new LinearLayout.LayoutParams(0, 80) { Weight = 1 });
        eagleCard.AddView(eBtnRow);

        var eStartStopRow = new LinearLayout(this) { Orientation = Orientation.Horizontal };
        eStartStopRow.LayoutParameters = new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.WrapContent) { TopMargin = 8 };
        var btnStartEagle = CreateDeckButton("▶ Start Eagle", "#10B981");
        btnStartEagle.Click += async (s, e) =>
        {
            Toast.MakeText(this, "Memulai Eagle GCS...", ToastLength.Short)?.Show();
            var res = await _droneService.StartEagleGcsAsync();
            Toast.MakeText(this, res.Message, ToastLength.Short)?.Show();
            if (_eagleDeckStatusText != null) _eagleDeckStatusText.Text = res.IsRunning ? "🟢 RUNNING (Port 5000)" : "🔴 GAGAL";
        };
        var btnStopEagle = CreateDeckButton("⏹ Stop Eagle", "#EF4444");
        btnStopEagle.Click += async (s, e) =>
        {
            await _droneService.StopEagleGcsAsync();
            Toast.MakeText(this, "Eagle GCS dihentikan.", ToastLength.Short)?.Show();
            if (_eagleDeckStatusText != null) _eagleDeckStatusText.Text = "⚪ OFFLINE";
        };
        eStartStopRow.AddView(btnStartEagle, new LinearLayout.LayoutParams(0, 72) { Weight = 1, RightMargin = 8 });
        eStartStopRow.AddView(btnStopEagle, new LinearLayout.LayoutParams(0, 72) { Weight = 1 });
        eagleCard.AddView(eStartStopRow);
        content.AddView(eagleCard);

        // Card 2: LilyGO T3 Wearable LoRa Bridge
        var wearCard = CreateDeckCard("#18181B", "#A855F7");
        var wHeader = new TextView(this) { Text = "⌚ LilyGO T3 LoRa 915MHz Smart Watch", TextSize = 16 };
        wHeader.SetTextColor(Android.Graphics.Color.White);
        wHeader.SetTypeface(null, Android.Graphics.TypefaceStyle.Bold);
        wearCard.AddView(wHeader);

        _wearableDeckStatusText = new TextView(this) { Text = "🟢 LoRa Telemetry Broadcast (UDP 14555) Siap", TextSize = 12 };
        _wearableDeckStatusText.SetTextColor(Android.Graphics.Color.ParseColor("#22C55E"));
        _wearableDeckStatusText.LayoutParameters = new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.WrapContent) { TopMargin = 6, BottomMargin = 12 };
        wearCard.AddView(_wearableDeckStatusText);

        var wBtnRow = new LinearLayout(this) { Orientation = Orientation.Horizontal };
        var btnPingWear = CreateDeckButton("📡 Ping Wearable", "#8B5CF6");
        btnPingWear.Click += (s, e) => SendWearableCommand(CMD_ARM);
        var btnVibe = CreateDeckButton("📳 Getar Jam (Alert)", "#EC4899");
        btnVibe.Click += (s, e) => SendWearableCommand(CMD_RTL);
        wBtnRow.AddView(btnPingWear, new LinearLayout.LayoutParams(0, 80) { Weight = 1, RightMargin = 8 });
        wBtnRow.AddView(btnVibe, new LinearLayout.LayoutParams(0, 80) { Weight = 1 });
        wearCard.AddView(wBtnRow);
        content.AddView(wearCard);

        // Card 3: Moonharvest
        var moonCard = CreateDeckCard("#132A13", "#22C55E");
        var mHeader = new TextView(this) { Text = "🌾 Moonharvest Agricultural AI Drone", TextSize = 16 };
        mHeader.SetTextColor(Android.Graphics.Color.White);
        mHeader.SetTypeface(null, Android.Graphics.TypefaceStyle.Bold);
        moonCard.AddView(mHeader);

        _moonharvestDeckStatusText = new TextView(this) { Text = "Memeriksa status...", TextSize = 12 };
        _moonharvestDeckStatusText.SetTextColor(Android.Graphics.Color.ParseColor("#94A3B8"));
        _moonharvestDeckStatusText.LayoutParameters = new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.WrapContent) { TopMargin = 6, BottomMargin = 12 };
        moonCard.AddView(_moonharvestDeckStatusText);

        var mBtnRow = new LinearLayout(this) { Orientation = Orientation.Horizontal };
        var btnStartMoon = CreateDeckButton("▶ Mulai Deteksi", "#16A34A");
        btnStartMoon.Click += async (s, e) =>
        {
            Toast.MakeText(this, "Memulai deteksi Moonharvest...", ToastLength.Short)?.Show();
            var res = await _droneService.StartMoonharvestDemoAsync();
            Toast.MakeText(this, res.Message, ToastLength.Short)?.Show();
            if (_moonharvestDeckStatusText != null) _moonharvestDeckStatusText.Text = res.IsRunning ? "🟢 RUNNING" : "🔴 GAGAL";
        };
        var btnStopMoon = CreateDeckButton("⏹ Berhenti", "#DC2626");
        btnStopMoon.Click += async (s, e) =>
        {
            await _droneService.StopMoonharvestAsync();
            Toast.MakeText(this, "Moonharvest dihentikan.", ToastLength.Short)?.Show();
            if (_moonharvestDeckStatusText != null) _moonharvestDeckStatusText.Text = "⚪ STANDBY";
        };
        mBtnRow.AddView(btnStartMoon, new LinearLayout.LayoutParams(0, 72) { Weight = 1, RightMargin = 8 });
        mBtnRow.AddView(btnStopMoon, new LinearLayout.LayoutParams(0, 72) { Weight = 1 });
        moonCard.AddView(mBtnRow);
        content.AddView(moonCard);

        // Card 4: Remote Node Center
        var nodeCard = CreateDeckCard("#1E293B", "#64748B");
        var nHeader = new TextView(this) { Text = "💻 Remote VIRA Lite Nodes", TextSize = 16 };
        nHeader.SetTextColor(Android.Graphics.Color.White);
        nHeader.SetTypeface(null, Android.Graphics.TypefaceStyle.Bold);
        nodeCard.AddView(nHeader);

        var nDesc = new TextView(this) { Text = "Kontrol PC/Laptop Linux, Windows, & Android dari tablet VIRA secara hidden.", TextSize = 12 };
        nDesc.SetTextColor(Android.Graphics.Color.ParseColor("#94A3B8"));
        nDesc.LayoutParameters = new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.WrapContent) { TopMargin = 4, BottomMargin = 12 };
        nodeCard.AddView(nDesc);

        var nBtnRow = new LinearLayout(this) { Orientation = Orientation.Horizontal };
        var btnTerm = CreateDeckButton("💻 Terminal CLI", "#0EA5E9");
        btnTerm.Click += (s, e) =>
        {
            var intent = new Intent(this, typeof(RemoteTerminalActivity));
            intent.PutExtra("deviceId", "all");
            intent.PutExtra("deviceAlias", "Linux PC");
            intent.PutExtra("deviceOS", "Linux");
            StartActivity(intent);
        };
        var btnFm = CreateDeckButton("📁 File Manager", "#8B5CF6");
        btnFm.Click += (s, e) => LaunchRemoteFileManager(null, null);
        var btnCc = CreateDeckButton("⚙ Hub Node", "#64748B");
        btnCc.Click += (s, e) =>
        {
            var intent = new Intent(this, typeof(CommandCenterActivity));
            StartActivity(intent);
        };
        nBtnRow.AddView(btnTerm, new LinearLayout.LayoutParams(0, 76) { Weight = 1, RightMargin = 6 });
        nBtnRow.AddView(btnFm, new LinearLayout.LayoutParams(0, 76) { Weight = 1, RightMargin = 6 });
        nBtnRow.AddView(btnCc, new LinearLayout.LayoutParams(0, 76) { Weight = 1 });
        nodeCard.AddView(nBtnRow);
        content.AddView(nodeCard);

        scroll.AddView(content);
        return scroll;
    }

    private LinearLayout CreateDeckCard(string bgColorHex, string borderColorHex)
    {
        var card = new LinearLayout(this)
        {
            Orientation = Orientation.Vertical,
            LayoutParameters = new LinearLayout.LayoutParams(
                ViewGroup.LayoutParams.MatchParent,
                ViewGroup.LayoutParams.WrapContent)
            {
                BottomMargin = 16
            }
        };
        var bg = new GradientDrawable();
        bg.SetColor(Android.Graphics.Color.ParseColor(bgColorHex));
        bg.SetCornerRadius(24);
        bg.SetStroke(2, Android.Graphics.Color.ParseColor(borderColorHex));
        card.Background = bg;
        card.SetPadding(20, 20, 20, 20);
        return card;
    }

    private Button CreateDeckButton(string text, string colorHex)
    {
        var btn = new Button(this)
        {
            Text = text,
            TextSize = 13
        };
        var bg = new GradientDrawable();
        bg.SetColor(Android.Graphics.Color.ParseColor(colorHex));
        bg.SetCornerRadius(18);
        btn.Background = bg;
        btn.SetTextColor(Android.Graphics.Color.White);
        btn.SetAllCaps(false);
        btn.SetPadding(16, 0, 16, 0);
        return btn;
    }

    private void OnVoiceToggleClick(object? sender, EventArgs e)
    {
        _voiceOutputEnabled = !_voiceOutputEnabled;
        var prefs = GetSharedPreferences("vira_settings", FileCreationMode.Private);
        var editor = prefs?.Edit();
        editor?.PutBoolean("voice_output_enabled", _voiceOutputEnabled);
        editor?.Apply();

        if (_voiceToggleButton != null)
        {
            _voiceToggleButton.Text = _voiceOutputEnabled ? "🔊" : "🔇";
            _voiceToggleButton.SetTextColor(Android.Graphics.Color.ParseColor(_voiceOutputEnabled ? "#8B5CF6" : _textSecondary));
        }

        if (!_voiceOutputEnabled)
        {
            try { _nativeTts?.Stop(); } catch { }
        }

        Toast.MakeText(this, _voiceOutputEnabled ? "🔊 Output Suara VIRA Diaktifkan" : "🔇 Output Suara VIRA Dimatikan", ToastLength.Short)?.Show();
    }

    private void InitNativeTts()
    {
        try
        {
            _nativeTts = new Android.Speech.Tts.TextToSpeech(this, new TtsInitListener(status =>
            {
                if (status == Android.Speech.Tts.OperationResult.Success)
                {
                    try
                    {
                        var locResult = _nativeTts?.SetLanguage(new Java.Util.Locale("id", "ID"));
                        if (locResult == Android.Speech.Tts.LanguageAvailableResult.MissingData ||
                            locResult == Android.Speech.Tts.LanguageAvailableResult.NotSupported)
                        {
                            _nativeTts?.SetLanguage(Java.Util.Locale.Default);
                        }
                        _nativeTts?.SetPitch(1.05f);
                        _nativeTts?.SetSpeechRate(1.0f);
                        _nativeTtsReady = true;
                        Android.Util.Log.Info(TAG, "🔊 Native Android TextToSpeech initialized successfully (id-ID)");
                    }
                    catch (Exception ex)
                    {
                        Android.Util.Log.Warn(TAG, $"Native TTS language setup warning: {ex.Message}");
                    }
                }
                else
                {
                    Android.Util.Log.Warn(TAG, $"Native TTS init failed with status: {status}");
                }
            }));
        }
        catch (Exception ex)
        {
            Android.Util.Log.Error(TAG, $"InitNativeTts exception: {ex.Message}");
        }
    }

    private void SpeakNativeTts(string text)
    {
        if (_nativeTts == null || !_nativeTtsReady || !_voiceOutputEnabled) return;
        try
        {
            RunOnUiThread(() =>
            {
                if (Build.VERSION.SdkInt >= BuildVersionCodes.Lollipop)
                {
                    _nativeTts.Speak(text, Android.Speech.Tts.QueueMode.Flush, null, "VIRA_TTS_" + Guid.NewGuid().ToString("N"));
                }
                else
                {
                    _nativeTts.Speak(text, Android.Speech.Tts.QueueMode.Flush, null);
                }
            });
        }
        catch (Exception ex)
        {
            Android.Util.Log.Error(TAG, $"SpeakNativeTts error: {ex.Message}");
        }
    }

    private void SendWearableCommand(byte cmdId)
    {
        _ = Task.Run(() =>
        {
            try
            {
                using var client = new System.Net.Sockets.UdpClient();
                var buf = new byte[10];
                buf[0] = 0xAA;
                buf[1] = 0x55;
                buf[2] = 0x02; // MSG_TYPE_COMMAND
                buf[3] = cmdId;
                // compute crc16
                ushort crc = 0xFFFF;
                for (int i = 0; i < 8; i++)
                {
                    crc ^= (ushort)(buf[i] << 8);
                    for (int j = 0; j < 8; j++)
                    {
                        if ((crc & 0x8000) != 0)
                            crc = (ushort)((crc << 1) ^ 0x1021);
                        else
                            crc = (ushort)(crc << 1);
                    }
                }
                buf[8] = (byte)(crc & 0xFF);
                buf[9] = (byte)((crc >> 8) & 0xFF);
                client.Send(buf, buf.Length, "127.0.0.1", 14555);
                RunOnUiThread(() => Toast.MakeText(this, $"⌚ Sinyal LoRa dikirim ke LilyGO T3 (Cmd: {cmdId})", ToastLength.Short)?.Show());
            }
            catch (Exception ex)
            {
                Android.Util.Log.Warn(TAG, $"Wearable command error: {ex.Message}");
            }
        });
    }
    
    private void OnSecretTitleClicked(object? sender, System.EventArgs e)
    {
        var now = System.DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        if (now - _lastTapTimestamp < 1500)
        {
            _secretTapCount++;
        }
        else
        {
            _secretTapCount = 1;
        }
        _lastTapTimestamp = now;

        // When 5 rapid taps are reached, prompt for Master PIN
        if (_secretTapCount >= 5)
        {
            _secretTapCount = 0;
            PromptMasterPin();
        }
    }

    private void PromptMasterPin()
    {
        var prefs = GetSharedPreferences("vira_settings", FileCreationMode.Private);
        var savedPin = prefs?.GetString("vira_master_pin", "1234") ?? "1234";

        var builder = new AlertDialog.Builder(this);
        builder.SetTitle("🔒 Security Authentication");

        var pinInput = new EditText(this)
        {
            Hint = "Enter Master PIN",
            InputType = Android.Text.InputTypes.ClassNumber | Android.Text.InputTypes.NumberVariationPassword
        };
        builder.SetView(pinInput);

        builder.SetPositiveButton("Authenticate", (s, e) =>
        {
            var entered = pinInput.Text?.Trim();
            if (entered == savedPin)
            {
                var intent = new Intent(this, typeof(CommandCenterActivity));
                StartActivity(intent);
            }
            else
            {
                Toast.MakeText(this, "Authentication Failed", ToastLength.Short)?.Show();
            }
        });

        builder.SetNegativeButton("Cancel", (s, e) => { });
        builder.Show();
    }
    
    private HorizontalScrollView CreateQuickActions()
    {
        _quickActionsScroll = new HorizontalScrollView(this)
        {
            LayoutParameters = new LinearLayout.LayoutParams(
                ViewGroup.LayoutParams.MatchParent,
                ViewGroup.LayoutParams.WrapContent)
            {
                TopMargin = 16,
                BottomMargin = 16
            }
        };
        _quickActionsScroll.HorizontalScrollBarEnabled = false;
        
        var container = new LinearLayout(this)
        {
            Orientation = Orientation.Horizontal,
            LayoutParameters = new ViewGroup.LayoutParams(
                ViewGroup.LayoutParams.WrapContent,
                ViewGroup.LayoutParams.WrapContent)
        };
        container.SetPadding(32, 0, 32, 0);
        
        foreach (var action in _quickActions)
        {
            var chip = CreateQuickActionChip(action);
            container.AddView(chip);
        }
        
        _quickActionsScroll.AddView(container);
        return _quickActionsScroll;
    }
    
    private Button CreateQuickActionChip(VIRA.Mobile.Models.QuickAction action)
    {
        var chip = new Button(this)
        {
            Text = $"{action.Icon} {action.Label}",
            LayoutParameters = new LinearLayout.LayoutParams(
                ViewGroup.LayoutParams.WrapContent,
                ViewGroup.LayoutParams.WrapContent)
            {
                RightMargin = 16
            }
        };
        
        var chipDrawable = new GradientDrawable();
        chipDrawable.SetColor(Android.Graphics.Color.ParseColor(_bgCard));
        chipDrawable.SetCornerRadius(60);
        chipDrawable.SetStroke(2, Android.Graphics.Color.ParseColor(_borderColor));
        chip.Background = chipDrawable;
        chip.SetTextColor(Android.Graphics.Color.ParseColor(_textPrimary));
        chip.TextSize = 14;
        chip.SetPadding(48, 24, 48, 24);
        chip.SetAllCaps(false);
        
        chip.Click += (s, e) => OnQuickActionClick(action.Action);
        
        return chip;
    }
    
    private LinearLayout CreateInputArea()
    {
        var inputLayout = new LinearLayout(this)
        {
            Orientation = Orientation.Horizontal,
            LayoutParameters = new LinearLayout.LayoutParams(
                ViewGroup.LayoutParams.MatchParent,
                ViewGroup.LayoutParams.WrapContent)
            {
                BottomMargin = 32,
                LeftMargin = 32,
                RightMargin = 32
            }
        };
        
        var inputContainerDrawable = new GradientDrawable();
        inputContainerDrawable.SetColor(Android.Graphics.Color.ParseColor(_bgCard));
        inputContainerDrawable.SetCornerRadius(96); // 32dp equivalent
        inputContainerDrawable.SetStroke(2, Android.Graphics.Color.ParseColor(_borderColor));
        inputLayout.Background = inputContainerDrawable;
        
        inputLayout.SetPadding(12, 12, 12, 12);
        inputLayout.SetGravity(GravityFlags.CenterVertical);
        
        // Plus button - Fixed size
        _plusButton = new Button(this)
        {
            Text = "➕",
            LayoutParameters = new LinearLayout.LayoutParams(
                100,
                100)
        };
        var plusDrawable = new GradientDrawable();
        plusDrawable.SetColor(Android.Graphics.Color.ParseColor(_bgCard));
        plusDrawable.SetCornerRadius(50);
        _plusButton.Background = plusDrawable;
        _plusButton.SetTextColor(Android.Graphics.Color.ParseColor(_textSecondary));
        _plusButton.TextSize = 20;
        _plusButton.SetPadding(0, 0, 0, 0);
        _plusButton.Gravity = GravityFlags.Center;
        _plusButton.Click += OnPlusClick;
        inputLayout.AddView(_plusButton);
        
        // Input box
        _inputBox = new EditText(this)
        {
            Hint = "Ask Vira anything...",
            LayoutParameters = new LinearLayout.LayoutParams(
                0,
                100)
            {
                Weight = 1,
                LeftMargin = 12,
                RightMargin = 12
            }
        };
        var inputDrawable = new GradientDrawable();
        inputDrawable.SetColor(Android.Graphics.Color.Transparent);
        _inputBox.Background = inputDrawable;
        _inputBox.SetTextColor(Android.Graphics.Color.ParseColor(_textPrimary));
        _inputBox.SetHintTextColor(Android.Graphics.Color.ParseColor(_textTertiary));
        _inputBox.SetPadding(24, 0, 24, 0);
        _inputBox.Gravity = GravityFlags.CenterVertical;
        _inputBox.TextChanged += OnInputTextChanged;
        inputLayout.AddView(_inputBox);
        
        // Voice button - Fixed size
        _voiceButton = new Button(this)
        {
            Text = "🎤",
            LayoutParameters = new LinearLayout.LayoutParams(
                100,
                100)
            {
                RightMargin = 8
            }
        };
        var voiceDrawable = new GradientDrawable();
        voiceDrawable.SetColor(Android.Graphics.Color.ParseColor(_bgCard));
        voiceDrawable.SetCornerRadius(50);
        _voiceButton.Background = voiceDrawable;
        _voiceButton.SetTextColor(Android.Graphics.Color.ParseColor(_textPrimary));
        _voiceButton.TextSize = 20;
        _voiceButton.SetPadding(0, 0, 0, 0);
        _voiceButton.Gravity = GravityFlags.Center;
        _voiceButton.Click += OnVoiceButtonClick;
        inputLayout.AddView(_voiceButton);
        
        // Send button - Fixed size
        _sendButton = new Button(this)
        {
            Text = "➤",
            LayoutParameters = new LinearLayout.LayoutParams(
                100,
                100)
        };
        var sendDrawable = new GradientDrawable();
        sendDrawable.SetOrientation(GradientDrawable.Orientation.LeftRight);
        sendDrawable.SetColors(new int[] { Android.Graphics.Color.ParseColor("#8B5CF6"), Android.Graphics.Color.ParseColor("#A855F7") });
        sendDrawable.SetCornerRadius(50);
        _sendButton.Background = sendDrawable;
        _sendButton.SetTextColor(Android.Graphics.Color.White);
        _sendButton.TextSize = 20;
        _sendButton.SetPadding(0, 0, 0, 0);
        _sendButton.Gravity = GravityFlags.Center;
        _sendButton.Enabled = false;
        _sendButton.Click += OnSendButtonClick;
        inputLayout.AddView(_sendButton);
        
        return inputLayout;
    }
    
    private void OnInputTextChanged(object? sender, Android.Text.TextChangedEventArgs e)
    {
        if (_sendButton != null)
        {
            var hasText = !string.IsNullOrWhiteSpace(_inputBox?.Text);
            _sendButton.Enabled = hasText;
            
            var sendDrawable = new GradientDrawable();
            sendDrawable.SetColor(Android.Graphics.Color.ParseColor(hasText ? "#3B82F6" : "#1E293B"));
            sendDrawable.SetCornerRadius(60);
            _sendButton.Background = sendDrawable;
        }
    }
    
    private void AddUserMessage(string text)
    {
        var card = CreateMessageCard(text, true, DateTime.Now);
        _chatLayout?.AddView(card);
        ScrollToBottom();
    }
    
    private void AddBotMessage(string text)
    {
        RunOnUiThread(() =>
        {
            var card = CreateMessageCard(text, false, DateTime.Now);
            _chatLayout?.AddView(card);
            ScrollToBottom();
        });
    }

    private void AddActionButton(string label, string actionCommand)
    {
        var btn = new Button(this)
        {
            Text = label,
            LayoutParameters = new LinearLayout.LayoutParams(
                ViewGroup.LayoutParams.WrapContent,
                ViewGroup.LayoutParams.WrapContent)
            {
                LeftMargin = 32,
                BottomMargin = 16
            }
        };
        var btnDrawable = new Android.Graphics.Drawables.GradientDrawable();
        btnDrawable.SetColor(Android.Graphics.Color.ParseColor("#8B5CF6"));
        btnDrawable.SetCornerRadius(48);
        btn.Background = btnDrawable;
        btn.SetTextColor(Android.Graphics.Color.White);
        btn.TextSize = 14;
        btn.SetPadding(48, 24, 48, 24);
        btn.SetAllCaps(false);
        btn.Click += (s, e) => ExecuteStringAction(actionCommand);
        _chatLayout?.AddView(btn);
        ScrollToBottom();
    }

    private void OnProactiveSuggestionReady(ProactiveSuggestion suggestion)
    {
        RunOnUiThread(() =>
        {
            AddBotMessage(suggestion.Message);
            if (suggestion.ActionCommand != "dismiss" && !string.IsNullOrEmpty(suggestion.ActionLabel))
                AddActionButton(suggestion.ActionLabel, suggestion.ActionCommand);
        });
    }
    
    private void AddBotMessageWithCard(ChatMessage message)
    {
        View? card = null;

        Android.Util.Log.Info(TAG, $"📝 AddBotMessageWithCard: Type={message.Type}");

        // Render rich card if data is available, otherwise fall back to text
        card = message.Type switch
        {
            MessageType.Weather when message.Weather != null => CreateWeatherCard(message),
            MessageType.Schedule when message.Schedule != null => CreateScheduleCard(message),
            MessageType.News when message.NewsItems != null => CreateNewsCard(message),
            MessageType.Traffic when message.TrafficData != null => CreateTrafficCard(message),
            MessageType.Reminder when message.Reminders != null => CreateReminderCard(message),
            MessageType.Coffee when message.Coffee != null => CreateCoffeeCard(message),
            MessageType.Music when message.Music != null => CreateMusicCard(message),
            _ => CreateMessageCard(message.Content, false, message.Timestamp)
        };

        if (card != null)
        {
            _chatLayout?.AddView(card);
            ScrollToBottom();
        }
    }
    
    private void ShowTypingIndicator()
    {
        if (_isTyping) return;
        _isTyping = true;
        
        var typingCard = CreateTypingIndicator();
        typingCard.Tag = "typing_indicator";
        _chatLayout?.AddView(typingCard);
        ScrollToBottom();
    }
    
    private void HideTypingIndicator()
    {
        _isTyping = false;
        
        if (_chatLayout == null) return;
        
        for (int i = 0; i < _chatLayout.ChildCount; i++)
        {
            var child = _chatLayout.GetChildAt(i);
            if (child?.Tag?.ToString() == "typing_indicator")
            {
                _chatLayout.RemoveView(child);
                break;
            }
        }
    }
    
    private View CreateTypingIndicator()
    {
        var container = new LinearLayout(this)
        {
            Orientation = Orientation.Vertical,
            LayoutParameters = new LinearLayout.LayoutParams(
                ViewGroup.LayoutParams.MatchParent,
                ViewGroup.LayoutParams.WrapContent)
            {
                BottomMargin = 32
            }
        };
        container.SetGravity(GravityFlags.Left);
        
        var card = new LinearLayout(this)
        {
            Orientation = Orientation.Horizontal,
            LayoutParameters = new LinearLayout.LayoutParams(
                ViewGroup.LayoutParams.WrapContent,
                ViewGroup.LayoutParams.WrapContent)
        };
        
        var cardDrawable = new GradientDrawable();
        cardDrawable.SetColor(Android.Graphics.Color.ParseColor(_bgCard));
        cardDrawable.SetStroke(2, Android.Graphics.Color.ParseColor(_borderColor));
        cardDrawable.SetCornerRadius(48);
        card.Background = cardDrawable;
        card.SetPadding(48, 32, 48, 32);
        card.SetGravity(GravityFlags.Center);
        
        var typingText = new TextView(this)
        {
            Text = "●  ●  ●",
            TextSize = 20
        };
        typingText.SetTextColor(Android.Graphics.Color.ParseColor(_textTertiary));
        
        card.AddView(typingText);
        container.AddView(card);
        
        return container;
    }
    
    private View CreateMessageCard(string text, bool isUser, DateTime timestamp)
    {
        var cardContainer = new LinearLayout(this)
        {
            Orientation = Orientation.Vertical,
            LayoutParameters = new LinearLayout.LayoutParams(
                ViewGroup.LayoutParams.MatchParent,
                ViewGroup.LayoutParams.WrapContent)
            {
                BottomMargin = 32
            }
        };
        cardContainer.SetGravity(isUser ? GravityFlags.Right : GravityFlags.Left);
        
        // Label (Vira or You)
        var label = new TextView(this)
        {
            Text = isUser ? "You" : "Vira",
            TextSize = 11,
            LayoutParameters = new LinearLayout.LayoutParams(
                ViewGroup.LayoutParams.WrapContent,
                ViewGroup.LayoutParams.WrapContent)
            {
                BottomMargin = 4
            }
        };
        label.SetTextColor(Android.Graphics.Color.ParseColor(_textSecondary));
        cardContainer.AddView(label);
        
        var card = new LinearLayout(this)
        {
            Orientation = Orientation.Vertical,
            LayoutParameters = new LinearLayout.LayoutParams(
                ViewGroup.LayoutParams.WrapContent,
                ViewGroup.LayoutParams.WrapContent)
        };
        
        var cardDrawable = new GradientDrawable();
        if (isUser)
        {
            cardDrawable.SetOrientation(GradientDrawable.Orientation.LeftRight);
            cardDrawable.SetColors(new int[] { Android.Graphics.Color.ParseColor("#8B5CF6"), Android.Graphics.Color.ParseColor("#A855F7") });
            cardDrawable.SetCornerRadii(new float[] { 48, 48, 48, 48, 4, 4, 48, 48 }); // rounded-t-2xl (16dp->~48px), rounded-br-[2px], rounded-bl-2xl
        }
        else
        {
            cardDrawable.SetColor(Android.Graphics.Color.ParseColor(_bgCard));
            cardDrawable.SetStroke(2, Android.Graphics.Color.ParseColor(_borderColor));
            cardDrawable.SetCornerRadii(new float[] { 48, 48, 48, 48, 48, 48, 4, 4 }); // rounded-t-2xl, rounded-br-2xl, rounded-bl-[2px]
        }
        
        card.Background = cardDrawable;
        card.SetPadding(48, 36, 48, 36);
        
        var textView = new TextView(this)
        {
            Text = text,
            TextSize = 16,
            LayoutParameters = new LinearLayout.LayoutParams(
                ViewGroup.LayoutParams.WrapContent,
                ViewGroup.LayoutParams.WrapContent)
        };
        textView.SetTextColor(Android.Graphics.Color.ParseColor(_textPrimary));
        textView.SetMaxWidth(800);
        
        card.AddView(textView);
        cardContainer.AddView(card);
        
        // Timestamp
        var timeText = new TextView(this)
        {
            Text = timestamp.ToString("HH:mm"),
            TextSize = 11,
            LayoutParameters = new LinearLayout.LayoutParams(
                ViewGroup.LayoutParams.WrapContent,
                ViewGroup.LayoutParams.WrapContent)
            {
                TopMargin = 8
            }
        };
        timeText.SetTextColor(Android.Graphics.Color.ParseColor(_textTertiary));
        cardContainer.AddView(timeText);
        
        return cardContainer;
    }
    
    private async void OnSendButtonClick(object? sender, System.EventArgs e)
    {
        var message = _inputBox?.Text?.Trim();
        if (string.IsNullOrEmpty(message)) return;
        
        Android.Util.Log.Info(TAG, "========================================");
        Android.Util.Log.Info(TAG, $"📤 Sending message: {message}");
        Android.Util.Log.Info(TAG, "========================================");
        
        // Clear input
        if (_inputBox != null)
            _inputBox.Text = "";
        
        // Add user message
        AddUserMessage(message);

        // ── Cek rule-based voice command dulu (app launcher, dll) ──
        if (await TryHandleAsVoiceCommandAsync(message))
            return; // sudah ditangani, tidak perlu kirim ke AI
        
        // Save user message to conversation
        var userChatMessage = new ChatMessage
        {
            Content = message,
            Role = ChatMessageRole.User,
            Timestamp = DateTime.Now,
            Type = MessageType.Text
        };
        _conversationManager?.AddMessageToCurrentConversation(userChatMessage);
        
        // Track question
        StatsTracker.IncrementQuestions(this);
        Android.Util.Log.Info(TAG, "✅ Question tracked");
        
        // Show typing indicator
        ShowTypingIndicator();
        Android.Util.Log.Info(TAG, "✅ Typing indicator shown");
        
        // Disable send button
        if (_sendButton != null)
            _sendButton.Enabled = false;
        
        try
        {
            // Check if ViewModel is available
            if (_viewModel == null)
            {
                Android.Util.Log.Error(TAG, "❌ ViewModel is null!");
                HideTypingIndicator();
                AddBotMessage("Maaf, terjadi kesalahan sistem. Silakan restart aplikasi.");
                return;
            }
            
            Android.Util.Log.Info(TAG, "✅ ViewModel is available");
            
            // Detect intent
            var intent = KeywordDetector.DetectIntent(message);
            Android.Util.Log.Info(TAG, $"🎯 Detected intent: {intent}");
            
            // Set InputText in ViewModel
            _viewModel.InputText = message;
            Android.Util.Log.Info(TAG, $"✅ Set ViewModel.InputText = {message}");
            
            // Send to API directly via chatService, bypass ViewModel message tracking
            // (ViewModel adds its own user message which causes duplicates)
            Android.Util.Log.Info(TAG, "📡 Calling Groq/AI directly...");
            var chatService = _viewModel.GetChatService();
            var history = _conversationManager?.GetCurrentConversation()?.Messages ?? new List<ChatMessage>();
            var response = await chatService.SendMessageAsync(message, history);
            Android.Util.Log.Info(TAG, "✅ AI response received");
            
            // Hide typing indicator
            HideTypingIndicator();

            var lastMessage = response;
            if (lastMessage != null)
            {
                Android.Util.Log.Info(TAG, "========================================");
                Android.Util.Log.Info(TAG, $"✅ Got response from API");
                Android.Util.Log.Info(TAG, $"   Message Count in ViewModel: {_viewModel.Messages.Count}");
                Android.Util.Log.Info(TAG, $"   Last Message Role: {lastMessage.Role}");
                Android.Util.Log.Info(TAG, $"   Last Message Type: {lastMessage.Type}");
                Android.Util.Log.Info(TAG, $"   Content length: {lastMessage.Content.Length}");
                Android.Util.Log.Info(TAG, $"   Content FULL TEXT:");
                Android.Util.Log.Info(TAG, $"   >>> {lastMessage.Content}");
                Android.Util.Log.Info(TAG, "========================================");
                
                // CRITICAL FIX: Use the SAME content for both display and voice
                // This ensures text displayed matches what is spoken
                var responseContent = lastMessage.Content;
                
                // Double-check content is not empty
                if (string.IsNullOrWhiteSpace(responseContent))
                {
                    Android.Util.Log.Error(TAG, "❌ ERROR: Response content is empty!");
                    responseContent = "Maaf, saya tidak mendapat respons yang valid dari API.";
                }

                // Check for AI-driven ecosystem action tags
                string? pendingActionTag = null;
                if (responseContent.Contains("[ACTION:"))
                {
                    var match = System.Text.RegularExpressions.Regex.Match(responseContent, @"\[ACTION:(?<act>[^\]]+)\]");
                    if (match.Success)
                    {
                        pendingActionTag = match.Groups["act"].Value;
                        responseContent = System.Text.RegularExpressions.Regex.Replace(responseContent, @"\[ACTION:[^\]]+\]", "").Trim();
                        lastMessage.Content = responseContent;
                    }
                }
                
                Android.Util.Log.Info(TAG, "📝 DISPLAYING TEXT:");
                Android.Util.Log.Info(TAG, $"   >>> {responseContent}");
                
                // Display the message with the correct content
                AddBotMessageWithCard(lastMessage);
                
                // Save bot message to conversation
                _conversationManager?.AddMessageToCurrentConversation(lastMessage);
                
                // Track conversation
                StatsTracker.IncrementConversations(this);
                Android.Util.Log.Info(TAG, "✅ Conversation tracked");
                
                // Execute AI action asynchronously if present
                if (!string.IsNullOrEmpty(pendingActionTag))
                {
                    _ = HandleAiEcosystemActionAsync(pendingActionTag);
                }

                Android.Util.Log.Info(TAG, "🎤 STARTING VOICE SYNTHESIS (BACKGROUND):");
                Android.Util.Log.Info(TAG, $"   >>> {responseContent}");
                
                // Synthesize and play speech in background (fire-and-forget)
                // This allows text to appear immediately without waiting for TTS
                _ = Task.Run(async () =>
                {
                    try
                    {
                        await SynthesizeAndPlaySpeechAsync(responseContent);
                    }
                    catch (Exception ex)
                    {
                        Android.Util.Log.Error(TAG, $"❌ Background TTS error: {ex.Message}");
                    }
                });
            }
            else
            {
                Android.Util.Log.Warn(TAG, "⚠️ No response from ViewModel");
                if (lastMessage != null)
                {
                    Android.Util.Log.Warn(TAG, $"   Last message role: {lastMessage.Role}");
                    Android.Util.Log.Warn(TAG, $"   Last message content: {lastMessage.Content}");
                }
                else
                {
                    Android.Util.Log.Warn(TAG, "   lastMessage is NULL");
                }
                AddBotMessage("Maaf, saya tidak mendapat respons. Pastikan API Key sudah diatur di Settings.");
            }
        }
        catch (System.Exception ex)
        {
            HideTypingIndicator();
            Android.Util.Log.Error(TAG, "========================================");
            Android.Util.Log.Error(TAG, $"❌ ERROR sending message: {ex.Message}");
            Android.Util.Log.Error(TAG, $"❌ Exception type: {ex.GetType().Name}");
            Android.Util.Log.Error(TAG, $"❌ Stack trace: {ex.StackTrace}");
            if (ex.InnerException != null)
            {
                Android.Util.Log.Error(TAG, $"❌ Inner exception: {ex.InnerException.Message}");
            }
            Android.Util.Log.Error(TAG, "========================================");
            AddBotMessage($"Maaf, terjadi kesalahan: {ex.Message}. Pastikan API Key Gemini sudah diatur di Settings.");
        }
        finally
        {
            // Re-enable send button if there's text
            if (_sendButton != null && !string.IsNullOrWhiteSpace(_inputBox?.Text))
            {
                _sendButton.Enabled = true;
            }
            Android.Util.Log.Info(TAG, "========================================");
            Android.Util.Log.Info(TAG, "OnSendButtonClick completed");
            Android.Util.Log.Info(TAG, "========================================");
        }
    }

    private async Task HandleAiEcosystemActionAsync(string actionTag)
    {
        try
        {
            var remote = new VIRA.Mobile.Services.RemoteDeviceManagerService();
            var parts = actionTag.Split(':', 3);
            var cmd = parts[0].Trim().ToUpperInvariant();
            string? target = parts.Length > 1 && !string.IsNullOrWhiteSpace(parts[1]) ? parts[1].Trim() : null;
            string? arg = parts.Length > 2 ? parts[2].Trim() : null;

            string feedback = "";

            switch (cmd)
            {
                case "EAGLE_START":
                    feedback = await remote.LaunchRemoteEagleAsync(target);
                    break;
                case "EAGLE_STOP":
                    feedback = await remote.StopRemoteEagleAsync(target);
                    break;
                case "EAGLE_STATUS":
                    feedback = await remote.GetRemoteEagleStatusAsync(target);
                    break;
                case "MOONHARVEST_START":
                    feedback = await remote.LaunchRemoteMoonharvestAsync(target);
                    break;
                case "MOONHARVEST_STOP":
                    feedback = await remote.StopRemoteMoonharvestAsync(target);
                    break;
                case "MOONHARVEST_STATUS":
                    feedback = await remote.GetRemoteMoonharvestStatusAsync(target);
                    break;
                case "NODE_STATUS":
                    var devices = await remote.GetConnectedDevicesAsync();
                    if (devices.Count == 0)
                    {
                        feedback = "📡 Belum ada perangkat VIRA Lite yang terhubung ke server.";
                    }
                    else
                    {
                        var sb = new System.Text.StringBuilder("📡 Status Perangkat Terhubung:\n");
                        foreach (var d in devices)
                        {
                            sb.AppendLine($"• {d.Alias} ({d.OS}) - {(d.IsOnline ? "🟢 Online" : "🔴 Offline")}");
                        }
                        feedback = sb.ToString().TrimEnd();
                    }
                    break;
                case "SHELL":
                {
                    // Shell di PC jarak jauh selalu minta konfirmasi: AI tidak boleh menjalankan
                    // perintah sistem tanpa persetujuan eksplisit pemilik perangkat.
                    var node = string.IsNullOrEmpty(arg) ? "all" : (target ?? "all");
                    var shellCmd = string.IsNullOrEmpty(arg) ? target : arg;
                    if (string.IsNullOrWhiteSpace(shellCmd))
                    {
                        feedback = "⚠️ Perintah shell kosong.";
                        break;
                    }
                    feedback = await DangerousUi.ConfirmAsync(this,
                        "⚠️ Jalankan perintah di PC?",
                        $"Perangkat: {node}\n\n{shellCmd}\n\nPerintah ini dijalankan langsung di PC Anda.",
                        "Jalankan",
                        async () =>
                        {
                            var res = await remote.ExecuteShellAsync(node, shellCmd!);
                            return res.Success
                                ? $"💻 [{node}] Eksekusi CLI:\n{res.Output}"
                                : $"❌ [{node}] Gagal CLI: {res.Output}";
                        });
                    break;
                }

                case "OPEN_FILE_MANAGER":
                case "FILE_MANAGER":
                    LaunchRemoteFileManager(target, arg);
                    feedback = $"📁 Membuka File Manager untuk {target ?? "perangkat aktif"}...";
                    break;

                case "OPEN_EAGLE_HUD":
                case "EAGLE_HUD":
                    LaunchEagleDashboard(target);
                    feedback = $"🦅 Membuka Eagle GCS Telemetry HUD untuk {target ?? "perangkat aktif"}...";
                    break;

                case "OPEN_EAGLE_QUICK":
                case "EAGLE_QUICK":
                case "EAGLE_ACTIONS":
                    ShowEagleQuickActionsDialog(target);
                    feedback = $"⚡ Membuka Eagle Quick Actions untuk {target ?? "perangkat aktif"}...";
                    break;

                case "EAGLE_CMD":
                    // Bentuk [ACTION:EAGLE_CMD:arm] (tanpa target) → target berisi perintahnya.
                    if (string.IsNullOrEmpty(arg) && !string.IsNullOrEmpty(target)
                        && DangerousCommandGate.Validate(target) == null
                        && !target.Contains(' '))
                    {
                        arg = target;
                        target = null;
                    }
                    if (!string.IsNullOrEmpty(arg))
                    {
                        var cmdErr = DangerousCommandGate.Validate(arg);
                        if (cmdErr != null) { feedback = cmdErr; break; }
                        // Alias/nama dari AI harus dipetakan ke DeviceId yang benar-benar online,
                        // kalau tidak perintah dikirim ke group kosong lalu dilaporkan "terkirim".
                        var (resolvedId, resolveMsg) = await remote.ResolveOnlineDeviceAsync(target);
                        if (resolvedId == null)
                        {
                            feedback = $"⚠️ {resolveMsg}";
                            break;
                        }
                        feedback = DangerousCommandGate.RequiresConfirmation(arg)
                            ? DangerousCommandGate.Request(resolvedId, arg, HealthService.Instance.PilotReadinessNote())
                            : await remote.SendEagleCommandAsync(resolvedId, arg);
                    }
                    else
                    {
                        feedback = "⚠️ Perintah drone tidak lengkap — sebutkan perintahnya (mis. “arm drone”).";
                    }
                    break;

                case "FILE_LIST":
                case "FILES":
                    var listRes = await remote.GetRemoteDirectoryListingAsync(target, arg);
                    if (listRes.Success && listRes.Items != null && listRes.Items.Count > 0)
                    {
                        var sb = new System.Text.StringBuilder();
                        sb.AppendLine($"📁 Berkas di `{listRes.CurrentPath}` ({listRes.Items.Count} item):");
                        foreach (var itm in listRes.Items.Take(12))
                        {
                            var icon = itm.IsDirectory ? "📁" : "📄";
                            sb.AppendLine($"• {icon} {itm.Name}");
                        }
                        if (listRes.Items.Count > 12)
                            sb.AppendLine($"... dan {listRes.Items.Count - 12} item lainnya.");
                        feedback = sb.ToString().TrimEnd();
                    }
                    else
                    {
                        feedback = $"⚠️ Tidak dapat membaca folder '{arg ?? "~"}': {listRes.Error}";
                    }
                    break;
            }

            if (!string.IsNullOrEmpty(feedback))
            {
                RunOnUiThread(() =>
                {
                    AddBotMessage(feedback);
                    _conversationManager?.AddMessageToCurrentConversation(new ChatMessage
                    {
                        Content = feedback,
                        Role = ChatMessageRole.Assistant,
                        Timestamp = DateTime.Now,
                        Type = MessageType.Text
                    });
                });
            }
        }
        catch (Exception ex)
        {
            Android.Util.Log.Error(TAG, $"❌ Error handling AI ecosystem action '{actionTag}': {ex.Message}");
        }
    }
    
    private async Task SynthesizeAndPlaySpeechAsync(string text)
    {
        try
        {
            Android.Util.Log.Info(TAG, "========================================");
            Android.Util.Log.Info(TAG, "🎤 SynthesizeAndPlaySpeechAsync called");
            Android.Util.Log.Info(TAG, $"   Original text length: {text.Length}");
            Android.Util.Log.Info(TAG, $"   Original text preview: {text.Substring(0, Math.Min(100, text.Length))}...");
            
            // Check if voice output is enabled (button toggle)
            if (!_voiceOutputEnabled)
            {
                Android.Util.Log.Info(TAG, "🔇 Voice output disabled by user (toggle button)");
                Android.Util.Log.Info(TAG, "========================================");
                return;
            }
            
            // Clean text for speech (remove markdown, emojis, etc)
            var cleanText = CleanTextForSpeech(text);
            
            Android.Util.Log.Info(TAG, $"   Cleaned text length: {cleanText.Length}");
            Android.Util.Log.Info(TAG, $"   Cleaned text preview: {cleanText.Substring(0, Math.Min(100, cleanText.Length))}...");
            
            var playedWithElevenLabs = false;

            if (_voiceService != null)
            {
                try
                {
                    Android.Util.Log.Info(TAG, "🎤 Using UnifiedVoiceService (ElevenLabs TTS)...");
                    await _voiceService.SpeakAsync(cleanText);
                    Android.Util.Log.Info(TAG, "✅ TTS playback completed");
                    playedWithElevenLabs = true;
                }
                catch (Exception ttsEx)
                {
                    Android.Util.Log.Error(TAG, $"❌ UnifiedVoiceService TTS failed: {ttsEx.Message}");
                }
            }

            if (!playedWithElevenLabs && _nativeTts != null && _nativeTtsReady)
            {
                Android.Util.Log.Info(TAG, "🔊 Falling back to Native Android TextToSpeech (Indonesian)...");
                SpeakNativeTts(cleanText);
            }
            else if (!playedWithElevenLabs)
            {
                Android.Util.Log.Warn(TAG, "⚠️ TTS unavailable — neither remote nor native TTS ready");
            }
            
            Android.Util.Log.Info(TAG, "========================================");
        }
        catch (Exception ex)
        {
            Android.Util.Log.Error(TAG, $"❌ Error in TTS: {ex.Message}");
            Android.Util.Log.Info(TAG, "========================================");
            // Don't throw - TTS is optional, continue without voice
        }
    }
    
    // TTS initialization listener helper class
    private class TtsInitListener : Java.Lang.Object, Android.Speech.Tts.TextToSpeech.IOnInitListener
    {
        private readonly Action<Android.Speech.Tts.OperationResult> _onInit;
        
        public TtsInitListener(Action<Android.Speech.Tts.OperationResult> onInit)
        {
            _onInit = onInit;
        }
        
        public void OnInit(Android.Speech.Tts.OperationResult status)
        {
            _onInit?.Invoke(status);
        }
    }
    
    private string CleanTextForSpeech(string text)
    {
        // Remove markdown formatting
        text = System.Text.RegularExpressions.Regex.Replace(text, @"\*\*(.*?)\*\*", "$1");
        text = System.Text.RegularExpressions.Regex.Replace(text, @"\*(.*?)\*", "$1");
        text = System.Text.RegularExpressions.Regex.Replace(text, @"__(.*?)__", "$1");
        text = System.Text.RegularExpressions.Regex.Replace(text, @"_(.*?)_", "$1");
        
        // Remove URLs
        text = System.Text.RegularExpressions.Regex.Replace(text, @"https?://\S+", "");
        
        // Remove emojis (most TTS don't handle them well)
        text = System.Text.RegularExpressions.Regex.Replace(text, @"[\u00A0-\u9999\uD800-\uDBFF\uDC00-\uDFFF\uE000-\uF8FF]+", "");
        
        // Remove extra whitespace
        text = System.Text.RegularExpressions.Regex.Replace(text, @"\s+", " ").Trim();
        
        // Limit length (ElevenLabs free tier has limits)
        if (text.Length > 500)
        {
            text = text.Substring(0, 500) + "...";
        }
        
        return text;
    }
    

    
    
    private void TriggerGreeting(bool speakVoice = true)
    {
        var timeGreeting = TimeGreeting.GetGreeting();
        var emoji = TimeGreeting.GetGreetingEmoji();

        var greetingText = $"{emoji} Halo! {timeGreeting}.\n\n" +
                           "Saya VIRA, asisten kecerdasan pribadi Anda. Senang sekali bisa menyapa Anda kembali!\n\n" +
                           "Hari ini saya siap mendampingi Anda untuk berbagai kebutuhan:\n" +
                           "• ☀️ Cek prakiraan cuaca, lalu lintas, & berita terbaru\n" +
                           "• 📅 Kelola agenda kalender, alarm, & daftar tugas\n" +
                           "• 📊 Pantau analisis intelijen & skor produktivitas harian PIA\n" +
                           "• 🛸 Kendalikan telemetri drone Eagle GCS & jam tangan LilyGO\n" +
                           "• 💻 Buka remote terminal CLI & file manager PC Anda\n\n" +
                           "Apa yang bisa saya bantu atau ingin kita mulai sekarang? 😊";

        AddBotMessage(greetingText);
        _conversationManager?.AddMessageToCurrentConversation(new ChatMessage
        {
            Content = greetingText,
            Role = ChatMessageRole.Assistant,
            Timestamp = DateTime.Now,
            Type = MessageType.Text
        });

        if (speakVoice)
        {
            var speechText = $"Halo! {timeGreeting}. Saya Vira, siap mendampingi Anda hari ini. Anda bisa menanyakan info cuaca, mengatur jadwal tugas, memantau skor performa PIA, atau mengontrol drone dan perangkat remote Anda. Apa yang bisa saya bantu hari ini?";
            _ = Task.Run(async () => await SynthesizeAndPlaySpeechAsync(speechText));
        }
    }

    private void OnQuickActionClick(string action)
    {
        if (action == "greet_me")
        {
            TriggerGreeting(speakVoice: true);
            return;
        }

        if (action == "health_band")
        {
            StartActivity(new Intent(this, typeof(HealthBandActivity)));
            return;
        }

        if (action == "nodes")
        {
            PromptMasterPin();
            return;
        }

        var message = action switch
        {
            "check_pc" => "Cek status device Linux",
            "weather" => "Bagaimana cuaca hari ini?",
            "news" => "Tampilkan berita hari ini",
            "reminder" => "Lihat jadwal dan pengingat saya",
            "traffic" => "Bagaimana lalu lintas hari ini?",
            "coffee" => "Rekomendasi kopi hari ini",
            "music" => "Putar musik fokus",
            _ => ""
        };
        
        if (!string.IsNullOrEmpty(message) && _inputBox != null)
        {
            _inputBox.Text = message;
            OnSendButtonClick(null, System.EventArgs.Empty);
        }
    }
    
    private void OnVoiceButtonClick(object? sender, System.EventArgs e)
    {
        var intent = new Intent(this, typeof(VoiceActiveActivity));
        StartActivityForResult(intent, 100);
    }
    
    private void OnPlusClick(object? sender, System.EventArgs e)
    {
        // Start new conversation
        Android.Util.Log.Info(TAG, "➕ Plus button clicked - Starting new conversation");
        
        // Create new conversation
        if (_conversationManager != null)
        {
            var newConversation = _conversationManager.CreateNewConversation();
            Android.Util.Log.Info(TAG, $"✅ New conversation created: {newConversation.Id}");
        }
        
        // Clear chat display
        _chatLayout?.RemoveAllViews();
        
        // Add welcome message
        TriggerGreeting(speakVoice: false);
        
        // Clear input
        if (_inputBox != null)
        {
            _inputBox.Text = "";
        }
        
        // Show toast
        Toast.MakeText(this, "New conversation started", ToastLength.Short)?.Show();
    }
    
    private void OnMenuClick(object? sender, System.EventArgs e)
    {
        // Toggle sidebar visibility
        if (_sidebar != null)
        {
            _sidebar.Show();
            Android.Util.Log.Info(TAG, "📂 Sidebar opened");
        }
    }
    
    private void OnSettingsClick(object? sender, System.EventArgs e)
    {
        var intent = new Intent(this, typeof(SettingsActivity));
        StartActivity(intent);
    }

    // ─── App Launcher & Voice Command Executor ────────────────────────────────

    /// <summary>
    /// Eksekusi OpenAppAction — buka WhatsApp, Instagram, Chrome, atau Camera.
    /// </summary>
    private void ExecuteOpenAppAction(OpenAppAction action)
    {
        try
        {
            if (action.Target == OpenAppHandler.AppTarget.Camera)
            {
                // Try device-specific camera packages first using LAUNCHER intent
                var cameraPackages = new[] {
                    "com.huawei.camera",
                    "com.samsung.android.camera",
                    "com.oppo.camera",
                    "com.vivo.camera",
                    "com.xiaomi.camera",
                    "com.oneplus.camera",
                    "com.android.camera2",
                    "com.android.camera"
                };
                foreach (var pkg in cameraPackages)
                {
                    try
                    {
                        // Use LAUNCHER category intent — works even when GetLaunchIntentForPackage fails
                        var camIntent = new Intent(Intent.ActionMain);
                        camIntent.AddCategory(Intent.CategoryLauncher);
                        camIntent.SetPackage(pkg);
                        camIntent.AddFlags(ActivityFlags.NewTask | ActivityFlags.ClearTop);
                        var resolveInfo = PackageManager?.QueryIntentActivities(camIntent, 0);
                        if (resolveInfo != null && resolveInfo.Count > 0)
                        {
                            var activityInfo = resolveInfo[0].ActivityInfo;
                            camIntent.SetClassName(activityInfo!.PackageName!, activityInfo.Name!);
                            StartActivity(camIntent);
                            Android.Util.Log.Info(TAG, $"✅ Opened camera: {pkg}/{activityInfo.Name}");
                            return;
                        }
                    }
                    catch { }
                }
                // Final fallback to MediaStore
                try
                {
                    var mediaIntent = new Intent(Android.Provider.MediaStore.ActionImageCapture);
                    mediaIntent.AddFlags(ActivityFlags.NewTask);
                    StartActivity(mediaIntent);
                }
                catch
                {
                    Toast.MakeText(this, "Aplikasi kamera tidak ditemukan", ToastLength.Short)?.Show();
                }
                return;
            }

            // Coba buka via package name dengan flags lengkap
            var launchIntent = PackageManager?.GetLaunchIntentForPackage(action.Package);
            if (launchIntent != null)
            {
                launchIntent.AddFlags(ActivityFlags.NewTask | ActivityFlags.ClearTop | ActivityFlags.SingleTop);
                StartActivity(launchIntent);
                Android.Util.Log.Info(TAG, $"✅ Opened {action.Label} via package");
                return;
            }

            // Fallback: buka via ACTION_VIEW dengan package
            try
            {
                var viewIntent = new Intent(Intent.ActionView);
                viewIntent.SetPackage(action.Package);
                viewIntent.AddFlags(ActivityFlags.NewTask);
                StartActivity(viewIntent);
                return;
            }
            catch { }

            // Fallback ke URL browser
            if (!string.IsNullOrEmpty(action.FallbackUrl))
            {
                var urlIntent = new Intent(Intent.ActionView, Android.Net.Uri.Parse(action.FallbackUrl));
                StartActivity(urlIntent);
                return;
            }

            Toast.MakeText(this, $"{action.Label} tidak terinstall", ToastLength.Short)?.Show();
        }
        catch (Exception ex)
        {
            Android.Util.Log.Error(TAG, $"ExecuteOpenAppAction error: {ex.Message}");
            Toast.MakeText(this, $"Gagal membuka {action.Label}: {ex.Message}", ToastLength.Short)?.Show();
        }
    }

    /// <summary>
    /// Eksekusi action string dari InlineHandler (volume, wifi, bluetooth, dll).
    /// </summary>
    /// <summary>Pembungkus sinkron: pemanggil lama tetap bisa memanggil tanpa await.</summary>
    private void ExecuteStringAction(string action)
        => _ = ExecuteStringActionAsync(action);

    private async Task ExecuteStringActionAsync(string action)
    {
        try
        {
            switch (action)
            {
                case "volume_up":
                    var audioManager = (Android.Media.AudioManager?)GetSystemService(AudioService);
                    audioManager?.AdjustVolume(Android.Media.Adjust.Raise, Android.Media.VolumeNotificationFlags.ShowUi);
                    break;

                case "volume_down":
                    var audioMgr = (Android.Media.AudioManager?)GetSystemService(AudioService);
                    audioMgr?.AdjustVolume(Android.Media.Adjust.Lower, Android.Media.VolumeNotificationFlags.ShowUi);
                    break;

                case "volume_mute":
                    var audioMute = (Android.Media.AudioManager?)GetSystemService(AudioService);
                    audioMute?.AdjustVolume(Android.Media.Adjust.Mute, Android.Media.VolumeNotificationFlags.ShowUi);
                    break;

                case "flashlight_on":
                case "flashlight_off":
                    ToggleFlashlight(action == "flashlight_on");
                    break;

                case "wifi_on":
                case "wifi_off":
                    // WifiManager deprecated di API 29+, buka settings sebagai fallback
                    var wifiIntent = new Intent(Android.Provider.Settings.ActionWifiSettings);
                    StartActivity(wifiIntent);
                    break;

                case "bluetooth_on":
                case "bluetooth_off":
                    var btIntent = new Intent(Android.Provider.Settings.ActionBluetoothSettings);
                    StartActivity(btIntent);
                    break;

                case "brightness_up":
                case "brightness_down":
                    var brightnessIntent = new Intent(Android.Provider.Settings.ActionDisplaySettings);
                    StartActivity(brightnessIntent);
                    break;

                case "media_play":
                    SendMediaKey(Android.Views.KeyEvent.KeyCodeFromString("KEYCODE_MEDIA_PLAY"));
                    break;
                case "media_pause":
                    SendMediaKey(Android.Views.KeyEvent.KeyCodeFromString("KEYCODE_MEDIA_PAUSE"));
                    break;
                case "media_next":
                    SendMediaKey(Android.Views.KeyEvent.KeyCodeFromString("KEYCODE_MEDIA_NEXT"));
                    break;
                case "media_previous":
                    SendMediaKey(Android.Views.KeyEvent.KeyCodeFromString("KEYCODE_MEDIA_PREVIOUS"));
                    break;

                case "alarm_set":
                    StartActivity(new Intent(Android.Provider.AlarmClock.ActionSetAlarm));
                    break;

                case "timer_start":
                    var timerIntent = new Intent(Android.Provider.AlarmClock.ActionSetTimer);
                    timerIntent.PutExtra(Android.Provider.AlarmClock.ExtraLength, 300);
                    timerIntent.PutExtra(Android.Provider.AlarmClock.ExtraSkipUi, false);
                    StartActivity(timerIntent);
                    break;

                case "reminder_set":
                    StartActivity(new Intent("android.intent.action.INSERT_OR_EDIT")
                        .SetData(Android.Provider.CalendarContract.Events.ContentUri));
                    break;

                case var ev when ev.StartsWith("event_add:"):
                {
                    var parts = ev.Split(':', 3);
                    if (parts.Length == 3 && long.TryParse(parts[1], out var startMs))
                    {
                        var ci = new Intent(Intent.ActionInsert, Android.Provider.CalendarContract.Events.ContentUri);
                        ci.PutExtra(Android.Provider.CalendarContract.EventsColumns.Title, parts[2]);
                        ci.PutExtra(Android.Provider.CalendarContract.ExtraEventBeginTime, startMs);
                        ci.PutExtra(Android.Provider.CalendarContract.ExtraEventEndTime, startMs + 3600_000);
                        if (!TryStartActivity(ci)) Toast.MakeText(this, "Tidak ada aplikasi kalender", ToastLength.Short)?.Show();
                    }
                    break;
                }

                case "dnd_on":
                case "dnd_off":
                    StartActivity(new Intent(Android.Provider.Settings.ActionNotificationPolicyAccessSettings));
                    break;

                case "focus_mode":
                    var focusIntent = new Intent("android.settings.DIGITAL_WELLBEING_SETTINGS");
                    if (!TryStartActivity(focusIntent))
                        StartActivity(new Intent(Android.Provider.Settings.ActionNotificationPolicyAccessSettings));
                    break;

                case "screenshot":
                    AddBotMessage("📸 Screenshot tidak bisa diambil dari dalam app. Gunakan tombol Power + Volume Down secara bersamaan.");
                    break;

                case "health_water":
                    _contextCollector?.LogWater();
                    AddBotMessage("Minum air dicatat! 💧 Tetap terhidrasi ya!");
                    break;

                case "health_breathe":
                    AddBotMessage("🧘 Latihan napas 4-7-8:\n• Tarik napas 4 detik\n• Tahan 7 detik\n• Hembuskan 8 detik\nUlangi 3-4 kali.");
                    break;

                // Jawaban kesehatan sudah ditampilkan dari data nyata (HealthService) oleh pemanggil.
                case "health_steps":
                case "health_heart_rate":
                case "health_sleep":
                case "smartband_status":
                case "health_report":
                case "health_log":
                    break;

                case "strava_connect":
                    if (!Services.HealthAndroidSetup.BeginStravaAuth(this))
                        StartActivity(new Intent(this, typeof(HealthBandActivity)));
                    break;

                case var a when a.StartsWith("set_mode:"):
                    break; // mode sudah diset & disimpan oleh handler pola

                case "health_connect_band":
                    StartActivity(new Intent(this, typeof(HealthBandActivity)));
                    break;

                case "health_disconnect_band":
                    Services.BandConnectionService.Stop(this);
                    break;

                case "search":
                    var searchIntent = new Intent(Intent.ActionWebSearch);
                    StartActivity(searchIntent);
                    break;

                case "translate":
                    var translateUri = Android.Net.Uri.Parse("googletranslate://translate");
                    var translateIntent = new Intent(Intent.ActionView, translateUri);
                    if (!TryStartActivity(translateIntent))
                        StartActivity(new Intent(Intent.ActionView, Android.Net.Uri.Parse("https://translate.google.com")));
                    break;

                case "calculate":
                    var calcIntent = PackageManager?.GetLaunchIntentForPackage("com.google.android.calculator");
                    if (calcIntent != null) StartActivity(calcIntent);
                    else AddBotMessage("🔢 Kalkulator tidak ditemukan. Coba buka kalkulator bawaan HP Anda.");
                    break;

                case "open_command_center":
                    StartActivity(new Intent(this, typeof(CommandCenterActivity)));
                    break;

                case "a11y_settings":
                    ViraAccessibilityService.OpenSettings(this);
                    AddBotMessage(ViraAccessibilityService.IsRunning
                        ? "Bantuan ketuk & ketik sudah aktif. Matikan dari halaman ini bila tidak diperlukan."
                        : "Nyalakan “VIRA — Bantuan Ketuk & Ketik” di halaman ini agar saya bisa menekan tombol kirim untuk Anda.");
                    break;

                case "list_apps":
                {
                    var apps = DeviceControlService.InstalledApps(this);
                    AddBotMessage(apps.Count == 0
                        ? "Tidak bisa membaca daftar aplikasi."
                        : $"📱 {apps.Count} aplikasi terpasang. Beberapa di antaranya:\n"
                          + string.Join("\n", apps.Take(15).Select(a => $"• {a.Label}"))
                          + (apps.Count > 15 ? $"\n…dan {apps.Count - 15} lainnya." : ""));
                    break;
                }

                case var oa when oa.StartsWith("open_app:", StringComparison.Ordinal):
                {
                    var query = oa["open_app:".Length..].Trim();
                    var app = query.Length == 0 ? null : DeviceControlService.FindApp(this, query);
                    if (app == null) { AddBotMessage($"❌ Aplikasi “{query}” tidak ditemukan di perangkat ini."); break; }
                    var appIntent = DeviceControlService.LaunchIntent(this, app.Package);
                    if (appIntent == null) { AddBotMessage($"❌ {app.Label} tidak punya layar yang bisa dibuka."); break; }
                    StartActivity(appIntent);
                    AddBotMessage($"📱 Membuka {app.Label}.");
                    break;
                }

                case var ph when ph.StartsWith("take_photo", StringComparison.Ordinal):
                    AddBotMessage(OpenCamera(ph.EndsWith(":front", StringComparison.Ordinal)));
                    break;

                case var fc when fc.StartsWith("find_contact:", StringComparison.Ordinal):
                    AddBotMessage(await LookupContactAsync(fc["find_contact:".Length..]));
                    break;

                case var ws when ws.StartsWith("wa_send:", StringComparison.Ordinal):
                {
                    // wa_send:<nama>:<pesan> — pesan boleh mengandung ':'
                    var rest = ws["wa_send:".Length..];
                    var sep = rest.IndexOf(':');
                    if (sep <= 0) { AddBotMessage("⚠️ Format pesan tidak lengkap."); break; }
                    AddBotMessage(await SendWhatsAppAsync(rest[..sep], rest[(sep + 1)..]));
                    break;
                }

                default:
                    // call:name atau whatsapp:name
                    if (action.StartsWith("call:"))
                    {
                        var name = action.Substring(5);
                        var callIntent = new Intent(Intent.ActionDial,
                            Android.Net.Uri.Parse($"tel:{Uri.EscapeDataString(name)}"));
                        StartActivity(callIntent);
                    }
                    else if (action.StartsWith("whatsapp:"))
                    {
                        var waIntent = PackageManager?.GetLaunchIntentForPackage("com.whatsapp");
                        if (waIntent != null) StartActivity(waIntent);
                        else StartActivity(new Intent(Intent.ActionView,
                            Android.Net.Uri.Parse("https://wa.me")));
                    }
                    else if (action.StartsWith("open_file_manager") || action == "open_file_manager")
                    {
                        var parts = action.Split(':', 3);
                        var target = parts.Length > 1 && !string.IsNullOrEmpty(parts[1]) ? parts[1] : null;
                        var path = parts.Length > 2 && !string.IsNullOrEmpty(parts[2]) ? parts[2] : "~";
                        LaunchRemoteFileManager(target, path);
                    }
                    else if (action.StartsWith("open_eagle_hud") || action == "open_eagle_hud" || action == "open_eagle")
                    {
                        var parts = action.Split(':', 2);
                        var target = parts.Length > 1 && !string.IsNullOrEmpty(parts[1]) ? parts[1] : null;
                        LaunchEagleDashboard(target);
                    }
                    else if (action.StartsWith("open_eagle_quick") || action == "open_eagle_quick")
                    {
                        var parts = action.Split(':', 2);
                        var target = parts.Length > 1 && !string.IsNullOrEmpty(parts[1]) ? parts[1] : null;
                        ShowEagleQuickActionsDialog(target);
                    }
                    else
                    {
                        Android.Util.Log.Warn(TAG, $"ExecuteStringAction: unknown action '{action}'");
                    }
                    break;
            }
        }
        catch (Exception ex)
        {
            Android.Util.Log.Error(TAG, $"ExecuteStringAction '{action}' error: {ex.Message}");
        }
    }

    private void LaunchEagleDashboard(string? targetDevice = null)
    {
        RunOnUiThread(async () =>
        {
            try
            {
                var remote = new VIRA.Mobile.Services.RemoteDeviceManagerService();
                var prefs = GetSharedPreferences("vira_settings", FileCreationMode.Private);
                var serverUrl = prefs?.GetString("vira_server_url", "http://103.142.21.178:5153") ?? "http://103.142.21.178:5153";
                var ownerToken = prefs?.GetString("vira_owner_token", "VIRA-OWNER-CHANGE-ME") ?? "VIRA-OWNER-CHANGE-ME";
                remote.Configure(serverUrl, ownerToken);

                var devices = await remote.GetConnectedDevicesAsync();
                var online = devices.FindAll(d => d.IsOnline);
                if (online.Count == 0)
                {
                    Toast.MakeText(this, "Tidak ada perangkat VIRA Lite yang online.", ToastLength.Short)?.Show();
                    return;
                }

                var target = !string.IsNullOrEmpty(targetDevice)
                    ? online.Find(d => d.DeviceId.Equals(targetDevice, StringComparison.OrdinalIgnoreCase) || d.Alias.Contains(targetDevice, StringComparison.OrdinalIgnoreCase))
                    : online[0];

                target ??= online[0];

                var intent = new Intent(this, typeof(EagleDashboardActivity));
                intent.PutExtra("deviceId", target.DeviceId);
                intent.PutExtra("deviceAlias", target.Alias);
                StartActivity(intent);
            }
            catch (Exception ex)
            {
                Android.Util.Log.Error(TAG, $"LaunchEagleDashboard error: {ex.Message}");
            }
        });
    }

    private void ShowEagleQuickActionsDialog(string? targetDevice = null)
    {
        RunOnUiThread(async () =>
        {
            try
            {
                var remote = new VIRA.Mobile.Services.RemoteDeviceManagerService();
                var prefs = GetSharedPreferences("vira_settings", FileCreationMode.Private);
                var serverUrl = prefs?.GetString("vira_server_url", "http://103.142.21.178:5153") ?? "http://103.142.21.178:5153";
                var ownerToken = prefs?.GetString("vira_owner_token", "VIRA-OWNER-CHANGE-ME") ?? "VIRA-OWNER-CHANGE-ME";
                remote.Configure(serverUrl, ownerToken);

                var devices = await remote.GetConnectedDevicesAsync();
                var online = devices.FindAll(d => d.IsOnline);
                if (online.Count == 0)
                {
                    Toast.MakeText(this, "Tidak ada perangkat VIRA Lite yang online.", ToastLength.Short)?.Show();
                    return;
                }

                var target = !string.IsNullOrEmpty(targetDevice)
                    ? online.Find(d => d.DeviceId.Equals(targetDevice, StringComparison.OrdinalIgnoreCase) || d.Alias.Contains(targetDevice, StringComparison.OrdinalIgnoreCase))
                    : online[0];

                target ??= online[0];

                var options = new string[]
                {
                    "📊 Buka Live Telemetry HUD Lengkap",
                    "✈️ Ubah Flight Mode (AUTO / LOITER / RTL / STABILIZE / LAND)",
                    "⚔️ ARM Drone (Aktifkan Motor)",
                    "🛡️ DISARM Drone (Matikan Motor)",
                    "🚀 Start Mission (Eksekusi Rute AUTO)",
                    "⏸️ Pause Mission (Hold / Loiter)",
                    "🛫 Takeoff Otomatis (15 Meter)",
                    "🛬 Land Otomatis (Pendaratan Sekarang)",
                    "🏠 RTL (Return To Launch / Pulang)",
                    "▶️ Resume Mission (Lanjutkan Rute)",
                    "⚠️ Force ARM (Override Pre-arm Check)",
                    "🛑 Emergency Motor Cut (Matikan Paksa)",
                    "🔄 Reboot FCU Autopilot",
                    "🎮 Jalankan Simulator MAVLink SITL"
                };

                var builder = new AlertDialog.Builder(this);
                builder.SetTitle($"⚡ Quick Actions Eagle - {target.Alias}");
                builder.SetItems(options, async (s, e) =>
                {
                    if (e.Which == 0)
                    {
                        LaunchEagleDashboard(target.DeviceId);
                        return;
                    }

                    if (e.Which == 1)
                    {
                        var modeList = new string[] { "AUTO (Misi Mandiri)", "LOITER (Tahan Posisi)", "RTL (Pulang)", "STABILIZE (Manual Stabil)", "LAND (Mendarat)", "GUIDED", "FBWA" };
                        var modeCodes = new string[] { "AUTO", "LOITER", "RTL", "STABILIZE", "LAND", "GUIDED", "FBWA" };
                        var mBuilder = new AlertDialog.Builder(this);
                        mBuilder.SetTitle("✈️ PILIH FLIGHT MODE");
                        mBuilder.SetItems(modeList, async (ms, me) =>
                        {
                            var chosen = modeCodes[me.Which];
                            await DangerousUi.RunAsync(this, target.Alias ?? target.DeviceId, $"mode:{chosen}", async () =>
                            {
                                Toast.MakeText(this, $"Mengubah mode ke {chosen}...", ToastLength.Short)?.Show();
                                var res = await remote.SendEagleCommandAsync(target.DeviceId, $"mode:{chosen}");
                                Toast.MakeText(this, res, ToastLength.Long)?.Show();
                                if (_voiceService != null) _ = _voiceService.SpeakAsync(res);
                            });
                        });
                        mBuilder.SetNegativeButton("Batal", (ms, me) => { });
                        mBuilder.Show();
                        return;
                    }

                    string cmd = e.Which switch
                    {
                        2 => "arm",
                        3 => "disarm",
                        4 => "start_mission",
                        5 => "pause_mission",
                        6 => "takeoff:15",
                        7 => "land",
                        8 => "rtl",
                        9 => "continue_mission",
                        10 => "force_arm",
                        11 => "force_disarm",
                        12 => "reboot",
                        13 => "sim",
                        _ => ""
                    };

                    if (!string.IsNullOrEmpty(cmd))
                    {
                        await DangerousUi.RunAsync(this, target.Alias ?? target.DeviceId, cmd, async () =>
                        {
                            Toast.MakeText(this, $"Mengirim perintah '{cmd}'...", ToastLength.Short)?.Show();
                            var res = await remote.SendEagleCommandAsync(target.DeviceId, cmd);
                            Toast.MakeText(this, res, ToastLength.Long)?.Show();
                            if (_voiceService != null) _ = _voiceService.SpeakAsync(res);
                        });
                    }
                });
                builder.SetNegativeButton("Tutup", (s, e) => { });
                builder.Show();
            }
            catch (Exception ex)
            {
                Android.Util.Log.Error(TAG, $"ShowEagleQuickActionsDialog error: {ex.Message}");
            }
        });
    }


    // ─── Kontrol perangkat: kamera, kontak, WhatsApp ──────────────────────────

    /// <summary>Buka aplikasi kamera. Mengembalikan teks umpan balik untuk pengguna.</summary>
    private string OpenCamera(bool front)
    {
        try
        {
            var i = new Intent(Android.Provider.MediaStore.ActionImageCapture);
            i.AddFlags(ActivityFlags.NewTask);
            // Petunjuk kamera depan; tidak semua aplikasi kamera menghormatinya.
            if (front)
            {
                i.PutExtra("android.intent.extras.CAMERA_FACING", 1);
                i.PutExtra("android.intent.extras.LENS_FACING_FRONT", 1);
                i.PutExtra("android.intent.extra.USE_FRONT_CAMERA", true);
            }
            if (PackageManager?.ResolveActivity(i, 0) == null)
                return "❌ Tidak ada aplikasi kamera di perangkat ini.";
            StartActivity(i);
            return front
                ? "📸 Kamera depan terbuka — tekan rana untuk memotret."
                : "📸 Kamera terbuka — tekan rana untuk memotret.";
        }
        catch (Exception ex) { return $"❌ Gagal membuka kamera: {ex.Message}"; }
    }

    private const int ReqContacts = 42;
    private TaskCompletionSource<bool>? _contactsPermission;

    /// <summary>
    /// Pastikan izin kontak ada, menunggu jawaban dialog bila perlu, sehingga pengguna
    /// tidak harus mengulang perintahnya setelah menekan “Izinkan”.
    /// </summary>
    private Task<bool> EnsureContactsPermissionAsync()
    {
        if (CheckSelfPermission(Android.Manifest.Permission.ReadContacts) == Permission.Granted)
            return Task.FromResult(true);
        if (Build.VERSION.SdkInt < BuildVersionCodes.M)
            return Task.FromResult(false);

        // Satu permintaan pada satu waktu; pemanggil berikutnya ikut menunggu jawaban yang sama.
        var pending = _contactsPermission;
        if (pending != null) return pending.Task;

        var tcs = new TaskCompletionSource<bool>();
        _contactsPermission = tcs;
        RunOnUiThread(() => RequestPermissions(new[] { Android.Manifest.Permission.ReadContacts }, ReqContacts));
        return tcs.Task;
    }

    private async Task<string> LookupContactAsync(string? name)
    {
        if (string.IsNullOrWhiteSpace(name)) return "⚠️ Sebutkan nama kontaknya.";
        if (!await EnsureContactsPermissionAsync())
            return "Izin kontak tidak diberikan, jadi saya tidak bisa membaca buku telepon.";
        var found = DeviceControlService.FindContacts(this, name!);
        if (found.Count == 0) return $"❌ Kontak “{name}” tidak ditemukan.";
        return "📇 " + string.Join("\n", found.Select(c => $"{c.Name}: {c.Number}"));
    }

    /// <summary>
    /// Siapkan pesan WhatsApp ke kontak. Pesan selalu ditampilkan lebih dulu; tombol kirim
    /// ditekan otomatis hanya bila Accessibility Service aktif DAN pengguna menyetujuinya.
    /// </summary>
    private async Task<string> SendWhatsAppAsync(string? name, string? text)
    {
        if (string.IsNullOrWhiteSpace(name)) return "⚠️ Sebutkan tujuan pesannya.";
        if (string.IsNullOrWhiteSpace(text)) return "⚠️ Isi pesannya apa?";

        if (!await EnsureContactsPermissionAsync())
            return "Izin kontak tidak diberikan, jadi saya tidak bisa mencari nomornya.";

        var found = DeviceControlService.FindContacts(this, name!);
        if (found.Count == 0) return $"❌ Kontak “{name}” tidak ditemukan di buku telepon.";

        // Beberapa kontak berbeda dengan nama mirip → minta pengguna memperjelas,
        // jangan menebak dan mengirim ke orang yang salah.
        var distinct = found
            .GroupBy(c => DeviceControlService.ToWaNumber(c.Number))
            .Select(g => g.First())
            .ToList();
        if (distinct.Count > 1)
            return $"⚠️ Ada {distinct.Count} kontak cocok dengan “{name}”: "
                 + string.Join(", ", distinct.Select(c => $"{c.Name} ({c.Number})"))
                 + ". Sebutkan nama yang lebih spesifik.";

        var contact = distinct[0];
        if (DeviceControlService.ToWaNumber(contact.Number).Length < 8)
            return $"❌ Nomor {contact.Name} ({contact.Number}) tidak terlihat seperti nomor WhatsApp yang valid.";

        var (intent, waPackage) = DeviceControlService.WhatsAppTo(this, contact.Number, text);
        if (waPackage == null)
            return "❌ WhatsApp tidak terpasang di perangkat ini.";

        var autoSend = ViraAccessibilityService.IsRunning && await ConfirmAutoSendAsync(contact.Name, text!);

        try { StartActivity(intent); }
        catch (Exception ex) { return $"❌ Gagal membuka WhatsApp: {ex.Message}"; }

        if (!autoSend)
        {
            var hint = ViraAccessibilityService.IsRunning
                ? ""
                : "\n(Aktifkan “bantuan ketuk” di Pengaturan Aksesibilitas bila ingin saya menekan kirim sendiri.)";
            return $"💬 Pesan untuk {contact.Name} sudah terisi di WhatsApp — tekan kirim.{hint}";
        }

        // Tunggu WhatsApp benar-benar di depan sebelum menekan apa pun, dan hanya ketuk
        // di dalam paket WhatsApp — jangan sampai menekan tombol di aplikasi lain.
        var tapped = false;
        for (int i = 0; i < 20 && !tapped; i++)
        {
            await Task.Delay(400);
            tapped = ViraAccessibilityService.TapButtonIn(waPackage, "Kirim", "Send");
        }
        return tapped
            ? $"✅ Pesan terkirim ke {contact.Name}: “{text}”"
            : $"⚠️ Pesan untuk {contact.Name} sudah terisi, tapi tombol kirim tidak ketemu — tekan kirim manual.";
    }

    /// <summary>Minta persetujuan sekali per pesan sebelum VIRA menekan tombol kirim sendiri.</summary>
    private Task<bool> ConfirmAutoSendAsync(string contactName, string text)
    {
        var tcs = new TaskCompletionSource<bool>();
        RunOnUiThread(() =>
        {
            if (IsFinishing || IsDestroyed) { tcs.TrySetResult(false); return; }
            new AlertDialog.Builder(this)
                .SetTitle("Kirim otomatis?")!
                .SetMessage($"Kirim pesan ini ke {contactName} tanpa Anda menekan tombol kirim?\n\n“{text}”")!
                .SetPositiveButton("Kirim otomatis", (s, e) => tcs.TrySetResult(true))!
                .SetNegativeButton("Saya tekan sendiri", (s, e) => tcs.TrySetResult(false))!
                .SetCancelable(false)!
                .Show();
        });
        return tcs.Task;
    }

    private void LaunchRemoteFileManager(string? targetDevice = null, string? initialPath = null)
    {
        RunOnUiThread(async () =>
        {
            try
            {
                var remote = new VIRA.Mobile.Services.RemoteDeviceManagerService();
                var prefs = GetSharedPreferences("vira_settings", FileCreationMode.Private);
                var serverUrl = prefs?.GetString("vira_server_url", "http://103.142.21.178:5153") ?? "http://103.142.21.178:5153";
                var ownerToken = prefs?.GetString("vira_owner_token", "VIRA-OWNER-CHANGE-ME") ?? "VIRA-OWNER-CHANGE-ME";
                remote.Configure(serverUrl, ownerToken);

                var devices = await remote.GetConnectedDevicesAsync();
                var online = devices.FindAll(d => d.IsOnline);
                if (online.Count == 0)
                {
                    Toast.MakeText(this, "Tidak ada perangkat VIRA Lite yang online.", ToastLength.Short)?.Show();
                    return;
                }

                var target = !string.IsNullOrEmpty(targetDevice)
                    ? online.Find(d => d.DeviceId.Equals(targetDevice, StringComparison.OrdinalIgnoreCase) || d.Alias.Contains(targetDevice, StringComparison.OrdinalIgnoreCase))
                    : online[0];

                target ??= online[0];

                var intent = new Intent(this, typeof(RemoteFileManagerActivity));
                intent.PutExtra("deviceId", target.DeviceId);
                intent.PutExtra("deviceAlias", target.Alias);
                intent.PutExtra("deviceOS", target.OS);
                intent.PutExtra("initialPath", initialPath ?? "~");
                StartActivity(intent);
            }
            catch (Exception ex)
            {
                Android.Util.Log.Error(TAG, $"LaunchRemoteFileManager error: {ex.Message}");
            }
        });
    }

    private bool TryStartActivity(Intent intent)
    {
        try { StartActivity(intent); return true; }
        catch { return false; }
    }

    private void ToggleFlashlight(bool on)
    {
        try
        {
            var cameraManager = (Android.Hardware.Camera2.CameraManager?)GetSystemService(CameraService);
            if (cameraManager == null) return;
            var cameraId = cameraManager.GetCameraIdList()?.FirstOrDefault();
            if (cameraId != null)
                cameraManager.SetTorchMode(cameraId, on);
        }
        catch (Exception ex)
        {
            Android.Util.Log.Error(TAG, $"Flashlight error: {ex.Message}");
        }
    }

    private void SendMediaKey(Android.Views.Keycode keyCode)
    {
        var audioManager = (Android.Media.AudioManager?)GetSystemService(AudioService);
        audioManager?.DispatchMediaKeyEvent(new Android.Views.KeyEvent(Android.Views.KeyEventActions.Down, keyCode));
        audioManager?.DispatchMediaKeyEvent(new Android.Views.KeyEvent(Android.Views.KeyEventActions.Up, keyCode));
    }

    /// <summary>
    /// Cek apakah pesan cocok dengan rule-based pattern.
    /// Jika cocok, eksekusi langsung tanpa kirim ke AI.
    /// Return true jika sudah ditangani.
    /// </summary>
    private async Task<bool> TryHandleAsVoiceCommandAsync(string message)
    {
        try
        {
            var lower = message.Trim().ToLowerInvariant();

            // Direct Comprehensive Greeting Voice & Text Commands
            if (lower == "halo" || lower == "hai" || lower == "hello" || lower == "hi" || lower == "hey" ||
                lower.Contains("halo vira") || lower.Contains("hai vira") || lower.Contains("hello vira") || lower.Contains("hi vira") ||
                lower.Contains("selamat pagi") || lower.Contains("selamat siang") || lower.Contains("selamat sore") || lower.Contains("selamat malam") ||
                lower.Contains("sapa saya") || lower.Contains("sapa aku") || lower == "sapa" || lower.Contains("sapa vira") ||
                lower.Contains("perkenalkan diri") || lower.Contains("siapa kamu"))
            {
                TriggerGreeting(speakVoice: true);
                return true;
            }

            // Direct Tab Navigation Voice Commands
            if (lower.Contains("buka pia") || lower.Contains("tampilkan pia") || lower.Contains("lihat skor") || 
                lower.Contains("skor saya") || lower.Contains("produktivitas") || lower.Contains("analisis saya") ||
                lower.Contains("dashboard pia") || lower == "pia" || lower == "skor")
            {
                SelectTab(1);
                var resp = "Membuka dasbor PIA Intelijen dan skor produktivitas harian Anda.";
                AddBotMessage(resp);
                _ = Task.Run(async () => await SynthesizeAndPlaySpeechAsync(resp));
                return true;
            }

            if (lower.Contains("buka drone") || lower.Contains("status drone") || lower.Contains("eagle gcs") || 
                lower.Contains("buka eagle") || lower.Contains("jam tangan") || lower.Contains("wearable") || 
                lower.Contains("hub drone") || lower.Contains("kendali drone") || lower.Contains("node center"))
            {
                SelectTab(2);
                var resp = "Membuka hub misi drone Eagle GCS, kamera Moonharvest, dan wearable LilyGO.";
                AddBotMessage(resp);
                _ = Task.Run(async () => await SynthesizeAndPlaySpeechAsync(resp));
                return true;
            }

            if (lower.Contains("mode chat") || lower.Contains("kembali ke chat") || lower.Contains("buka chat") || 
                lower.Contains("obrolan") || lower.Contains("ke obrolan"))
            {
                SelectTab(0);
                var resp = "Kembali ke ruang obrolan VIRA.";
                AddBotMessage(resp);
                _ = Task.Run(async () => await SynthesizeAndPlaySpeechAsync(resp));
                return true;
            }

            var registry = GetPatternRegistry();
            if (registry == null) return false;

            var patternMatch = registry.FindMatch(message);
            if (patternMatch == null) return false;

            var context = new ConversationContext();
            var result = await patternMatch.Pattern.Handler
                .HandleAsync(patternMatch.Match, context);

            if (result.DeferToAi) return false; // tidak ada data nyata → serahkan ke AI

            // Tampilkan response
            AddBotMessage(result.Response);
            if (result.Speak)
            {
                _ = Task.Run(async () => await SynthesizeAndPlaySpeechAsync(result.Response));
            }

            // Eksekusi action
            if (result.Action is OpenAppAction openAction)
                ExecuteOpenAppAction(openAction);
            else if (result.Action is string strAction && !string.IsNullOrEmpty(strAction))
                ExecuteStringAction(strAction);

            return true;
        }
        catch (Exception ex)
        {
            Android.Util.Log.Error(TAG, $"TryHandleAsVoiceCommand error: {ex.Message}");
            return false;
        }
    }

    private PatternRegistry? _patternRegistry;

    private PatternRegistry? GetPatternRegistry()
    {
        if (_patternRegistry != null) return _patternRegistry;
        try
        {
            var httpClient = new System.Net.Http.HttpClient();
            _patternRegistry = new PatternRegistry(
                TaskManager.Shared,
                new WeatherApiService(httpClient),
                new NewsApiService(httpClient));
        }
        catch (Exception ex)
        {
            Android.Util.Log.Error(TAG, $"GetPatternRegistry error: {ex.Message}");
        }
        return _patternRegistry;
    }
    
    protected override void OnActivityResult(int requestCode, Result resultCode, Intent? data)
    {
        base.OnActivityResult(requestCode, resultCode, data);
        
        // VoiceActiveActivity result (requestCode 100) — alur utama voice
        if (requestCode == 100 && resultCode == Result.Ok && data != null)
        {
            var transcription = data.GetStringExtra("transcription");
            Android.Util.Log.Info(TAG, $"🎙️ Voice transcription received: '{transcription}'");
            if (!string.IsNullOrEmpty(transcription) && _inputBox != null)
            {
                _inputBox.Text = transcription;
                OnSendButtonClick(null, System.EventArgs.Empty);
            }
            else
            {
                Android.Util.Log.Warn(TAG, $"⚠️ Voice result empty or _inputBox null. transcription='{transcription}', _inputBox={_inputBox != null}");
            }
        }
        
        // STT result from Android RecognizerIntent (requestCode 10) — handled by AndroidAudioRecorder
        // UnifiedVoiceService handles this internally via RecognizeSpeechAsync()
        if (requestCode == 10)
        {
            Android.Util.Log.Info(TAG, "STT result received (requestCode 10) — handled by UnifiedVoiceService");
        }
    }
    
    private void ScrollToBottom()
    {
        _scrollView?.Post(() => _scrollView.FullScroll(FocusSearchDirection.Down));
    }

    private void StartBatteryAnalysisService()
    {
        try
        {
            var serviceIntent = new Intent(this, typeof(Services.BatteryAnalysisService));
            if (Build.VERSION.SdkInt >= BuildVersionCodes.O)
                StartForegroundService(serviceIntent);
            else
                StartService(serviceIntent);
            Android.Util.Log.Info(TAG, "✅ BatteryAnalysisService started");
        }
        catch (Exception ex)
        {
            Android.Util.Log.Warn(TAG, $"⚠️ Could not start BatteryAnalysisService: {ex.Message}");
        }
    }

    private void StartPeriodicTimer()
    {
        _periodicTimer = new System.Threading.Timer(async _ =>
        {
            if (_isInBackground) return;
            try
            {
                if (_contextAnalysis != null)
                    await _contextAnalysis.AnalyzeIfDueAsync();
                if (_proactiveSuggestion != null)
                    await _proactiveSuggestion.OnPeriodicCheckAsync();
            }
            catch (Exception ex)
            {
                Android.Util.Log.Error(TAG, $"Periodic timer error: {ex.Message}");
            }
        }, null, TimeSpan.FromMinutes(30), TimeSpan.FromMinutes(30));
        Android.Util.Log.Info(TAG, "✅ Periodic timer started (30 min interval)");
    }

    private void RegisterBatteryReceiver()
    {
        try
        {
            if (_contextCollector == null) return;
            _batteryReceiver = new Services.BatteryUpdateReceiver(_contextCollector);
            RegisterReceiver(_batteryReceiver, new IntentFilter(Intent.ActionBatteryChanged));
            Android.Util.Log.Info(TAG, "✅ BatteryUpdateReceiver registered");
        }
        catch (Exception ex)
        {
            Android.Util.Log.Warn(TAG, $"⚠️ Could not register BatteryUpdateReceiver: {ex.Message}");
        }
    }

    public override void OnRequestPermissionsResult(int requestCode, string[] permissions, Permission[] grantResults)
    {
        base.OnRequestPermissionsResult(requestCode, permissions, grantResults);
        
        if (requestCode == ReqContacts)
        {
            var granted = grantResults.Length > 0 && grantResults.All(g => g == Permission.Granted);
            var pending = _contactsPermission;
            _contactsPermission = null;
            pending?.TrySetResult(granted);
            return;
        }

        if (requestCode == 1)
        {
            Android.Util.Log.Info(TAG, "Permissions result received");
        }
    }
    
    // Rich Card Creation Methods
    
    private View CreateWeatherCard(ChatMessage message)
    {
        var container = CreateCardContainer(false);
        
        var card = new LinearLayout(this)
        {
            Orientation = Orientation.Vertical,
            LayoutParameters = new LinearLayout.LayoutParams(
                ViewGroup.LayoutParams.WrapContent,
                ViewGroup.LayoutParams.WrapContent)
        };
        
        var cardDrawable = new GradientDrawable();
        cardDrawable.SetColor(Android.Graphics.Color.ParseColor("#0DFFFFFF")); cardDrawable.SetStroke(2, Android.Graphics.Color.ParseColor("#1AFFFFFF"));
        cardDrawable.SetCornerRadius(48);
        card.Background = cardDrawable;
        card.SetPadding(48, 32, 48, 32);
        
        // Title
        var title = new TextView(this)
        {
            Text = "🌤 Cuaca Hari Ini",
            TextSize = 18
        };
        title.SetTextColor(Android.Graphics.Color.White);
        title.SetTypeface(null, Android.Graphics.TypefaceStyle.Bold);
        card.AddView(title);
        
        if (message.Weather != null)
        {
            // Temperature
            var temp = new TextView(this)
            {
                Text = message.Weather.Temp,
                TextSize = 48,
                LayoutParameters = new LinearLayout.LayoutParams(
                    ViewGroup.LayoutParams.WrapContent,
                    ViewGroup.LayoutParams.WrapContent)
                {
                    TopMargin = 16
                }
            };
            temp.SetTextColor(Android.Graphics.Color.White);
            temp.SetTypeface(null, Android.Graphics.TypefaceStyle.Bold);
            card.AddView(temp);
            
            // Condition
            var condition = new TextView(this)
            {
                Text = message.Weather.Condition,
                TextSize = 16
            };
            condition.SetTextColor(Android.Graphics.Color.ParseColor("#94A3B8"));
            card.AddView(condition);
            
            // Details
            var details = new LinearLayout(this)
            {
                Orientation = Orientation.Horizontal,
                LayoutParameters = new LinearLayout.LayoutParams(
                    ViewGroup.LayoutParams.MatchParent,
                    ViewGroup.LayoutParams.WrapContent)
                {
                    TopMargin = 24
                }
            };
            
            details.AddView(CreateWeatherDetail("💧", "Kelembaban", message.Weather.Humidity));
            details.AddView(CreateWeatherDetail("☀️", "UV Index", message.Weather.UV));
            
            card.AddView(details);
            
            // Tomorrow
            var tomorrow = new TextView(this)
            {
                Text = $"Besok: {message.Weather.Tomorrow}",
                TextSize = 14,
                LayoutParameters = new LinearLayout.LayoutParams(
                    ViewGroup.LayoutParams.WrapContent,
                    ViewGroup.LayoutParams.WrapContent)
                {
                    TopMargin = 16
                }
            };
            tomorrow.SetTextColor(Android.Graphics.Color.ParseColor("#64748B"));
            card.AddView(tomorrow);
        }
        
        container.AddView(card);
        return container;
    }
    
    private LinearLayout CreateWeatherDetail(string icon, string label, string value)
    {
        var detail = new LinearLayout(this)
        {
            Orientation = Orientation.Vertical,
            LayoutParameters = new LinearLayout.LayoutParams(
                0,
                ViewGroup.LayoutParams.WrapContent)
            {
                Weight = 1
            }
        };
        
        var iconText = new TextView(this)
        {
            Text = icon,
            TextSize = 24
        };
        detail.AddView(iconText);
        
        var labelText = new TextView(this)
        {
            Text = label,
            TextSize = 12
        };
        labelText.SetTextColor(Android.Graphics.Color.ParseColor("#64748B"));
        detail.AddView(labelText);
        
        var valueText = new TextView(this)
        {
            Text = value,
            TextSize = 16
        };
        valueText.SetTextColor(Android.Graphics.Color.White);
        valueText.SetTypeface(null, Android.Graphics.TypefaceStyle.Bold);
        detail.AddView(valueText);
        
        return detail;
    }
    
    private View CreateScheduleCard(ChatMessage message)
    {
        var container = CreateCardContainer(false);
        
        var card = new LinearLayout(this)
        {
            Orientation = Orientation.Vertical,
            LayoutParameters = new LinearLayout.LayoutParams(
                ViewGroup.LayoutParams.WrapContent,
                ViewGroup.LayoutParams.WrapContent)
        };
        
        var cardDrawable = new GradientDrawable();
        cardDrawable.SetColor(Android.Graphics.Color.ParseColor("#0DFFFFFF")); cardDrawable.SetStroke(2, Android.Graphics.Color.ParseColor("#1AFFFFFF"));
        cardDrawable.SetCornerRadius(48);
        card.Background = cardDrawable;
        card.SetPadding(48, 32, 48, 32);
        
        // Title
        var title = new TextView(this)
        {
            Text = "📅 Jadwal Hari Ini",
            TextSize = 18
        };
        title.SetTextColor(Android.Graphics.Color.White);
        title.SetTypeface(null, Android.Graphics.TypefaceStyle.Bold);
        card.AddView(title);
        
        if (message.Schedule != null)
        {
            foreach (var item in message.Schedule)
            {
                var scheduleItem = CreateScheduleItem(item);
                card.AddView(scheduleItem);
            }
        }
        
        container.AddView(card);
        return container;
    }
    
    private LinearLayout CreateScheduleItem(ScheduleItem item)
    {
        var itemLayout = new LinearLayout(this)
        {
            Orientation = Orientation.Horizontal,
            LayoutParameters = new LinearLayout.LayoutParams(
                ViewGroup.LayoutParams.MatchParent,
                ViewGroup.LayoutParams.WrapContent)
            {
                TopMargin = 24
            }
        };
        itemLayout.SetGravity(GravityFlags.CenterVertical);
        
        // Color indicator
        var indicator = new View(this)
        {
            LayoutParameters = new LinearLayout.LayoutParams(8, 80)
            {
                RightMargin = 24
            }
        };
        var indicatorDrawable = new GradientDrawable();
        indicatorDrawable.SetColor(Android.Graphics.Color.ParseColor(item.Color));
        indicatorDrawable.SetCornerRadius(4);
        indicator.Background = indicatorDrawable;
        itemLayout.AddView(indicator);
        
        // Content
        var content = new LinearLayout(this)
        {
            Orientation = Orientation.Vertical,
            LayoutParameters = new LinearLayout.LayoutParams(
                0,
                ViewGroup.LayoutParams.WrapContent)
            {
                Weight = 1
            }
        };
        
        var time = new TextView(this)
        {
            Text = item.Time,
            TextSize = 14
        };
        time.SetTextColor(Android.Graphics.Color.ParseColor("#64748B"));
        content.AddView(time);
        
        var titleText = new TextView(this)
        {
            Text = item.Title,
            TextSize = 16
        };
        titleText.SetTextColor(Android.Graphics.Color.White);
        titleText.SetTypeface(null, Android.Graphics.TypefaceStyle.Bold);
        content.AddView(titleText);
        
        var location = new TextView(this)
        {
            Text = item.Location,
            TextSize = 14
        };
        location.SetTextColor(Android.Graphics.Color.ParseColor("#94A3B8"));
        content.AddView(location);
        
        itemLayout.AddView(content);
        
        return itemLayout;
    }
    
    private View CreateNewsCard(ChatMessage message)
    {
        var container = CreateCardContainer(false);
        
        var card = new LinearLayout(this)
        {
            Orientation = Orientation.Vertical,
            LayoutParameters = new LinearLayout.LayoutParams(
                ViewGroup.LayoutParams.WrapContent,
                ViewGroup.LayoutParams.WrapContent)
        };
        
        var cardDrawable = new GradientDrawable();
        cardDrawable.SetColor(Android.Graphics.Color.ParseColor("#0DFFFFFF")); cardDrawable.SetStroke(2, Android.Graphics.Color.ParseColor("#1AFFFFFF"));
        cardDrawable.SetCornerRadius(48);
        card.Background = cardDrawable;
        card.SetPadding(48, 32, 48, 32);
        
        // Title
        var title = new TextView(this)
        {
            Text = "📰 Berita Terkini",
            TextSize = 18
        };
        title.SetTextColor(Android.Graphics.Color.White);
        title.SetTypeface(null, Android.Graphics.TypefaceStyle.Bold);
        card.AddView(title);
        
        if (message.NewsItems != null)
        {
            foreach (var item in message.NewsItems)
            {
                var newsItem = CreateNewsItem(item);
                card.AddView(newsItem);
            }
        }
        
        container.AddView(card);
        return container;
    }
    
    private LinearLayout CreateNewsItem(NewsItem item)
    {
        var itemLayout = new LinearLayout(this)
        {
            Orientation = Orientation.Vertical,
            LayoutParameters = new LinearLayout.LayoutParams(
                ViewGroup.LayoutParams.MatchParent,
                ViewGroup.LayoutParams.WrapContent)
            {
                TopMargin = 24
            }
        };
        
        var category = new TextView(this)
        {
            Text = item.Category,
            TextSize = 12
        };
        category.SetTextColor(Android.Graphics.Color.ParseColor("#3B82F6"));
        itemLayout.AddView(category);
        
        var titleText = new TextView(this)
        {
            Text = item.Title,
            TextSize = 16,
            LayoutParameters = new LinearLayout.LayoutParams(
                ViewGroup.LayoutParams.MatchParent,
                ViewGroup.LayoutParams.WrapContent)
            {
                TopMargin = 8
            }
        };
        titleText.SetTextColor(Android.Graphics.Color.White);
        itemLayout.AddView(titleText);
        
        return itemLayout;
    }
    
    private View CreateTrafficCard(ChatMessage message)
    {
        var container = CreateCardContainer(false);
        
        var card = new LinearLayout(this)
        {
            Orientation = Orientation.Vertical,
            LayoutParameters = new LinearLayout.LayoutParams(
                ViewGroup.LayoutParams.WrapContent,
                ViewGroup.LayoutParams.WrapContent)
        };
        
        var cardDrawable = new GradientDrawable();
        cardDrawable.SetColor(Android.Graphics.Color.ParseColor("#0DFFFFFF")); cardDrawable.SetStroke(2, Android.Graphics.Color.ParseColor("#1AFFFFFF"));
        cardDrawable.SetCornerRadius(48);
        card.Background = cardDrawable;
        card.SetPadding(48, 32, 48, 32);
        
        // Title
        var title = new TextView(this)
        {
            Text = "🚗 Kondisi Lalu Lintas",
            TextSize = 18
        };
        title.SetTextColor(Android.Graphics.Color.White);
        title.SetTypeface(null, Android.Graphics.TypefaceStyle.Bold);
        card.AddView(title);
        
        if (message.TrafficData != null)
        {
            foreach (var route in message.TrafficData)
            {
                var routeItem = CreateTrafficRoute(route);
                card.AddView(routeItem);
            }
        }
        
        container.AddView(card);
        return container;
    }
    
    private LinearLayout CreateTrafficRoute(TrafficRoute route)
    {
        var itemLayout = new LinearLayout(this)
        {
            Orientation = Orientation.Horizontal,
            LayoutParameters = new LinearLayout.LayoutParams(
                ViewGroup.LayoutParams.MatchParent,
                ViewGroup.LayoutParams.WrapContent)
            {
                TopMargin = 24
            }
        };
        itemLayout.SetGravity(GravityFlags.CenterVertical);
        
        // Content
        var content = new LinearLayout(this)
        {
            Orientation = Orientation.Vertical,
            LayoutParameters = new LinearLayout.LayoutParams(
                0,
                ViewGroup.LayoutParams.WrapContent)
            {
                Weight = 1
            }
        };
        
        var routeText = new TextView(this)
        {
            Text = route.Route,
            TextSize = 16
        };
        routeText.SetTextColor(Android.Graphics.Color.White);
        routeText.SetTypeface(null, Android.Graphics.TypefaceStyle.Bold);
        content.AddView(routeText);
        
        var status = new TextView(this)
        {
            Text = route.Status,
            TextSize = 14
        };
        status.SetTextColor(Android.Graphics.Color.ParseColor(route.Color));
        content.AddView(status);
        
        itemLayout.AddView(content);
        
        // ETA
        var eta = new TextView(this)
        {
            Text = route.ETA,
            TextSize = 20
        };
        eta.SetTextColor(Android.Graphics.Color.White);
        eta.SetTypeface(null, Android.Graphics.TypefaceStyle.Bold);
        itemLayout.AddView(eta);
        
        return itemLayout;
    }
    
    private View CreateReminderCard(ChatMessage message)
    {
        var container = CreateCardContainer(false);
        
        var card = new LinearLayout(this)
        {
            Orientation = Orientation.Vertical,
            LayoutParameters = new LinearLayout.LayoutParams(
                ViewGroup.LayoutParams.WrapContent,
                ViewGroup.LayoutParams.WrapContent)
        };
        
        var cardDrawable = new GradientDrawable();
        cardDrawable.SetColor(Android.Graphics.Color.ParseColor("#0DFFFFFF")); cardDrawable.SetStroke(2, Android.Graphics.Color.ParseColor("#1AFFFFFF"));
        cardDrawable.SetCornerRadius(48);
        card.Background = cardDrawable;
        card.SetPadding(48, 32, 48, 32);
        
        // Title
        var title = new TextView(this)
        {
            Text = "🔔 Pengingat Aktif",
            TextSize = 18
        };
        title.SetTextColor(Android.Graphics.Color.White);
        title.SetTypeface(null, Android.Graphics.TypefaceStyle.Bold);
        card.AddView(title);
        
        if (message.Reminders != null)
        {
            foreach (var reminder in message.Reminders)
            {
                var reminderItem = CreateReminderItem(reminder);
                card.AddView(reminderItem);
            }
        }
        
        container.AddView(card);
        return container;
    }
    
    private LinearLayout CreateReminderItem(ReminderItem reminder)
    {
        var itemLayout = new LinearLayout(this)
        {
            Orientation = Orientation.Horizontal,
            LayoutParameters = new LinearLayout.LayoutParams(
                ViewGroup.LayoutParams.MatchParent,
                ViewGroup.LayoutParams.WrapContent)
            {
                TopMargin = 24
            }
        };
        itemLayout.SetGravity(GravityFlags.CenterVertical);
        
        // Checkbox
        var checkbox = new TextView(this)
        {
            Text = reminder.IsCompleted ? "✅" : "⬜",
            TextSize = 20,
            LayoutParameters = new LinearLayout.LayoutParams(
                ViewGroup.LayoutParams.WrapContent,
                ViewGroup.LayoutParams.WrapContent)
            {
                RightMargin = 24
            }
        };
        itemLayout.AddView(checkbox);
        
        // Content
        var content = new LinearLayout(this)
        {
            Orientation = Orientation.Vertical,
            LayoutParameters = new LinearLayout.LayoutParams(
                0,
                ViewGroup.LayoutParams.WrapContent)
            {
                Weight = 1
            }
        };
        
        var time = new TextView(this)
        {
            Text = reminder.Time,
            TextSize = 14
        };
        time.SetTextColor(Android.Graphics.Color.ParseColor("#64748B"));
        content.AddView(time);
        
        var titleText = new TextView(this)
        {
            Text = reminder.Title,
            TextSize = 16
        };
        titleText.SetTextColor(reminder.IsCompleted 
            ? Android.Graphics.Color.ParseColor("#64748B") 
            : Android.Graphics.Color.White);
        if (reminder.IsCompleted)
        {
            titleText.PaintFlags = titleText.PaintFlags | Android.Graphics.PaintFlags.StrikeThruText;
        }
        content.AddView(titleText);
        
        itemLayout.AddView(content);
        
        return itemLayout;
    }
    
    private View CreateCoffeeCard(ChatMessage message)
    {
        var container = CreateCardContainer(false);
        
        var card = new LinearLayout(this)
        {
            Orientation = Orientation.Vertical,
            LayoutParameters = new LinearLayout.LayoutParams(
                ViewGroup.LayoutParams.WrapContent,
                ViewGroup.LayoutParams.WrapContent)
        };
        
        var cardDrawable = new GradientDrawable();
        cardDrawable.SetColor(Android.Graphics.Color.ParseColor("#0DFFFFFF")); cardDrawable.SetStroke(2, Android.Graphics.Color.ParseColor("#1AFFFFFF"));
        cardDrawable.SetCornerRadius(48);
        card.Background = cardDrawable;
        card.SetPadding(48, 32, 48, 32);
        
        // Title
        var title = new TextView(this)
        {
            Text = "☕ Pesanan Kopi",
            TextSize = 18
        };
        title.SetTextColor(Android.Graphics.Color.White);
        title.SetTypeface(null, Android.Graphics.TypefaceStyle.Bold);
        card.AddView(title);
        
        if (message.Coffee != null)
        {
            // Order details
            var orderText = new TextView(this)
            {
                Text = $"{message.Coffee.Size} {message.Coffee.Type}",
                TextSize = 20,
                LayoutParameters = new LinearLayout.LayoutParams(
                    ViewGroup.LayoutParams.WrapContent,
                    ViewGroup.LayoutParams.WrapContent)
                {
                    TopMargin = 16
                }
            };
            orderText.SetTextColor(Android.Graphics.Color.White);
            orderText.SetTypeface(null, Android.Graphics.TypefaceStyle.Bold);
            card.AddView(orderText);
            
            // Location
            var location = new TextView(this)
            {
                Text = $"📍 {message.Coffee.Location}",
                TextSize = 14,
                LayoutParameters = new LinearLayout.LayoutParams(
                    ViewGroup.LayoutParams.WrapContent,
                    ViewGroup.LayoutParams.WrapContent)
                {
                    TopMargin = 8
                }
            };
            location.SetTextColor(Android.Graphics.Color.ParseColor("#94A3B8"));
            card.AddView(location);
            
            // ETA and Price
            var details = new LinearLayout(this)
            {
                Orientation = Orientation.Horizontal,
                LayoutParameters = new LinearLayout.LayoutParams(
                    ViewGroup.LayoutParams.MatchParent,
                    ViewGroup.LayoutParams.WrapContent)
                {
                    TopMargin = 24
                }
            };
            
            var eta = new TextView(this)
            {
                Text = $"⏱ {message.Coffee.ETA}",
                TextSize = 14,
                LayoutParameters = new LinearLayout.LayoutParams(
                    0,
                    ViewGroup.LayoutParams.WrapContent)
                {
                    Weight = 1
                }
            };
            eta.SetTextColor(Android.Graphics.Color.ParseColor("#3B82F6"));
            details.AddView(eta);
            
            var price = new TextView(this)
            {
                Text = message.Coffee.Price,
                TextSize = 16
            };
            price.SetTextColor(Android.Graphics.Color.White);
            price.SetTypeface(null, Android.Graphics.TypefaceStyle.Bold);
            details.AddView(price);
            
            card.AddView(details);
            
            // Confirmation
            var confirm = new TextView(this)
            {
                Text = "✅ Pesanan dikonfirmasi",
                TextSize = 14,
                LayoutParameters = new LinearLayout.LayoutParams(
                    ViewGroup.LayoutParams.WrapContent,
                    ViewGroup.LayoutParams.WrapContent)
                {
                    TopMargin = 16
                }
            };
            confirm.SetTextColor(Android.Graphics.Color.ParseColor("#22C55E"));
            card.AddView(confirm);
        }
        
        container.AddView(card);
        return container;
    }
    
    private View CreateMusicCard(ChatMessage message)
    {
        var container = CreateCardContainer(false);
        
        var card = new LinearLayout(this)
        {
            Orientation = Orientation.Vertical,
            LayoutParameters = new LinearLayout.LayoutParams(
                ViewGroup.LayoutParams.WrapContent,
                ViewGroup.LayoutParams.WrapContent)
        };
        
        var cardDrawable = new GradientDrawable();
        cardDrawable.SetColor(Android.Graphics.Color.ParseColor("#0DFFFFFF")); cardDrawable.SetStroke(2, Android.Graphics.Color.ParseColor("#1AFFFFFF"));
        cardDrawable.SetCornerRadius(48);
        card.Background = cardDrawable;
        card.SetPadding(48, 32, 48, 32);
        
        // Title
        var title = new TextView(this)
        {
            Text = "🎵 Sedang Diputar",
            TextSize = 18
        };
        title.SetTextColor(Android.Graphics.Color.White);
        title.SetTypeface(null, Android.Graphics.TypefaceStyle.Bold);
        card.AddView(title);
        
        if (message.Music != null)
        {
            // Playlist
            var playlist = new TextView(this)
            {
                Text = message.Music.Playlist,
                TextSize = 14,
                LayoutParameters = new LinearLayout.LayoutParams(
                    ViewGroup.LayoutParams.WrapContent,
                    ViewGroup.LayoutParams.WrapContent)
                {
                    TopMargin = 16
                }
            };
            playlist.SetTextColor(Android.Graphics.Color.ParseColor("#8B5CF6"));
            card.AddView(playlist);
            
            // Current song
            var song = new TextView(this)
            {
                Text = message.Music.CurrentSong,
                TextSize = 20,
                LayoutParameters = new LinearLayout.LayoutParams(
                    ViewGroup.LayoutParams.WrapContent,
                    ViewGroup.LayoutParams.WrapContent)
                {
                    TopMargin = 8
                }
            };
            song.SetTextColor(Android.Graphics.Color.White);
            song.SetTypeface(null, Android.Graphics.TypefaceStyle.Bold);
            card.AddView(song);
            
            // Artist
            var artist = new TextView(this)
            {
                Text = message.Music.Artist,
                TextSize = 16,
                LayoutParameters = new LinearLayout.LayoutParams(
                    ViewGroup.LayoutParams.WrapContent,
                    ViewGroup.LayoutParams.WrapContent)
                {
                    TopMargin = 4
                }
            };
            artist.SetTextColor(Android.Graphics.Color.ParseColor("#94A3B8"));
            card.AddView(artist);
            
            // Total songs
            var total = new TextView(this)
            {
                Text = $"{message.Music.TotalSongs} lagu dalam playlist",
                TextSize = 14,
                LayoutParameters = new LinearLayout.LayoutParams(
                    ViewGroup.LayoutParams.WrapContent,
                    ViewGroup.LayoutParams.WrapContent)
                {
                    TopMargin = 16
                }
            };
            total.SetTextColor(Android.Graphics.Color.ParseColor("#64748B"));
            card.AddView(total);
        }
        
        container.AddView(card);
        return container;
    }
    
    private LinearLayout CreateCardContainer(bool isUser)
    {
        var cardContainer = new LinearLayout(this)
        {
            Orientation = Orientation.Vertical,
            LayoutParameters = new LinearLayout.LayoutParams(
                ViewGroup.LayoutParams.MatchParent,
                ViewGroup.LayoutParams.WrapContent)
            {
                BottomMargin = 32
            }
        };
        cardContainer.SetGravity(isUser ? GravityFlags.Right : GravityFlags.Left);
        
        // Label (Vira or You)
        var label = new TextView(this)
        {
            Text = isUser ? "You" : "Vira",
            TextSize = 12,
            LayoutParameters = new LinearLayout.LayoutParams(
                ViewGroup.LayoutParams.WrapContent,
                ViewGroup.LayoutParams.WrapContent)
            {
                BottomMargin = 12
            }
        };
        label.SetTextColor(Android.Graphics.Color.ParseColor("#64748B"));
        cardContainer.AddView(label);
        
        return cardContainer;
    }

    /// <summary>
    /// Creates and configures UnifiedVoiceService with keys from SharedPreferences.
    /// Called once on startup and again when keys change in Settings.
    /// </summary>
    private UnifiedVoiceService CreateVoiceService(Android.Content.ISharedPreferences? prefs)
    {
        var recorder = new Services.AndroidAudioRecorder();
        var service  = new UnifiedVoiceService(new HttpClient(), recorder);

        var geminiKey   = prefs?.GetString("gemini_api_key", null);
        var groqKey     = prefs?.GetString("groq_api_key", null);
        var geminiVoice = prefs?.GetString("gemini_tts_voice", "Sulafat");

        service.SetApiKey(geminiKey ?? string.Empty);
        service.SetGroqApiKey(groqKey ?? string.Empty);
        service.SetVoice(geminiVoice ?? "Sulafat");
        service.SetLanguage("id-ID");

        var geminiStatus = string.IsNullOrEmpty(geminiKey) ? "❌ not set" : $"✅ set ({geminiKey.Length} chars)";
        var groqStatus   = string.IsNullOrEmpty(groqKey) ? "❌ not set" : $"✅ set ({groqKey.Length} chars)";
        Android.Util.Log.Info(TAG, $"✅ UnifiedVoiceService created — Gemini: {geminiStatus}, Groq: {groqStatus}, voice: {geminiVoice}");

        return service;
    }
    
    private HybridMessageProcessor CreateMessageProcessor(IGeminiService chatService)
    {
        // Create all required dependencies
        var httpClient = new HttpClient();
        var taskManager = TaskManager.Shared;
        var weatherService = new WeatherApiService(httpClient);
        var newsService = new NewsApiService(httpClient);
        var patternRegistry = new PatternRegistry(taskManager, weatherService, newsService);
        var ruleProcessor = new RuleBasedProcessor(patternRegistry);
        var prefsService = new PreferencesService();
        
        return new HybridMessageProcessor(ruleProcessor, chatService, chatService, chatService, prefsService);
    }
    
    // Sidebar listener implementation
    private class SidebarListener : Java.Lang.Object, ChatHistorySidebar.ISidebarListener
    {
        private readonly MainActivity _activity;
        
        public SidebarListener(MainActivity activity)
        {
            _activity = activity;
        }
        
        public void OnConversationSelected(string conversationId)
        {
            Android.Util.Log.Info(TAG, $"📂 Conversation selected: {conversationId}");
            _activity.LoadConversation(conversationId);
        }
        
        public void OnNewChatRequested()
        {
            Android.Util.Log.Info(TAG, "📂 New chat requested");
            _activity.CreateNewChat();
        }
        
        public void OnClearHistoryRequested()
        {
            Android.Util.Log.Info(TAG, "📂 Clear history requested");
            _activity.ShowClearHistoryConfirmation();
        }
    }
    
    private void LoadConversation(string conversationId)
    {
        try
        {
            var conversation = _conversationManager?.SwitchToConversation(conversationId);
            if (conversation != null)
            {
                // Clear current chat display
                _chatLayout?.RemoveAllViews();
                
                // Load and display messages from conversation
                foreach (var msg in conversation.Messages)
                {
                    if (msg.Role == ChatMessageRole.User)
                    {
                        AddUserMessage(msg.Content);
                    }
                    else
                    {
                        AddBotMessage(msg.Content);
                    }
                }
                
                ScrollToBottom();
                Android.Util.Log.Info(TAG, $"✅ Loaded conversation with {conversation.Messages.Count} messages");
            }
        }
        catch (Exception ex)
        {
            Android.Util.Log.Error(TAG, $"❌ Error loading conversation: {ex.Message}");
            Toast.MakeText(this, "Gagal memuat percakapan", ToastLength.Short)?.Show();
        }
    }
    
    private void CreateNewChat()
    {
        try
        {
            _conversationManager?.CreateNewConversation();
            
            // Clear current chat display
            _chatLayout?.RemoveAllViews();
            
            // Add welcome message
            TriggerGreeting(speakVoice: false);
            
            Android.Util.Log.Info(TAG, "✅ Created new chat");
            Toast.MakeText(this, "Percakapan baru dibuat", ToastLength.Short)?.Show();
        }
        catch (Exception ex)
        {
            Android.Util.Log.Error(TAG, $"❌ Error creating new chat: {ex.Message}");
        }
    }
    
    private void ShowClearHistoryConfirmation()
    {
        new AlertDialog.Builder(this)
            .SetTitle("Hapus Semua Riwayat")
            .SetMessage("Apakah Anda yakin ingin menghapus semua riwayat percakapan? Tindakan ini tidak dapat dibatalkan.")
            .SetPositiveButton("Hapus", (s, e) =>
            {
                try
                {
                    _conversationManager?.DeleteAllConversations();
                    
                    // Clear current chat display
                    _chatLayout?.RemoveAllViews();
                    
                    // Create new conversation
                    CreateNewChat();
                    
                    // Refresh sidebar
                    _sidebar?.RefreshConversations();
                    
                    Android.Util.Log.Info(TAG, "✅ Cleared all conversation history");
                    Toast.MakeText(this, "Semua riwayat dihapus", ToastLength.Short)?.Show();
                }
                catch (Exception ex)
                {
                    Android.Util.Log.Error(TAG, $"❌ Error clearing history: {ex.Message}");
                    Toast.MakeText(this, "Gagal menghapus riwayat", ToastLength.Short)?.Show();
                }
            })
            .SetNegativeButton("Batal", (s, e) => { })
            .Show();
    }
}
