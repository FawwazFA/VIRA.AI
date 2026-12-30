#!/bin/bash
# ─────────────────────────────────────────────────────────────────────────────
# VIRA Desktop — Setup & Run (Linux)
# ─────────────────────────────────────────────────────────────────────────────
set -e

SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
CONFIG_DIR="$HOME/.vira"
CONFIG_FILE="$CONFIG_DIR/config.env"

echo ""
echo "╔══════════════════════════════════════╗"
echo "║   VIRA Desktop — Linux Setup         ║"
echo "╚══════════════════════════════════════╝"
echo ""

# ── Check dependencies ────────────────────────────────────────────────────────
echo "🔍 Memeriksa dependencies..."

if ! command -v dotnet &>/dev/null; then
    echo "❌ .NET SDK tidak ditemukan. Install dengan:"
    echo "   sudo apt install dotnet-sdk-9.0"
    exit 1
fi
echo "   ✅ .NET $(dotnet --version)"

if ! dpkg -l libasound2-dev &>/dev/null 2>&1 | grep -q "^ii"; then
    echo "   ⚠️  libasound2-dev tidak ada — menginstall..."
    sudo apt-get install -y libasound2-dev
fi
echo "   ✅ ALSA (libasound2-dev)"

# ── Create config if not exists ───────────────────────────────────────────────
mkdir -p "$CONFIG_DIR"

if [ ! -f "$CONFIG_FILE" ]; then
    echo ""
    echo "📝 Membuat file konfigurasi: $CONFIG_FILE"
    echo ""
    
    read -p "   Masukkan Gemini API key (dari aistudio.google.com/apikey): " GEMINI_KEY
    
    echo ""
    echo "   AI Provider untuk chat:"
    echo "   1) gemini  — Gemini 2.0 Flash (pakai Gemini key)"
    echo "   2) groq    — Llama 3.3 70B (lebih cepat, perlu Groq key)"
    read -p "   Pilih [1/2, default=1]: " PROVIDER_CHOICE
    
    AI_PROVIDER="gemini"
    GROQ_KEY=""
    if [ "$PROVIDER_CHOICE" = "2" ]; then
        AI_PROVIDER="groq"
        read -p "   Masukkan Groq API key (dari console.groq.com): " GROQ_KEY
    fi
    
    echo ""
    echo "   Pilih suara VIRA (perempuan):"
    echo "   1) Sulafat     — Warm/hangat (default)"
    echo "   2) Aoede       — Breezy/santai"
    echo "   3) Achernar    — Soft/lembut"
    echo "   4) Zephyr      — Bright/cerah"
    read -p "   Pilih [1-4, default=1]: " VOICE_CHOICE
    
    VOICE="Sulafat"
    case "$VOICE_CHOICE" in
        2) VOICE="Aoede" ;;
        3) VOICE="Achernar" ;;
        4) VOICE="Zephyr" ;;
    esac
    
    cat > "$CONFIG_FILE" << EOF
# VIRA Desktop Configuration
# Edit file ini untuk mengubah pengaturan

GEMINI_API_KEY=$GEMINI_KEY
GROQ_API_KEY=$GROQ_KEY
AI_PROVIDER=$AI_PROVIDER
GEMINI_VOICE=$VOICE
EOF
    
    echo ""
    echo "✅ Konfigurasi disimpan di: $CONFIG_FILE"
else
    echo "✅ Konfigurasi ditemukan: $CONFIG_FILE"
fi

# ── Build ─────────────────────────────────────────────────────────────────────
echo ""
echo "🔨 Building VIRA Desktop..."
cd "$SCRIPT_DIR"

dotnet build -c Release --nologo -v quiet

echo "✅ Build berhasil!"

# ── Run ───────────────────────────────────────────────────────────────────────
echo ""
echo "🚀 Menjalankan VIRA..."
echo "   Tepuk tangan 2x untuk mengaktifkan VIRA"
echo "   Ketik 'test' untuk trigger manual"
echo "   Ketik 'exit' atau Ctrl+C untuk keluar"
echo ""

dotnet run -c Release --no-build
