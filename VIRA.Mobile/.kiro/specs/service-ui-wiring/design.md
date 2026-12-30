# Design Document: Service-UI Wiring

## Overview

Fitur ini menghubungkan service-service yang sudah ada ke UI aplikasi VIRA Android. Semua service (`ContextAnalysisService`, `ProactiveSuggestionService`, `SmartAlertService`, `ProductivityScoringService`, `DailyPlanningService`, `UserContextCollector`) sudah diimplementasi tetapi belum dipanggil dari `MainActivity` maupun layout. Komponen UI (`SmartAlertDisplay`, `DailyInsightsPanel`, `ProductivityDashboard`) juga sudah dibuat tetapi belum ditambahkan ke layout. Voice command patterns sudah terdaftar di `PatternRegistry` tetapi `ExecuteStringAction` belum diimplementasi.

Tujuan utama:
1. Wire service konteks ke `MainActivity` dengan inisialisasi dan timer periodik 30 menit
2. Tambahkan `SmartAlertDisplay` ke layout `MainActivity`
3. Implementasi `ExecuteStringAction` untuk semua voice command categories
4. Wire `DailyInsightsPanel` dan `ProductivityDashboard` ke `SettingsActivity`
5. Sambungkan `BatteryAnalysisService` ke `UserContextCollector`
6. Tambahkan data retention cleanup dan weather fallback

---

## Architecture

```mermaid
graph TD
    subgraph MainActivity
        A[OnCreate] --> B[Init Services]
        A --> C[BuildUI]
        A --> D[Start Timer 30min]
        A --> E[Register BatteryReceiver]
        A --> F[DeleteOldConversations async]
        B --> G[UserContextCollector]
        B --> H[ContextAnalysisService]
        B --> I[SmartAlertService]
        B --> J[ProactiveSuggestionService]
        C --> K[SmartAlertDisplay]
        D --> L[AnalyzeIfDueAsync loop]
        L --> M[OnPeriodicCheckAsync]
    end

    subgraph SettingsActivity
        N[OnCreate] --> O[DailyInsightsPanel]
        N --> P[ProductivityDashboard]
        O --> H
        P --> Q[ProductivityScoringService]
    end

    subgraph Services
        G --> R[WeatherApiService fallback]
        H --> G
        H --> I
        I --> K
        J --> H
        S[BatteryAnalysisService] --> G
    end

    subgraph SharedState
        T[Singleton/Static instances]
        H --> T
        I --> T
        Q --> T
        T --> N
    end
```

### Pola Shared State antara MainActivity dan SettingsActivity

`ContextAnalysisService`, `SmartAlertService`, dan `ProductivityScoringService` harus di-share antara `MainActivity` dan `SettingsActivity`. Karena VIRA menggunakan Android Activity (bukan MAUI DI container), pendekatan yang dipilih adalah **static singleton** yang diinisialisasi di `MainActivity.OnCreate()` dan diakses dari `SettingsActivity`.

```csharp
// Di MainActivity — inisialisasi saat app start
public static ContextAnalysisService? SharedContextAnalysis { get; private set; }
public static SmartAlertService? SharedSmartAlert { get; private set; }
public static ProductivityScoringService? SharedProductivityScoring { get; private set; }
public static UserContextCollector? SharedContextCollector { get; private set; }
```

---

## Components and Interfaces

### 1. MainActivity — Service Initialization

Field baru yang ditambahkan ke `MainActivity`:

```csharp
// Service fields
private UserContextCollector? _contextCollector;
private ContextAnalysisService? _contextAnalysis;
private SmartAlertService? _smartAlertService;
private ProactiveSuggestionService? _proactiveSuggestion;

// UI components
private SmartAlertDisplay? _smartAlertDisplay;

// Timer periodik
private System.Threading.Timer? _periodicTimer;
private bool _isInBackground = false;

// Battery receiver
private BatteryUpdateReceiver? _batteryReceiver;
```

Urutan inisialisasi di `OnCreate()`:

```csharp
// 1. Buat dependencies
var taskManager = new TaskManager(this);
var weatherService = new WeatherApiService(new HttpClient());
_contextCollector = new UserContextCollector(taskManager, weatherService);

// 2. Buat services (urutan penting: SmartAlert dulu, baru ContextAnalysis)
_smartAlertService = new SmartAlertService();
_contextAnalysis = new ContextAnalysisService(_contextCollector, chatService, _smartAlertService);
_proactiveSuggestion = new ProactiveSuggestionService(_contextAnalysis, chatService);

// 3. Expose sebagai static untuk SettingsActivity
SharedContextAnalysis = _contextAnalysis;
SharedSmartAlert = _smartAlertService;
SharedContextCollector = _contextCollector;

// 4. Subscribe events
_proactiveSuggestion.OnSuggestionReady += OnProactiveSuggestionReady;

// 5. Jalankan analisis awal (fire-and-forget)
_ = Task.Run(async () => {
    try {
        await _contextAnalysis.AnalyzeNowAsync();
        await _proactiveSuggestion.OnAppOpenedAsync();
    } catch (Exception ex) {
        Android.Util.Log.Error(TAG, $"Context analysis error: {ex.Message}");
    }
});

// 6. Mulai timer periodik
StartPeriodicTimer();

// 7. Register battery receiver
RegisterBatteryReceiver();

// 8. Data retention cleanup
_ = Task.Run(async () => {
    try { await Task.Run(() => _storageService?.DeleteOldConversations(30)); }
    catch (Exception ex) { Android.Util.Log.Error(TAG, $"Cleanup error: {ex.Message}"); }
});
```

### 2. SmartAlertDisplay Integration

Di `BuildUI()`, tambahkan `SmartAlertDisplay` antara header dan scroll view:

```csharp
// Setelah header, sebelum _scrollView
if (_smartAlertService != null)
{
    _smartAlertDisplay = new SmartAlertDisplay(this, _smartAlertService);
    _smartAlertDisplay.LayoutParameters = new LinearLayout.LayoutParams(
        ViewGroup.LayoutParams.MatchParent,
        ViewGroup.LayoutParams.WrapContent);
    mainLayout.AddView(_smartAlertDisplay);
}
```

Di `OnResume()`, tambahkan refresh:

```csharp
_smartAlertDisplay?.Refresh();
```

### 3. ExecuteStringAction — Voice Command Handler

Method `ExecuteStringAction` yang sudah ada di `MainActivity` perlu diisi implementasinya. Struktur switch-case:

```csharp
private void ExecuteStringAction(string action, string? context = null)
{
    Android.Util.Log.Info(TAG, $"ExecuteStringAction: {action}");
    switch (action)
    {
        // ── Alarm & Timer ──────────────────────────────────────────────────
        case "alarm_set":
            StartActivity(new Intent(AlarmClock.ActionSetAlarm));
            break;
        case "timer_start":
            var timerIntent = new Intent(AlarmClock.ActionSetTimer);
            timerIntent.PutExtra(AlarmClock.ExtraLength, 300); // default 5 menit
            timerIntent.PutExtra(AlarmClock.ExtraSkipUi, false);
            StartActivity(timerIntent);
            break;

        // ── Reminder ──────────────────────────────────────────────────────
        case "reminder_set":
            StartActivity(new Intent(Intent.ActionInsertEdit)
                .SetData(Android.Provider.CalendarContract.Events.ContentUri));
            break;

        // ── DND & Focus ───────────────────────────────────────────────────
        case "dnd_on":
        case "dnd_off":
            StartActivity(new Intent(Android.Provider.Settings.ActionNotificationPolicyAccessSettings));
            break;
        case "focus_mode":
            var focusIntent = new Intent("android.settings.DIGITAL_WELLBEING_SETTINGS");
            if (!TryStartActivity(focusIntent))
                StartActivity(new Intent(Android.Provider.Settings.ActionNotificationPolicyAccessSettings));
            break;

        // ── Screenshot ────────────────────────────────────────────────────
        case "screenshot":
            AddBotMessage("📸 Screenshot tidak bisa diambil dari dalam app. Gunakan tombol Power + Volume Down secara bersamaan.");
            break;

        // ── Media Control ─────────────────────────────────────────────────
        case "media_play":
            DispatchMediaKey(KeyEvent.KeyCodeFromString("KEYCODE_MEDIA_PLAY"));
            break;
        case "media_pause":
            DispatchMediaKey(KeyEvent.KeyCodeFromString("KEYCODE_MEDIA_PAUSE"));
            break;
        case "media_next":
            DispatchMediaKey(KeyEvent.KeyCodeFromString("KEYCODE_MEDIA_NEXT"));
            break;

        // ── Health ────────────────────────────────────────────────────────
        case "health_water":
            _contextCollector?.LogWater();
            AddBotMessage("Minum air dicatat! 💧 Tetap terhidrasi ya!");
            break;
        case "health_breathe":
            AddBotMessage("🧘 Latihan napas 4-7-8:\n• Tarik napas 4 detik\n• Tahan 7 detik\n• Hembuskan 8 detik\nUlangi 3-4 kali.");
            break;
        case "health_steps":
            var fitIntent = PackageManager?.GetLaunchIntentForPackage("com.google.android.apps.fitness");
            if (fitIntent != null) StartActivity(fitIntent);
            else AddBotMessage("📱 Google Fit tidak terinstall. Coba Samsung Health atau aplikasi kesehatan lainnya.");
            break;

        // ── Utility ───────────────────────────────────────────────────────
        case "search":
            var searchIntent = new Intent(Intent.ActionWebSearch);
            searchIntent.PutExtra(SearchManager.Query, context ?? "");
            StartActivity(searchIntent);
            break;
        case "translate":
            var translateUri = Android.Net.Uri.Parse($"googletranslate://translate?text={Uri.EscapeDataString(context ?? "")}");
            var translateIntent = new Intent(Intent.ActionView, translateUri);
            if (!TryStartActivity(translateIntent))
                StartActivity(new Intent(Intent.ActionView, Android.Net.Uri.Parse("https://translate.google.com")));
            break;
        case "calculate":
            var calcIntent = PackageManager?.GetLaunchIntentForPackage("com.google.android.calculator");
            if (calcIntent != null) StartActivity(calcIntent);
            else AddBotMessage($"🔢 Hasil: {TryEvaluateExpression(context)}");
            break;

        // ── Default ───────────────────────────────────────────────────────
        default:
            Android.Util.Log.Warn(TAG, $"ExecuteStringAction: unknown action '{action}'");
            break;
    }
}
```

Helper methods:

```csharp
private bool TryStartActivity(Intent intent)
{
    try { StartActivity(intent); return true; }
    catch { return false; }
}

private void DispatchMediaKey(Keycode keyCode)
{
    var audioManager = (AudioManager?)GetSystemService(AudioService);
    var downEvent = new KeyEvent(KeyEventActions.Down, keyCode);
    var upEvent = new KeyEvent(KeyEventActions.Up, keyCode);
    audioManager?.DispatchMediaKeyEvent(downEvent);
    audioManager?.DispatchMediaKeyEvent(upEvent);
}
```

### 4. ProactiveSuggestion Event Handler

```csharp
private void OnProactiveSuggestionReady(ProactiveSuggestion suggestion)
{
    RunOnUiThread(() =>
    {
        AddBotMessage(suggestion.Message);
        if (suggestion.ActionCommand != "dismiss" && !string.IsNullOrEmpty(suggestion.ActionLabel))
        {
            AddActionButton(suggestion.ActionLabel, suggestion.ActionCommand);
        }
    });
}
```

### 5. Periodic Timer

```csharp
private void StartPeriodicTimer()
{
    _periodicTimer = new System.Threading.Timer(async _ =>
    {
        if (_isInBackground) return;
        try
        {
            await _contextAnalysis!.AnalyzeIfDueAsync();
            await _proactiveSuggestion!.OnPeriodicCheckAsync();
        }
        catch (Exception ex)
        {
            Android.Util.Log.Error(TAG, $"Periodic timer error: {ex.Message}");
        }
    }, null, TimeSpan.FromMinutes(30), TimeSpan.FromMinutes(30));
}

protected override void OnPause()
{
    base.OnPause();
    _isInBackground = true;
}

protected override void OnResume()
{
    base.OnResume();
    _isInBackground = false;
    // Trigger immediate check on resume
    _ = Task.Run(async () => {
        try { await _contextAnalysis?.AnalyzeIfDueAsync()!; }
        catch { }
    });
}

protected override void OnDestroy()
{
    _periodicTimer?.Dispose();
    _periodicTimer = null;
    if (_batteryReceiver != null)
        UnregisterReceiver(_batteryReceiver);
    base.OnDestroy();
}
```

### 6. BatteryUpdateReceiver

```csharp
// File baru: Services/BatteryUpdateReceiver.cs
[BroadcastReceiver]
public class BatteryUpdateReceiver : BroadcastReceiver
{
    private readonly UserContextCollector _collector;

    public BatteryUpdateReceiver(UserContextCollector collector)
    {
        _collector = collector;
    }

    public override void OnReceive(Context? context, Intent? intent)
    {
        if (intent?.Action != Intent.ActionBatteryChanged) return;
        var level = intent.GetIntExtra(BatteryManager.ExtraLevel, -1);
        var scale = intent.GetIntExtra(BatteryManager.ExtraScale, 100);
        if (scale > 0 && level > 0)
        {
            var percent = (int)((level / (float)scale) * 100);
            _collector.UpdateBattery(percent); // validation ada di UserContextCollector
        }
    }
}
```

Registrasi di `MainActivity.OnCreate()`:

```csharp
private void RegisterBatteryReceiver()
{
    _batteryReceiver = new BatteryUpdateReceiver(_contextCollector!);
    RegisterReceiver(_batteryReceiver, new IntentFilter(Intent.ActionBatteryChanged));
}
```

### 7. UserContextCollector — Battery Validation

Tambahkan validasi di `UpdateBattery()`:

```csharp
public void UpdateBattery(int level)
{
    if (level <= 0 || level > 100) return; // abaikan nilai invalid
    _batteryLevel = level;
}
```

### 8. WeatherApiService — Mock Fallback

Modifikasi `GetWeatherAsync()` untuk mengembalikan mock data saat API key tidak ada atau request gagal:

```csharp
public async Task<WeatherResponse?> GetWeatherAsync(string city = "Surabaya")
{
    if (string.IsNullOrEmpty(_apiKey))
    {
        Android.Util.Log.Warn("VIRA_Weather", "No API key — returning mock data");
        return GetMockWeather(city);
    }

    try
    {
        // ... existing HTTP call ...
    }
    catch (Exception ex)
    {
        Android.Util.Log.Warn("VIRA_Weather", $"Request failed: {ex.Message} — returning mock data");
        return GetMockWeather(city);
    }
}

private static WeatherResponse GetMockWeather(string city) => new()
{
    City = city,
    Temp = "28°C",
    Condition = "Cerah ☀️",
    Humidity = "70%",
    FeelsLike = "30°C",
    WindSpeed = "3 m/s",
    Description = "cerah"
};
```

### 9. SettingsActivity — DailyInsightsPanel dan ProductivityDashboard

Di `SettingsActivity.BuildUI()`, tambahkan panel di bagian atas sebelum profile card:

```csharp
// Tambahkan setelah header, sebelum profile card
var contextAnalysis = MainActivity.SharedContextAnalysis;
var productivityScoring = MainActivity.SharedProductivityScoring;

if (contextAnalysis?.LastResult != null)
{
    var insightsPanel = new DailyInsightsPanel(this, contextAnalysis);
    insightsPanel.LayoutParameters = new LinearLayout.LayoutParams(
        ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.WrapContent)
    { LeftMargin = 32, RightMargin = 32, BottomMargin = 16 };
    mainLayout.AddView(insightsPanel);
}

if (productivityScoring != null)
{
    var dashboard = new ProductivityDashboard(this, productivityScoring);
    dashboard.LayoutParameters = new LinearLayout.LayoutParams(
        ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.WrapContent)
    { LeftMargin = 32, RightMargin = 32, BottomMargin = 16 };
    mainLayout.AddView(dashboard);
}
```

---

## Data Models

Model-model yang sudah ada dan digunakan dalam wiring ini:

```csharp
// SharedModels/UserContextSnapshot.cs — sudah ada
public class UserContextSnapshot
{
    public int BatteryLevel { get; set; }       // diupdate via UpdateBattery()
    public double TemperatureCelsius { get; set; }
    public string WeatherCondition { get; set; }
    // ... field lainnya
}

// SharedModels/SmartAlert.cs — sudah ada
public class SmartAlert
{
    public string Id { get; set; }
    public AlertSeverity Severity { get; set; }
    public string Title { get; set; }
    public string Message { get; set; }
    public bool AutoDismiss { get; set; }
    public int AutoDismissSeconds { get; set; }
    public bool IsDismissed { get; set; }
}

// SharedServices/ProactiveSuggestionService.cs — sudah ada
public class ProactiveSuggestion
{
    public string Message { get; set; }
    public string ActionLabel { get; set; }
    public string ActionCommand { get; set; }
}
```

Tidak ada model baru yang perlu dibuat — semua wiring menggunakan model yang sudah ada.

---

## Correctness Properties

*A property is a characteristic or behavior that should hold true across all valid executions of a system — essentially, a formal statement about what the system should do. Properties serve as the bridge between human-readable specifications and machine-verifiable correctness guarantees.*

### Property 1: Unknown action tidak menyebabkan side effect

*For any* string yang tidak ada dalam daftar action yang dikenal (`alarm_set`, `timer_start`, `reminder_set`, `dnd_on`, `dnd_off`, `focus_mode`, `screenshot`, `media_play`, `media_pause`, `media_next`, `health_water`, `health_breathe`, `health_steps`, `search`, `translate`, `calculate`), memanggil `ExecuteStringAction` tidak boleh melempar exception dan tidak boleh mengubah state aplikasi.

**Validates: Requirements 4.11**

### Property 2: ProactiveSuggestion message selalu ditampilkan di chat

*For any* `ProactiveSuggestion` yang valid (Message tidak null/empty), ketika `OnSuggestionReady` event dipicu, `suggestion.Message` harus muncul sebagai bot message di chat area.

**Validates: Requirements 7.2**

### Property 3: Tombol aksi muncul untuk semua non-dismiss commands

*For any* `ProactiveSuggestion` dengan `ActionCommand != "dismiss"` dan `ActionLabel` tidak kosong, setelah event `OnSuggestionReady` dipicu, tombol aksi dengan label `ActionLabel` harus ditampilkan di bawah pesan.

**Validates: Requirements 7.5**

### Property 4: Battery level valid selalu diupdate

*For any* battery level dalam range [1, 100], memanggil `UserContextCollector.UpdateBattery(level)` harus mengubah nilai internal `_batteryLevel` menjadi `level` tersebut.

**Validates: Requirements 9.1, 9.3**

### Property 5: Battery level invalid selalu diabaikan

*For any* battery level di luar range [1, 100] (yaitu <= 0 atau > 100), memanggil `UserContextCollector.UpdateBattery(level)` tidak boleh mengubah nilai internal `_batteryLevel`.

**Validates: Requirements 9.3**

### Property 6: Data retention menghapus semua percakapan lama

*For any* set percakapan dengan berbagai tanggal `UpdatedAt`, setelah `DeleteOldConversations(N)` dipanggil, tidak boleh ada percakapan yang tersisa dengan `UpdatedAt` lebih dari N hari yang lalu.

**Validates: Requirements 10.2**

### Property 7: CollectAsync selalu menghasilkan snapshot valid

*For any* kondisi `WeatherApiService` (null response, mock data, network error), `UserContextCollector.CollectAsync()` harus selalu menghasilkan `UserContextSnapshot` yang tidak null dengan field-field wajib terisi (BatteryLevel, HourOfDay, DayOfWeek).

**Validates: Requirements 11.3**

---

## Error Handling

| Skenario | Penanganan |
|---|---|
| `ContextAnalysisService.AnalyzeNowAsync()` throw exception | Log error ke `Android.Util.Log.Error(TAG, ...)`, lanjutkan eksekusi |
| `WeatherApiService` gagal / no API key | Return mock data (28°C, Cerah ☀️, 70%) |
| `ExecuteStringAction` dengan action tidak dikenal | Log warning, tidak ada aksi |
| `ConversationStorageService.DeleteOldConversations()` throw exception | Log error, lanjutkan eksekusi |
| `ProactiveSuggestion` event di non-UI thread | Gunakan `RunOnUiThread()` |
| `SmartAlertDisplay` event di non-UI thread | Sudah menggunakan `Post()` di konstruktor |
| Battery level invalid (<= 0 atau > 100) | Abaikan update, pertahankan nilai sebelumnya |
| `TryStartActivity()` gagal (app tidak terinstall) | Return false, fallback ke alternatif |
| Timer periodik saat app di background | Skip eksekusi via `_isInBackground` flag |

---

## Testing Strategy

Fitur ini adalah wiring layer — menghubungkan komponen yang sudah ada. Sebagian besar logic sudah ada di service-service yang sudah ditest. Testing fokus pada:

**Unit Tests (xUnit + Moq)**

- `ExecuteStringAction` dengan setiap action yang dikenal — verifikasi Intent/API yang benar dipanggil
- `ExecuteStringAction` dengan action tidak dikenal — verifikasi tidak ada exception
- `UserContextCollector.UpdateBattery()` dengan nilai valid dan invalid
- `WeatherApiService.GetWeatherAsync()` tanpa API key — verifikasi mock data dikembalikan
- `WeatherApiService.GetWeatherAsync()` dengan HTTP error — verifikasi mock data dikembalikan
- `ConversationStorageService.DeleteOldConversations()` — verifikasi percakapan lama dihapus

**Property-Based Tests (FsCheck untuk C#)**

Setiap property test dikonfigurasi minimum 100 iterasi.

- **Property 1** — `ExecuteStringAction` dengan random unknown strings tidak throw exception
  - Tag: `Feature: service-ui-wiring, Property 1: Unknown action tidak menyebabkan side effect`
- **Property 4 & 5** — `UpdateBattery` dengan random valid/invalid levels
  - Tag: `Feature: service-ui-wiring, Property 4: Battery level valid selalu diupdate`
  - Tag: `Feature: service-ui-wiring, Property 5: Battery level invalid selalu diabaikan`
- **Property 6** — `DeleteOldConversations` dengan random sets of conversations
  - Tag: `Feature: service-ui-wiring, Property 6: Data retention menghapus semua percakapan lama`
- **Property 7** — `CollectAsync` dengan berbagai kondisi WeatherApiService
  - Tag: `Feature: service-ui-wiring, Property 7: CollectAsync selalu menghasilkan snapshot valid`

**Integration Tests (manual / device)**

- Verifikasi `SmartAlertDisplay` muncul di layout `MainActivity`
- Verifikasi `DailyInsightsPanel` dan `ProductivityDashboard` muncul di `SettingsActivity`
- Verifikasi timer periodik berjalan dan berhenti saat app di background
- Verifikasi `BatteryUpdateReceiver` terdaftar dan menerima update
- Verifikasi voice commands membuka app/dialog yang benar di device fisik
