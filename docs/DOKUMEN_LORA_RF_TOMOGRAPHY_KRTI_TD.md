# 🛰️ DOKUMEN SPESIFIKASI TEKNIS & PROPOSAL INOVASI KRTI TD
## Sistem Dual-Fungsi LoRa 433MHz Mesh: Telemetri Komunikasi & Detektor Spasial Tanpa Sensor (Device-Free RF-Tomography) Terintegrasi Ekosistem VIRA, EAGLE GCS, dan Custom FC

---

## 📌 1. RINGKASAN EKSEKUTIF (EXECUTIVE SUMMARY)

* **Nama Sistem:** **VIRA-SENTINEL: Dual-Function LoRa 433MHz Mesh Telemetry & Device-Free RF-Tomography Spatial Sensing System**
* **Kategori Kompetisi:** Kontes Robot Terbang Indonesia (KRTI) – Divisi *Technology Development* (TD).
* **Fokus Riset:** Kemandirian rekayasa avionik, pemrosesan sinyal radio nirkabel (*Radio Frequency Digital Signal Processing*), integrasi multi-agent (*Swarm Intelligence*), dan wahana *Omnidirectional Thrust-Vectoring*.
* **Tujuan Utama:** Mengembangkan ekosistem UAV otonom yang mampu menjalankan fungsi komunikasi telemetri jarak jauh sekaligus berfungsi sebagai **sensor radar spasial tembus pandang (RF-Tomography)** tanpa memerlukan kamera/LiDAR tambahan, serta memecahkan keterbatasan deteksi di medan ekstrem (kabut, malam hari, dedaunan lebat, atau kamuflase visual).

---

## 🔬 2. PRINSIP SAINS & TEORI FISIKA: LORA 433MHz SEBAGAI SENSOR

### 2.1. Karakteristik Propagasi Gelombang Radio 433MHz
Frekuensi ISM 433 MHz memiliki panjang gelombang ($\lambda$):
$$\lambda = \frac{c}{f} = \frac{3 \times 10^8 \text{ m/s}}{433 \times 10^6 \text{ Hz}} \approx 0.692 \text{ meter (69.2 cm)}$$

Karakteristik fisik gelombang $\approx 70\text{ cm}$:
1. **Penetrasi Tinggi:** Mampu menembus partikel asap, kabut pekat, rimbun dedaunan, dan dinding kayu tipis (berbeda dengan laser LiDAR $\approx 905\text{ nm}$ yang langsung terbiaskan oleh asap).
2. **Sensitivitas Terhadap Tubuh Manusia/Logam:** Tubuh manusia tersusun atas $\approx 65-70\%$ air yang memiliki permitivitas dielektrik relatif tinggi ($\varepsilon_r \approx 80$). Saat tubuh melintasi garis perambatan gelombang radio, terjadi penyerapan (*absorption*), hamburan (*scattering*), dan difraksi energi elektromagnetik.

### 2.2. Mekanisme Ekstraksi Data: RSSI & SNR Attenuation
Setiap modul LoRa (SX1278) mengekstraksi dua metrik penting saat membedah paket data masuk:
1. **RSSI (*Received Signal Strength Indicator*):** Besaran logaritmik daya sinyal yang diterima (dalam dBm).
2. **SNR (*Signal-to-Noise Ratio*):** Rasio kekuatan sinyal terhadap derau latar belakang (dB).

Model pelemahan lintasan (*Shadowing Loss Model*):
$$P_{rx}(d) = P_{tx} - PL(d_0) - 10\eta \log_{10}\left(\frac{d}{d_0}\right) - S_{obs} + X_\sigma$$

Di mana:
* $P_{rx}$: Daya sinyal yang diterima (RSSI).
* $S_{obs}$: Pelemahan tambahan akibat adanya rintangan fisik (*obstacle attenuation*) di dalam zona elipsoid Fresnel (*Fresnel Zone*).

### 2.3. Algoritma Radio Tomographic Imaging (RTI)
Ketika jaringan Swarm membentuk $M$ jalur nirkabel (*wireless links*) antar-node yang saling bersilangan, area operasi dibagi menjadi kisi piksel spasial (*grid* $N \times N$).

Hubungan linier antara penurunan vektor RSSI ($\Delta \mathbf{y}$) dan citra redaman rintangan ($\mathbf{x}$):
$$\Delta \mathbf{y} = \mathbf{W}\mathbf{x} + \mathbf{n}$$

* $\Delta \mathbf{y} \in \mathbb{R}^M$: Vektor penurunan RSSI dari setiap link komunikasi.
* $\mathbf{W} \in \mathbb{R}^{M \times P}$: Matriks bobot elips Fresnel (*Weight Matrix*). Elemen $W_{ij}$ merepresentasikan seberapa besar kontribusi piksel $j$ terhadap link radio $i$.
* $\mathbf{x} \in \mathbb{R}^P$: Vektor densitas redaman objek (peta citra spasial yang dicari).
* $\mathbf{n}$: Noise pengukuran.

Untuk merekonstruksi posisi target secara *real-time* di komputasi ringan (Raspberry Pi VIRA Lite), digunakan metode Tikhonov Regularization:
$$\hat{\mathbf{x}} = (\mathbf{W}^T \mathbf{W} + \alpha \mathbf{Q}^T \mathbf{Q})^{-1} \mathbf{W}^T \Delta \mathbf{y}$$

Di mana $\mathbf{Q}$ adalah matriks beda hingga (*difference matrix*) untuk memastikan peta spasial mulus (*smoothness prior*), dan $\alpha$ adalah parameter regulasi.

```
       [ Drone 1 (VIRA) ]
             /   \
            /     \   (Link 1 & 2)
           /  [X]  \   <-- Target menyerap gelombang (RSSI Drop)
          /         \
   [ Node Darat A ]───[ Node Darat B ]
           (Link 3: Sinyal Terputus/Redam)
```

---

## 🏛️ 3. ARSITEKTUR EKOSISTEM SISTEM LENGKAP

Ekosistem terbagi ke dalam 4 lapisan perangkat keras dan perangkat lunak terintegrasi:

```
┌────────────────────────────────────────────────────────────────────────┐
│                   LAPISAN DARAT: EAGLE GCS & VIRA CORE                │
│  - EAGLE GCS Dashboard (Peta Mesh 3D, Heatmap RTI, Kontrol MAVLink)  │
│  - VIRA Universal Engine (LLM Kognitif, Intent Parser, Failsafe)       │
│  - VIRA Wear OS (Smartwatch QuickAction Tile & Haptic Feedback)        │
└──────────────────────────────────┬─────────────────────────────────────┘
                                   │ LoRa Mesh Packets (433MHz)
                                   ▼
┌────────────────────────────────────────────────────────────────────────┐
│               LAPISAN TELEMETRI & JARINGAN: LORA SWARM MESH            │
│  - Modul SX1278 SPI terhubung ke ESP32 Coprocessor / Companion SBC     │
│  - Protokol Routing: Ad-hoc Decentralized Mesh (AODV-Light)           │
│  - Dual-Use: Paket Telemetri MAVLink + Header RSSI Sampling Ping       │
└──────────────────────────────────┬─────────────────────────────────────┘
                                   │ UART / CAN-Bus Inter-Processor
                                   ▼
┌────────────────────────────────────────────────────────────────────────┐
│              LAPISAN KOMPUTASI MISI: COMPANION (VIRA LITE)             │
│  - Hardware: Raspberry Pi Zero 2 W / Orange Pi 3 LTS                  │
│  - Runtime: C# .NET 8 Worker Service (VIRA.Lite)                      │
│  - Service Aktif: HubConnectionService, CommandRouterService,          │
│                   AcousticEngineService, RTICalculatorService          │
└──────────────────────────────────┬─────────────────────────────────────┘
                                   │ Serial MAVLink High-Speed (921600 baud)
                                   ▼
┌────────────────────────────────────────────────────────────────────────┐
│             LAPISAN KENDALI TERBANG: CUSTOM FLIGHT CONTROLLER          │
│  - Hardware: Custom PCB STM32H743VIT6 / ESP32-S3 Dual-Core In-House   │
│  - Sensor: IMU ICM-42688P, Barometer DPS310, I2S Digital Mic (INMP441)│
│  - Algoritma: 6-DoF Decoupled Control Mixer + Acoustic FFT Failsafe    │
│  - Aktuator: 4x Motor AT3125 + 4x Worm-Gear Tilt Servos (Aero-Vector)  │
└────────────────────────────────────────────────────────────────────────┘
```

---

## ⚙️ 4. SPESIFIKASI WAHANA: OMNI-VECTOR 4-MOTOR TILT-ROTOR

Untuk mendukung kestabilan pengukuran gelombang radio, wahana dirancang agar bodi antena selalu datar (0 derajat kemiringan) saat bermanuver mengejar target.

### 4.1. Spesifikasi Mekanik & Propulsi
* **Konfigurasi Rangka:** Quad-Rotor H-Frame dengan *Independent Tilt Pods* pada setiap lengan.
* **Motor Penggerak (4 Unit Utama):** T-Motor / Sunnysky **AT3125** Brushless Motor (High-Torque Outrunner).
* **Motor Cadangan (1 Unit):** 1x AT3125 dialokasikan sebagai modul uji laboratorium (*test bench rig*) dan *spare-part crash*.
* **Baling-Baling:** 10x4.5 atau 11x4.7 Carbon/Reinforced Nylon (Opsional: Toroidal Propeller 3D-Print untuk *Acoustic Stealth*).
* **ESC:** 4x 45A-60A BLHeli_32 dengan DShot600 telemetri arus/voltase aktif.
* **Baterai:** 6S LiPo 4500mAh - 6000mAh 70C.

### 4.2. Mekanisme Reduksi Transmisi Tilt Anti-Gagal (Worm-Gear System)
Kelemahan fatal sistem *tilt* di masa lalu dieliminasi dengan melarang sambungan langsung (*direct drive*) dari servo ke motor.

* **Desain Mekanik:** Poros motor AT3125 bertumpu pada *dual-flange ball bearing* di dalam rumah lengan karbon.
* **Transmisi:** Servo menggerakkan batang ulir baja cacing (**Worm-Gear** rasio 1:20 atau 1:30) yang memutar gir kuningan pada poros motor.
* **Karakteristik Kunci (*Self-Locking*):** Getaran aerodinamis motor AT3125 tidak dapat memutar balik gir servo secara pasif. Torsi servo yang dibutuhkan berkurang 70%, dan tidak ada risiko gigi servo rontok (*anti-strip gear*).

---

## 💻 5. PROTOKOL DATA & ALUR KERJA SISTEM

### 5.1. Struktur Paket LoRa Dual-Use
Paket data dikirim setiap 50 ms (20 Hz) dengan struktur biner terkompresi (24 Byte) untuk meminimalkan *time-on-air*:

| Byte Offset | Panjang | Parameter | Deskripsi |
| :---: | :---: | :--- | :--- |
| `0x00` | 1 Byte | `Node_ID` | Identitas Pengirim (0x01: Drone 1, 0x02: Drone 2, 0x00: GCS) |
| `0x01` | 1 Byte | `Seq_Num` | Nomor urut paket (untuk kalkulasi packet loss) |
| `0x02 - 0x09`| 8 Byte | `GPS_Coord` | Latitude & Longitude (int32 terkompresi, resolusi 1e-7) |
| `0x0A - 0x0B`| 2 Byte | `Altitude` | Ketinggian relatif (int16 dalam satuan cm) |
| `0x0C - 0x0D`| 2 Byte | `Heading_Pitch`| Orientasi wahana (int8 x 2) |
| `0x0E - 0x0F`| 2 Byte | `Battery_V_I`| Tegangan dan Arus per-sel |
| `0x10 - 0x13`| 4 Byte | `Neighbor_RSSI`| Tabel pembacaan kekuatan sinyal link tetangga (dBm) |
| `0x14 - 0x15`| 2 Byte | `System_Flags`| Bitmask status (Bit 0: Target Detected, Bit 1: Motor Degraded) |
| `0x16 - 0x17`| 2 Byte | `CRC16` | Checksum validasi integritas biner |

### 5.2. Alur Eksekusi Perangkat Lunak (VIRA Lite & Custom FC)
1. **Sampling Loop (20 Hz):** VIRA Lite menerima paket LoRa dari node tetangga. Nilai RSSI dan SNR lokal langsung dimasukkan ke dalam *Circular Buffer*.
2. **Anomaly Threshold Check:** Algoritma *Adaptive Moving Average* mendeteksi penurunan RSSI di luar deviasi standar ($\Delta RSSI > 2.5\sigma$).
3. **Peta Heatmap RTI:** VIRA Lite mengeksekusi Tikhonov Inverse Matrix pada grid $10 \times 10$ meter. Koordinat puncak redaman ($X_{target}, Y_{target}$) dihitung.
4. **Target Tracking Command:** VIRA Lite mengirim paket MAVLink `SET_POSITION_TARGET_LOCAL_NED` ke Custom FC.
5. **Decoupled Tilt Actuation:** Custom FC memiringkan ke-4 motor ke depan sebesar $\theta = \arctan(a_x / g)$, sementara bodi wahana tetap bertahan pada kemiringan $\phi = 0^\circ, \theta_{body} = 0^\circ$. Drone melesat membayangi target secara otonom.

---

## 🎬 6. RENCANA SKENARIO DEMO LAPANGAN KRTI TD (OUTDOOR)

* **Tema Demo:** *"The Blind Sentinel: Autonomous Perimeter Interception via Device-Free RF-Tomography & Omni-Vector Airframe"*.
* **Area Demo:** Lapangan terbuka / rumput tinggi ukuran $50 \times 50$ meter.
* **Target Simulasi:** Kru manusia bertindak sebagai penyusup tak bersuara, bergerak melintasi perimeter.

```
[ Helipad / GCS ] ──(Sinyal LoRa)──> [ Ground Node A ]
      │                                     │
      │                                     │ (Garis Radio Link 1)
 (Sinyal LoRa)                              ▼
      │                             [ Area Penetrasi ] <─── Target Berjalan
      ▼                                     ▲
[ Drone Omni-Vector Hover ] ──(Link 2)──────┘
```

### Urutan Babak Demonstrasi (Durasi 10 Menit):

#### Babak 1: The Blindfold Verification (Menit 00:00 - 02:00)
* Operator mendemonstrasikan ke dewan juri bahwa bagian depan drone tidak memiliki kamera atau sensor optik aktif (ditutup stiker/lakban hitam transparan di hadapan juri).
* Operator menekan ubin *[ LAUNCH SENTINEL ]* pada **Smartwatch Wear OS**.
* Drone lepas landas secara vertikal dan mengunci ketinggian di 5 meter secara otonom.

#### Babak 2: Formasi Radio Mesh (Menit 02:00 - 04:00)
* Drone melayang stabil. Layar **EAGLE GCS** memproyeksikan topologi jaringan LoRa Mesh hijau yang saling bertukar data antara Drone, Ground Node A, dan GCS.
* Nilai RSSI baseline stabil di angka $-58\text{ dBm} \pm 2\text{ dBm}$.

#### Babak 3: Deteksi Penetrasi Bisu (Menit 04:00 - 07:00)
* Target (penyusup) melangkah masuk memotong garis antara Ground Node A dan Drone.
* Nilai RSSI link tersebut langsung anjlok ke $-79\text{ dBm}$.
* Layar **EAGLE GCS** menampilkan *Heatmap* Tomografi berwarna merah terang pada titik koordinat perpotongan tersebut secara instan.
* Suara **VIRA AI** terintegrasi mengumumkan: *"Peringatan. Penetrasi radio terdeteksi pada Sektor Alpha. Melakukan manuver pelacakan."*

#### Babak 4: Manuver Omni-Vector Tracking (Menit 07:00 - 09:00)
* Drone melesat mengejar posisi target. 
* **Atraksi Visual Utama:** Badan drone tetap datar sempurna (horizontal), sementara ke-4 motor AT3125 menunduk serentak menggerakkan wahana maju secara agresif membayangi target (*Shadowing*).

#### Babak 5: Acoustic Health Failsafe & Pendaratan (Menit 09:00 - 10:00)
* Sensor mikrofon internal pada Custom FC membaca spektrum harmonik motor.
* Operator menekan tombol *[ MISSION ACCOMPLISHED ]* di Smartwatch. Drone kembali ke posisi helipad (*Return to Launch*) dan mendarat mulus secara vertikal.

---

## 💰 7. RANCANGAN ANGGARAN BIAYA (RAB) – MAKSIMAL RP 25 JUTA

Alokasi dana dioptimalkan dengan memanfaatkan 5 unit motor AT3125 yang sudah dimiliki tim, mengalokasikan porsi terbesar untuk fabrikasi presisi, avionik mandiri, dan dana cadangan uji coba:

| Kategori | Rincian Item Komponen | Volume | Estimasi Biaya (Rp) |
| :--- | :--- | :---: | :---: |
| **Avionik FC Mandiri** | Fabrikasi Custom PCB 4-Layer (JLCPCB), IC STM32H7/ESP32-S3, IMU ICM-42688P, Barometer DPS310, Komponen Pasif SMD | 5 Set | 1.800.000 |
| **Companion & Sensor** | Raspberry Pi Zero 2 W / Orange Pi, 4x Modul LoRa SX1278 SPI, Antena 433MHz High-Gain, Mikrofon MEMS INMP441 | 1 Paket | 1.400.000 |
| **Mekanik Worm-Gear Tilt**| 4x Set Transmisi Roda Gigi Cacing (Worm-Gear Rasio 1:20), Metal Bearing, Servo Torsi Tinggi Coreless (Savox/JX) | 4 Set | 2.200.000 |
| **Sistem Propulsi** | *4x Motor AT3125 (Sudah Tersedia)*, 4x ESC 50A BLHeli_32 DShot, Baling-Baling 11 Inch Carbon, Baut & Wiring | 1 Paket | 2.500.000 |
| **Airframe & Shell** | Tabung Carbon Fiber 3K 16mm/20mm, CNC Carbon Plate, Material Cangkang Siluman (Vacuum-Forming ABS / Carbon) | 1 Unit | 3.200.000 |
| **Baterai & Daya** | 2x Baterai LiPo 6S 5000mAh 70C, Smart Balance Charger 150W | 1 Paket | 3.800.000 |
| **Perangkat Stasiun Darat** | Ground LoRa Receiver USB, Wear OS Smartwatch (Bekas berkualitas untuk demo lapangan) | 1 Paket | 1.600.000 |
| **DANA CADANGAN (FAILSAFE)**| **Spare Parts Motor AT3125 (1 Unit Tersedia), Cadangan Baling-baling, Komponen Pengganti Crash Test, Revisi PCB v2.0** | **Margin** | **8.500.000** |
| **TOTAL KESELURUHAN** | *(Seluruh Kebutuhan Riset, Fabrikasi, & Safety Margin)* | | **Rp 25.000.000** |

---

## 📅 8. ROADMAP PENGERJAAN 6 BULAN (TIM MAHASISWA)

```mermaid
gantt
    title Jadwal Kerja 6 Bulan VIRA-SENTINEL KRTI TD
    dateFormat  YYYY-MM-DD
    section Bulan 1: Desain & Simulasi
    Skematik PCB Custom FC & Pengadaan Sensor      :2026-11-01, 30d
    CAD Desain Rangka H-Frame & Worm-Gear Tilt     :2026-11-01, 30d
    Simulasi Algoritma RTI LoRa di Python/Matlab   :2026-11-15, 25d
    section Bulan 2: Fabrikasi
    Cetak PCB FC v1.0 & Soldering SMD              :2026-12-01, 20d
    Pemesinan CNC Carbon & Perakitan Roda Gigi     :2026-12-10, 25d
    section Bulan 3: Firmware & Software
    Coding Firmware PID & Mixer Decoupled Tilt     :2027-01-01, 30d
    Integrasi VIRA.Lite (C# Worker & Packet Parser):2027-01-15, 25d
    section Bulan 4: Integrasi Meja (Bench Test)
    Uji Meja Resonansi Motor & Kalibrasi RSSI      :2027-02-01, 20d
    Uji Komunikasi EAGLE GCS via LoRa Mesh UDP     :2027-02-15, 20d
    section Bulan 5: Uji Terbang Lapangan
    Uji Terbang Hovering & Tuning PID Lapangan     :2027-03-01, 25d
    Uji Deteksi Halangan LoRa Lapangan (Trial-Error):2027-03-15, 25d
    section Bulan 6: Finalisasi & HKI
    Penyempurnaan Tampilan UI EAGLE GCS & Wear OS  :2027-04-01, 15d
    Pendaftaran Paten Sederhana / Hak Cipta & Video:2027-04-10, 20d
```

---

## 🏆 9. NILAI UNGGUL PENJURIAN KRTI TD (SCORING RUBRIC IMPACT)

1. **Orisinalitas Riset (Skor Maksimal):** Belum ada kontestan di Indonesia yang mengeksploitasi redaman propagasi sinyal telemetri LoRa untuk pemetaan spasial tanpa sensor kamera/LiDAR (*Device-Free Passive Sensing*).
2. **Kemandirian Sistem Avionik:** Membuktikan integrasi menyeluruh buatan sendiri dari tingkat silikon (*Custom PCB FC*), pemrosesan tepi (*C# .NET VIRA Lite*), stasiun kendali darat (*EAGLE GCS*), hingga *Wearable UI*.
3. **Penyelesaian Trauma Desain:** Menaklukkan kerumitan sistem kendali *Thrust-Vectoring* melalui solusi transmisi mekanik roda gigi cacing (*Worm-Gear*), yang menghasilkan manuver terbang decoupled tanpa memiringkan badan wahana.
