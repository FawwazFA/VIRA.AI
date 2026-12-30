#!/bin/bash
# ==============================================================================
#  AUTO INSTALLER VIRA & DRONE ECOSYSTEM KE TABLET VIA USB DEBUGGING
# ==============================================================================
set -e

SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
ROOT_DIR="$(cd "$SCRIPT_DIR/.." && pwd)"
APK_DIR="$ROOT_DIR/publish/distributions/gdrive/1_Android_Mobile"

VIRA_APK="$APK_DIR/VIRA_Assistant_Android.apk"
EAGLE_APK="$APK_DIR/EAGLE_GCS_Android.apk"
MOON_APK="$APK_DIR/MOONHARVEST_GCS_Android.apk"

echo "=========================================================="
echo "  🚀 PENGINSTAL OTOMATIS VIRA & DRONE SUITE KE TABLET"
echo "=========================================================="
echo ""

if ! command -v adb &>/dev/null; then
    echo "❌ Error: ADB tidak ditemukan di sistem."
    exit 1
fi

echo "🔍 Memeriksa status koneksi tablet..."
echo "Pastikan:"
echo " 1. Kabel USB terpasang dari PC ke Tablet."
echo " 2. Mode 'USB Debugging' di Opsi Pengembang (Developer Options) aktif."
echo " 3. Notifikasi USB di tablet diatur ke 'Transfer File' (bukan Hanya Mengisi Daya)."
echo ""

# Loop tunggu sampai perangkat terdeteksi
while true; do
    DEVICE_COUNT=$(adb devices | grep -w "device" | wc -l)
    UNAUTH_COUNT=$(adb devices | grep -w "unauthorized" | wc -l)

    if [ "$DEVICE_COUNT" -ge 1 ]; then
        DEVICE_ID=$(adb devices | grep -w "device" | head -n 1 | awk '{print $1}')
        MODEL=$(adb -s "$DEVICE_ID" shell getprop ro.product.model 2>/dev/null | tr -d '\r\n')
        echo "✅ Tablet Terdeteksi: $MODEL (ID: $DEVICE_ID)"
        break
    elif [ "$UNAUTH_COUNT" -ge 1 ]; then
        echo "⚠️ Perangkat terdeteksi tetapi BELUM DIIZINKAN (Unauthorized)."
        echo "   👉 Silakan lihat layar tablet Anda dan pilih 'Selalu izinkan dari komputer ini' (OK)."
        sleep 2
    else
        echo -ne "⏳ Menunggu tablet dicolokkan ke USB... (Tekan Ctrl+C untuk batal)\r"
        sleep 2
    fi
done

echo ""
echo "=========================================================="
echo "  MEMULAI INSTALASI APLIKASI KE TABLET ($MODEL)"
echo "=========================================================="

# 1. Install VIRA Assistant
if [ -f "$VIRA_APK" ]; then
    echo ""
    echo "[1/3] 📱 Menginstal VIRA Assistant (~27 MB)..."
    adb -s "$DEVICE_ID" install -r -d "$VIRA_APK"
    echo "   🔓 Memberikan izin mikrofon & notifikasi otomatis..."
    adb -s "$DEVICE_ID" shell pm grant com.vira.assistant android.permission.RECORD_AUDIO 2>/dev/null || true
    adb -s "$DEVICE_ID" shell pm grant com.vira.assistant android.permission.POST_NOTIFICATIONS 2>/dev/null || true
    echo "   ✅ VIRA Assistant berhasil diinstal!"
else
    echo "⚠️ File $VIRA_APK tidak ditemukan."
fi

# 2. Install Eagle GCS
if [ -f "$EAGLE_APK" ]; then
    echo ""
    echo "[2/3] 🦅 Menginstal Eagle GCS Drone (~79 MB)..."
    adb -s "$DEVICE_ID" install -r -d "$EAGLE_APK"
    adb -s "$DEVICE_ID" shell pm grant com.pigeonuno.eagle android.permission.ACCESS_FINE_LOCATION 2>/dev/null || true
    echo "   ✅ Eagle GCS berhasil diinstal!"
else
    echo "⚠️ File $EAGLE_APK tidak ditemukan."
fi

# 3. Install Moonharvest GCS
if [ -f "$MOON_APK" ]; then
    echo ""
    echo "[3/3] 🌾 Menginstal Moonharvest GCS Pertanian (~307 MB)..."
    adb -s "$DEVICE_ID" install -r -d "$MOON_APK"
    adb -s "$DEVICE_ID" shell pm grant com.harvestmoon.gcs android.permission.CAMERA 2>/dev/null || true
    echo "   ✅ Moonharvest GCS berhasil diinstal!"
else
    echo "⚠️ File $MOON_APK tidak ditemukan."
fi

echo ""
echo "=========================================================="
echo "  🎉 SEMUA APLIKASI BERHASIL DIINSTAL DI TABLET!"
echo "=========================================================="
echo ""
echo "🚀 Membuka aplikasi VIRA Assistant di tablet sekarang..."
adb -s "$DEVICE_ID" shell monkey -p com.vira.assistant -c android.intent.category.LAUNCHER 1 >/dev/null 2>&1 || true
echo "Selesai! Silakan nikmati VIRA di tablet Anda."
