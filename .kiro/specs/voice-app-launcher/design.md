# Design Document: Voice Command App Launcher

## Ikhtisar

Fitur **Voice Command App Launcher** memungkinkan pengguna VIRA membuka aplikasi Android (WhatsApp, Instagram, Chrome, Kamera) menggunakan perintah suara dalam Bahasa Indonesia atau campuran Indonesia-Inggris.

Fitur ini sepenuhnya dibangun di atas infrastruktur yang sudah ada:
- `PatternRegistry` — mencocokkan input teks dengan regex pattern
- `OpenAppHandler` + `OpenAppAction` — menghasilkan payload intent
- `HybridMessageProcessor` → `RuleBasedProcessor` — orkestrasi pemrosesan
- `MainActivity.ExecuteOpenAppAction()` — mengeksekusi Android Intent

Tidak ada komponen baru yang perlu dibuat; yang diperlukan adalah memastikan implementasi `ExecuteOpenAppAction()` sudah lengkap sesuai requirements dan menambahkan test coverage.

---

## Arsitektur

### Alur Lengkap: Voice Input → App Launch

```mermaid
sequenceDiagram
    participant User
    participant VoiceService as AndroidVoiceService
    participant Hybrid as HybridMessageProcessor
    participant Rule as RuleBasedProcessor
    participant Registry as PatternRegistry
    participant Handler as OpenAppHandler
    participant Main as MainActivity
    participant Android as Android OS

    User->>VoiceService: Ucapkan "buka whatsapp"
    VoiceService->>Hybrid: ProcessMessageAsync(text)
    Hybrid->>Rule: ProcessMessageAsync(text)
    Rule->>Registry: FindMatch(text)
    Registry-->>Rule: PatternMatch(open_whatsapp, match)
    Rule->>Handler: HandleAsync(match, context)
    Handler-->>Rule: CommandResult(response, OpenAppAction{WhatsApp}, confidence=1.0)
    Rule-->>Hybrid: RuleBasedResult(confidence=1.0)
    Note over Hybrid: confidence >= 0.8 → skip AI
    Hybrid-->>Main: RuleBasedResult
    Main->>Main: TTS speak("Oke, membuka WhatsApp...")
    Main->>Main: ExecuteOpenAppAction(action)
    alt App terinstall
        Main->>Android: StartActivity(LaunchIntent)
        Android-->>User: WhatsApp terbuka
    else App tidak terinstall, ada FallbackUrl
        Main->>Android: StartActivity(Intent.ActionView, FallbackUrl)
        Android-->>User: Browser terbuka ke wa.me
    else App tidak terinstall, tidak ada FallbackUrl
        Main-->>User: Toast "WhatsApp tidak terinstall"
    end
```

### Keputusan Desain Utama

1. **Rule-based first, AI skip**: Semua pattern app launcher memiliki confidence `1.0`, sehingga `HybridMessageProcessor` tidak pernah memanggil AI service untuk perintah ini. Ini menghemat quota API dan latensi.

2. **Camera via MediaStore, bukan package name**: Kamera tidak memiliki package name tetap di semua vendor Android. Menggunakan `MediaStore.ActionImageCapture` memastikan kompatibilitas lintas perangkat.

3. **Fallback URL sebagai safety net**: Jika app tidak terinstall, pengguna tetap mendapat respons berguna (dibuka di browser) daripada diam tanpa feedback.

4. **TTS sebelum Intent**: Feedback suara diucapkan sebelum `ExecuteOpenAppAction()` dipanggil, sehingga pengguna langsung tahu perintah dikenali meski intent membutuhkan waktu.

---

## Komponen dan Antarmuka

### PatternRegistry — `RegisterAppLaunchPatterns()`

Mendaftarkan 4 pattern dengan prioritas `100` (tertinggi, dievaluasi pertama):

| Pattern ID | Regex (ringkas) | AppTarget |
|---|---|---|
| `open_whatsapp` | `(buka\|open\|launch\|jalankan\|nyalakan)\s+(whatsapp\|wa\|whats\s*app)` | `WhatsApp` |
| `open_instagram` | `(buka\|open\|launch\|jalankan)\s+(instagram\|ig\|insta)` | `Instagram` |
| `open_chrome` | `(buka\|open\|launch\|jalankan)\s+(chrome\|browser\|google\s*chrome\|internet)` | `Chrome` |
| `open_camera` | `(buka\|open\|launch\|jalankan\|ambil\|nyalakan)\s+(kamera\|camera\|foto\|selfie)` | `Camera` |

Semua pattern menggunakan `\b` word boundary untuk mencegah false positive pada substring.

### OpenAppHandler

Menerima `AppTarget` di constructor, menghasilkan `CommandResult` dengan:
- `response`: `"Oke, membuka {Label}..."`
- `action`: instance `OpenAppAction` dengan `Target` yang sesuai
- `confidence`: `1.0f`
- `speak`: `true`

### OpenAppAction

Data payload yang dibawa oleh `CommandResult.Action`:

| Property | WhatsApp | Instagram | Chrome | Camera |
|---|---|---|---|---|
| `Package` | `com.whatsapp` | `com.instagram.android` | `com.android.chrome` | `""` (kosong) |
| `Label` | `WhatsApp` | `Instagram` | `Chrome` | `Kamera` |
| `FallbackUrl` | `https://wa.me` | `https://instagram.com` | `https://google.com` | `""` (kosong) |

Camera tidak memiliki `Package` maupun `FallbackUrl` karena menggunakan MediaStore Intent.

### MainActivity — `ExecuteOpenAppAction()`

```
ExecuteOpenAppAction(OpenAppAction action)
├── if Target == Camera
│   ├── buat intent MediaStore.ActionImageCapture
│   ├── if ResolveActivity != null → StartActivity(cameraIntent)
│   └── else → Toast "Aplikasi kamera tidak ditemukan"
├── else (app dengan package name)
│   ├── launchIntent = PackageManager.GetLaunchIntentForPackage(action.Package)
│   ├── if launchIntent != null
│   │   ├── launchIntent.AddFlags(ActivityFlags.NewTask)
│   │   └── StartActivity(launchIntent)
│   ├── else if FallbackUrl tidak kosong
│   │   └── StartActivity(Intent.ActionView, Uri.Parse(FallbackUrl))
│   └── else → Toast "{Label} tidak terinstall"
└── catch Exception
    ├── Log.Error("VIRA_MainActivity", message)
    └── Toast "Gagal membuka {Label}"
```

---

## Model Data

### AppTarget Enum

```csharp
public enum AppTarget { WhatsApp, Instagram, Chrome, Camera }
```

### OpenAppAction

```csharp
public class OpenAppAction
{
    public OpenAppHandler.AppTarget Target { get; set; }
    public string Package { get; }   // computed property
    public string Label { get; }     // computed property
    public string FallbackUrl { get; } // computed property
}
```

Semua property adalah computed (switch expression), tidak ada state yang bisa berubah setelah konstruksi. Ini menjamin konsistensi antara `Target`, `Package`, `Label`, dan `FallbackUrl`.

### CommandResult (relevan untuk fitur ini)

```csharp
public class CommandResult
{
    public string Response { get; }   // teks TTS
    public object? Action { get; }    // OpenAppAction untuk app launcher
    public float Confidence { get; }  // selalu 1.0f untuk app launcher
    public bool Speak { get; }        // selalu true untuk app launcher
}
```

### RuleBasedResult

```csharp
public class RuleBasedResult : ProcessingResult
{
    public string Response { get; }
    public object? Action { get; }
    public float Confidence { get; }  // 1.0f → HybridProcessor skip AI
}
```

---

## Correctness Properties

*A property is a characteristic or behavior that should hold true across all valid executions of a system — essentially, a formal statement about what the system should do. Properties serve as the bridge between human-readable specifications and machine-verifiable correctness guarantees.*

Fitur ini cocok untuk property-based testing karena:
- `PatternRegistry.FindMatch()` adalah fungsi murni (input string → output PatternMatch?)
- `OpenAppHandler.HandleAsync()` adalah fungsi deterministik (AppTarget → CommandResult)
- `OpenAppAction` adalah computed properties (AppTarget → Package/Label/FallbackUrl)
- Semua properti berlaku universal untuk semua nilai `AppTarget` dan semua variasi input valid

Library yang digunakan: **FsCheck** (via `FsCheck.Xunit` untuk C#).

**Property Reflection — Eliminasi Redundansi:**

Setelah analisis prework, beberapa criteria dapat digabung:
- Criteria 1.1, 2.1, 3.1, 4.1 (pattern matching per app) → digabung menjadi **Property 1** (completeness universal)
- Criteria 1.2, 2.2, 3.2, 4.2 (handler menghasilkan target yang benar) → digabung ke **Property 2** (target consistency)
- Criteria 1.3, 2.3, 3.3, 4.3 (Package/FallbackUrl per app) → digabung ke **Property 3** (data invariant)
- Criteria 7.1–7.5 (response TTS dan confidence) → digabung ke **Property 4** dan **Property 5**
- Criteria 9.1, 9.2 (integrasi hybrid processor) → **Property 6** dan **Property 7**
- Criteria 1.4 (no false positive) → **Property 8**

---

### Property 1: Completeness — Semua Input Valid Selalu Menghasilkan Match

*For any* kombinasi kata kerja pembuka yang valid (`buka`, `open`, `launch`, `jalankan`, `nyalakan`, `ambil`) dan nama aplikasi yang terdaftar (`whatsapp`, `wa`, `instagram`, `ig`, `insta`, `chrome`, `browser`, `internet`, `kamera`, `camera`, `foto`, `selfie`), `PatternRegistry.FindMatch(input)` SHALL selalu mengembalikan `PatternMatch` yang tidak null.

**Validates: Requirements 1.1, 2.1, 3.1, 4.1**

---

### Property 2: Target Consistency — Handler Selalu Menghasilkan Target yang Benar

*For any* `AppTarget` dalam enum `AppTarget`, `OpenAppHandler(target).HandleAsync(match, ctx)` SHALL menghasilkan `CommandResult` dengan `Action` bertipe `OpenAppAction` dan `Action.Target` sama dengan `target` yang diberikan.

**Validates: Requirements 1.2, 2.2, 3.2, 4.2**

---

### Property 3: Data Invariant — Package, Label, FallbackUrl Konsisten per Target

*For any* `AppTarget`, `new OpenAppAction { Target = target }` SHALL selalu menghasilkan:
- `Label` tidak null dan tidak kosong
- `Package` tidak kosong untuk semua target kecuali `Camera`
- `Package` kosong untuk `Camera` (by design, menggunakan MediaStore Intent)
- `FallbackUrl` tidak kosong untuk `WhatsApp`, `Instagram`, `Chrome`

**Validates: Requirements 1.3, 2.3, 3.3, 4.3**

---

### Property 4: TTS Response Selalu Mengandung Label Aplikasi

*For any* `AppTarget`, teks `response` dalam `CommandResult` yang dihasilkan `OpenAppHandler.HandleAsync()` SHALL selalu mengandung `Label` dari `OpenAppAction` yang bersangkutan (metamorphic property: response berubah sesuai target, tapi selalu mengandung label).

**Validates: Requirements 7.1, 7.2, 7.3, 7.4, 5.3**

---

### Property 5: Confidence dan Speak Selalu 1.0 / true

*For any* `AppTarget`, `OpenAppHandler.HandleAsync()` SHALL selalu menghasilkan `CommandResult` dengan `Confidence == 1.0f` dan `Speak == true`.

**Validates: Requirements 7.5**

---

### Property 6: App Launcher Selalu Diproses Rule-Based dengan Confidence Penuh

*For any* input string yang cocok dengan salah satu pattern app launcher, `RuleBasedProcessor.ProcessMessageAsync(input, ctx)` SHALL menghasilkan `RuleBasedResult` dengan `Confidence == 1.0f`.

**Validates: Requirements 9.1**

---

### Property 7: HybridProcessor Tidak Memanggil AI untuk App Launcher

*For any* input string yang cocok dengan pattern app launcher, `HybridMessageProcessor.ProcessMessageAsync(input, ctx)` SHALL mengembalikan hasil tanpa memanggil AI service (verifikasi via mock AI service yang mencatat apakah dipanggil).

**Validates: Requirements 9.2**

---

### Property 8: Precision — Tidak Ada False Positive untuk Input Non-Perintah

*For any* string input yang tidak mengandung kombinasi kata kerja pembuka diikuti nama aplikasi yang terdaftar, `PatternRegistry.FindMatch(input)` SHALL tidak mengembalikan pattern dengan ID yang mengandung `"open_"`.

**Validates: Requirements 1.4**

---

## Error Handling

### Matriks Error

| Kondisi | Behavior | User Feedback |
|---|---|---|
| App terinstall | `StartActivity(launchIntent)` | TTS "Oke, membuka..." |
| App tidak terinstall, ada FallbackUrl | `StartActivity(ActionView, url)` | Browser terbuka |
| App tidak terinstall, tidak ada FallbackUrl | Toast | `"{Label} tidak terinstall"` |
| Camera, tidak ada app kamera | Toast | `"Aplikasi kamera tidak ditemukan"` |
| `StartActivity` throw exception | Log Error + Toast | `"Gagal membuka {Label}"` |
| Input kosong/whitespace | `ErrorResult` dari `RuleBasedProcessor` | TTS "Maaf, saya tidak menangkap..." |
| Input tidak cocok pattern | `RuleBasedResult(confidence=0.0)` → AI fallback | Tergantung AI / help message |

### Prinsip Error Handling

1. **Tidak crash**: Semua path di `ExecuteOpenAppAction()` dibungkus `try-catch`. Exception tidak boleh propagate ke caller.
2. **Selalu ada feedback**: Setiap kondisi error menghasilkan feedback ke pengguna (Toast atau TTS), tidak ada silent failure.
3. **Log untuk debugging**: Setiap exception dicatat ke Android log dengan tag `"VIRA_MainActivity"` dan level `Error`.
4. **Graceful degradation**: Urutan prioritas — app native → fallback URL → Toast informatif.

---

## Testing Strategy

### Pendekatan Dual Testing

Fitur ini menggunakan dua lapisan test yang saling melengkapi:

1. **Property-based tests** (FsCheck): Memverifikasi correctness properties universal di atas
2. **Unit tests** (xUnit): Memverifikasi contoh spesifik, edge case, dan error conditions

### Property-Based Tests (FsCheck)

Library: `FsCheck.Xunit` (NuGet)
Konfigurasi: minimum **100 iterasi** per property test.
Tag format: `// Feature: voice-app-launcher, Property {N}: {deskripsi}`

Setiap property di atas diimplementasikan sebagai satu test FsCheck:

```csharp
// Feature: voice-app-launcher, Property 1: Completeness
[Property(MaxTest = 200)]
public Property AllValidInputsMatchPattern()
{
    var validVerbs = new[] { "buka", "open", "launch", "jalankan", "nyalakan" };
    var validApps = new[] { "whatsapp", "wa", "instagram", "ig", "chrome", "browser", "kamera", "camera" };
    return Prop.ForAll(
        Gen.Elements(validVerbs).ToArbitrary(),
        Gen.Elements(validApps).ToArbitrary(),
        (verb, app) => _registry.FindMatch($"{verb} {app}") != null
    );
}

// Feature: voice-app-launcher, Property 3: Data Invariant
[Property(MaxTest = 100)]
public Property AppTargetDataInvariant()
{
    var targets = Enum.GetValues<OpenAppHandler.AppTarget>();
    return Prop.ForAll(
        Gen.Elements(targets).ToArbitrary(),
        target => {
            var action = new OpenAppAction { Target = target };
            return !string.IsNullOrEmpty(action.Label)
                && (target == OpenAppHandler.AppTarget.Camera || !string.IsNullOrEmpty(action.Package));
        }
    );
}
```

### Unit Tests (xUnit)

Fokus pada contoh spesifik dan edge case yang tidak tercakup property tests:

```
PatternRegistryTests
├── FindMatch_BukaWhatsApp_ReturnsOpenWhatsappPattern
├── FindMatch_BukaWa_ReturnsOpenWhatsappPattern
├── FindMatch_BukaIg_ReturnsOpenInstagramPattern
├── FindMatch_BukaKamera_ReturnsOpenCameraPattern
├── FindMatch_EmptyInput_ReturnsNull
└── FindMatch_RandomText_DoesNotMatchAppLauncher

OpenAppHandlerTests
├── HandleAsync_WhatsApp_ReturnsCorrectResponse
├── HandleAsync_Camera_ReturnsCorrectResponse
└── HandleAsync_AllTargets_ConfidenceIsOne

ExecuteOpenAppActionTests (dengan mock Android)
├── Execute_AppInstalled_CallsStartActivity
├── Execute_AppNotInstalled_WithFallback_OpensBrowser
├── Execute_AppNotInstalled_NoFallback_ShowsToast
├── Execute_Camera_NoHandler_ShowsToast
└── Execute_StartActivityThrows_ShowsToastAndLogs
```

### Integration Tests

Tidak diperlukan test integrasi dengan Android OS yang sebenarnya untuk unit test. Gunakan mock `IPackageManager` dan `IActivityStarter` untuk mengisolasi logika dari Android runtime.

End-to-end testing dilakukan secara manual di device/emulator dengan skenario:
1. WhatsApp terinstall → app terbuka
2. WhatsApp tidak terinstall → browser terbuka ke wa.me
3. Kamera tersedia → kamera terbuka
4. Ucapan tidak dikenali → AI fallback atau help message
