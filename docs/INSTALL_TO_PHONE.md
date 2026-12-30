# 📱 Cara Install VIRA ke HP Android

## ✅ APK Siap Install

**File APK**: `VIRA-Final-Release.apk` (25MB)
**Lokasi**: Di root folder project ini

## 🔧 Perubahan Terbaru

✅ TTS Bahasa Indonesia penuh dengan suara wanita
✅ Tema dinamis (Light/Dark/System)
✅ Footer "Made with ⭐ by Kiro Team" sudah dihapus
✅ Chat persistence (pesan tidak hilang saat buka Settings)

## 📲 Cara 1: Transfer via USB

### Langkah-langkah:

1. **Hubungkan HP ke komputer via USB**
   - Pastikan USB debugging aktif di HP (Settings → Developer Options → USB Debugging)

2. **Copy APK ke HP**
   ```bash
   adb push VIRA-Final-Release.apk /sdcard/Download/
   ```

3. **Install di HP**
   - Buka File Manager di HP
   - Masuk ke folder Download
   - Tap file `VIRA-Final-Release.apk`
   - Tap "Install"
   - Jika muncul "Install from unknown sources", aktifkan
   - Tunggu instalasi selesai
   - Tap "Open" untuk buka aplikasi

## 📲 Cara 2: Transfer via Email/Cloud

### Langkah-langkah:

1. **Upload APK ke Google Drive / Dropbox / Email**
   - File: `VIRA-Final-Release.apk` (25MB)

2. **Download di HP**
   - Buka link download di HP
   - Download file APK

3. **Install di HP**
   - Buka File Manager
   - Masuk ke folder Download
   - Tap file `VIRA-Final-Release.apk`
   - Tap "Install"
   - Aktifkan "Install from unknown sources" jika diminta
   - Tunggu instalasi selesai

## 📲 Cara 3: Transfer via ADB (Langsung Install)

### Langkah-langkah:

1. **Hubungkan HP via USB**

2. **Install langsung via ADB**
   ```bash
   adb install -r VIRA-Final-Release.apk
   ```

3. **Buka aplikasi di HP**
   ```bash
   adb shell am start -n com.vira.assistant/crc64b923e307a6396fec.MainActivity
   ```

## 🎤 Setup TTS Bahasa Indonesia di HP

Setelah install, untuk mengaktifkan suara bahasa Indonesia:

1. **Buka Settings HP** → **System** → **Languages & input**
2. Pilih **Text-to-speech output**
3. Pilih **Google Text-to-speech Engine**
4. Tap **Settings** (icon gear)
5. Tap **Install voice data**
6. Download **Indonesian (Indonesia)** atau **Bahasa Indonesia**
7. Kembali dan set **Language** ke **Indonesian**
8. Pilih **female voice** jika tersedia

## 🔑 Setup API Key

Setelah install dan buka aplikasi:

1. Tap icon **Settings** (⚙️) di kanan atas
2. Scroll ke **API CONFIGURATION**
3. Pilih **API Provider** (Gemini/Groq/OpenAI)
4. Paste **API Key** Anda
5. Tap **Save Configuration**
6. Kembali ke chat dan test!

## 🎨 Ganti Tema

1. Buka **Settings**
2. Scroll ke **PREFERENCES**
3. Di **Theme Appearance**, pilih:
   - ☀️ **Light** - Tema terang
   - 🌙 **Dark** - Tema gelap (default)
   - 🌐 **System** - Ikuti tema sistem

## ✅ Verifikasi Instalasi

Setelah install, cek:
- ✅ Aplikasi terbuka tanpa crash
- ✅ Chat berfungsi (kirim pesan)
- ✅ Suara keluar dalam bahasa Indonesia
- ✅ Tema bisa diganti (Light/Dark)
- ✅ Settings tidak ada teks "Kiro Team"

## 🐛 Troubleshooting

### Aplikasi tidak bisa diinstall
- Aktifkan "Install from unknown sources" di Settings
- Pastikan ada space minimal 50MB di HP

### Suara tidak keluar
- Cek volume HP
- Install TTS bahasa Indonesia (lihat section Setup TTS di atas)
- Restart aplikasi

### API Key tidak tersimpan
- Pastikan koneksi internet aktif
- Coba restart aplikasi
- Masukkan API Key lagi

## 📍 Lokasi File APK

```
/mnt/Data1/Test ai/VIRA-UNO/VIRA-Final-Release.apk
```

Atau di root folder project:
```
VIRA-Final-Release.apk
```

## 🎉 Selesai!

Aplikasi VIRA siap digunakan di HP Anda dengan:
- 🎤 TTS Bahasa Indonesia
- 🎨 Tema dinamis
- 💬 Chat yang persistent
- ⚙️ Settings yang bersih (tanpa branding Kiro)
