# Requirements Document

## Introduction

Fitur ini menghubungkan service-service yang sudah ada (ContextAnalysisService, ProactiveSuggestionService, SmartAlertService, ProductivityScoringService, DailyPlanningService, UserContextCollector) ke UI aplikasi VIRA Android (Xamarin/MAUI). Saat ini semua service sudah diimplementasi tetapi tidak ada yang dipanggil dari MainActivity maupun layout. Selain itu, beberapa komponen UI (SmartAlertDisplay, DailyInsightsPanel, ProductivityDashboard, DailyPlanView, VoiceCommandIndicator) sudah dibuat tetapi belum ditambahkan ke layout. Voice command patterns untuk alarm, timer, screenshot, DND, media control, dan lainnya juga sudah terdaftar di PatternRegistry tetapi action-nya belum diimplementasi di `ExecuteStringAction`.

Prioritas implementasi:
- **TINGGI**: Wire ContextAnalysisService + SmartAlertService + SmartAlertDisplay ke MainActivity; implementasi ExecuteStringAction untuk alarm, timer, screenshot, DND, media control
- **SEDANG**: Wire ProactiveSuggestionService ke MainActivity; tambahkan DailyInsightsPanel / ProductivityDashboard ke halaman terpisah
- **RENDAH**: Sambungkan UserContextCollector.UpdateBattery() ke BatteryAnalysisService; data retention cleanup; WeatherApiService fallback

---

## Glossary

- **MainActivity**: Activity utama VIRA Android, entry point aplikasi, file `Activities/MainActivity.cs`
- **ContextAnalysisService**: Service yang menganalisis konteks user setiap 30 menit, menghasilkan `ContextAnalysisResult` berisi status, insights, dan saran
- **SmartAlertService**: Service 3-layer (rule-based, statistik, AI) yang menghasilkan `SmartAlert` berdasarkan kondisi user (baterai, meeting, deadline, air, inaktivitas, cuaca)
- **SmartAlertDisplay**: View Android yang menampilkan daftar `SmartAlert` aktif dengan warna severity dan tombol dismiss
- **ProactiveSuggestionService**: Service yang mengirim `ProactiveSuggestion` secara inisiatif berdasarkan konteks user
- **ProductivityScoringService**: Service yang menghitung skor produktivitas harian (0–100) dari `UserContextSnapshot`
- **DailyPlanningService**: Service yang menghasilkan `DailyPlan` berisi prediksi dan saran rencana harian
- **UserContextCollector**: Service yang mengumpulkan data konteks user (task, cuaca, kesehatan, device) menjadi `UserContextSnapshot`
- **BatteryAnalysisService**: Android Foreground Service yang sudah berjalan di background, memantau baterai
- **ExecuteStringAction**: Method di MainActivity yang mengeksekusi action string dari voice command handler
- **PatternRegistry**: Registry pattern voice command yang sudah berisi pola untuk alarm, timer, screenshot, DND, media, dll
- **ConversationStorageService**: Service penyimpanan percakapan yang mendukung `DeleteOldConversations(days)`
- **WeatherApiService**: Service cuaca yang menggunakan OpenWeatherMap API, fallback ke data mock jika key tidak ada
- **DailyInsightsPanel**: View Android yang menampilkan ringkasan harian dari ContextAnalysisService
- **ProductivityDashboard**: View Android yang menampilkan skor produktivitas dan trend 7 hari
- **DailyPlanView**: View Android yang menampilkan rencana harian dari DailyPlanningService
- **VoiceCommandIndicator**: View Android yang menampilkan indikator saat voice command sedang diproses
- **SettingsActivity**: Activity pengaturan VIRA, tempat yang tepat untuk menampilkan DailyInsightsPanel dan ProductivityDashboard

---

## Requirements

### Requirement 1: Inisialisasi Service Konteks saat App Dibuka

**User Story:** Sebagai pengguna VIRA, saya ingin aplikasi langsung menganalisis konteks saya saat dibuka, sehingga Vira bisa memberikan saran dan alert yang relevan sejak awal.

#### Acceptance Criteria

1. WHEN `MainActivity.OnCreate()` selesai dijalankan, THE `MainActivity` SHALL menginisialisasi instance `UserContextCollector`, `ContextAnalysisService`, `SmartAlertService`, dan `ProactiveSuggestionService` sebagai field private.
2. WHEN `MainActivity.OnCreate()` selesai dijalankan, THE `MainActivity` SHALL memanggil `ContextAnalysisService.AnalyzeNowAsync()` secara asinkron tanpa memblokir UI thread.
3. WHEN `ContextAnalysisService.AnalyzeNowAsync()` dipanggil, THE `ContextAnalysisService` SHALL memanggil `UserContextCollector.CollectAsync()` untuk mendapatkan snapshot terkini.
4. WHEN `ContextAnalysisService.AnalyzeNowAsync()` selesai, THE `ContextAnalysisService` SHALL memanggil `SmartAlertService.EvaluateRules()` dengan data dari snapshot.
5. IF `ContextAnalysisService.AnalyzeNowAsync()` melempar exception, THEN THE `MainActivity` SHALL mencatat error ke Android log dengan tag "VIRA_MainActivity" dan melanjutkan eksekusi tanpa crash.

---

### Requirement 2: Analisis Konteks Periodik Setiap 30 Menit

**User Story:** Sebagai pengguna VIRA, saya ingin Vira terus memantau konteks saya selama aplikasi terbuka, sehingga alert dan saran selalu up-to-date.

#### Acceptance Criteria

1. WHEN `MainActivity.OnCreate()` selesai dijalankan, THE `MainActivity` SHALL memulai timer periodik dengan interval 30 menit menggunakan `System.Threading.Timer` atau `Task.Delay` loop.
2. WHEN timer periodik aktif dan interval 30 menit telah berlalu, THE `MainActivity` SHALL memanggil `ContextAnalysisService.AnalyzeIfDueAsync()` pada background thread.
3. WHEN `MainActivity.OnDestroy()` dipanggil, THE `MainActivity` SHALL menghentikan timer periodik dan membuang resource-nya.
4. IF aplikasi berada di background (setelah `OnPause()`), THEN THE `MainActivity` SHALL menghentikan sementara timer periodik untuk menghemat baterai.
5. WHEN `MainActivity.OnResume()` dipanggil, THE `MainActivity` SHALL memulai ulang timer periodik dan memanggil `ContextAnalysisService.AnalyzeIfDueAsync()` sekali langsung.

---

### Requirement 3: Tampilan SmartAlertDisplay di Layout MainActivity

**User Story:** Sebagai pengguna VIRA, saya ingin melihat alert penting (baterai rendah, deadline, meeting) langsung di layar utama, sehingga saya tidak melewatkan informasi kritis.

#### Acceptance Criteria

1. WHEN `MainActivity.BuildUI()` dipanggil, THE `MainActivity` SHALL membuat instance `SmartAlertDisplay` dengan `SmartAlertService` yang sudah diinisialisasi dan menambahkannya ke layout di antara header dan area chat.
2. WHEN `SmartAlertService.OnAlertTriggered` event dipicu, THE `SmartAlertDisplay` SHALL menampilkan card alert baru di UI thread dalam waktu kurang dari 500ms.
3. WHEN pengguna menekan tombol dismiss pada alert card, THE `SmartAlertDisplay` SHALL memanggil `SmartAlertService.DismissAlert(alertId)` dan menghapus card dari tampilan.
4. WHEN alert memiliki `AutoDismiss = true`, THE `SmartAlertDisplay` SHALL menghapus card secara otomatis setelah `AutoDismissSeconds` detik.
5. WHEN `MainActivity.OnResume()` dipanggil, THE `SmartAlertDisplay` SHALL memanggil `Refresh()` untuk menampilkan ulang alert yang masih aktif.

---

### Requirement 4: Implementasi ExecuteStringAction untuk Voice Commands Prioritas Tinggi

**User Story:** Sebagai pengguna VIRA, saya ingin bisa mengatur alarm, timer, screenshot, DND, dan kontrol media lewat perintah suara, sehingga saya bisa mengontrol HP tanpa menyentuh layar.

#### Acceptance Criteria

1. WHEN `ExecuteStringAction("alarm_set")` dipanggil, THE `MainActivity` SHALL membuka Android Clock app via `Intent(AlarmClock.ActionSetAlarm)` dengan parameter waktu yang diekstrak dari context action.
2. WHEN `ExecuteStringAction("timer_start")` dipanggil, THE `MainActivity` SHALL membuka Android Clock app via `Intent(AlarmClock.ActionSetTimer)` dengan durasi yang diekstrak dari context action.
3. WHEN `ExecuteStringAction("reminder_set")` dipanggil, THE `MainActivity` SHALL membuka Android Calendar atau menampilkan dialog konfirmasi reminder menggunakan `AlarmManager` dengan waktu yang ditentukan.
4. WHEN `ExecuteStringAction("dnd_on")` dipanggil, THE `MainActivity` SHALL membuka Android Sound Settings via `Intent(Settings.ActionNotificationPolicyAccessSettings)` karena DND memerlukan izin khusus.
5. WHEN `ExecuteStringAction("dnd_off")` dipanggil, THE `MainActivity` SHALL membuka Android Sound Settings via `Intent(Settings.ActionNotificationPolicyAccessSettings)`.
6. WHEN `ExecuteStringAction("screenshot")` dipanggil, THE `MainActivity` SHALL menampilkan pesan kepada user bahwa screenshot tidak dapat diambil secara programatik dari dalam app dan menyarankan tombol hardware.
7. WHEN `ExecuteStringAction("focus_mode")` dipanggil, THE `MainActivity` SHALL membuka Digital Wellbeing settings via `Intent` dengan action `Settings.ActionDigitalWellbeingSettings` atau fallback ke DND settings.
8. WHEN `ExecuteStringAction("media_play")` dipanggil, THE `MainActivity` SHALL mengirim `KeyEvent.KEYCODE_MEDIA_PLAY` via `AudioManager.dispatchMediaKeyEvent()`.
9. WHEN `ExecuteStringAction("media_pause")` dipanggil, THE `MainActivity` SHALL mengirim `KeyEvent.KEYCODE_MEDIA_PAUSE` via `AudioManager.dispatchMediaKeyEvent()`.
10. WHEN `ExecuteStringAction("media_next")` dipanggil, THE `MainActivity` SHALL mengirim `KeyEvent.KEYCODE_MEDIA_NEXT` via `AudioManager.dispatchMediaKeyEvent()`.
11. IF action string tidak dikenali oleh `ExecuteStringAction`, THEN THE `MainActivity` SHALL mencatat warning ke Android log dan tidak melakukan aksi apapun.

---

### Requirement 5: Implementasi ExecuteStringAction untuk Voice Commands Kesehatan

**User Story:** Sebagai pengguna VIRA, saya ingin bisa mencatat minum air, latihan napas, dan cek langkah kaki lewat perintah suara, sehingga Vira bisa memantau kesehatan saya secara akurat.

#### Acceptance Criteria

1. WHEN `ExecuteStringAction("health_water")` dipanggil, THE `MainActivity` SHALL memanggil `UserContextCollector.LogWater()` dan menampilkan pesan konfirmasi "Minum air dicatat! 💧" sebagai bot message di chat.
2. WHEN `ExecuteStringAction("health_breathe")` dipanggil, THE `MainActivity` SHALL menampilkan pesan panduan latihan napas singkat (4-7-8 atau box breathing) sebagai bot message di chat.
3. WHEN `ExecuteStringAction("health_steps")` dipanggil, THE `MainActivity` SHALL membuka Google Fit atau Samsung Health via `PackageManager.getLaunchIntentForPackage()`, dengan fallback ke pesan informatif jika tidak terinstall.

---

### Requirement 6: Implementasi ExecuteStringAction untuk Voice Commands Utilitas

**User Story:** Sebagai pengguna VIRA, saya ingin bisa melakukan pencarian, terjemahan, dan kalkulasi lewat perintah suara, sehingga saya bisa mengakses informasi dengan cepat.

#### Acceptance Criteria

1. WHEN `ExecuteStringAction("search")` dipanggil dengan query, THE `MainActivity` SHALL membuka Google Search via `Intent(Intent.ActionWeb_Search)` dengan query yang diekstrak dari context.
2. WHEN `ExecuteStringAction("translate")` dipanggil dengan teks, THE `MainActivity` SHALL membuka Google Translate via deep link `Intent(Intent.ActionView, Uri.parse("googletranslate://..."))` atau fallback ke browser.
3. WHEN `ExecuteStringAction("calculate")` dipanggil dengan ekspresi, THE `MainActivity` SHALL membuka Android Calculator app via `Intent` atau menampilkan hasil kalkulasi sederhana sebagai bot message jika ekspresi dapat dievaluasi secara lokal.

---

### Requirement 7: Wire ProactiveSuggestionService ke MainActivity

**User Story:** Sebagai pengguna VIRA, saya ingin Vira secara proaktif menyapa dan memberi saran relevan tanpa saya harus bertanya, sehingga pengalaman menggunakan VIRA terasa lebih personal.

#### Acceptance Criteria

1. WHEN `MainActivity.OnCreate()` selesai dijalankan, THE `MainActivity` SHALL subscribe ke event `ProactiveSuggestionService.OnSuggestionReady`.
2. WHEN `ProactiveSuggestionService.OnSuggestionReady` event dipicu dengan `ProactiveSuggestion`, THE `MainActivity` SHALL menampilkan `suggestion.Message` sebagai bot message di chat area pada UI thread.
3. WHEN `ContextAnalysisService.AnalyzeNowAsync()` selesai pada saat app dibuka, THE `MainActivity` SHALL memanggil `ProactiveSuggestionService.OnAppOpenedAsync()`.
4. WHEN timer periodik 30 menit aktif, THE `MainActivity` SHALL memanggil `ProactiveSuggestionService.OnPeriodicCheckAsync()` bersamaan dengan `ContextAnalysisService.AnalyzeIfDueAsync()`.
5. IF `ProactiveSuggestion.ActionCommand` bukan "dismiss", THEN THE `MainActivity` SHALL menampilkan tombol aksi di bawah pesan saran dengan label `ProactiveSuggestion.ActionLabel`.

---

### Requirement 8: DailyInsightsPanel dan ProductivityDashboard di SettingsActivity

**User Story:** Sebagai pengguna VIRA, saya ingin melihat ringkasan insights harian dan skor produktivitas saya di halaman terpisah, sehingga saya bisa memantau perkembangan tanpa mengganggu tampilan chat utama.

#### Acceptance Criteria

1. WHEN `SettingsActivity` dibuka, THE `SettingsActivity` SHALL menampilkan `DailyInsightsPanel` di bagian atas halaman jika `ContextAnalysisService.LastResult` tidak null.
2. WHEN `SettingsActivity` dibuka, THE `SettingsActivity` SHALL menampilkan `ProductivityDashboard` di bawah `DailyInsightsPanel` jika `ProductivityScoringService.GetTodayScore()` tidak null.
3. WHEN `ContextAnalysisService.OnAnalysisComplete` event dipicu saat `SettingsActivity` terbuka, THE `DailyInsightsPanel` SHALL memperbarui tampilan secara otomatis pada UI thread.
4. WHEN `SettingsActivity` dibuka dan belum ada data skor hari ini, THE `ProductivityDashboard` SHALL menampilkan placeholder "Belum ada data — selesaikan beberapa task untuk melihat skor".
5. THE `SettingsActivity` SHALL meneruskan instance `ContextAnalysisService` dan `ProductivityScoringService` yang sama (singleton atau shared instance) yang digunakan oleh `MainActivity`.

---

### Requirement 9: Sambungkan UserContextCollector.UpdateBattery() ke BatteryAnalysisService

**User Story:** Sebagai pengguna VIRA, saya ingin data baterai yang digunakan untuk analisis konteks selalu akurat, sehingga alert baterai rendah dan saran pengisian daya tepat waktu.

#### Acceptance Criteria

1. WHEN `BatteryAnalysisService` menerima update level baterai dari Android system, THE `BatteryAnalysisService` SHALL memanggil `UserContextCollector.UpdateBattery(level)` dengan level baterai terkini.
2. WHEN `MainActivity.OnCreate()` selesai dijalankan, THE `MainActivity` SHALL mendaftarkan `BroadcastReceiver` untuk `Intent.ActionBatteryChanged` yang memanggil `UserContextCollector.UpdateBattery(level)`.
3. IF level baterai yang diterima kurang dari atau sama dengan 0 atau lebih dari 100, THEN THE `UserContextCollector` SHALL mengabaikan update tersebut dan mempertahankan nilai sebelumnya.

---

### Requirement 10: Data Retention Cleanup saat App Start

**User Story:** Sebagai pengguna VIRA, saya ingin percakapan lama dihapus otomatis agar penyimpanan HP tidak penuh, sehingga aplikasi tetap berjalan lancar dalam jangka panjang.

#### Acceptance Criteria

1. WHEN `MainActivity.OnCreate()` selesai dijalankan, THE `MainActivity` SHALL memanggil `ConversationStorageService.DeleteOldConversations(30)` secara asinkron untuk menghapus percakapan yang lebih dari 30 hari.
2. WHEN `ConversationStorageService.DeleteOldConversations(30)` dipanggil, THE `ConversationStorageService` SHALL menghapus semua percakapan dengan `LastUpdated` lebih dari 30 hari yang lalu.
3. IF `ConversationStorageService.DeleteOldConversations(30)` melempar exception, THEN THE `MainActivity` SHALL mencatat error ke Android log dan melanjutkan eksekusi tanpa crash.

---

### Requirement 11: WeatherApiService Fallback ke Mock Data

**User Story:** Sebagai pengguna VIRA, saya ingin fitur cuaca tetap berfungsi meskipun tidak ada API key OpenWeatherMap, sehingga analisis konteks tidak gagal karena ketergantungan eksternal.

#### Acceptance Criteria

1. WHEN `WeatherApiService.GetWeatherAsync()` dipanggil dan OpenWeatherMap API key tidak dikonfigurasi, THE `WeatherApiService` SHALL mengembalikan data cuaca mock dengan nilai default (suhu 28°C, kondisi "Cerah ☀️", kelembaban 70%).
2. WHEN `WeatherApiService.GetWeatherAsync()` dipanggil dan API key dikonfigurasi tetapi request gagal karena network error, THE `WeatherApiService` SHALL mengembalikan data cuaca mock dan mencatat warning ke log.
3. THE `UserContextCollector` SHALL tetap menghasilkan `UserContextSnapshot` yang valid meskipun `WeatherApiService` mengembalikan data mock.
