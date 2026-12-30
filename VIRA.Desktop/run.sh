#!/bin/bash
# Jalankan VIRA Desktop langsung (tanpa setup interaktif)
# Usage: ./run.sh
# Atau dengan API key: GEMINI_API_KEY=xxx ./run.sh

SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
dotnet run --project "$SCRIPT_DIR/VIRA.Desktop.csproj" -c Release
