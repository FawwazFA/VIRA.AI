# ⌚ PANDUAN LENGKAP VIRA WEARABLE (LILYGO T3 / T-BEAM ESP32 LORA)
**Tactical Wrist Controller & Telemetry Bridge for UAV Pilots & Field Operators**

Dokumen ini menjelaskan integrasi menyeluruh ekosistem **VIRA Assistant & Eagle GCS** ke perangkat wearable pergelangan tangan (LilyGO T3 LoRa32 / T-Beam ESP32). Dengan sistem ini, pilot atau operator drone di lapangan dapat memantau status wahana dan mengeksekusi aksi cepat (Quick Actions) secara langsung dari jam tangan tanpa perlu membuka laptop ground station.

---

## 📑 DAFTAR ISI
1. [Spesifikasi Hardware & Pinout](#1-spesifikasi-hardware--pinout)
2. [Arsitektur & Protokol Biner Kompak 32-Byte](#2-arsitektur--protokol-biner-kompak-32-byte)
3. [Format Layar Carousel OLED 128x64](#3-format-layar-carousel-oled-128x64)
4. [Navigasi Tombol Fisik & Aksi Cepat (Quick Actions)](#4-navigasi-tombol-fisik--aksi-cepat-quick-actions)
5. [Panduan Flashing Firmware](#5-panduan-flashing-firmware)
   - [Opsi A: Arduino IDE](#opsi-a-arduino-ide-1-klik)
   - [Opsi B: VS Code + PlatformIO](#opsi-b-vs-code--platformio)
6. [Pengujian Tanpa Alat Fisik (Terminal Emulator)](#6-pengujian-tanpa-alat-fisik-terminal-emulator)
7. [Integrasi dengan VIRA Mobile Android Tablet](#7-integrasi-dengan-vira-mobile-android-tablet)

---

## 1. SPESIFIKASI HARDWARE & PINOUT

Firmware ini dirancang khusus dan dioptimalkan untuk board ESP32 LoRa berikut:
- **LilyGO T3 LoRa32 OLED V2.1.6** (Rekomendasi utama)
- **LilyGO T-Beam ESP32** (Dengan GPS onboard)
- **Heltec WiFi LoRa 32 V2 / V3**

### Pinout Standar (LilyGO T3 LoRa32 V2.1.6)
| Modul | Pin ESP32 | Keterangan |
|---|---|---|
| **OLED Display** | SDA: GPIO 21, SCL: GPIO 22 | Layar 0.96 inch SSD1306 128x64 I2C |
| **LoRa SX1276 / SX1278** | SCK: 5, MISO: 19, MOSI: 27 | Jalur SPI Bus LoRa |
| **LoRa Control** | SS (NSS): 18, RST: 23, DIO0: 26 | Chip Select, Reset, Interrupt |
| **User Push Button** | GPIO 0 (atau GPIO 38 pada T-Beam) | Tombol navigasi tunggal di bodi |
| **Status LED** | GPIO 25 | Indikator blink TX/RX radio |
| **Battery Voltage** | GPIO 35 (ADC1 Channel 7) | Pembagi tegangan 100k/100k LiPo/18650 |

---

## 2. ARSITEKTUR & PROTOKOL BINER KOMPAK 32-BYTE

Untuk memastikan jangkauan transmisi LoRa sejauh mungkin (5 - 10 km Line-of-Sight) dengan latensi ultra-rendah (<70ms pada Spreading Factor SF7 BW 125kHz), VIRA menggunakan format paket biner kompak presisi tinggi:

### A. Paket Telemetri Drone (32 Byte, Frekuensi 1 - 2 Hz)
```
Offset   Panjang   Tipe Data       Deskripsi
────────────────────────────────────────────────────────────────────────
0..1     2 byte    0xAA 0x55       Header / Magic Bytes
2        1 byte    0x01            MsgType: Telemetry
3        1 byte    uint8 (Flags)   Bit 0: Armed, Bit 1: Link OK, Bits 2..4: GpsFix
4        1 byte    uint8           Flight Mode ID (0=Standby, 2=Stab, 4=Auto, 6=RTL)
5        1 byte    int8            Persentase Baterai (-1 s/d 100%)
6..7     2 byte    uint16 (mV)     Tegangan Baterai (misal: 12600 = 12.60 V)
8..9     2 byte    int16 (dm)      Ketinggian Relatif (decimeter: 155 = 15.5 m)
10..11   2 byte    int16 (dm)      Ketinggian MSL / DPL (decimeter)
12..13   2 byte    uint16 (cm/s)   Groundspeed (1520 = 15.20 m/s = 54.7 km/h)
14..15   2 byte    int16 (cm/s)    Climb Rate / Vertical Speed (+250 = +2.5 m/s)
16..17   2 byte    uint16 (deg)    Heading kompas (0 - 359 derajat)
18..21   4 byte    int32 (1e7)     Latitude koordinat drone (-62087600 = -6.20876°)
22..25   4 byte    int32 (1e7)     Longitude koordinat drone (1068456000 = 106.84560°)
26       1 byte    uint8           Jumlah Satelit GPS terlihat (0 - 32)
27       1 byte    uint8           Sequence counter bergulir (0 - 255)
28       1 byte    uint8           Nomor Waypoint misi aktif
29       1 byte    uint8           Throttle persen motor drone (0 - 100%)
30..31   2 byte    uint16          CRC-16 CCITT Checksum (Poly 0x1021, Init 0xFFFF)
────────────────────────────────────────────────────────────────────────
Total Ukuran Paket: TEPAT 32 BYTE
```

### B. Paket Perintah Cepat dari Jam Tangan (10 Byte)
```
Offset   Panjang   Tipe Data       Deskripsi
────────────────────────────────────────────────────────────────────────
0..1     2 byte    0xAA 0x55       Header / Magic Bytes
2        1 byte    0x02            MsgType: Command
3        1 byte    uint8 (0x01)    Target System ID
4..5     2 byte    uint16          Command ID (1=ARM, 2=DISARM, 3=RTL, 4=TAKEOFF...)
6..7     2 byte    int16           Parameter Perintah (misal: alt 15m untuk TAKEOFF)
8..9     2 byte    uint16          CRC-16 CCITT Checksum
────────────────────────────────────────────────────────────────────────
Total Ukuran Paket: TEPAT 10 BYTE
```

### C. Paket Konfirmasi Balasan (10 Byte ACK)
Ketika perintah diterima oleh `VIRA.Lite`, sistem langsung mengirimkan kembali paket konfirmasi 10-byte dengan `MsgType=0x03` dan `ResultCode=0 (Success)` sehingga layar OLED LilyGO langsung menampilkan `ACK: CMD #X OK`.

---

## 3. FORMAT LAYAR CAROUSEL OLED 128x64

Firmware dilengkapi 5 layar taktis beresolusi tinggi yang dapat digeser:

```
┌──────────────────────────────────────────────────────────────────────┐
│ SCREEN 0: TACTICAL HUD & STATUS                                      │
│ ┌───────┐ 84% 12.4V       LINK OK                                    │
│ │ ARMED │                                                            │
│ └───────┘ [    AUTO    ]                                             │
│ LINK OK  RSSI:-68dBm                                                 │
│ GPS: 3D FIX (14 Sats)                                                │
│ ● ○ ○ ○ ○                                                            │
└──────────────────────────────────────────────────────────────────────┘

┌──────────────────────────────────────────────────────────────────────┐
│ SCREEN 1: FLIGHT DYNAMICS                                            │
│ --- FLIGHT DYNAMICS ---                                              │
│ ALT :  124.5 m (MSL 340m)                                            │
│ SPD :   48.2 km/h                                                    │
│ CLB :   +2.1 m/s                                                     │
│ THR :    58%  WP: #3                                                 │
│ ○ ● ○ ○ ○                                                            │
└──────────────────────────────────────────────────────────────────────┘

┌──────────────────────────────────────────────────────────────────────┐
│ SCREEN 2: NAVIGATION & GPS                                           │
│ --- NAVIGATION & GPS --                                              │
│ HDG: 215 deg (SW)                                                    │
│ FIX: 3D FIX (14Sats)                                                 │
│ LAT:  -6.208761                                                      │
│ LON: 106.845620                                                      │
│ ○ ○ ● ○ ○                                                            │
└──────────────────────────────────────────────────────────────────────┘

┌──────────────────────────────────────────────────────────────────────┐
│ SCREEN 3: QUICK ACTIONS MENU (KONTROL PERGELANGAN TANGAN)            │
│ >> QUICK ACTIONS <<                                                  │
│   1. ARM DRONE                                                       │
│ > 2. RETURN HOME (RTL)   <-- Terpilih                                │
│   3. TAKEOFF (15M)                                                   │
│ [Click]:Next [Hold]:Run                                              │
│ ○ ○ ○ ● ○                                                            │
└──────────────────────────────────────────────────────────────────────┘

┌──────────────────────────────────────────────────────────────────────┐
│ SCREEN 4: WEARABLE SYS & LORA LINK METRICS                           │
│ --- WEARABLE STATS ---                                               │
│ Freq: 915.0MHz SF7                                                   │
│ RX Pkts: 1420  TX: 12                                                │
│ LilyBat: 4.02V                                                       │
│ Up: 12:45 BLE:ON                                                     │
│ ○ ○ ○ ○ ●                                                            │
└──────────────────────────────────────────────────────────────────────┘
```

---

## 4. NAVIGASI TOMBOL FISIK & AKSI CEPAT (QUICK ACTIONS)

Perangkat dapat dikontrol sepenuhnya hanya dengan **1 tombol fisik tunggal** di bodi jam:

1. **Tekan Singkat (Short Click < 1 detik)**:
   - Pada Layar 0, 1, 2, 4: Berpindah ke layar berikutnya dalam Carousel.
   - Pada Layar 3 (Quick Actions): Menggulung (scroll) pilihan menu perintah drone.
2. **Tekan & Tahan (Long Press > 1.2 detik)**:
   - Pada Layar 3 (Quick Actions): **Mengeksekusi perintah yang sedang disorot!** Layar akan menampilkan indikator `[HOLDING TO SEND...]` -> mentransmisikan paket 10-byte LoRa -> menampilkan `ACK: CMD #X OK`.
   - Pada Layar Lain: Mengaktifkan/menonaktifkan **Auto-Cycle Carousel** (layar berganti otomatis setiap 6 detik).

### Daftar Aksi Cepat yang Didukung:
1. `ARM DRONE` (Mengaktifkan motor drone)
2. `DISARM DRONE` (Mematikan motor saat mendarat)
3. `RETURN HOME (RTL)` (Drone otomatis kembali ke titik awal peluncuran)
4. `TAKEOFF (15M)` (Drone lepas landas otomatis ke ketinggian 15 meter)
5. `LAND NOW` (Drone melakukan pendaratan darurat di posisi saat ini)
6. `SET MODE: AUTO` (Melanjutkan rute misi waypoint terprogram)
7. `SET MODE: LOITER` (Drone berhenti di udara dan mempertahankan posisi)
8. `START MISSION` (Memulai penerbangan misi terencana)
9. `PAUSE MISSION` (Menjeda misi dan hovering)
10. `EMERGENCY CUT` (Pemutusan darurat daya motor)

---

## 5. PANDUAN FLASHING FIRMWARE

### Opsi A: Arduino IDE (1-Klik)
1. Buka folder `Arduino_Sketch/`.
2. Buka file `lilygo_t3_wearable.ino` di Arduino IDE 2.x.
3. Buka **Tools -> Board -> ESP32 Arduino -> TTGO LoRa32-OLED V2.1.6** (atau ESP32 Dev Module).
4. Pastikan library berikut terpasang dari Library Manager (**Ctrl+Shift+I**):
   - `Adafruit SSD1306` (oleh Adafruit)
   - `Adafruit GFX Library` (oleh Adafruit)
   - `LoRa` (oleh Sandeep Mistry)
5. Pilih Port COM perangkat USB (misal `/dev/ttyUSB0` atau `COM3`).
6. Tekan tombol **Upload (Ctrl+U)**.

### Opsi B: VS Code + PlatformIO
1. Buka folder `PlatformIO_Project/` di VS Code dengan ekstensi PlatformIO.
2. Pilih environment frekuensi yang sesuai di `platformio.ini`:
   - `lilygo_t3_915mhz` (Default untuk frekuensi 915 MHz di Indonesia)
   - `lilygo_t3_433mhz` (Untuk modul radio 433 MHz)
   - `lilygo_t3_868mhz` (Untuk modul radio 868 MHz)
   - `lilygo_t_beam` (Untuk board LilyGO T-Beam)
3. Klik ikon checklist PlatformIO **Build** atau panah **Upload**.

---

## 6. PENGUJIAN TANPA ALAT FISIK (TERMINAL EMULATOR)

Anda dapat menguji seluruh fungsi Wearable langsung di terminal Linux/Mac/Windows tanpa memerlukan perangkat keras LilyGO fisik tercolok saat ini:

1. Pastikan background service `vira-lite` sedang aktif di PC:
   ```bash
   systemctl --user status vira-lite.service
   ```
2. Jalankan skrip simulator interaktif:
   ```bash
   python3 scripts/wearable_lora_emulator.py
   ```
3. Terminal akan menampilkan replika grafis layar OLED 128x64 dengan data telemetri nyata dari MAVLink.
4. Tekan tombol angka `[1]` untuk uji ARM, `[3]` untuk RTL, `[4]` untuk TAKEOFF, dan periksa balasan ACK instan dari VIRA!

---

## 7. INTEGRASI DENGAN VIRA MOBILE ANDROID TABLET

Aplikasi tablet **VIRA Mobile** telah dilengkapi kartu kontrol khusus:
1. Buka aplikasi **VIRA Mobile** di tablet Android.
2. Buka menu **🦅 EAGLE UAV DASHBOARD**.
3. Di bawah tombol Quick Actions, terdapat panel:
   **⌚ WEARABLE LILYGO T3 / LORA BRIDGE**
4. Anda dapat menekan:
   - **📊 Cek Status Gateway**: Menampilkan statistik paket terkirim, paket diterima, dan status koneksi radio jam tangan.
   - **🎮 Uji Aksi Jam Tangan**: Memilih simulasi perintah wrist controller langsung dari layar tablet untuk memastikan kompatibilitas end-to-end.

---
*VIRA Unified Intelligence Ecosystem — Eagle GCS & Wearable Robotics Division.*
