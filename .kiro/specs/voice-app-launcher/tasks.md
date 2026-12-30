# Rencana Implementasi: Voice Command App Launcher

## Ikhtisar

Fitur ini sudah memiliki infrastruktur inti yang lengkap (`PatternRegistry`, `OpenAppHandler`, `OpenAppAction`, `ExecuteOpenAppAction`, `TryHandleAsVoiceCommand`). Pekerjaan yang tersisa adalah: (1) memverifikasi dan memperluas cakupan regex pattern, (2) memastikan TTS dipanggil sebelum intent dieksekusi, dan (3) menambahkan test coverage (property-based + unit tests).

## Tasks

- [x] 1. Verifikasi dan perluas regex pattern di PatternRegistry
  - Buka `VIRA-UNO/VIRA.Mobile/SharedServices/PatternRegistry.cs`, method `RegisterAppLaunchPatterns()`
  - Verifikasi pattern `open_whatsapp` sudah mencakup: `buka wa`, `buka whats app`, `nyalakan whatsapp`
  - Verifikasi pattern `open_instagram` sudah mencakup: `buka ig`, `buka insta`
  - Verifikasi pattern `open_chrome` sudah mencakup: `buka internet`, `buka google chrome`
  - Verifikasi pattern `open_camera` sudah mencakup: `ambil foto`, `ambil selfie`, `nyalakan kamera`
  - Tambahkan variasi yang belum ada; pastikan semua kata kerja dari Requirements 1.1–4.1 tercakup
  - _Requirements: 1.1, 2.1, 3.1, 4.1, 9.3_

- [x] 2. Pastikan TTS diucapkan sebelum eksekusi intent di TryHandleAsVoiceCommand
  - Buka `VIRA-UNO/VIRA.Mobile/Activities/MainActivity.cs`, method `TryHandleAsVoiceCommand()` (sekitar line 1586)
  - Verifikasi urutan: `SpeakAsync(result.Response)` dipanggil **sebelum** `ExecuteOpenAppAction(openAction)`
  - Jika urutan terbalik, pindahkan pemanggilan TTS agar mendahului eksekusi intent
  - Pastikan `result.Speak == true` dicek sebelum memanggil TTS
  - _Requirements: 5.3, 7.1, 7.2, 7.3, 7.4_

- [x] 3. Verifikasi implementasi ExecuteOpenAppAction sudah sesuai requirements
  - Buka `VIRA-UNO/VIRA.Mobile/Activities/MainActivity.cs`, method `ExecuteOpenAppAction()` (sekitar line 1432)
  - Verifikasi path Camera: menggunakan `MediaStore.ActionImageCapture`, Toast jika tidak ada handler
  - Verifikasi path app terinstall: `GetLaunchIntentForPackage` + `AddFlags(ActivityFlags.NewTask)` + `StartActivity`
  - Verifikasi path fallback URL: `Intent.ActionView` + `Uri.Parse(FallbackUrl)`
  - Verifikasi path tidak terinstall tanpa fallback: Toast `"{Label} tidak terinstall"`
  - Verifikasi catch block: `Log.Error("VIRA_MainActivity", ...)` + Toast `"Gagal membuka {Label}"`
  - _Requirements: 5.1, 5.2, 6.1, 6.2, 6.3, 8.1, 8.2, 8.3_

- [x] 4. Siapkan project test dan setup FsCheck
  - Buat atau verifikasi project test `VIRA-UNO/VIRA.Mobile.Tests/` (xUnit + FsCheck.Xunit)
  - Tambahkan NuGet packages: `xunit`, `xunit.runner.visualstudio`, `FsCheck.Xunit`, `Moq`
  - Buat file `VIRA-UNO/VIRA.Mobile.Tests/VoiceAppLauncher/PatternRegistryTests.cs` (kosong, siap diisi)
  - Buat file `VIRA-UNO/VIRA.Mobile.Tests/VoiceAppLauncher/OpenAppHandlerTests.cs` (kosong, siap diisi)
  - Buat file `VIRA-UNO/VIRA.Mobile.Tests/VoiceAppLauncher/AppLauncherPropertyTests.cs` (kosong, siap diisi)
  - _Requirements: semua_

- [x] 5. Implementasi property-based tests (FsCheck) untuk Properties 1–8
  - [x] 5.1 Property 1 — Completeness: semua input valid selalu menghasilkan match
    - Di `AppLauncherPropertyTests.cs`, tulis test FsCheck yang generate kombinasi kata kerja × nama app
    - Kata kerja: `buka`, `open`, `launch`, `jalankan`, `nyalakan`, `ambil`
    - Nama app: `whatsapp`, `wa`, `instagram`, `ig`, `insta`, `chrome`, `browser`, `internet`, `kamera`, `camera`, `foto`, `selfie`
    - Assert: `registry.FindMatch($"{verb} {app}") != null`
    - Tag: `// Feature: voice-app-launcher, Property 1: Completeness`
    - **Property 1: Completeness — Semua Input Valid Selalu Menghasilkan Match**
    - **Validates: Requirements 1.1, 2.1, 3.1, 4.1**

  - [x] 5.2 Property 2 — Target Consistency: handler menghasilkan target yang benar
    - Tulis FsCheck property yang iterasi semua nilai `AppTarget` enum
    - Assert: `handler.HandleAsync(match, ctx).Result.Action` adalah `OpenAppAction` dengan `Target == target`
    - Tag: `// Feature: voice-app-launcher, Property 2: Target Consistency`
    - **Property 2: Target Consistency — Handler Selalu Menghasilkan Target yang Benar**
    - **Validates: Requirements 1.2, 2.2, 3.2, 4.2**

  - [x] 5.3 Property 3 — Data Invariant: Package, Label, FallbackUrl konsisten per target
    - Tulis FsCheck property yang iterasi semua `AppTarget`
    - Assert: `Label` tidak null/kosong; `Package` tidak kosong kecuali Camera; `FallbackUrl` tidak kosong untuk WhatsApp/Instagram/Chrome
    - Tag: `// Feature: voice-app-launcher, Property 3: Data Invariant`
    - **Property 3: Data Invariant — Package, Label, FallbackUrl Konsisten per Target**
    - **Validates: Requirements 1.3, 2.3, 3.3, 4.3**

  - [x] 5.4 Property 4 — TTS Response mengandung Label aplikasi
    - Tulis FsCheck property yang iterasi semua `AppTarget`
    - Assert: `result.Response.Contains(action.Label) == true`
    - Tag: `// Feature: voice-app-launcher, Property 4: TTS Response Contains Label`
    - **Property 4: TTS Response Selalu Mengandung Label Aplikasi**
    - **Validates: Requirements 7.1, 7.2, 7.3, 7.4, 5.3**

  - [x] 5.5 Property 5 — Confidence dan Speak selalu 1.0 / true
    - Tulis FsCheck property yang iterasi semua `AppTarget`
    - Assert: `result.Confidence == 1.0f && result.Speak == true`
    - Tag: `// Feature: voice-app-launcher, Property 5: Confidence and Speak Invariant`
    - **Property 5: Confidence dan Speak Selalu 1.0 / true**
    - **Validates: Requirements 7.5**

  - [x] 5.6 Property 6 — App launcher selalu diproses rule-based dengan confidence penuh
    - Tulis FsCheck property dengan input valid app launcher
    - Assert: `RuleBasedProcessor.ProcessMessageAsync(input, ctx).Result` adalah `RuleBasedResult` dengan `Confidence == 1.0f`
    - Tag: `// Feature: voice-app-launcher, Property 6: Rule-Based Full Confidence`
    - **Property 6: App Launcher Selalu Diproses Rule-Based dengan Confidence Penuh**
    - **Validates: Requirements 9.1**

  - [x] 5.7 Property 7 — HybridProcessor tidak memanggil AI untuk app launcher
    - Tulis FsCheck property dengan mock `IGeminiService` yang mencatat apakah dipanggil
    - Assert: mock AI service tidak pernah dipanggil untuk input app launcher
    - Tag: `// Feature: voice-app-launcher, Property 7: No AI Call for App Launcher`
    - **Property 7: HybridProcessor Tidak Memanggil AI untuk App Launcher**
    - **Validates: Requirements 9.2**

  - [x] 5.8 Property 8 — Precision: tidak ada false positive untuk input non-perintah
    - Tulis FsCheck property dengan generator string acak yang tidak mengandung pola app launcher
    - Assert: `FindMatch(input)?.Pattern.Id` tidak mengandung `"open_"`
    - Tag: `// Feature: voice-app-launcher, Property 8: No False Positive`
    - **Property 8: Precision — Tidak Ada False Positive untuk Input Non-Perintah**
    - **Validates: Requirements 1.4**

- [x] 6. Checkpoint — Pastikan semua property tests lulus
  - Pastikan semua tests lulus, tanyakan ke user jika ada pertanyaan.

- [x] 7. Implementasi unit tests untuk PatternRegistry
  - Di `PatternRegistryTests.cs`, tulis unit tests xUnit berikut:
  - [x] 7.1 `FindMatch_BukaWhatsApp_ReturnsOpenWhatsappPattern`
    - Input: `"buka whatsapp"` → assert pattern ID == `"open_whatsapp"`
    - _Requirements: 1.1_
  - [x] 7.2 `FindMatch_BukaWa_ReturnsOpenWhatsappPattern`
    - Input: `"buka wa"` → assert pattern ID == `"open_whatsapp"`
    - _Requirements: 1.1_
  - [x] 7.3 `FindMatch_BukaIg_ReturnsOpenInstagramPattern`
    - Input: `"buka ig"` → assert pattern ID == `"open_instagram"`
    - _Requirements: 2.1_
  - [x] 7.4 `FindMatch_BukaKamera_ReturnsOpenCameraPattern`
    - Input: `"buka kamera"` → assert pattern ID == `"open_camera"`
    - _Requirements: 4.1_
  - [x] 7.5 `FindMatch_AmbilFoto_ReturnsOpenCameraPattern`
    - Input: `"ambil foto"` → assert pattern ID == `"open_camera"`
    - _Requirements: 4.1_
  - [x] 7.6 `FindMatch_EmptyInput_ReturnsNull`
    - Input: `""` dan `"   "` → assert result == null
    - _Requirements: 1.4_
  - [x] 7.7 `FindMatch_RandomText_DoesNotMatchAppLauncher`
    - Input: `"cuaca hari ini"`, `"halo vira"` → assert pattern ID tidak mengandung `"open_"`
    - _Requirements: 1.4_

- [x] 8. Implementasi unit tests untuk OpenAppHandler
  - Di `OpenAppHandlerTests.cs`, tulis unit tests xUnit berikut:
  - [x] 8.1 `HandleAsync_WhatsApp_ReturnsCorrectResponseAndTarget`
    - Assert: `response == "Oke, membuka WhatsApp..."`, `action.Target == AppTarget.WhatsApp`
    - _Requirements: 1.2, 7.1_
  - [x] 8.2 `HandleAsync_Instagram_ReturnsCorrectResponseAndTarget`
    - Assert: `response == "Oke, membuka Instagram..."`, `action.Target == AppTarget.Instagram`
    - _Requirements: 2.2, 7.2_
  - [x] 8.3 `HandleAsync_Chrome_ReturnsCorrectResponseAndTarget`
    - Assert: `response == "Oke, membuka Chrome..."`, `action.Target == AppTarget.Chrome`
    - _Requirements: 3.2, 7.3_
  - [x] 8.4 `HandleAsync_Camera_ReturnsCorrectResponseAndTarget`
    - Assert: `response == "Oke, membuka Kamera..."`, `action.Target == AppTarget.Camera`
    - _Requirements: 4.2, 7.4_
  - [x] 8.5 `HandleAsync_AllTargets_ConfidenceIsOneAndSpeakIsTrue`
    - Iterasi semua `AppTarget`, assert `confidence == 1.0f` dan `speak == true`
    - _Requirements: 7.5_

- [x] 9. Implementasi unit tests untuk OpenAppAction data invariants
  - Di `OpenAppHandlerTests.cs` atau file terpisah, tulis tests berikut:
  - [x] 9.1 `OpenAppAction_WhatsApp_HasCorrectPackageAndFallback`
    - Assert: `Package == "com.whatsapp"`, `FallbackUrl == "https://wa.me"`, `Label == "WhatsApp"`
    - _Requirements: 1.3_
  - [x] 9.2 `OpenAppAction_Instagram_HasCorrectPackageAndFallback`
    - Assert: `Package == "com.instagram.android"`, `FallbackUrl == "https://instagram.com"`
    - _Requirements: 2.3_
  - [x] 9.3 `OpenAppAction_Chrome_HasCorrectPackageAndFallback`
    - Assert: `Package == "com.android.chrome"`, `FallbackUrl == "https://google.com"`
    - _Requirements: 3.3_
  - [x] 9.4 `OpenAppAction_Camera_HasEmptyPackageAndNoFallback`
    - Assert: `Package == ""`, `FallbackUrl == ""`, `Label == "Kamera"`
    - _Requirements: 4.3_

- [x] 10. Final checkpoint — Pastikan semua tests lulus
  - Pastikan semua tests lulus, tanyakan ke user jika ada pertanyaan.

## Catatan

- Tasks bertanda `*` bersifat opsional dan dapat dilewati untuk MVP yang lebih cepat
- Setiap task mereferensikan requirements spesifik untuk traceability
- Property tests memvalidasi correctness properties universal (Properties 1–8 dari design.md)
- Unit tests memvalidasi contoh spesifik dan edge case
- `ExecuteOpenAppAction()` sudah ada di `MainActivity.cs` — Task 3 hanya verifikasi, bukan implementasi ulang
