#!/bin/bash
# ==============================================================================
#  VIRA ECOSYSTEM — COMPLETE MULTI-DEVICE DISTRIBUTION PACKAGER FOR GOOGLE DRIVE
#  Packages VIRA, VIRA Lite, VIRA Server, Eagle GCS, and Moonharvest
#  for Android, Windows, Linux x64, Raspberry Pi ARM64, and Cloud VPS.
# ==============================================================================
set -e

SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
ROOT_DIR="$(cd "$SCRIPT_DIR/.." && pwd)"
DIST_DIR="$ROOT_DIR/publish/distributions"
GDRIVE_DIR="$DIST_DIR/gdrive"

echo "=========================================================="
echo "  Mempersiapkan Master Paket Distribusi Google Drive"
echo "=========================================================="

# 1. Pastikan folder tujuan tersedia
mkdir -p "$GDRIVE_DIR/1_Android_Mobile"
mkdir -p "$GDRIVE_DIR/2_Windows_PC"
mkdir -p "$GDRIVE_DIR/3_Linux_PC_x64"
mkdir -p "$GDRIVE_DIR/4_RaspberryPi_Drone_ARM64"
mkdir -p "$GDRIVE_DIR/5_Server_VPS_Cloud"

# 2. Build VIRA Lite (Linux x64, Win x64, Linux ARM64)
echo "[*] Mengompilasi VIRA Lite..."
dotnet publish "$ROOT_DIR/VIRA.Lite/VIRA.Lite.csproj" -c Release -r linux-x64 --self-contained true -p:PublishSingleFile=true -p:EnableCompressionInSingleFile=true -o "$ROOT_DIR/publish/lite-linux-x64" >/dev/null
dotnet publish "$ROOT_DIR/VIRA.Lite/VIRA.Lite.csproj" -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:EnableCompressionInSingleFile=true -o "$ROOT_DIR/publish/lite-win-x64" >/dev/null
dotnet publish "$ROOT_DIR/VIRA.Lite/VIRA.Lite.csproj" -c Release -r linux-arm64 --self-contained true -p:PublishSingleFile=true -p:EnableCompressionInSingleFile=true -o "$ROOT_DIR/publish/lite-linux-arm64" >/dev/null

# 3. Build VIRA Desktop (Linux x64, Win x64, Linux ARM64)
echo "[*] Mengompilasi VIRA Desktop..."
dotnet publish "$ROOT_DIR/VIRA.Desktop/VIRA.Desktop.csproj" -c Release -r linux-x64 --self-contained true -p:PublishSingleFile=true -p:EnableCompressionInSingleFile=true -o "$ROOT_DIR/publish/vira-desktop/linux-x64" >/dev/null
dotnet publish "$ROOT_DIR/VIRA.Desktop/VIRA.Desktop.csproj" -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:EnableCompressionInSingleFile=true -o "$ROOT_DIR/publish/vira-desktop/win-x64" >/dev/null
dotnet publish "$ROOT_DIR/VIRA.Desktop/VIRA.Desktop.csproj" -c Release -r linux-arm64 --self-contained true -p:PublishSingleFile=true -p:EnableCompressionInSingleFile=true -o "$ROOT_DIR/publish/vira-desktop/linux-arm64" >/dev/null

# 4. Build VIRA Server (Linux x64, Win x64, Linux ARM64)
echo "[*] Mengompilasi VIRA Server..."
dotnet publish "$ROOT_DIR/VIRA.Server/VIRA.Server.csproj" -c Release -r linux-x64 --self-contained true -p:PublishSingleFile=true -o "$ROOT_DIR/publish/server-linux-x64" >/dev/null
dotnet publish "$ROOT_DIR/VIRA.Server/VIRA.Server.csproj" -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -o "$ROOT_DIR/publish/server-win-x64" >/dev/null
dotnet publish "$ROOT_DIR/VIRA.Server/VIRA.Server.csproj" -c Release -r linux-arm64 --self-contained true -p:PublishSingleFile=true -o "$ROOT_DIR/publish/server-linux-arm64" >/dev/null

# 5. Salin APK Android
echo "[*] Memperbarui Paket Android..."
[ -f "$ROOT_DIR/VIRA.Mobile/bin/Release/net8.0-android/publish/com.vira.assistant-Signed.apk" ] && \
  cp -f "$ROOT_DIR/VIRA.Mobile/bin/Release/net8.0-android/publish/com.vira.assistant-Signed.apk" "$GDRIVE_DIR/1_Android_Mobile/VIRA_Assistant_Android.apk"

# 6. Kemas Arsip Distribusi
echo "[*] Mengemas Arsip Distribusi..."
# Windows PC
(cd "$ROOT_DIR/publish/vira-desktop/win-x64" && zip -q -r "$GDRIVE_DIR/2_Windows_PC/VIRA_Desktop_Windows_x64.zip" vira.exe run.bat)
(cd "$ROOT_DIR/publish/lite-win-x64" && zip -q -r "$GDRIVE_DIR/2_Windows_PC/VIRA_Lite_Windows_x64.zip" vira-lite.exe appsettings.json run_vira_lite.bat run_background.vbs)
(cd "$ROOT_DIR/publish/server-win-x64" && zip -q -r "$GDRIVE_DIR/2_Windows_PC/VIRA_Server_Windows_x64.zip" VIRA.Server.exe appsettings.json start_server.bat web.config)

# Linux PC x64
tar -czf "$GDRIVE_DIR/3_Linux_PC_x64/VIRA_Desktop_Linux_x64.tar.gz" -C "$ROOT_DIR/publish/vira-desktop/linux-x64" vira run.sh
tar -czf "$GDRIVE_DIR/3_Linux_PC_x64/VIRA_Lite_Linux_x64.tar.gz" -C "$ROOT_DIR/publish/lite-linux-x64" vira-lite appsettings.json install.sh vira-lite.service

# Raspberry Pi / ARM64
tar -czf "$GDRIVE_DIR/4_RaspberryPi_Drone_ARM64/VIRA_Desktop_Linux_ARM64.tar.gz" -C "$ROOT_DIR/publish/vira-desktop/linux-arm64" vira run.sh
tar -czf "$GDRIVE_DIR/4_RaspberryPi_Drone_ARM64/VIRA_Lite_Linux_ARM64.tar.gz" -C "$ROOT_DIR/publish/lite-linux-arm64" vira-lite appsettings.json install.sh vira-lite.service
tar -czf "$GDRIVE_DIR/4_RaspberryPi_Drone_ARM64/VIRA_Server_Linux_ARM64.tar.gz" -C "$ROOT_DIR/publish/server-linux-arm64" VIRA.Server appsettings.json start.sh stop.sh status.sh uninstall.sh update.sh README_PANDUAN.md

# Server VPS Cloud
ln -f "$GDRIVE_DIR/4_RaspberryPi_Drone_ARM64/VIRA_Server_Linux_ARM64.tar.gz" "$GDRIVE_DIR/5_Server_VPS_Cloud/" 2>/dev/null || true
ln -f "$GDRIVE_DIR/2_Windows_PC/VIRA_Server_Windows_x64.zip" "$GDRIVE_DIR/5_Server_VPS_Cloud/" 2>/dev/null || true

echo ""
echo "=========================================================="
echo "  SELESAI! Folder Siap Diupload ke Google Drive:"
echo "  Path: $GDRIVE_DIR"
echo "=========================================================="
ls -lh "$GDRIVE_DIR"
echo "=========================================================="
