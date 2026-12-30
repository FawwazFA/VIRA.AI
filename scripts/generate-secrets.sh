#!/usr/bin/env bash
# Membuat rahasia acak untuk server VIRA. Tidak menulis file apa pun — salin hasilnya sendiri.
set -euo pipefail
dev=$(openssl rand -hex 24); own=$(openssl rand -hex 24)
cat <<OUT
# 1) Server (VIRA.Server) — environment variable atau appsettings.Production.json (JANGAN commit):
ViraHub__DeviceSharedSecret=$dev
ViraHub__OwnerToken=$own

# 2) Setiap VIRA.Lite: appsettings.json -> "ViraLite": { "DeviceToken": "$dev" }
# 3) Aplikasi Android: PIN/Owner token yang sama dengan OwnerToken di atas.
OUT
