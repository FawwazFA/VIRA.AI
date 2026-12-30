# VIRA — Dokumen Wajib Baca
> Baca ini sebelum menyentuh kode apapun.
> Dokumen ini menjelaskan: apa itu VIRA, kondisi saat ini, apa yang sudah jalan, dan apa yang perlu dikerjakan.

---

## 1. Apa Itu VIRA?

VIRA (Virtual Intelligent Responsive Assistant) adalah aplikasi asisten pribadi berbasis AI untuk Android. Intinya seperti Google Assistant atau Siri, tapi dengan kontrol penuh — kamu yang tentukan kepribadiannya, fiturnya, dan API-nya.

Cara kerja sederhananya:
```
Kamu bicara/ketik → VIRA proses → VIRA jawab (teks + suara)
```

---

## 2. Proyek Ini Punya Dua Bagian

### Bagian A — UI Prototype (React/TypeScript)
Lokasi: `VIRA-UNO/AI Assistant Mobile UI/`

Ini adalah tampilan visual VIRA yang dibuat dengan React. Fungsinya sebagai **desain referensi** — bukan aplikasi Android yang sesungguhnya. Dijalankan di browser untuk preview tampilan.

Yang ada di sini:
- Halaman chat utama
- Halaman voice mode (orb animasi)
- Halaman settings
- Semua komponen UI (kartu cuaca, berita, jadwal, dll)

### Bagian B — Aplikasi Android Asli (C#/Uno Platform)
Lokasi: `VIRA-UNO/VIRA.Mobile/` dan `VIRA-UNO/VIRA.Shared/`

Ini adalah aplikasi Android yang sesungguhnya — dikompilasi jadi APK dan dijalankan di HP. Dibangun dengan C# menggunakan Uno Platform.

Yang ada di sini:
- Koneksi ke Gemini API (AI engine)
- STT/TTS native Android (suara)
- Penyimpanan riwayat chat (SQLite)
- Semua logika bisnis

---

## 3. Kondisi Saat Ini — Apa yang Sudah Jalan

### Sudah Berfungsi di APK
- Chat dengan Gemini AI (teks masuk, jawaban keluar)
- Suara masuk (STT) via Android SpeechRecognizer
- Suara keluar (TTS) via Android TextToSpeech
- Riwayat percakapan tersimpan di SQLite
- Multi-provider AI: bisa pilih Gemini, Groq, atau OpenAI
- Settings: simpan API key, pilih model, toggle fitur
- Sidebar riwayat chat

### Sudah Ada Tapi Belum Sempurna
- Voice mode (animasi orb sudah ada, tapi masih simulasi di UI React)
- Rule-based processor (pattern matching untuk perintah sederhana)
- ElevenLabs TTS (kode sudah ada, perlu API key)

### Belum Ada Sama Sekali
- Voice command database (40+ perintah terstruktur)
- Analisis konteks harian (cuaca + jadwal + produktivitas)
- Smart alert proaktif (Vira yang inisiatif kasih peringatan)
- Productivity scoring (skor harian)
- Prediksi kebutuhan harian

---

## 4. Arsitektur — Cara Kerja di Balik Layar

```
User bicara/ketik
       ↓
HybridMessageProcessor
  ├── Coba RuleBasedProcessor dulu (cepat, offline)
  │     └── Cocok? → langsung jawab
  └── Tidak cocok? → kirim ke AI
            ↓
     GeminiChatbotService (atau Groq/OpenAI)
            ↓
     Jawaban dikembalikan ke UI
            ↓
     AndroidVoiceService.SpeakAsync() → suara keluar
```

Kunci penting: **dua tahap processing**. Rule-based dulu (< 1ms), baru AI kalau tidak cocok. Ini hemat quota API.

---

## 5. API yang Digunakan

| API | Fungsi | Gratis? | Perlu Login? |
|-----|--------|---------|--------------|
| Google Gemini | AI utama (otak VIRA) | Ya (free tier) | Ya (Google account) |
| Groq | AI backup (lebih cepat) | Ya (free tier) | Ya |
| OpenAI | AI backup alternatif | Tidak (berbayar) | Ya |
| ElevenLabs | TTS premium (suara natural) | Ya (10k char/bulan) | Ya |
| OpenWeatherMap | Data cuaca real | Ya (free tier) | Ya |
| NewsAPI | Berita terkini | Ya (free tier) | Ya |
| Android STT | Suara ke teks | Gratis, bawaan OS | Tidak |
| Android TTS | Teks ke suara | Gratis, bawaan OS | Tidak |

Untuk mulai, yang wajib hanya **Gemini API key** — yang lain opsional.

---

## 6. Konfigurasi Suara VIRA

TTS Android dikonfigurasi agar terdengar seperti suara perempuan Indonesia:

```
Bahasa  : id-ID (Indonesia)
Pitch   : 1.1  (sedikit lebih tinggi dari normal)
Speed   : 0.9  (sedikit lebih lambat, terdengar elegan)
```

Kalau pakai ElevenLabs, suaranya jauh lebih natural. Default voice: **Rachel** (female, calm).

---

## 7. Rencana Pengembangan (dari PIA)

Proyek ini mengadaptasi sistem AI drone bernama PIA. Inti arsitekturnya sama, hanya konteksnya yang diganti dari "kontrol drone" ke "asisten kehidupan sehari-hari".

### 6 Fitur yang Perlu Dibangun

**Fitur 1 — Voice Command Database** (Prioritas Tinggi)
Saat ini VIRA hanya bisa chat. Perlu ditambahkan 40+ perintah suara terstruktur:
- "set alarm jam 7" → buat alarm
- "cuaca hari ini" → ambil data cuaca
- "tambah task beli susu" → simpan ke task list
- "telepon mama" → buka dialer
- "putar musik" → buka music player

**Fitur 2 — Context Analysis** (Prioritas Tinggi)
Setiap 30 menit, VIRA menganalisis konteks user (jadwal, cuaca, produktivitas) dan memberikan saran proaktif. Mirip cara PIA menganalisis sensor drone setiap 30 detik.

**Fitur 3 — Smart Alert** (Prioritas Tinggi)
VIRA yang inisiatif memberi peringatan:
- "Baterai HP 15%, segera charge"
- "Meeting dalam 15 menit"
- "Cuaca hujan sore ini, bawa payung"

**Fitur 4 — Enhanced Chat** (Prioritas Sedang)
Chat yang sudah ada perlu ditingkatkan:
- Vira bisa eksekusi perintah berantai ("set alarm, ingatkan bawa payung, pesan kopi")
- Intent classification lebih pintar
- Konteks real-time diinjeksi ke prompt Gemini

**Fitur 5 — Daily Planning** (Prioritas Rendah)
Prediksi kebutuhan harian berdasarkan pola historis user.

**Fitur 6 — Productivity Scoring** (Prioritas Rendah)
Skor harian 0-100 dengan AI feedback personal.

---

## 8. File-File Penting yang Perlu Kamu Tahu

### File yang Paling Sering Disentuh
```
VIRA.Mobile/Services/AndroidVoiceService.cs
→ Semua logika STT dan TTS ada di sini

VIRA.Mobile/SharedServices/GeminiChatbotService.cs
→ Koneksi ke Gemini API + system prompt VIRA

VIRA.Mobile/SharedServices/HybridMessageProcessor.cs
→ Otak pemrosesan pesan (rule-based + AI)

VIRA.Mobile/SharedServices/PatternRegistry.cs
→ Database perintah rule-based (perlu diperluas)

VIRA.Mobile/ViewModels/MainChatViewModel.cs
→ Logika utama halaman chat

VIRA.Mobile/Activities/VoiceActiveActivity.cs
→ Halaman voice mode di Android (animasi + STT)
```

### File Konfigurasi
```
VIRA.Mobile/AndroidManifest.xml
→ Izin Android (RECORD_AUDIO, INTERNET, dll)

VIRA.Mobile/App.cs
→ Entry point aplikasi, inisialisasi semua service
```

### Dokumen Referensi
```
VIRA-UNO/BACA_INI_DULU.md          ← kamu sedang baca ini
VIRA-UNO/VOICE_ASSISTANT_DOCS.md   ← detail teknis STT/TTS/animasi
VIRA-UNO/VIRA_FROM_PIA_MAPPING.md  ← rencana fitur lengkap dari PIA
VIRA Virtual Intelligent.txt        ← dokumen awal konsep VIRA
```

---

## 9. Cara Mulai Development

### Jalankan UI Prototype (untuk lihat tampilan)
```bash
cd "VIRA-UNO/AI Assistant Mobile UI"
npm install
npm run dev
# Buka browser → localhost:5173
```

### Build APK Android
```bash
cd VIRA-UNO
./build.sh
# atau
dotnet build VIRA.Mobile/VIRA.Mobile.csproj -t:PackageForAndroid
```

### Install ke HP
```bash
adb install VIRA-UNO/publish/com.vira.assistant-Signed.apk
```

### Konfigurasi API Key (wajib sebelum pakai)
1. Buka app → Settings
2. Masukkan Gemini API Key (dapat dari https://aistudio.google.com/apikey)
3. Pilih model: Gemini Flash (paling cepat) atau Gemini Pro
4. Tap "Save Configuration"

---

## 10. Urutan Baca Dokumen

Kalau baru pertama kali masuk proyek ini, baca dalam urutan ini:

1. **Dokumen ini** (BACA_INI_DULU.md) — gambaran besar
2. **VOICE_ASSISTANT_DOCS.md** — kalau mau kerja di fitur suara/animasi
3. **VIRA_FROM_PIA_MAPPING.md** — kalau mau tambah fitur baru
4. **VIRA Virtual Intelligent.txt** — kalau mau tahu sejarah dan konsep awal

---

*Terakhir diperbarui: April 2026*
