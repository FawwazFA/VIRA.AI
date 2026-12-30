#!/bin/bash

# VIRA APK Installation Script
# This script helps you install VIRA APK to your Android device

set -e

APK_FILE="VIRA-v1.0-release.apk"
PACKAGE_NAME="com.vira.assistant"

echo "================================================"
echo "   VIRA APK Installation Script"
echo "================================================"
echo ""

# Check if APK exists
if [ ! -f "$APK_FILE" ]; then
    echo "❌ Error: APK file not found: $APK_FILE"
    echo "Please make sure you're in the correct directory."
    exit 1
fi

echo "✅ APK file found: $APK_FILE"
echo "📦 Size: $(du -h "$APK_FILE" | cut -f1)"
echo ""

# Check if adb is installed
if ! command -v adb &> /dev/null; then
    echo "⚠️  ADB not found. Please install Android SDK Platform Tools."
    echo ""
    echo "Installation options:"
    echo "  Ubuntu/Debian: sudo apt install adb"
    echo "  Fedora: sudo dnf install android-tools"
    echo "  Arch: sudo pacman -S android-tools"
    echo ""
    echo "Or download from: https://developer.android.com/studio/releases/platform-tools"
    exit 1
fi

echo "✅ ADB found: $(which adb)"
echo ""

# Check for connected devices
echo "🔍 Checking for connected Android devices..."
DEVICES=$(adb devices | grep -v "List" | grep "device$" | wc -l)

if [ "$DEVICES" -eq 0 ]; then
    echo "❌ No Android devices found!"
    echo ""
    echo "Please:"
    echo "  1. Connect your Android device via USB"
    echo "  2. Enable USB Debugging in Developer Options"
    echo "  3. Accept the USB debugging prompt on your device"
    echo ""
    echo "Run 'adb devices' to check connection status."
    exit 1
fi

echo "✅ Found $DEVICES Android device(s)"
echo ""
adb devices
echo ""

# Ask user to confirm
read -p "📲 Install VIRA to connected device? (y/n) " -n 1 -r
echo ""

if [[ ! $REPLY =~ ^[Yy]$ ]]; then
    echo "Installation cancelled."
    exit 0
fi

echo ""
echo "🚀 Installing APK..."
echo ""

# Check if app is already installed
if adb shell pm list packages | grep -q "$PACKAGE_NAME"; then
    echo "⚠️  VIRA is already installed. Replacing with new version..."
    adb install -r "$APK_FILE"
else
    echo "📦 Installing VIRA for the first time..."
    adb install "$APK_FILE"
fi

echo ""
echo "================================================"
echo "   ✅ Installation Complete!"
echo "================================================"
echo ""
echo "🎉 VIRA has been installed successfully!"
echo ""
echo "Next steps:"
echo "  1. Open VIRA app on your device"
echo "  2. Complete the onboarding"
echo "  3. (Optional) Configure AI provider in Settings"
echo "  4. Start chatting with VIRA!"
echo ""
echo "To uninstall: adb uninstall $PACKAGE_NAME"
echo "To view logs: adb logcat | grep VIRA"
echo ""
