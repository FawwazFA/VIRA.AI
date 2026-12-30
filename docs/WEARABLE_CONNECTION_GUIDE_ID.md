# Panduan Koneksi Wearable (ESP32) ↔ VIRA.Server

## Overview
Panduan ini menjelaskan cara **jam pintar berbasis ESP32** (misalnya **LilyGO T‑Watch / T‑Watch S3**) berkomunikasi dengan **VIRA.Server** sambil tetap ter‑pair dengan laptop/PC untuk debugging atau UI.

Kami membahas:
1. **Topologi jaringan** – Wi‑Fi ↔ WebSocket ↔ VIRA.Server dan LoRa ↔ ESP32.
2. **Desain dual‑core FreeRTOS** – tugas terpisah untuk Wi‑Fi/WebSocket (core 0) dan LoRa/UI (core 1).
3. **Format pesan** – skema JSON yang dipakai oleh `ViraHub` (hub WebSocket).
4. **Autentikasi & reconnect**.
5. **Contoh kode ESP‑IDF (C)** untuk klien Wi‑Fi/WebSocket dan jembatan LoRa‑ke‑WS.
6. **Catatan build & menuconfig**.
7. **Tips testing & debugging**.

---

## 1. Topologi Jaringan
```mermaid
graph LR
    subgraph ESP32 Watch
        LORA[LoRa (SX1278) <br/> Core 1] -->|queue| WS[WebSocket Client <br/> Core 0]
        WS -->|Wi‑Fi| Router[Router Wi‑Fi]
        Router -->|TCP| Server[VIRA.Server (ASP.NET Core)]
    end
    Laptop[Linux Laptop/PC] -->|WebSocket (opsional UI)| Server
```
* Jam memakai **Wi‑Fi** untuk menghubungi server lewat koneksi TCP/WebSocket.
* Paket LoRa yang diterima pada **Core 1** dimasukkan ke antrian FreeRTOS dan diteruskan oleh tugas Wi‑Fi ke server.
* Server dapat mengirim perintah kembali ke jam (misalnya membuka aplikasi, menampilkan notifikasi).
* Laptop dapat terhubung langsung ke endpoint WebSocket yang sama untuk debugging atau UI pendamping.

---

## 2. Desain Dual‑core FreeRTOS
| Core | Nama Tugas | Tanggung Jawab |
|------|------------|----------------|
| 0 | `wifi_task` | Inisialisasi Wi‑Fi, menjaga koneksi WebSocket, mengirim paket LoRa yang antri, menerima perintah, menaruhnya di `ws_to_lora_queue`. |
| 1 | `lora_task` | Inisialisasi driver LoRa, membaca paket, menaruhnya di `lora_to_ws_queue`, memproses perintah masuk (misalnya aksi UI). |

### Definisi Antrian (global)
```c
// Antrian – ditempatkan di header yang dapat diakses kedua tugas
extern QueueHandle_t lora_to_ws_queue;   // LoRa → WS (keluar)
extern QueueHandle_t ws_to_lora_queue;   // WS → LoRa (masuk)
```
### Pembuatan tugas (biasanya di `app_main`)
```c
void app_main(void) {
    // 1️⃣ Buat antrian (size = 10, tiap elemen = char* payload JSON)
    lora_to_ws_queue = xQueueCreate(10, sizeof(char *));
    ws_to_lora_queue = xQueueCreate(10, sizeof(char *));

    // 2️⃣ Pin tugas ke core masing‑masing
    xTaskCreatePinnedToCore(wifi_task, "wifi_task", 8192, NULL, 5, NULL, 0);
    xTaskCreatePinnedToCore(lora_task, "lora_task", 8192, NULL, 5, NULL, 1);
}
```
---

## 3. Skema JSON (kompatibel dengan `ViraHub`)
Server mengharapkan **envelop JSON‑RPC‑like** minimal.

### 3.1 Telemetri (LoRa → Server)
```json
{
  "type": "telemetry",
  "source": "watch",
  "timestamp": 1730287200,
  "payload": {
    "rssi": -72,
    "data": "BASE64_ENCODED_PAYLOAD"
  }
}
```
* `type`: `telemetry`
* `source`: identifier perangkat (bisa MAC atau nama ramah).
* `payload.data` harus di‑Base64 supaya server dapat memperlakukan sebagai biner.

### 3.2 Perintah (Server → Jam)
```json
{
  "type": "command",
  "action": "open_app",
  "target": "whatsapp",
  "timestamp": 1730287225
}
```
Nilai `action` yang didukung harus sesuai dengan **enum `AppTarget`** yang sudah ada di `VIRA.Shared/Services/Handlers/OpenAppHandler.cs`.

---

## 4. Autentikasi & Reconnect
1. **API‑Key statis** – buat UUID (atau secret sederhana) dan simpan di `sdkconfig` sebagai `CONFIG_VIRA_API_KEY`.
2. Pada handshake WebSocket, tambahkan header:
   ```c
   esp_websocket_client_config_t ws_cfg = {
       .uri = "ws://<SERVER_IP>:8080/vira",
       .event_handler = ws_event_handler,
       .user_agent = "VIRA-ESP32",
       .disable_auto_reconnect = false,
   };
   // Header khusus
   const char *auth_hdr = "Authorization: Bearer <YOUR_API_KEY>";
   ws_cfg.headers = auth_hdr;
   ```
3. **Logika reconnect** – klien ESP‑IDF otomatis mencoba kembali. Di `ws_event_handler`, tangani `WEBSOCKET_EVENT_DISCONNECTED` dengan memanggil `esp_websocket_client_restart(ws);`.
4. **Heartbeat** – kirim ping ringan tiap 30 s agar NAT tetap terbuka:
   ```c
   const int HEARTBEAT_MS = 30000;
   static void heartbeat_task(void *arg) {
       while (1) {
           vTaskDelay(pdMS_TO_TICKS(HEARTBEAT_MS));
           const char *ping = "{\"type\":\"ping\"}";
           esp_websocket_client_send_text(ws, ping, strlen(ping), portMAX_DELAY);
       }
   }
   xTaskCreatePinnedToCore(heartbeat_task, "heartbeat", 4096, NULL, 4, NULL, 0);
   ```
---

## 5. Contoh Kode ESP‑IDF (C)
Berikut potongan penting yang dapat Anda salin ke `main/main.c` (atau modul terpisah).

### 5.1 Inisialisasi Wi‑Fi (Core 0)
```c
static void wifi_init(void) {
    esp_netif_init();
    esp_event_loop_create_default();
    esp_netif_create_default_wifi_sta();
    wifi_init_config_t cfg = WIFI_INIT_CONFIG_DEFAULT();
    esp_wifi_init(&cfg);
    esp_wifi_set_mode(WIFI_MODE_STA);
    wifi_config_t sta_cfg = {
        .sta = {
            .ssid = "<YOUR_SSID>",
            .password = "<YOUR_PASSWORD>",
            .threshold.authmode = WIFI_AUTH_WPA2_PSK,
        },
    };
    esp_wifi_set_config(ESP_IF_WIFI_STA, &sta_cfg);
    esp_wifi_start();
    esp_wifi_connect();
}
```
### 5.2 Klien WebSocket (Core 0)
```c
static void ws_event_handler(void *handler_args, esp_event_base_t base, int32_t event_id, void *event_data) {
    esp_websocket_event_data_t *edata = (esp_websocket_event_data_t *)event_data;
    switch(event_id) {
        case WEBSOCKET_EVENT_CONNECTED:
            ESP_LOGI(TAG, "WebSocket terhubung");
            break;
        case WEBSOCKET_EVENT_DATA:
            ESP_LOGI(TAG, "Menerima %d byte", edata->data_len);
            char *msg = strndup(edata->data_ptr, edata->data_len);
            // Masukkan ke antrian inbound untuk tugas LoRa/UI
            xQueueSend(ws_to_lora_queue, &msg, pdMS_TO_TICKS(100));
            free(msg);
            break;
        case WEBSOCKET_EVENT_DISCONNECTED:
            ESP_LOGW(TAG, "WebSocket terputus – akan reconnect");
            esp_websocket_client_restart(edata->client);
            break;
        default:
            break;
    }
}

static void wifi_task(void *arg) {
    wifi_init();
    // ---- Konfigurasi WebSocket ----
    esp_websocket_client_config_t ws_cfg = {
        .uri = "ws://192.168.1.100:8080/vira",
        .event_handler = ws_event_handler,
        .user_agent = "VIRA-ESP32",
        .disable_auto_reconnect = false,
        .headers = "Authorization: Bearer abcdef12-3456-7890-abcd-ef1234567890",
    };
    esp_websocket_client_handle_t ws = esp_websocket_client_init(&ws_cfg);
    esp_websocket_client_start(ws);

    // Loop utama – kirim paket LoRa ke server
    char *out_msg;
    while (1) {
        if (xQueueReceive(lora_to_ws_queue, &out_msg, pdMS_TO_TICKS(1000)) == pdTRUE) {
            esp_websocket_client_send_text(ws, out_msg, strlen(out_msg), portMAX_DELAY);
            free(out_msg);
        }
    }
}
```
### 5.3 Driver LoRa (Core 1) – memakai library Arduino‑LoRa (kompatibel ESP‑IDF)
```c
#include <LoRa.h>

static void lora_task(void *arg) {
    // Pin SPI – sesuaikan dengan board Anda
    const int ss = 5, rst = 14, dio0 = 2;
    LoRa.setPins(ss, rst, dio0);
    if (!LoRa.begin(433E6)) {
        ESP_LOGE(TAG, "Inisialisasi LoRa gagal");
        vTaskDelete(NULL);
    }
    ESP_LOGI(TAG, "LoRa siap");

    while (1) {
        int packetSize = LoRa.parsePacket();
        if (packetSize) {
            // Baca data mentah
            uint8_t buf[256];
            int len = 0;
            while (LoRa.available() && len < sizeof(buf)) {
                buf[len++] = LoRa.read();
            }
            // Encode ke Base64 (pakai mbedtls helper)
            size_t out_len;
            char *b64 = NULL;
            mbedtls_base64_encode(NULL, 0, &out_len, buf, len);
            b64 = malloc(out_len + 1);
            mbedtls_base64_encode((unsigned char *)b64, out_len, &out_len, buf, len);
            b64[out_len] = '\0';

            // Buat payload JSON telemetri
            char *json_msg;
            asprintf(&json_msg,
                "{\"type\":\"telemetry\",\"source\":\"watch\",\"timestamp\":%ld,\"payload\":{\"rssi\":%d,\"data\":\"%s\"}}",
                time(NULL), LoRa.packetRssi(), b64);
            free(b64);

            // Enqueue ke tugas Wi‑Fi
            xQueueSend(lora_to_ws_queue, &json_msg, pdMS_TO_TICKS(100));
        }
        // Periksa perintah masuk dari server
        char *cmd_msg;
        if (xQueueReceive(ws_to_lora_queue, &cmd_msg, pdMS_TO_TICKS(10)) == pdTRUE) {
            ESP_LOGI(TAG, "Perintah dari server: %s", cmd_msg);
            // TODO: parsing & aksi (vibrasi, UI, dll.)
            free(cmd_msg);
        }
        vTaskDelay(pdMS_TO_TICKS(10));
    }
}
```
> **Catatan** – contoh di atas memakai `asprintf` dan `mbedtls_base64_encode`; pastikan menautkan `-lmbedcrypto` bila diperlukan.

---

## 6. Build & Menuconfig
| Setting | Nilai / Rekomendasi |
|---------|---------------------|
| **Component config → ESP‑IDF → Wi‑Fi** | Aktifkan `WIFI_STA_MODE` (station). |
| **Component config → ESP‑IDF → WebSocket** | Pastikan `ESP_WEB_SOCKET_SUPPORT` aktif (default). |
| **Component config → ESP‑IDF → LoRa** | Aktifkan `Component config → LoRa → SX127x (SPI)` dan atur pin SPI yang tepat. |
| **Component config → ESP‑IDF → mbedTLS** | Diperlukan untuk encoding Base64; biarkan aktif. |
| **Custom options** | Tambahkan `CONFIG_VIRA_SERVER_IP` dan `CONFIG_VIRA_API_KEY` untuk menyimpan URL dan secret. |

Setelah mengedit `sdkconfig`, jalankan:
```bash
idf.py menuconfig   # isi nilai di atas
idf.py build && idf.py -p (PORT) flash monitor
```
---

## 7. Testing & Debugging
1. **Uji WebSocket dengan `wscat`** di laptop:
   ```bash
   wscat -c ws://<SERVER_IP>:8080/vira -H "Authorization: Bearer <API_KEY>"
   ```
   Kirim JSON dummy untuk memastikan server menerima.
2. **Loop‑back LoRa** – gunakan dua jam LilyGO, satu TX satu RX, pastikan payload JSON muncul di log server (`dotnet watch run` di `VIRA.Server`).
3. **Logging server** – tambahkan logger sederhana di `ViraHub.cs` (jika belum ada) untuk mencetak pesan masuk:
   ```csharp
   public override async Task OnReceivedAsync(string message) {
       _logger.LogInformation("[WebSocket] Received: {msg}", message);
       await base.OnReceivedAsync(message);
   }
   ```
4. **Monitor log ESP‑32** – `idf.py monitor` menampilkan `ESP_LOGI`. Perhatikan `WebSocket connected` dan baris JSON telemetry.
5. **Reconnect** – putuskan Wi‑Fi secara manual, lihat upaya reconnect otomatis pada log ESP. Paket yang menunggu tetap berada di `lora_to_ws_queue`.

---

## 8. Laptop / PC Companion (Opsional)
Jika ingin laptop menampilkan UI overlay (misalnya menampilkan telemetri secara real‑time), cukup buka endpoint WebSocket yang sama seperti langkah 7‑1. Server akan men‑broadcast pesan ke semua client, sehingga jam dan laptop menerima stream yang sama.

---

## 9. Langkah Selanjutnya untuk Anda
1. **Buat proyek ESP‑IDF** (gunakan `idf.py create-project ViraWatch`).
2. Tambahkan implementasi `wifi_task` dan `lora_task` di atas ke `main/main.c`.
3. Isi `sdkconfig` dengan SSID, password, IP server, dan API‑Key.
4. Build & flash firmware.
5. Jalankan `dotnet watch run` di folder `VIRA.Server` dan perhatikan log.
6. Uji telemetri dengan mengirim paket LoRa dari jam (atau pengirim LoRa terpisah).
7. Implementasikan handler perintah tambahan pada sisi jam (misalnya getar, tampilkan notifikasi) sesuai nilai `action` pada JSON.

---

**Selamat mencoba integrasi!** Jika Anda memerlukan kode tambahan (misalnya `CMakeLists.txt`, wrapper library, atau contoh handler perintah), beri tahu saya dan saya akan menambahkannya.
