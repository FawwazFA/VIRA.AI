# 🤖 MASTER BLUEPRINT: VIRA UNIVERSAL HERMES ENGINE & JARVIS ECOSYSTEM

> **Status:** Menunggu Koreksi & Persetujuan Operator  
> **Versi:** 3.0.0-PROPOSAL  
> **Target Infrastruktur:** 1-Core VPS Server, Linux Laptop, Android Mobile, Smartwatch (Wear OS), Raspberry Pi 5, Drone Eagle (UAV) & LoRa Mesh.

---

## 🧭 1. Ringkasan Eksekutif & Visi Sistem

Dokumen ini merupakan cetak biru (*master plan*) arsitektur untuk mentransformasi proyek **VIRA** menjadi **Universal AI Engine (Hermes-Class)** yang berfungsi sebagai **Pusat Komando (JARVIS)** lintas proyek dalam ekosistem Anda.

### 🎯 4 Pilar Utama Ekosistem:
1. **Universal Central Brain (1-Core Server):** Server backend ultra-ringan berbasis .NET 8 / WebSocket yang menjadi pusat orkestrasi AI (Groq Llama 3.3 70B & Gemini 2.0 Flash) dan memori permanen.
2. **EAGLE GCS & SAR Integration (UAV Copilot):** Terhubung ke telemetri MAVLink dan radio darurat LoRa Mesh (433MHz) dari repositori `Multi-code`.
3. **Moonharvest Agri-Vision Copilot:** Menganalisis stream video real-time YOLOv8 dari Raspberry Pi 5 untuk pemantauan pertanian dan deteksi anomali.
4. **VIRA Wear OS (Smartwatch Wrist Controller):** Antarmuka pergelangan tangan taktis *hands-free* dengan *QuickAction Tiles*, kontrol gerakan tangan (*wrist gestures*), dan peringatan haptik darurat.

---

## 🏛️ 2. Topologi Arsitektur Sistem

```mermaid
flowchart TD
    subgraph WEARABLE["⌚ Wearable & Clients"]
        W["Smartwatch (Wear OS / VIRA Wrist)"]
        M["Mobile App (Android VIRA)"]
        D["Desktop HUD (Linux/PC)"]
    end

    subgraph SERVER["🧠 VIRA Universal Server (1-Core VPS / Local Host)"]
        GW["WebSocket / REST Gateway (ASP.NET Core)"]
        AGENT["Hermes Agent Loop (ReAct & Tool Dispatcher)"]
        DB[(SQLite + Vector Memory)]
        ROUTER["Smart Model Router (Groq / Gemini)"]
    end

    subgraph SUBSYSTEMS["🦅 Multi-Code Subsystems"]
        EAGLE["🦅 EAGLE GCS (MAVLink + LoRa Mesh)"]
        MOON["🌾 Moonharvest (YOLOv8 + RPi 5)"]
        PC["💻 PC System Control (Bash/Cmd/Automation)"]
        FUTURE["🚀 Future Products (via VIRA.SDK)"]
    end

    W <-->|"WebSocket"| GW
    M <-->|"WebSocket"| GW
    D <-->|"WebSocket"| GW

    GW <--> AGENT
    AGENT <--> DB
    AGENT <--> ROUTER
    AGENT <--> EAGLE
    AGENT <--> MOON
    AGENT <--> PC
    AGENT <--> FUTURE
```

---

## 📦 3. Rincian Modul & Fitur Utama

### 🧠 MODUL A: VIRA Central Engine (Server Hub 1-Core)
* **Framework:** .NET 8 (C#) WebAPI + SignalR / WebSocket murni.
* **Kebutuhan Resource:** Sangat ringan ($\approx 50-120 \text{ MB RAM}$, $<5\% \text{ CPU}$ 1 core).
* **Smart AI Router:**
  * Pertanyaan cepat, suara, & eksekusi instan $\rightarrow$ **Groq Llama 3.3 70B** (latency $< 0.5\text{s}$).
  * Analisis visi & penalaran multi-step $\rightarrow$ **Gemini 2.0 Flash**.
  * Offline / Tanpa Internet (Lapangan) $\rightarrow$ **Local Rule-Based Fallback Engine**.
* **Hermes Tool Dispatcher:** Sistem otomatis yang menerjemahkan niat (*intent*) menjadi pemanggilan fungsi (*Tool/Function Calling*) ke drone, PC, atau kamera.

---

### 🦅 MODUL B: Integrasi EAGLE GCS (UAV & SAR Copilot)
* **Koneksi MAVLink:** Terhubung ke `mavlink_websocket_proxy.py` untuk membaca telemetri (Baterai %, Altitude, GPS, Status Arm/Disarm, Flight Mode).
* **Koneksi LoRa Mesh:** Terhubung ke `lora_dummy_udp.py` / radio SX1278 433MHz untuk pemantauan 3 Node LoRa darurat SAR.
* **Safety Confirmation Gate:**
  * Perintah kritis (*Takeoff, Disarm, Mission Start*) wajib melalui konfirmasi ganda di layar jam/HP dalam durasi 15 detik sebelum dieksekusi.
* **Automatic RTL Trigger:** Peringatan instan dan rekomendasi Return-to-Home jika baterai drone $< 20\%$ atau sinyal telemetri *stale* $> 15\text{ detik}$.

---

### 🌾 MODUL C: Integrasi Moonharvest (Agri-Vision AI)
* **Stream Ingestion:** Menangkap metadata deteksi dari `moonharvest_detect_stream.py`.
* **Proactive Agri-Alerts:** Memberi tahu operator via suara/jam jika model YOLOv8 mendeteksi penyakit tanaman, tingkat kematangan padi tertentu, atau anomali visual.
* **Companion Status:** Memantau suhu CPU dan performa Raspberry Pi 5 di lapangan.

---

### ⌚ MODUL D: VIRA Wear OS (Smartwatch Wrist Copilot)
* **Desain Antarmuka:** Tampilan melingkar minimalis (454x454 AMOLED) dengan tema Cyberpunk/Tactical.
* **Dynamic QuickAction Tiles:**
  * **Tile 1 (UAV & SAR):** Tombol besar `[ RTL DARURAT ]`, `[ TELEMETRI ]`, `[ SCAN LoRa ]`.
  * **Tile 2 (Voice & Daily):** 1-Tap Mic Record + visualizer gelombang suara, `[ KUNCI PC ]`, `[ CATAT MEMO ]`.
  * **Tile 3 (Moonharvest):** Status kamera & ringkasan deteksi terkini.
* **Sensor & Gesture:**
  * *Wrist Flick (Gerakan Tangan):* Mengaktifkan *Voice Assistant* tanpa menyentuh layar.
  * *Haptic Pulse:* Getaran berirama untuk peringatan darurat (beda getaran untuk notifikasi biasa vs bahaya UAV).
  * *Biometric Mode:* Membaca detak jantung (BPM) untuk beralih otomatis antara *Normal Mode* dan *Tactical Alert Mode*.

---

### 🔌 MODUL E: VIRA Universal SDK (`VIRA.Connect`)
* **Protokol:** JSON-RPC over WebSocket & REST.
* **SDK Multi-Bahasa:** C# (.NET), Python, dan TypeScript.
* **Penggunaan untuk Produk Masa Depan:**
  ```python
  # Contoh: Mengintegrasikan VIRA Brain ke proyek baru dalam 3 baris kode
  from vira_sdk import ViraClient
  vira = ViraClient(host="ws://server-ip:8080", secret="key")
  response = vira.execute("Cek status baterai drone dan kirim laporan ke Telegram")
  ```

---

## 🗓️ 4. Rencana Kerja Bertahap (Phased Roadmap)

```mermaid
gantt
    title Roadmap Pengerjaan VIRA Hermes Ecosystem (3 Minggu)
    dateFormat  YYYY-MM-DD
    section Fase 1: Core Hub
    VIRA.Server (1-Core Hub) & WebSocket     :done, 2026-10-04, 3d
    Hermes Tool Registry & AI Router         :active, 2026-10-07, 2d
    section Fase 2: GCS & Vision
    Eagle GCS Bridge (MAVLink + LoRa)        :2026-10-09, 3d
    Moonharvest Vision Bridge                :2026-10-12, 2d
    section Fase 3: Smartwatch
    Setup Wear OS Virtual Emulator (Linux)   :2026-10-14, 1d
    Wear OS UI, QuickAction Tiles & Voice    :2026-10-15, 4d
    section Fase 4: Testing
    Integrasi End-to-End & Field Testing     :2026-10-19, 4d
```

| Fase | Target Utama | Durasi | Hasil yang Diharapkan |
| :--- | :--- | :---: | :--- |
| **Fase 1** | **Central Server Engine** | 3-5 Hari | Server .NET 8 aktif di VPS/PC, menerima WebSocket dari semua client, routing Groq/Gemini, dan SQLite DB. |
| **Fase 2** | **Eagle & Moonharvest Bridge** | 4-5 Hari | AI VIRA bisa membaca telemetri MAVLink drone, status LoRa 433MHz, dan feed YOLOv8. |
| **Fase 3** | **Wear OS Smartwatch Client** | 4-5 Hari | Aplikasi jam tangan (Emulator & Fisik) dengan tombol QuickAction dan input suara. |
| **Fase 4** | **Universal SDK & Polish** | 3-4 Hari | Library SDK untuk produk masa depan dan uji coba terintegrasi penuh. |

---

## 🛠️ 5. Strategi Perangkat & Uji Coba (Hardware Plan)

1. **Tahap 1 (Tanpa Biaya / Rp 0):**
   - Menjalankan **Wear OS Emulator (KVM Hardware Accelerated)** di laptop Linux Ryzen 5 + RTX 3050 Anda.
   - Simulasi drone memakai `uav_lora_simulator.py` dan MAVLink SITL.
2. **Tahap 2 (Hardware Fisik):**
   - Deploy server ke VPS 1-Core.
   - Sideload APK ke Smartwatch fisik (Rekomendasi: *Samsung Galaxy Watch 4 bekas ~Rp 600-800rb*).
   - Pengujian terhubung ke hardware radio LoRa SX1278 dan Raspberry Pi 5.

---

## 📝 6. Poin Keputusan & Konfirmasi untuk Anda

Mohon tinjau poin-poin berikut sebelum kita mulai mengeksekusi kode:
1. **Bahasa Backend Server:** Apakah Anda setuju backend pusat menggunakan **.NET 8 (C#)** agar berbagi model data langsung dengan `VIRA.Shared` yang sudah ada?
2. **Prioritas Alur:** Apakah kita mulai dari **Fase 1 (VIRA.Server WebSocket Hub + Hermes Tool Registry)** terlebih dahulu?
3. **Simulasi Jam Tangan:** Apakah kita siapkan **Wear OS Emulator di Linux Anda** sebagai target deploy pertama untuk UI Smartwatch?
