# VIRA Voice Assistant — Dokumentasi Lengkap

> Dokumen ini menjelaskan seluruh fitur, alur kerja, konfigurasi, dan animasi dari sistem Voice Assistant VIRA.
> Mencakup dua layer: **UI Layer** (React/TypeScript) dan **Native Layer** (C#/Android).

---

## Daftar Isi

1. [Arsitektur Sistem Voice](#1-arsitektur-sistem-voice)
2. [Speech-to-Text (STT)](#2-speech-to-text-stt)
3. [Text-to-Speech (TTS)](#3-text-to-speech-tts)
4. [ElevenLabs TTS (Premium)](#4-elevenlabs-tts-premium)
5. [Alur Kerja Voice Mode](#5-alur-kerja-voice-mode)
6. [Animasi & Visual](#6-animasi--visual)
7. [Izin & Permission](#7-izin--permission)
8. [Pengaturan di Settings](#8-pengaturan-di-settings)
9. [Source Files Referensi](#9-source-files-referensi)

---

## 1. Arsitektur Sistem Voice

VIRA menggunakan dua engine suara yang bisa dipilih:

```
User Input (Suara)
       │
       ▼
┌─────────────────────────────────┐
│   Android SpeechRecognizer      │  ← STT (gratis, native OS)
│   RecognizerIntent / API        │
└─────────────────────────────────┘
       │ teks hasil transkripsi
       ▼
┌─────────────────────────────────┐
│   Gemini API / Groq / OpenAI    │  ← AI Engine (proses jawaban)
└─────────────────────────────────┘
       │ teks jawaban
       ▼
┌──────────────────┬──────────────────┐
│  Android TTS     │  ElevenLabs TTS  │  ← Pilih salah satu
│  (native, gratis)│  (cloud, premium)│
└──────────────────┴──────────────────┘
       │ audio output
       ▼
    Speaker / Earphone
```

---

## 2. Speech-to-Text (STT)

### Engine yang Digunakan
- **Android Native SpeechRecognizer** — bawaan OS Android, tidak memerlukan API key, bisa bekerja offline (tergantung perangkat).

### File Sumber
- `VIRA-UNO/VIRA.Mobile/Services/AndroidVoiceService.cs`
- `VIRA-UNO/VIRA.Mobile/Activities/VoiceActiveActivity.cs`
- `VIRA-UNO/VIRA.Mobile/SharedServices/IVoiceService.cs`

### Interface
```csharp
// IVoiceService.cs
public interface IVoiceService
{
    Task<string> RecognizeSpeechAsync();
    Task SpeakAsync(string text);
    Task PlayAudioAsync(byte[] audioData);
    void StopAudio();
    bool IsAvailable { get; }
}
```

### Konfigurasi STT (AndroidVoiceService.cs)
```csharp
var intent = new Intent(RecognizerIntent.ActionRecognizeSpeech);
intent.PutExtra(RecognizerIntent.ExtraLanguageModel, RecognizerIntent.LanguageModelFreeForm);
intent.PutExtra(RecognizerIntent.ExtraLanguage, "id-ID");       // Bahasa Indonesia
intent.PutExtra(RecognizerIntent.ExtraPrompt, "Katakan sesuatu...");
intent.PutExtra(RecognizerIntent.ExtraMaxResults, 1);           // Ambil 1 hasil terbaik
```

### Mode Recognizer (VoiceActiveActivity.cs)
VoiceActiveActivity menggunakan `SpeechRecognizer` langsung (tanpa dialog popup):
```csharp
_speechRecognizer = SpeechRecognizer.CreateSpeechRecognizer(this);
_recognizerIntent.PutExtra(RecognizerIntent.ExtraPartialResults, true); // Live transcription
```

### State Machine STT
| State | Keterangan |
|-------|-----------|
| `LISTENING` | Mikrofon aktif, menunggu ucapan |
| `Processing...` | Ucapan selesai, sedang diproses |
| `DONE` | Transkripsi berhasil, siap dikirim |
| `FAILED` | Gagal mengenali, tampilkan tombol Try Again |

### Callback Events
```csharp
OnReadyForSpeech()    // Mikrofon siap → "Speak now..."
OnBeginningOfSpeech() // Suara terdeteksi → "Listening..."
OnPartialResults()    // Live update teks saat berbicara
OnEndOfSpeech()       // Ucapan berhenti → "Processing..."
OnResults()           // Hasil final → pindah ke state DONE
OnError()             // Error → tampilkan pesan + tombol Try Again
OnRmsChanged()        // Update waveform visual berdasarkan level audio
```

---

## 3. Text-to-Speech (TTS)

### Engine yang Digunakan
- **Android Native TextToSpeech** — bawaan OS Android, gratis, tidak perlu internet.

### File Sumber
- `VIRA-UNO/VIRA.Mobile/Services/AndroidVoiceService.cs`

### Konfigurasi Suara
```csharp
// Set bahasa Indonesia
var locale = new Java.Util.Locale("id", "ID");
_textToSpeech.SetLanguage(locale);

// Pitch 1.1f = sedikit lebih tinggi → kesan suara perempuan
_textToSpeech.SetPitch(1.1f);

// SpeechRate 0.9f = sedikit lebih lambat → terdengar elegan & jelas
_textToSpeech.SetSpeechRate(0.9f);
```

### Penjelasan Parameter
| Parameter | Nilai | Efek |
|-----------|-------|------|
| `Locale` | `id-ID` | Bahasa Indonesia |
| `Pitch` | `1.1f` | Nada lebih tinggi, kesan suara perempuan |
| `SpeechRate` | `0.9f` | Kecepatan 90% dari normal, lebih elegan |

### Text Cleaning Sebelum Diucapkan
```csharp
private string CleanTextForSpeech(string text)
{
    // Hapus markdown bold **teks**
    text = Regex.Replace(text, @"\*\*(.*?)\*\*", "$1");
    // Hapus markdown italic *teks*
    text = Regex.Replace(text, @"\*(.*?)\*", "$1");
    return text;
}
```

### Playback Audio (untuk ElevenLabs)
```csharp
// Simpan ke file temp → putar via MediaPlayer
var tempPath = Path.Combine(CacheDir, $"vira_tts_{Guid.NewGuid()}.mp3");
await File.WriteAllBytesAsync(tempPath, audioData);

_mediaPlayer = new MediaPlayer();
_mediaPlayer.SetDataSource(tempPath);
_mediaPlayer.Prepare();
_mediaPlayer.Start();
// File temp dihapus otomatis setelah selesai
```

---

## 4. ElevenLabs TTS (Premium)

### Kapan Digunakan
Jika user memasukkan ElevenLabs API Key di Settings, VIRA akan menggunakan ElevenLabs sebagai engine TTS menggantikan Android native TTS. Kualitas suara jauh lebih natural dan realistis.

### File Sumber
- `VIRA-UNO/VIRA.Mobile/SharedServices/ElevenLabsTTSService.cs`
- `VIRA-UNO/VIRA.Shared/Services/ElevenLabsTTSService.cs`
- `VIRA-UNO/VIRA.Mobile/SharedServices/ITTSService.cs`

### Interface
```csharp
public interface ITTSService
{
    void SetApiKey(string apiKey);
    void SetVoiceId(string voiceId);
    Task<byte[]> SynthesizeSpeechAsync(string text);
    Task<bool> TestConnectionAsync();
}
```

### Konfigurasi API
```csharp
// Endpoint
POST https://api.elevenlabs.io/v1/text-to-speech/{voiceId}

// Header
xi-api-key: {API_KEY}
Accept: audio/mpeg

// Default Voice
Voice ID : 21m00Tcm4TlvDq8ikWAM  // Rachel — Female, calm, natural (Free Tier)
```

### Voice Settings
```csharp
voice_settings = new {
    stability = 0.5,           // Konsistensi suara (0-1)
    similarity_boost = 0.75,   // Kemiripan dengan suara asli (0-1)
    style = 0.0,               // Ekspresi gaya (0-1)
    use_speaker_boost = true   // Kejernihan suara lebih tinggi
}
```

### Model yang Digunakan
```
eleven_multilingual_v2
```
Model ini mendukung bahasa Indonesia dan banyak bahasa lain.

### Batas Free Tier
- 10.000 karakter per bulan
- Jika melebihi → error `429 Too Many Requests`

### Error Handling
| HTTP Status | Pesan ke User |
|-------------|--------------|
| `401 Unauthorized` | API Key tidak valid, cek di Settings |
| `429 Too Many Requests` | Quota habis, tunggu atau upgrade plan |
| Lainnya | Pesan error generik |

### Cara Ganti Voice ID
Di `ElevenLabsTTSService.cs` (Mobile layer), voice ID bisa diubah via:
```csharp
public void SetVoiceId(string voiceId)
{
    if (!string.IsNullOrEmpty(voiceId))
        _voiceId = voiceId;
}
```

Beberapa Voice ID ElevenLabs yang bisa digunakan:
| Voice ID | Nama | Karakter |
|----------|------|---------|
| `21m00Tcm4TlvDq8ikWAM` | Rachel | Female, calm (default) |
| `AZnzlk1XvdvUeBnXmlld` | Domi | Female, strong |
| `EXAVITQu4vr4xnSDxMaL` | Bella | Female, soft |
| `ErXwobaYiN019PkySvjV` | Antoni | Male, well-rounded |

---

## 5. Alur Kerja Voice Mode

### Trigger dari MainChat
```
User tap tombol Mic di MainChat
    │
    ├─ Belum ada izin mikrofon?
    │       └─ Tampilkan PermissionRationaleDialog
    │               └─ User klik "Allow" → navigate ke /voice
    │
    └─ Sudah ada izin → navigate ke /voice (VoiceActive)
```

### Alur di VoiceActive (React UI)
```
VoiceActive mount
    │
    ▼
state: 'listening'
    │ SpeechRecognizer aktif
    │ Orb pulse cyan, waveform bergerak
    │
    ▼ (ucapan selesai)
state: 'processing'
    │ Logo "V" berkedip, warna purple
    │
    ▼ (~2.2 detik)
state: 'done'
    │ Orb stabil, warna hijau
    │ Tampil tombol "Send to Vira"
    │
    ▼ User tap "Send to Vira"
navigate('/') dengan state { voiceQuery: "teks transkripsi" }
    │
    ▼
MainChat.useEffect mendeteksi voiceQuery
    └─ sendMessage(voiceQuery) → proses ke AI
```

### Alur di VoiceActiveActivity (Android Native C#)
```
Activity onCreate
    │
    ├─ BuildUI() → buat layout programatik
    ├─ StartAnimations() → orb pulse + ring pulse + waveform
    └─ StartVoiceRecognition()
            │
            ▼
    SpeechRecognizer.StartListening()
            │
            ├─ OnPartialResults → update teks live
            ├─ OnResults → OnRecognitionComplete(text)
            │       └─ Tampil tombol Send + Try Again
            │           Orb berubah hijau + scale animation
            └─ OnError → OnRecognitionFailed()
                    └─ Orb berubah merah + shake animation
                        Tampil tombol Try Again
```

---

## 6. Animasi & Visual

### A. ViraOrb (React — VoiceActive.tsx)

Orb utama berbentuk lingkaran dengan gradient dan glow effect.

```tsx
// State → animasi berbeda
isActive (listening/processing):
  - Outer glow: scale [1, 1.15, 1], opacity [0.25, 0.4, 0.25], durasi 2.5s
  - Ring 1: scale [1, 1.08, 1], durasi 3s
  - Ring 2: scale [1, 1.12, 1], durasi 4s, delay 0.5s
  - Main orb: scale [1, 1.04, 1], durasi 2s
  - Inner orb: rotate 360° terus-menerus (20s/putaran)

processing:
  - Logo "V": opacity [1, 0.4, 1], durasi 1.2s (berkedip)

done:
  - Semua animasi berhenti, stabil
```

### B. VoiceRecordingIndicator (React — VoiceRecordingIndicator.tsx)

Waveform bar animasi saat merekam.

```tsx
// Props yang bisa dikonfigurasi
barCount  = 28        // jumlah bar
height    = 36        // tinggi maksimal bar (px)
minHeight = 4         // tinggi minimal bar (px)
colorFrom = '#25d1f4' // warna bawah (cyan)
colorTo   = '#a855f7' // warna atas (purple)

// Animasi per bar (Framer Motion)
isActive = true:
  height: [minHeight, randomHeight, minHeight]
  opacity: [0.5, 1, 0.5]
  duration: 0.5–1.1s (random per bar)
  delay: 0–0.6s (random per bar)
  ease: 'easeInOut'
  repeat: Infinity

isActive = false:
  height: minHeight
  opacity: 0.2
```

### C. WaveformVisualizer (React — VoiceChat.tsx)

40 bar dengan distribusi bell curve (bar tengah lebih tinggi).

```tsx
bars = 40
update interval = 50ms

// Bell curve formula
bellCurve = 1 - Math.pow(dist / maxDist, 2)

// Tinggi bar
listening  → baseHeight 25, warna merah
speaking   → baseHeight 40, warna purple
idle       → height 4*bellCurve+2, warna abu-abu

// Animasi (Framer Motion spring)
type: "spring", stiffness: 300, damping: 20
```

### D. Animasi Android Native (VoiceActiveActivity.cs)

Menggunakan Android `ViewPropertyAnimator`:

```csharp
// Orb pulse (1.6s cycle)
orbText.Animate()
    .ScaleX(1.1f).ScaleY(1.1f)
    .SetDuration(800)
    // → kembali ke 1.0f dalam 800ms

// Ring pulse (2.4s cycle)
outerRing1.Animate()
    .ScaleX(1.15f).ScaleY(1.15f).Alpha(0.1f)
    .SetDuration(1200)

// Waveform text (150ms per frame)
waveforms = ["▁ ▂ ▃ ▄ ▅ ▆ ▇ █ ▇ ▆ ▅ ▄ ▃ ▂ ▁", ...]
// Berputar melalui 8 frame animasi

// RMS-based waveform (real audio level)
OnRmsChanged(float rmsdB) → update bar visual sesuai level mikrofon

// Completion animation (state DONE)
orbText.Animate().ScaleX(1.2f).ScaleY(1.2f).SetDuration(300)
// Orb berubah warna → hijau (#10B981)

// Error animation (state FAILED)
orbText.Animate().TranslationX(-20f) → +20f → 0f  // Shake
// Orb berubah warna → merah (#EF4444)
```

### E. Status Indicator Colors

| State | Warna | Hex |
|-------|-------|-----|
| idle | Abu-abu | `#94a3b8` |
| listening | Cyan | `#25d1f4` |
| processing | Purple | `#a855f7` |
| done | Hijau | `#22c55e` |
| failed | Merah | `#EF4444` |

---

## 7. Izin & Permission

### AndroidManifest.xml
```xml
<uses-permission android:name="android.permission.RECORD_AUDIO" />
<uses-permission android:name="android.permission.INTERNET" />
```

### PermissionRationaleDialog (React)
Dialog yang muncul sebelum meminta izin mikrofon ke user.

File: `VIRA-UNO/AI Assistant Mobile UI/src/app/components/ui/PermissionRationaleDialog.tsx`

```tsx
// Mendukung 3 tipe permission
permissionType: 'microphone' | 'camera' | 'location'

// Alur di MainChat
handleVoiceClick():
  if (hasMicPermission) → navigate('/voice')
  else → setShowMicPermission(true) → tampilkan dialog

handleGrantPermission():
  setHasMicPermission(true)
  navigate('/voice')
```

---

## 8. Pengaturan di Settings

File: `VIRA-UNO/AI Assistant Mobile UI/src/app/pages/Settings.tsx`

### Toggle yang Berhubungan dengan Voice
| Setting | Default | Fungsi |
|---------|---------|--------|
| Voice Output | ON | Aktifkan TTS saat Vira menjawab |
| Haptics | ON | Getaran saat interaksi voice |

### Konfigurasi API
| Field | Keterangan |
|-------|-----------|
| Gemini API Key | Key untuk AI engine utama |
| AI Model | Pilih: Gemini Flash / Pro / Ultra |

### AI Behaviour
| Setting | Default | Fungsi |
|---------|---------|--------|
| Memory Mode | ON | Ingat konteks antar sesi |
| Privacy Mode | OFF | Jangan simpan riwayat percakapan |
| Language | English | Bahasa respons Vira |
| Response Style | Balanced | Gaya jawaban: Concise/Balanced/Detailed/Creative |

---

## 9. Source Files Referensi

### UI Layer (React/TypeScript)
| File | Fungsi |
|------|--------|
| `src/app/pages/VoiceActive.tsx` | Halaman utama voice mode, orb animasi, state machine |
| `src/app/components/VoiceChat.tsx` | Komponen voice chat alternatif dengan waveform 40-bar |
| `src/app/components/ui/VoiceRecordingIndicator.tsx` | Komponen waveform bar animasi |
| `src/app/components/ui/PermissionRationaleDialog.tsx` | Dialog izin mikrofon |
| `src/app/pages/MainChat.tsx` | Trigger voice, handle voiceQuery dari VoiceActive |
| `src/app/pages/Settings.tsx` | Pengaturan voice output, API key, model |
| `src/app/routes.ts` | Routing `/voice` → VoiceActive |

### Native Android Layer (C#)
| File | Fungsi |
|------|--------|
| `VIRA.Mobile/Services/AndroidVoiceService.cs` | Implementasi STT + TTS native Android |
| `VIRA.Mobile/Activities/VoiceActiveActivity.cs` | Activity Android untuk voice mode + animasi native |
| `VIRA.Mobile/SharedServices/ElevenLabsTTSService.cs` | TTS premium via ElevenLabs API |
| `VIRA.Mobile/SharedServices/ITTSService.cs` | Interface untuk TTS service |
| `VIRA.Mobile/SharedServices/IVoiceService.cs` | Interface untuk Voice service |
| `VIRA.Shared/Services/ElevenLabsTTSService.cs` | Shared version ElevenLabs TTS |
| `VIRA.Shared/Services/AnimationService.cs` | Service animasi shared |
| `VIRA.Shared/Models/VoiceRecognitionState.cs` | Model state voice recognition |
| `VIRA.Mobile/AndroidManifest.xml` | Izin RECORD_AUDIO dan INTERNET |

### Shared Models
| File | Fungsi |
|------|--------|
| `VIRA.Shared/Models/VoiceRecognitionState.cs` | Enum/model state voice |
| `VIRA.Shared/Behaviors/PulseBehavior.cs` | Behavior animasi pulse untuk XAML |
| `VIRA.Shared/Behaviors/FadeInBehavior.cs` | Behavior animasi fade |
| `VIRA.Shared/Views/VoiceModeView.xaml` | View XAML untuk voice mode |
| `VIRA.Shared/Views/WaveformVisualizer.xaml` | View XAML waveform |

---

*Dokumen ini dibuat berdasarkan source code aktual proyek VIRA per April 2026.*
