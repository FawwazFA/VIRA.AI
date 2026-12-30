# 🌐 Catatan Deployment: VIRA Server 24/7 Docker Container

Dokumen ini mencatat konfigurasi resmi operasional **VIRA Server (Central AI Hub & Telemetry Relay)** yang berjalan secara kontinyu (24/7) di dalam Docker Container pada Dedicated Server.

---

## 🖥️ 1. Spesifikasi Server Target
* **Hardware:** Dedicated Server (Dual Xeon E5)
* **IP Publik Utama:** `103.142.21.178`
* **OS:** Linux x86_64
* **Akses:** SSH (`root@103.142.21.178`)
* **Metode Isolasi:** 100% Docker Containerized (Stealth & Zero Host Footprint)

---

## ⚙️ 2. Konfigurasi Operasional 24/7 (High-Availability)
Container dikonfigurasi untuk keandalan maksimal tanpa intervensi manual:
* **Restart Policy:** `restart: always`  
  * Jika server mati lampu/reboot, Docker otomatis menyalakan VIRA Server seketika OS hidup kembali.
  * Jika service mengalami crash, Docker otomatis melakukan auto-heal dan restart dalam hitungan detik.
* **Log Rotation (Pencegah Disk Penuh):**
  * Driver: `json-file`
  * Max Log Size: `10m`
  * Max Files: `3` (Maksimal akumulasi log hanya 30 MB, aman dijalankan bertahun-tahun).
* **Port Binding:** `103.142.21.178:5153:5153` (Terisolasi di port 5153, tidak menyentuh port 80/443/22/3306).

---

## 📡 3. Endpoint & Layanan yang Aktif
| Komponen | Protokol / URL | Keterangan |
| :--- | :--- | :--- |
| **VIRA Lite Hub** | `ws://103.142.21.178:5153/vira-lite` | Koneksi realtime agen VIRA Lite (screen, shell, remote control) |
| **Drone Telemetry Hub** | `ws://103.142.21.178:5153/drone-hub` | Streaming telemetri MAVLink dari Eagle GCS & Moonharvest |
| **Device Registry API** | `http://103.142.21.178:5153/api/devices` | Monitoring daftar perangkat drone/GCS/node yang sedang online |
| **AI Message Hub** | `ws://103.142.21.178:5153/hub/vira` | Koordinasi percakapan & asisten suara VIRA |

---

## 🔒 4. Keamanan & Stealth (Zero Residue)
* **Filesystem Host Bersih:** Setelah build image, seluruh file instalasi di `/root/` dihapus. Tidak ada jejak skrip atau binary di harddisk host.
* **Process Isolation:** Proses berjalan di dalam PID namespace Docker, terpisah dari proses sistem Linux host.
* **Pembersihan Total Sekali Perintah:**
  ```bash
  docker rm -f vira-server && docker rmi -f $(docker images -q 'vira-server*')
  ```
  Menghapus container, image, dan semua alokasi memori secara instan.

---

## 📋 5. Perintah Pengelolaan Cepat (Cheat Sheet)
```bash
# Melihat log realtime
docker logs -f vira-server

# Cek status kesehatan & uptime container
docker ps --filter "name=vira-server"

# Restart container jika diperlukan
docker restart vira-server

# Menghentikan sementara
docker stop vira-server

# Menghapus total (uninstall bersih 100%)
docker rm -f vira-server && docker rmi -f $(docker images -q 'vira-server*')
```
