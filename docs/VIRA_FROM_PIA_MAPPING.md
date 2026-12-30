# VIRA — Fitur Adaptasi dari PIA
> Mapping fitur PIA (drone assistant) → VIRA (personal life assistant)
> Inti arsitektur sama, konteks diganti dari "kontrol drone" ke "asisten kehidupan sehari-hari"

---

## Ringkasan Perbandingan

| Aspek | PIA (Drone) | VIRA (Personal) |
|-------|-------------|-----------------|
| Domain | Ground Control Station | Asisten Harian Mobile |
| Input | Suara + Teks (perintah drone) | Suara + Teks (perintah harian) |
| AI Engine | Gemini + Grok (fallback) | Gemini + Groq + OpenAI (sudah ada) |
| STT | Cross-platform native | Android native (sudah ada) |
| TTS | Cross-platform native | Android native + ElevenLabs (sudah ada) |
| Data Source | MAVLink telemetri drone | Cuaca, Berita, Jadwal, Lokasi |
| Analisis | Telemetri 50+ parameter | Rutinitas harian + konteks user |
| Anomali | Deteksi bahaya drone | Deteksi anomali jadwal/kesehatan/cuaca |

---

## FITUR 1: VOICE COMMAND SYSTEM
**Status VIRA saat ini:** Sudah ada STT/TTS dasar, belum ada command database terstruktur

### Yang Perlu Ditambahkan ke VIRA

Ganti 40+ perintah drone PIA → 40+ perintah kehidupan harian VIRA:

#### A. Komunikasi & Pesan (10 perintah)
| Perintah | Contoh Ucapan | Aksi |
|----------|---------------|------|
| CALL | "telepon mama", "hubungi John" | Buka dialer / intent telepon |
| MESSAGE | "kirim pesan ke Budi" | Buka SMS/WhatsApp |
| EMAIL | "baca email terbaru" | Buka email client |
| REPLY | "balas pesan terakhir" | Reply pesan terakhir |
| READ_NOTIF | "baca notifikasi" | TTS baca notifikasi |
| SILENT | "mode senyap", "jangan ganggu" | Toggle DND mode |
| ALARM | "set alarm jam 7 pagi" | Buat alarm |
| TIMER | "timer 10 menit" | Mulai countdown |
| REMINDER | "ingatkan saya beli susu jam 5" | Buat reminder |
| BROADCAST | "kirim lokasi ke keluarga" | Share lokasi |

#### B. Informasi & Cuaca (8 perintah)
| Perintah | Contoh Ucapan | Aksi |
|----------|---------------|------|
| WEATHER | "cuaca hari ini", "besok hujan?" | WeatherApiService |
| NEWS | "berita terkini", "headline hari ini" | NewsApiService |
| TRAFFIC | "kondisi lalu lintas", "macet gak?" | Traffic API |
| SEARCH | "cari restoran terdekat" | Web search |
| TRANSLATE | "terjemahkan hello ke Indonesia" | Gemini translate |
| CALCULATE | "berapa 15% dari 200 ribu" | Calculator |
| CONVERT | "konversi 100 dollar ke rupiah" | Currency API |
| DEFINE | "apa itu inflasi" | Gemini explain |

#### C. Produktivitas (8 perintah)
| Perintah | Contoh Ucapan | Aksi |
|----------|---------------|------|
| ADD_TASK | "tambah task beli susu" | TaskManager |
| LIST_TASKS | "daftar task hari ini" | TaskManager |
| COMPLETE_TASK | "selesaikan task pertama" | TaskManager |
| SCHEDULE | "jadwal hari ini" | Calendar |
| ADD_EVENT | "tambah meeting jam 3 sore" | Calendar |
| NOTE | "catat: ide aplikasi baru" | Notes |
| FOCUS | "mode fokus 25 menit" | Pomodoro timer |
| SUMMARY | "ringkas hari ini" | AI daily summary |

#### D. Smart Home & Device (6 perintah)
| Perintah | Contoh Ucapan | Aksi |
|----------|---------------|------|
| BRIGHTNESS | "layar lebih terang" | Screen brightness |
| VOLUME | "volume naik", "mute" | Audio control |
| WIFI | "matikan wifi" | WiFi toggle |
| BLUETOOTH | "nyalakan bluetooth" | BT toggle |
| FLASHLIGHT | "nyalakan senter" | Flashlight |
| SCREENSHOT | "screenshot layar ini" | Capture screen |

#### E. Hiburan (5 perintah)
| Perintah | Contoh Ucapan | Aksi |
|----------|---------------|------|
| MUSIC | "putar musik", "lagu berikutnya" | Music player |
| PODCAST | "putar podcast teknologi" | Podcast app |
| JOKE | "ceritakan lelucon" | Gemini joke |
| STORY | "ceritakan cerita pendek" | Gemini story |
| TRIVIA | "tanya trivia" | Gemini trivia |

#### F. Kesehatan & Wellness (3 perintah)
| Perintah | Contoh Ucapan | Aksi |
|----------|---------------|------|
| STEPS | "berapa langkah hari ini" | Health API |
| WATER | "catat minum air" | Health tracker |
| BREATHE | "mulai latihan napas" | Breathing exercise |

### Algoritma Confidence (sama persis dengan PIA)
```csharp
// Sudah ada di PatternRegistry.cs — tinggal perluas
Exact match     → 100%
Contains match  → 90%
Word match      → 70% × ratio
Levenshtein     → similarity × 80%
Threshold minimum: 60%
```

### File yang Perlu Dimodifikasi
- `VIRA.Mobile/SharedServices/PatternRegistry.cs` — tambah 40+ pattern baru
- `VIRA.Mobile/SharedServices/RuleBasedProcessor.cs` — sudah ada, tinggal extend
- `VIRA.Mobile/SharedServices/HybridMessageProcessor.cs` — sudah ada

---

## FITUR 2: INTELLIGENT CONTEXT ANALYSIS
**Adaptasi dari:** PIA Telemetry Analysis (analisis 50+ parameter drone setiap 30 detik)
**Status VIRA saat ini:** Belum ada analisis konteks periodik

### Konsep Adaptasi
PIA menganalisis data sensor drone → VIRA menganalisis konteks kehidupan user

```
PIA:  Drone telemetri (battery, GPS, vibration) → AI insights
VIRA: User context (jadwal, cuaca, lokasi, waktu) → AI proactive suggestions
```

### Parameter Konteks VIRA (pengganti 50+ telemetri PIA)

**Waktu & Jadwal (10 param)**
- Jam saat ini, hari dalam seminggu
- Jumlah task hari ini, task yang belum selesai
- Meeting berikutnya (waktu + lokasi)
- Deadline terdekat
- Waktu tidur rata-rata (dari history)

**Cuaca & Lingkungan (8 param)**
- Suhu, kondisi cuaca, kelembaban
- Prakiraan hujan hari ini
- Kualitas udara (AQI)
- Sunrise/sunset time

**Produktivitas (7 param)**
- Jumlah pesan belum dibaca
- Streak produktivitas (hari berturut-turut)
- Rata-rata waktu respons chat
- Skor fokus hari ini

**Kesehatan (5 param)**
- Langkah kaki hari ini
- Jumlah air minum
- Waktu layar (screen time)
- Terakhir istirahat

### Output Analisis (sama strukturnya dengan PIA)
```json
{
  "overallStatus": "PRODUCTIVE | BUSY | RELAXED | STRESSED",
  "keyInsights": "Anda punya 3 meeting hari ini, cuaca cerah cocok untuk jalan kaki",
  "suggestions": ["Istirahat 10 menit sebelum meeting jam 3", "Bawa payung, hujan sore"],
  "proactiveAlerts": ["Baterai HP 15%, segera charge", "Meeting dalam 30 menit"],
  "confidence": 0.87
}
```

### Interval Analisis
- Setiap 30 menit (lebih jarang dari PIA karena konteks berubah lebih lambat)
- Trigger otomatis saat: buka app, setelah voice command, pagi hari

### File yang Perlu Dibuat
- `VIRA.Shared/Services/ContextAnalysisService.cs` — baru (adaptasi TelemetryAnalysisService PIA)
- `VIRA.Shared/Services/UserContextCollector.cs` — baru (kumpulkan parameter konteks)
- `VIRA.Shared/Models/UserContextSnapshot.cs` — baru (adaptasi TelemetrySnapshot PIA)

---

## FITUR 3: SMART ALERT SYSTEM
**Adaptasi dari:** PIA Anomaly Detection (3 layer: rule-based, statistical, AI)
**Status VIRA saat ini:** Ada ErrorSnackbar, belum ada sistem alert proaktif

### Konsep Adaptasi
PIA mendeteksi anomali berbahaya drone → VIRA mendeteksi situasi yang perlu perhatian user

```
PIA:  Battery < 15% → Auto RTL (darurat)
VIRA: Baterai HP < 15% → Alert + saran charge
```

### 3 Layer Deteksi (sama dengan PIA)

**Layer 1 — Rule-Based (< 1ms)**
Threshold deterministik, langsung:

| Kondisi | Severity | Alert |
|---------|----------|-------|
| Baterai HP < 15% | Critical | "Segera charge HP Anda" |
| Meeting dalam 15 menit | Warning | "Meeting segera dimulai" |
| Deadline hari ini belum selesai | Warning | "Ada deadline yang belum selesai" |
| Cuaca hujan + tidak ada payung di jadwal | Info | "Bawa payung hari ini" |
| Belum minum air 3 jam | Info | "Waktunya minum air" |
| Tidak ada aktivitas 2 jam | Info | "Waktunya istirahat sejenak" |

**Layer 2 — Statistical**
Deteksi pola tidak biasa dari history user:
- Produktivitas hari ini jauh di bawah rata-rata
- Waktu tidur lebih pendek dari biasanya
- Lebih banyak task tertunda dari biasanya

**Layer 3 — AI-Powered**
Gemini menganalisis pola kontekstual:
- "Anda terlihat sibuk minggu ini, pertimbangkan delegasi task"
- "Cuaca buruk + meeting outdoor = perlu rencana cadangan"

### 12 Jenis Alert VIRA (adaptasi 12 anomali PIA)

**Critical:**
1. Baterai kritis (< 10%)
2. Koneksi internet hilang saat meeting online
3. Lokasi tidak aman (geofence keluarga)
4. SOS / emergency

**Warning:**
5. Baterai rendah (< 20%)
6. Meeting dalam 15 menit
7. Deadline hari ini
8. Cuaca ekstrem (hujan lebat, panas > 38°C)
9. Traffic parah di rute biasa
10. Notifikasi penting belum dibaca > 1 jam

**Info:**
11. Produktivitas di bawah rata-rata
12. Pengingat kesehatan (air, istirahat, langkah)

### File yang Perlu Dibuat/Dimodifikasi
- `VIRA.Shared/Services/SmartAlertService.cs` — baru (adaptasi AnomalyDetectionService PIA)
- `VIRA.Shared/Views/ErrorSnackbar.xaml` — sudah ada, perlu extend untuk severity levels

---

## FITUR 4: NATURAL LANGUAGE ASSISTANT (CHAT)
**Status VIRA saat ini:** Sudah ada! GeminiChatbotService + HybridMessageProcessor

### Yang Sudah Ada di VIRA ✅
- Multi-provider: Gemini + Groq + OpenAI
- Context management (10 pesan terakhir)
- Rule-based + AI fallback (HybridMessageProcessor)
- Intent detection (DetectMessageType)
- Conversation history (ConversationManager + SQLite)

### Yang Perlu Ditingkatkan (dari PIA)

**1. Intent Classification lebih lengkap**
```csharp
// Tambah ke DetectMessageType di GeminiChatbotService.cs
enum ChatIntent {
    StatusQuery,      // "berapa baterai?" → sudah ada sebagian
    AnalysisRequest,  // "analisis hari saya" → belum ada
    Command,          // "set alarm jam 7" → belum ada
    Troubleshooting,  // "kenapa HP lambat?" → belum ada
    Learning,         // "apa itu inflasi?" → sudah ada via Gemini
    Confirmation,     // "ya", "tidak", "lanjutkan" → belum ada
    Greeting,         // "halo", "selamat pagi" → sudah ada
    Proactive         // Vira inisiatif → belum ada
}
```

**2. Proactive Suggestions (dari PIA)**
```
PIA:  "Baterai drone 25%, pertimbangkan RTL dalam 5 menit"
VIRA: "Anda punya meeting dalam 20 menit, cuaca cerah, 
       perkiraan perjalanan 15 menit. Berangkat sekarang?"
```

**3. Complex Command Chaining**
```
PIA:  "Terbang ke WP3, foto, RTL"
VIRA: "Set alarm jam 7, ingatkan bawa payung, 
       dan pesan kopi untuk pickup jam 8"
```

**4. System Prompt Enhancement**
Tambahkan ke `GetSystemPrompt()` di `GeminiChatbotService.cs`:
```csharp
// Tambahkan konteks real-time
"Konteks saat ini:\n" +
$"- Waktu: {DateTime.Now:HH:mm}\n" +
$"- Cuaca: {currentWeather}\n" +
$"- Task hari ini: {taskCount} task, {pendingCount} belum selesai\n" +
$"- Meeting berikutnya: {nextMeeting}\n"
```

### File yang Perlu Dimodifikasi
- `VIRA.Mobile/SharedServices/GeminiChatbotService.cs` — enhance system prompt + intent
- `VIRA.Shared/Services/ProactiveSuggestionService.cs` — sudah ada, perlu implementasi

---

## FITUR 5: PREDICTIVE DAILY PLANNING
**Adaptasi dari:** PIA Predictive Maintenance
**Status VIRA saat ini:** Belum ada

### Konsep Adaptasi
```
PIA:  Prediksi kapan motor/baterai drone perlu maintenance
VIRA: Prediksi kebutuhan harian user berdasarkan pola historis
```

### Yang Diprediksi VIRA

| Komponen PIA | Adaptasi VIRA |
|-------------|---------------|
| Battery degradation | Kapan user biasanya butuh charge (pola harian) |
| Motor wear | Kapan user biasanya produktif vs lelah |
| Propeller balance | Keseimbangan work-life (jam kerja vs istirahat) |
| Sensor drift | Drift dari rutinitas normal (tidur, makan, olahraga) |

### Output Prediksi
```json
{
  "component": "Produktivitas",
  "currentCondition": 72,
  "prediction": "Berdasarkan pola Anda, Selasa sore biasanya produktivitas turun",
  "estimatedDays": 0,
  "severity": "info",
  "recommendation": "Jadwalkan task berat di pagi hari"
}
```

### File yang Perlu Dibuat
- `VIRA.Shared/Services/DailyPlanningService.cs` — baru (adaptasi MaintenancePredictionService PIA)
- `VIRA.Shared/Services/TaskAnalyticsService.cs` — sudah ada, perlu enhance

---

## FITUR 6: PERFORMANCE SCORING → PRODUCTIVITY SCORING
**Adaptasi dari:** PIA Performance Scoring (skor pilot 0-100)
**Status VIRA saat ini:** Ada TaskAnalyticsService, belum ada scoring

### Formula Skor (adaptasi dari PIA)
```
Total = Produktivitas (30%) + Konsistensi (25%) + Keseimbangan (25%) + Pencapaian (20%)

Grade:
  A+ : 90-100  → "Hari yang luar biasa produktif!"
  A  : 85-89   → "Performa sangat baik hari ini"
  B+ : 80-84   → "Hari yang baik, ada ruang untuk improvement"
  B  : 75-79   → "Cukup produktif, pertahankan"
  C  : 65-74   → "Hari biasa, coba tingkatkan besok"
  D  : < 65    → "Hari yang berat, istirahat yang cukup"
```

### Detail Komponen

**Produktivitas (30%) — adaptasi Efisiensi PIA**
- Task selesai / task total hari ini
- Waktu fokus (tanpa distraksi)
- Kecepatan penyelesaian task vs estimasi

**Konsistensi (25%) — adaptasi Stabilitas PIA**
- Streak hari produktif berturut-turut
- Konsistensi waktu tidur/bangun
- Konsistensi rutinitas harian

**Keseimbangan (25%) — adaptasi Keselamatan PIA**
- Rasio kerja vs istirahat
- Waktu untuk diri sendiri
- Tidak ada overtime berlebihan

**Pencapaian (20%) — adaptasi Skill PIA**
- Goal mingguan/bulanan progress
- Habit tracking
- Learning progress

### AI Feedback (sama dengan PIA)
```
"Hari ini Anda menyelesaikan 8 dari 10 task (80%). 
Kekuatan: konsisten di pagi hari, fokus tinggi.
Area improvement: sering terdistraksi jam 2-4 sore.
Saran: coba blok waktu 2-4 sore untuk deep work."
```

### File yang Perlu Dibuat/Dimodifikasi
- `VIRA.Shared/Services/ProductivityScoringService.cs` — baru (adaptasi PerformanceScoringService PIA)
- `VIRA.Shared/Services/TaskAnalyticsService.cs` — sudah ada, perlu enhance

---

## Prioritas Implementasi

### Phase 1 — Quick Wins (Minggu 1-2)
Fitur yang paling berdampak dan paling mudah karena infrastruktur sudah ada:

1. **Perluas PatternRegistry** — tambah 40+ voice command harian
2. **Enhance System Prompt** — inject konteks real-time ke Gemini
3. **Intent Classification** — tambah AnalysisRequest, Command, Confirmation
4. **Smart Alert Layer 1** — rule-based alerts (baterai, meeting, deadline)

### Phase 2 — Core Features (Minggu 3-4)
5. **ContextAnalysisService** — kumpulkan + analisis konteks user setiap 30 menit
6. **ProactiveSuggestionService** — Vira inisiatif memberi saran
7. **Complex Command Chaining** — eksekusi perintah berantai

### Phase 3 — Advanced (Minggu 5-6)
8. **SmartAlertService** — 3 layer detection (rule + statistical + AI)
9. **ProductivityScoringService** — skor harian + AI feedback
10. **DailyPlanningService** — prediksi kebutuhan harian

---

## File Existing yang Perlu Dimodifikasi

| File | Perubahan |
|------|-----------|
| `SharedServices/PatternRegistry.cs` | Tambah 40+ pattern voice command |
| `SharedServices/GeminiChatbotService.cs` | Enhance system prompt + intent classification |
| `SharedServices/HybridMessageProcessor.cs` | Tambah command chaining |
| `Shared/Services/ProactiveSuggestionService.cs` | Implementasi logika proaktif |
| `Shared/Services/TaskAnalyticsService.cs` | Tambah scoring metrics |

## File Baru yang Perlu Dibuat

| File | Adaptasi dari PIA |
|------|------------------|
| `Shared/Services/ContextAnalysisService.cs` | TelemetryAnalysisService |
| `Shared/Services/UserContextCollector.cs` | TelemetryBuffer |
| `Shared/Services/SmartAlertService.cs` | AnomalyDetectionService |
| `Shared/Services/ProductivityScoringService.cs` | PerformanceScoringService |
| `Shared/Services/DailyPlanningService.cs` | MaintenancePredictionService |
| `Shared/Models/UserContextSnapshot.cs` | TelemetrySnapshot |
| `Shared/Models/DailyScore.cs` | PerformanceScore |
| `Shared/Models/SmartAlert.cs` | Anomaly |

---

*Dokumen ini adalah panduan adaptasi PIA → VIRA. Inti arsitektur (hybrid processing, multi-provider AI, confidence scoring, 3-layer detection) dipertahankan, hanya domain dan konteks yang diganti.*
*Status: Planning | Versi: 1.0 | April 2026*

---

## Technical Requirements (dari PIA TR-1 s/d TR-6)

### TR-1: LLM Integration
Sudah ada sebagian di VIRA. Yang perlu ditambahkan:

| Requirement PIA | Status VIRA | Aksi |
|----------------|-------------|------|
| Gemini primary + Grok backup | Sudah ada (+ OpenAI) | Pastikan fallback otomatis aktif |
| Rate limiting token bucket | Belum ada | Buat `RateLimiterService.cs` |
| Retry exponential backoff | Belum ada | Tambah ke `GeminiChatbotService.cs` |
| Response caching TTL 5 menit | Belum ada | Buat `CacheService.cs` (sudah ada file, perlu implementasi) |
| Offline mode graceful degradation | Sebagian (rule-based fallback) | Perkuat offline response |

Target: 60 req/menit, 1500 req/hari (Gemini free tier)

### TR-2: Voice Recognition
| Requirement PIA | Status VIRA | Aksi |
|----------------|-------------|------|
| Android STT | Sudah ada | - |
| Confidence threshold 60% | Sudah ada di PatternRegistry | - |
| Levenshtein fuzzy matching | Sudah ada | - |
| Noise cancellation | Belum eksplisit | Tambah `adjust_for_ambient_noise` |
| Windows STT (System.Speech) | Belum ada | Buat `WindowsVoiceService.cs` |
| Linux STT (Vosk) | Belum ada | Buat `LinuxVoiceService.cs` |
| macOS STT (NSSpeechRecognizer) | Belum ada | Buat `MacVoiceService.cs` |

### TR-3: Data Management
| Requirement PIA | Status VIRA | Aksi |
|----------------|-------------|------|
| SQLite persistent storage | Sudah ada | - |
| Data retention 30 hari | Belum ada | Tambah cleanup job di `ConversationStorageService.cs` |
| Thread-safe operations | Sebagian | Review semua async calls |
| Circular buffer (konteks) | Belum ada | Buat `UserContextBuffer.cs` |

### TR-4: Performance Targets

| Operasi | Target PIA | Adaptasi VIRA | Status |
|---------|-----------|---------------|--------|
| Rule-based processing | < 1ms | < 1ms | Sudah ada |
| Alert detection | < 100ms | < 100ms | Perlu dibuat |
| Voice command | < 500ms | < 500ms | Sudah ada |
| LLM analysis | < 5 detik | < 5 detik | Sudah ada |
| Chat response | < 3 detik | < 3 detik | Sudah ada |
| Memory usage | < 200MB | < 200MB | Perlu diukur |

### TR-5: Security
| Requirement PIA | Status VIRA | Aksi |
|----------------|-------------|------|
| API key terenkripsi | Sebagian (SharedPreferences) | Migrasi ke Android Keystore |
| Validasi command sebelum eksekusi | Sudah ada (CommandValidator) | Perluas untuk 40+ command baru |
| Audit log aksi AI | Belum ada | Tambah logging ke SQLite |
| User consent data collection | Belum ada | Tambah dialog consent di onboarding |

### TR-6: Cross-Platform
Target platform VIRA (sama dengan PIA):
- Android — sudah jalan
- Windows — perlu `WindowsVoiceService.cs`
- Linux — perlu `LinuxVoiceService.cs`
- macOS — perlu `MacVoiceService.cs`
- iOS — perlu `iOSVoiceService.cs`
- WebAssembly — perlu `WebVoiceService.cs` (Web Speech API)

---

## UI Components yang Perlu Dibuat

Adaptasi dari PIA UI Components → VIRA UI Components:

| Komponen PIA | Komponen VIRA | File |
|-------------|---------------|------|
| Voice Command Indicator | VoiceCommandIndicator | `Views/VoiceCommandIndicator.cs` |
| AI Chat Panel | Sudah ada (MainChatView) | Enhance existing |
| Anomaly Alert Display | SmartAlertDisplay | `Views/SmartAlertDisplay.cs` |
| AI Insights Panel | DailyInsightsPanel | `Views/DailyInsightsPanel.cs` |
| Performance Dashboard | ProductivityDashboard | `Views/ProductivityDashboard.cs` |
| Maintenance Schedule View | DailyPlanView | `Views/DailyPlanView.cs` |

### Detail Setiap Komponen

**VoiceCommandIndicator**
Menampilkan status voice command secara real-time:
- Status: IDLE / LISTENING / PROCESSING / DONE / ERROR
- Teks transkripsi live
- Confidence score (0-100%)
- Waveform animasi

**SmartAlertDisplay**
List alert aktif dengan prioritas:
- Warna berdasarkan severity (merah/kuning/biru)
- Dismiss per alert
- Auto-dismiss untuk info alerts setelah 5 detik
- Persistent untuk critical alerts

**DailyInsightsPanel**
Panel ringkasan harian dari ContextAnalysisService:
- Status keseluruhan: PRODUCTIVE / BUSY / RELAXED / STRESSED
- 2-3 insight utama
- Saran proaktif
- Refresh setiap 30 menit

**ProductivityDashboard**
Dashboard skor harian:
- Skor 0-100 dengan grade (A+/A/B+/B/C/D)
- Breakdown 4 komponen (donut chart)
- Trend 7 hari terakhir (line chart)
- AI feedback teks

**DailyPlanView**
Rencana harian prediktif:
- Timeline hari ini
- Prediksi waktu produktif
- Saran penjadwalan task
- Reminder maintenance rutinitas

---

## Dependencies & NuGet Packages

### Yang Sudah Ada di VIRA
```xml
<PackageReference Include="System.Text.Json" />
<PackageReference Include="Microsoft.Extensions.Http" />
```

### Yang Perlu Ditambahkan (dari PIA)
```xml
<!-- Rate limiting -->
<PackageReference Include="System.Threading.RateLimiting" Version="7.0.0" />

<!-- Caching -->
<PackageReference Include="Microsoft.Extensions.Caching.Memory" Version="7.0.0" />

<!-- Windows STT (kondisional) -->
<PackageReference Include="System.Speech" Version="7.0.0"
  Condition="'$(TargetFramework)' == 'net9.0-windows'" />

<!-- SQLite (jika belum ada) -->
<PackageReference Include="sqlite-net-pcl" Version="1.9.172" />

<!-- Levenshtein (jika belum ada implementasi sendiri) -->
<PackageReference Include="FuzzySharp" Version="2.0.2" />
```

---

## Konfigurasi Lengkap (dari PIA)

Tambahkan ke settings VIRA (`appsettings.json` atau SharedPreferences):

```json
{
  "AI": {
    "Provider": "Gemini",
    "GeminiApiKey": "",
    "GrokApiKey": "",
    "OpenAIApiKey": "",
    "AnalysisInterval": 1800,
    "MinConfidence": 0.7,
    "VoiceCommandEnabled": true,
    "SmartAlertEnabled": true,
    "ProactiveSuggestionsEnabled": true,
    "CacheTTLMinutes": 5
  },
  "VoiceCommand": {
    "ConfidenceThreshold": 0.6,
    "VoiceFeedbackEnabled": true,
    "Language": "id-ID",
    "MaxResults": 1,
    "PartialResultsEnabled": true
  },
  "SmartAlert": {
    "Thresholds": {
      "BatteryCritical": 10,
      "BatteryWarning": 20,
      "MeetingWarningMinutes": 15,
      "InactivityWarningMinutes": 120,
      "WaterReminderHours": 3
    },
    "AutoDismissInfoSeconds": 5,
    "MaxActiveAlerts": 5
  },
  "ContextAnalysis": {
    "IntervalMinutes": 30,
    "BufferSizeHours": 24,
    "DataRetentionDays": 30
  },
  "ProductivityScoring": {
    "Weights": {
      "Productivity": 0.30,
      "Consistency": 0.25,
      "Balance": 0.25,
      "Achievement": 0.20
    }
  },
  "TTS": {
    "Provider": "Android",
    "ElevenLabsApiKey": "",
    "ElevenLabsVoiceId": "21m00Tcm4TlvDq8ikWAM",
    "AndroidPitch": 1.1,
    "AndroidSpeechRate": 0.9,
    "Language": "id-ID"
  }
}
```

---

## Estimasi Biaya

| Environment | Provider | Estimasi |
|-------------|----------|----------|
| Development | Gemini Free Tier | Rp 0/bulan |
| Development | Groq Free Tier | Rp 0/bulan |
| Production ringan | Gemini Flash (pay-per-use) | ~$0-5/bulan |
| Production normal | Gemini Pro | ~$5-15/bulan |
| TTS Premium | ElevenLabs Free | Rp 0 (10k char/bulan) |
| TTS Premium | ElevenLabs Starter | ~$5/bulan (30k char) |

Estimasi penggunaan normal: ~5.000 request/bulan = ~$5 (Gemini Pro)
Dengan response caching 30% hit rate → hemat ~$1.5/bulan

---

## Success Metrics

### Akurasi
| Metrik | Target |
|--------|--------|
| Voice command recognition | > 90% |
| Smart alert precision | > 85% |
| Smart alert recall | > 90% |
| LLM response relevance | > 80% |
| Context analysis accuracy | > 85% |

### Performa
| Metrik | Target |
|--------|--------|
| Voice command latency | < 500ms |
| Alert detection | < 100ms |
| LLM analysis | < 5 detik |
| Chat response | < 3 detik |
| Memory usage | < 200MB |
| App startup time | < 3 detik |

### Usage (target setelah 1 bulan pakai)
| Metrik | Target |
|--------|--------|
| Voice command digunakan | > 50% sesi |
| Chat interactions per hari | > 5 |
| Smart alert false positives | < 3 per hari |
| User satisfaction | > 4.0/5.0 |
| Daily active usage | > 10 menit/hari |

---

## Out of Scope (tidak akan dibangun)

Hal-hal berikut TIDAK termasuk dalam VIRA (adaptasi dari PIA out of scope):

| PIA Out of Scope | VIRA Out of Scope |
|-----------------|-------------------|
| Multi-drone control | Multi-user / family sharing |
| Custom ML model training | Custom AI model training |
| Offline LLM | Offline LLM (tetap cloud-only) |
| Video analysis dengan AI | Video call analysis |
| Autonomous flight planning | Autonomous task execution tanpa konfirmasi |
| Swarm intelligence | Social/group features |
| Computer vision integration | AR/camera AI features |

---

*Dokumen diperbarui: April 2026 — semua fitur PIA sudah tercakup*
