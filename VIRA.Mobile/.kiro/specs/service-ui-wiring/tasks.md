# Implementation Plan: Service-UI Wiring

## Overview

Menghubungkan service-service yang sudah ada ke UI aplikasi VIRA Android (C# / Xamarin.Android).
Semua service sudah diimplementasi — tugas ini murni wiring: inisialisasi, event subscription, layout injection, dan implementasi handler yang belum ada.

Bahasa implementasi: **C#**

---

## Tasks

- [x] 1. Tambahkan static shared properties dan field service baru ke MainActivity
  - Tambahkan static properties `SharedContextAnalysis`, `SharedSmartAlert`, `SharedProductivityScoring`, `SharedContextCollector` ke `MainActivity`
  - Tambahkan private fields: `_contextCollector`, `_contextAnalysis`, `_smartAlertService`, `_proactiveSuggestion`, `_smartAlertDisplay`, `_periodicTimer`, `_isInBackground`, `_batteryReceiver`
  - Tambahkan `using` yang diperlukan: `VIRA.Mobile.SharedServices`, `VIRA.Mobile.Views`
  - _Requirements: 1.1, 2.1, 3.1_

- [x] 2. Inisialisasi service konteks di MainActivity.OnCreate()
  - [x] 2.1 Implementasi inisialisasi UserContextCollector, SmartAlertService, ContextAnalysisService, ProactiveSuggestionService di OnCreate() setelah step inisialisasi ViewModel yang sudah ada
    - Buat `TaskManager`, `WeatherApiService`, `UserContextCollector`
    - Buat `SmartAlertService`, lalu `ContextAnalysisService(_contextCollector, chatService, _smartAlertService)`
    - Buat `ProactiveSuggestionService(_contextAnalysis, chatService)`
    - Assign ke static shared properties
    - Subscribe `_proactiveSuggestion.OnSuggestionReady += OnProactiveSuggestionReady`
    - _Requirements: 1.1, 1.2, 7.1_

  - [x] 2.2 Jalankan analisis awal dan ProactiveSuggestion.OnAppOpenedAsync() secara fire-and-forget
    - Wrap dalam `Task.Run(async () => { ... })` dengan try-catch
    - Log error ke `Android.Util.Log.Error(TAG, ...)` jika exception
    - _Requirements: 1.2, 1.5, 7.3_

  - [x] 2.3 Implementasi StartPeriodicTimer() dan RegisterBatteryReceiver() lalu panggil dari OnCreate()
    - `StartPeriodicTimer()`: buat `System.Threading.Timer` dengan interval 30 menit, panggil `AnalyzeIfDueAsync()` dan `OnPeriodicCheckAsync()` di background thread, skip jika `_isInBackground`
    - `RegisterBatteryReceiver()`: buat `BatteryUpdateReceiver(_contextCollector!)` dan daftarkan dengan `IntentFilter(Intent.ActionBatteryChanged)`
    - _Requirements: 2.1, 2.2, 9.2_

  - [x] 2.4 Jalankan data retention cleanup secara fire-and-forget di OnCreate()
    - `Task.Run(() => _storageService?.DeleteOldConversations(30))` dengan try-catch dan log error
    - _Requirements: 10.1, 10.3_

  - [x] 2.5 Tulis unit test untuk inisialisasi service
    - Verifikasi semua service tidak null setelah OnCreate()
    - Verifikasi static shared properties ter-assign
    - _Requirements: 1.1_

- [x] 3. Update lifecycle methods OnPause(), OnResume(), OnDestroy() di MainActivity
  - Di `OnPause()`: set `_isInBackground = true`
  - Di `OnResume()`: set `_isInBackground = false`, panggil `_smartAlertDisplay?.Refresh()`, trigger `_contextAnalysis?.AnalyzeIfDueAsync()` secara fire-and-forget
  - Di `OnDestroy()`: dispose `_periodicTimer`, unregister `_batteryReceiver`
  - _Requirements: 2.3, 2.4, 2.5, 3.5_

- [x] 4. Tambahkan SmartAlertDisplay ke layout MainActivity.BuildUI()
  - Di `BuildUI()`, setelah `mainLayout.AddView(header)` dan sebelum `mainLayout.AddView(_scrollView)`, tambahkan:
    ```csharp
    if (_smartAlertService != null)
    {
        _smartAlertDisplay = new SmartAlertDisplay(this, _smartAlertService);
        _smartAlertDisplay.LayoutParameters = new LinearLayout.LayoutParams(
            ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.WrapContent);
        mainLayout.AddView(_smartAlertDisplay);
    }
    ```
  - _Requirements: 3.1, 3.2, 3.3, 3.4_

- [x] 5. Checkpoint — Pastikan semua test pass
  - Pastikan semua test pass, tanyakan ke user jika ada pertanyaan.

- [x] 6. Implementasi ExecuteStringAction — Alarm, Timer, Reminder, DND, Screenshot, Focus, Media
  - [x] 6.1 Implementasi case alarm, timer, reminder, DND, screenshot, focus_mode di ExecuteStringAction
    - `alarm_set`: `StartActivity(new Intent(AlarmClock.ActionSetAlarm))`
    - `timer_start`: `Intent(AlarmClock.ActionSetTimer)` dengan `ExtraLength = 300`, `ExtraSkipUi = false`
    - `reminder_set`: `Intent(Intent.ActionInsertEdit).SetData(CalendarContract.Events.ContentUri)`
    - `dnd_on` / `dnd_off`: `Intent(Settings.ActionNotificationPolicyAccessSettings)`
    - `screenshot`: `AddBotMessage("📸 Screenshot tidak bisa diambil dari dalam app...")`
    - `focus_mode`: coba `android.settings.DIGITAL_WELLBEING_SETTINGS`, fallback ke DND settings via `TryStartActivity()`
    - _Requirements: 4.1, 4.2, 4.3, 4.4, 4.5, 4.6, 4.7_

  - [x] 6.2 Implementasi case media control di ExecuteStringAction
    - Tambahkan helper `DispatchMediaKey(Keycode keyCode)` yang menggunakan `AudioManager.DispatchMediaKeyEvent()`
    - `media_play`: `DispatchMediaKey(Keycode.MediaPlay)`
    - `media_pause`: `DispatchMediaKey(Keycode.MediaPause)`
    - `media_next`: `DispatchMediaKey(Keycode.MediaNext)`
    - _Requirements: 4.8, 4.9, 4.10_

  - [x] 6.3 Implementasi case health commands di ExecuteStringAction
    - `health_water`: `_contextCollector?.LogWater()` + `AddBotMessage("Minum air dicatat! 💧 Tetap terhidrasi ya!")`
    - `health_breathe`: `AddBotMessage("🧘 Latihan napas 4-7-8:\n• Tarik napas 4 detik\n• Tahan 7 detik\n• Hembuskan 8 detik\nUlangi 3-4 kali.")`
    - `health_steps`: coba buka Google Fit via `PackageManager?.GetLaunchIntentForPackage("com.google.android.apps.fitness")`, fallback ke pesan informatif
    - _Requirements: 5.1, 5.2, 5.3_

  - [x] 6.4 Implementasi case utility commands dan default case di ExecuteStringAction
    - `search`: `Intent(Intent.ActionWebSearch)` dengan `SearchManager.Query = context`
    - `translate`: deep link `googletranslate://translate?text=...` via `TryStartActivity()`, fallback ke `https://translate.google.com`
    - `calculate`: coba buka kalkulator via `PackageManager`, fallback ke `AddBotMessage($"🔢 Hasil: {TryEvaluateExpression(context)}")`
    - `default`: `Android.Util.Log.Warn(TAG, $"ExecuteStringAction: unknown action '{action}'")`
    - Tambahkan helper `TryStartActivity(Intent intent)` yang return bool
    - _Requirements: 4.11, 6.1, 6.2, 6.3_

  - [x] 6.5 Tulis property test untuk ExecuteStringAction — unknown action tidak throw exception
    - **Property 1: Unknown action tidak menyebabkan side effect**
    - **Validates: Requirements 4.11**
    - Gunakan FsCheck: generate random string yang bukan action yang dikenal, verifikasi tidak ada exception

  - [x] 6.6 Tulis unit test untuk setiap known action di ExecuteStringAction
    - Test setiap case: verifikasi Intent yang benar dipanggil atau bot message yang benar ditampilkan
    - _Requirements: 4.1–4.11, 5.1–5.3, 6.1–6.3_

- [x] 7. Implementasi OnProactiveSuggestionReady event handler di MainActivity
  - Tambahkan method `OnProactiveSuggestionReady(ProactiveSuggestion suggestion)`:
    ```csharp
    RunOnUiThread(() => {
        AddBotMessage(suggestion.Message);
        if (suggestion.ActionCommand != "dismiss" && !string.IsNullOrEmpty(suggestion.ActionLabel))
            AddActionButton(suggestion.ActionLabel, suggestion.ActionCommand);
    });
    ```
  - _Requirements: 7.2, 7.5_

  - [x] 7.1 Tulis unit test untuk OnProactiveSuggestionReady
    - **Property 2: ProactiveSuggestion message selalu ditampilkan di chat**
    - **Validates: Requirements 7.2**
    - **Property 3: Tombol aksi muncul untuk semua non-dismiss commands**
    - **Validates: Requirements 7.5**

- [x] 8. Checkpoint — Pastikan semua test pass
  - Pastikan semua test pass, tanyakan ke user jika ada pertanyaan.

- [x] 9. Buat BatteryUpdateReceiver dan sambungkan ke UserContextCollector
  - [x] 9.1 Buat file baru `Services/BatteryUpdateReceiver.cs`
    - Class `BatteryUpdateReceiver : BroadcastReceiver` dengan constructor `(UserContextCollector collector)`
    - Di `OnReceive()`: ekstrak level dan scale dari intent, hitung persentase, panggil `_collector.UpdateBattery(percent)`
    - Anotasi `[BroadcastReceiver]`
    - _Requirements: 9.1, 9.2_

  - [x] 9.2 Tambahkan validasi di UserContextCollector.UpdateBattery()
    - Tambahkan guard: `if (level <= 0 || level > 100) return;`
    - _Requirements: 9.3_

  - [x] 9.3 Tulis property test untuk UpdateBattery
    - **Property 4: Battery level valid selalu diupdate**
    - **Validates: Requirements 9.1, 9.3**
    - **Property 5: Battery level invalid selalu diabaikan**
    - **Validates: Requirements 9.3**
    - Gunakan FsCheck: generate random int, verifikasi behavior sesuai range [1, 100]

- [x] 10. Implementasi WeatherApiService mock fallback
  - [x] 10.1 Modifikasi `WeatherApiService.GetWeatherAsync()` untuk return mock data jika API key kosong
    - Tambahkan check di awal method: `if (string.IsNullOrEmpty(_apiKey)) return GetMockWeather(city);`
    - Log warning: `Android.Util.Log.Warn("VIRA_Weather", "No API key — returning mock data")`
    - _Requirements: 11.1_

  - [x] 10.2 Tambahkan try-catch di WeatherApiService.GetWeatherAsync() untuk fallback saat network error
    - Wrap existing HTTP call dalam try-catch
    - Di catch: log warning dan `return GetMockWeather(city)`
    - Tambahkan private static method `GetMockWeather(string city)` yang return `WeatherResponse` dengan nilai default (28°C, "Cerah ☀️", 70%)
    - _Requirements: 11.2, 11.3_

  - [x] 10.3 Tulis property test untuk CollectAsync dengan berbagai kondisi WeatherApiService
    - **Property 7: CollectAsync selalu menghasilkan snapshot valid**
    - **Validates: Requirements 11.3**
    - Verifikasi snapshot tidak null dan field wajib (BatteryLevel, HourOfDay, DayOfWeek) selalu terisi

- [x] 11. Wire DailyInsightsPanel dan ProductivityDashboard ke SettingsActivity
  - [x] 11.1 Tambahkan static property `SharedProductivityScoring` ke MainActivity dan assign di OnCreate()
    - Buat `ProductivityScoringService` dan assign ke `MainActivity.SharedProductivityScoring`
    - _Requirements: 8.5_

  - [x] 11.2 Modifikasi SettingsActivity.BuildUI() untuk menampilkan DailyInsightsPanel dan ProductivityDashboard
    - Setelah `mainLayout.AddView(CreateHeader())` dan sebelum `mainLayout.AddView(CreateProfileCard())`, tambahkan:
      - Cek `MainActivity.SharedContextAnalysis?.LastResult != null` → tambahkan `DailyInsightsPanel`
      - Cek `MainActivity.SharedProductivityScoring != null` → tambahkan `ProductivityDashboard`
    - Jika tidak ada data skor, `ProductivityDashboard` menampilkan placeholder "Belum ada data — selesaikan beberapa task untuk melihat skor"
    - _Requirements: 8.1, 8.2, 8.4, 8.5_

  - [x] 11.3 Tulis unit test untuk SettingsActivity panel visibility
    - Verifikasi panel hanya muncul jika data tersedia
    - _Requirements: 8.1, 8.2_

- [x] 12. Implementasi ConversationStorageService.DeleteOldConversations()
  - Verifikasi method `DeleteOldConversations(int days)` sudah ada di `ConversationStorageService.cs`
  - Jika belum ada, implementasi: filter conversations dengan `UpdatedAt < DateTime.Now.AddDays(-days)` dan hapus dari storage
  - _Requirements: 10.2_

  - [x] 12.1 Tulis property test untuk DeleteOldConversations
    - **Property 6: Data retention menghapus semua percakapan lama**
    - **Validates: Requirements 10.2**
    - Gunakan FsCheck: generate random set conversations dengan berbagai tanggal, verifikasi tidak ada yang tersisa dengan UpdatedAt > N hari

- [x] 13. Checkpoint final — Pastikan semua test pass
  - Pastikan semua test pass, tanyakan ke user jika ada pertanyaan.

---

## Notes

- Tasks bertanda `*` bersifat opsional dan bisa dilewati untuk MVP yang lebih cepat
- Semua wiring menggunakan C# / Xamarin.Android — tidak ada model baru yang perlu dibuat
- Static singleton pattern digunakan untuk shared state antara MainActivity dan SettingsActivity
- Property tests menggunakan FsCheck (NuGet: `FsCheck` atau `FsCheck.Xunit`)
- Unit tests menggunakan xUnit + Moq
- Urutan task mengikuti prioritas: TINGGI (1–8) → RENDAH (9–12)
