#include <Arduino.h>
#include <SPI.h>
#include <Wire.h>
#include <LoRa.h>
#include <Adafruit_GFX.h>
#include <Adafruit_SSD1306.h>
#include <BLEDevice.h>
#include <BLEServer.h>
#include <BLEUtils.h>
#include <BLE2902.h>

#include "config.h"
#include "packet_protocol.h"

// ══════════════════════════════════════════════════════════════════════════════
// VIRA WEARABLE TACTICAL WRIST CONTROLLER - LILYGO T3 ESP32 LORA
// ══════════════════════════════════════════════════════════════════════════════

// Display Instance
Adafruit_SSD1306 display(SCREEN_WIDTH, SCREEN_HEIGHT, &Wire, OLED_RST);

// State Variables
DroneTelemetry g_telem;
uint8_t g_currentScreen = SCREEN_HUD;
int8_t g_selectedAction = 0;
bool g_autoCycle = false;
uint32_t g_lastScreenSwitchMs = 0;

// Button Handling
bool g_buttonLastState = HIGH;
uint32_t g_buttonPressStartMs = 0;
bool g_isHolding = false;
bool g_holdActionTriggered = false;

// Statistics
uint32_t g_totalRxPackets = 0;
uint32_t g_totalTxCommands = 0;
uint32_t g_lastTxMs = 0;
String g_lastAckMessage = "Standby";
uint32_t g_lastAckTimeMs = 0;

// BLE Pointers
BLEServer* g_pBleServer = nullptr;
BLECharacteristic* g_pTelemCharacteristic = nullptr;
BLECharacteristic* g_pCmdCharacteristic = nullptr;
bool g_bleConnected = false;

// Action List
const char* ACTION_LABELS[] = {
    "1. ARM DRONE",
    "2. DISARM DRONE",
    "3. RETURN HOME (RTL)",
    "4. TAKEOFF (15M)",
    "5. LAND NOW",
    "6. SET MODE: AUTO",
    "7. SET MODE: LOITER",
    "8. START MISSION",
    "9. PAUSE MISSION",
    "10. EMERGENCY CUT"
};
const uint8_t TOTAL_ACTIONS = 10;

// Function Prototypes
void setupLoRa();
void setupDisplay();
void setupBLE();
void handleLoRaRx();
void handleButton();
void sendLoRaCommand(uint16_t cmdId, int16_t param = 0);
void drawCurrentScreen();
void drawScreenHud();
void drawScreenDynamics();
void drawScreenNav();
void drawScreenActions();
void drawScreenSystem();
float readLilyGoBatteryVoltage();
const char* headingToCompass(uint16_t hdg);

// ── BLE Callbacks ─────────────────────────────────────────────────────────────
class BleServerCallbacks : public BLEServerCallbacks {
    void onConnect(BLEServer* pServer) {
        g_bleConnected = true;
    }
    void onDisconnect(BLEServer* pServer) {
        g_bleConnected = false;
        pServer->getAdvertising()->start();
    }
};

class BleCmdCallbacks : public BLECharacteristicCallbacks {
    void onWrite(BLECharacteristic* pChar) {
        std::string val = pChar->getValue();
        if (val.length() >= COMMAND_PACKET_LEN) {
            uint16_t cmdId = (uint16_t)(uint8_t)val[4] | ((uint16_t)(uint8_t)val[5] << 8);
            int16_t param = (int16_t)((uint16_t)(uint8_t)val[6] | ((uint16_t)(uint8_t)val[7] << 8));
            sendLoRaCommand(cmdId, param);
        }
    }
};

// ── SETUP ─────────────────────────────────────────────────────────────────────
void setup() {
    Serial.begin(115200);
    delay(200);
    Serial.println("\n[VIRA-WEARABLE] Memulai LilyGO T3 Tactical Controller...");

    pinMode(BUTTON_PIN, INPUT_PULLUP);
    pinMode(LED_PIN, OUTPUT);
    digitalWrite(LED_PIN, LOW);

    // Default Telemetry State
    memset(&g_telem, 0, sizeof(g_telem));
    g_telem.batteryPercent = -1;
    g_telem.flightModeId = MODE_ID_STANDBY;

    setupDisplay();
    setupLoRa();
    setupBLE();

    // Splash Screen
    display.clearDisplay();
    display.setTextColor(SSD1306_WHITE);
    display.setTextSize(1);
    display.setCursor(14, 8);
    display.println("VIRA WEARABLE");
    display.setTextSize(1);
    display.setCursor(20, 24);
    display.println("LILYGO T3 LORA");
    display.setCursor(8, 42);
    display.println("Connecting Link...");
    display.display();
    delay(1200);
}

// ── MAIN LOOP ─────────────────────────────────────────────────────────────────
void loop() {
    handleLoRaRx();
    handleButton();

    // Auto-cycle screen carousel jika diaktifkan
    if (g_autoCycle && (millis() - g_lastScreenSwitchMs > AUTO_CYCLE_MS)) {
        g_currentScreen = (g_currentScreen + 1) % TOTAL_SCREENS;
        g_lastScreenSwitchMs = millis();
    }

    // Refresh OLED Display (10 FPS)
    static uint32_t lastDisplayMs = 0;
    if (millis() - lastDisplayMs >= 100) {
        lastDisplayMs = millis();
        drawCurrentScreen();
    }

    delay(5);
}

// ── HARDWARE INIT ─────────────────────────────────────────────────────────────
void setupDisplay() {
    Wire.begin(OLED_SDA, OLED_SCL);
    if (!display.begin(SSD1306_SWITCHCAPVCC, OLED_ADDR)) {
        Serial.println("[ERR] Gagal inisialisasi OLED SSD1306!");
        for (;;);
    }
    display.clearDisplay();
    display.display();
}

void setupLoRa() {
    SPI.begin(LORA_SCK, LORA_MISO, LORA_MOSI, LORA_SS);
    LoRa.setPins(LORA_SS, LORA_RST, LORA_DIO0);

    if (!LoRa.begin(LORA_BAND)) {
        Serial.println("[ERR] Gagal inisialisasi LoRa SX1276/SX1278!");
        display.clearDisplay();
        display.setCursor(10, 24);
        display.println("LoRa Init FAILED!");
        display.display();
        delay(2000);
        return;
    }

    LoRa.setSpreadingFactor(LORA_SPREADING);
    LoRa.setSignalBandwidth(LORA_BANDWIDTH);
    LoRa.setCodingRate4(LORA_CODING_RATE);
    LoRa.setSyncWord(LORA_SYNC_WORD);
    LoRa.setTxPower(LORA_TX_POWER);
    LoRa.enableCrc();

    Serial.printf("[LoRa] Aktif di %.1f MHz (SF%d, BW 125k, Sync 0x%02X)\n",
                  LORA_BAND / 1E6, LORA_SPREADING, LORA_SYNC_WORD);
}

void setupBLE() {
    BLEDevice::init(BLE_DEVICE_NAME);
    g_pBleServer = BLEDevice::createServer();
    g_pBleServer->setCallbacks(new BleServerCallbacks());

    BLEService* pService = g_pBleServer->createService(BLE_SERVICE_UUID);

    g_pTelemCharacteristic = pService->createCharacteristic(
        BLE_CHAR_TELEM_UUID,
        BLECharacteristic::PROPERTY_READ | BLECharacteristic::PROPERTY_NOTIFY
    );
    g_pTelemCharacteristic->addDescriptor(new BLE2902());

    g_pCmdCharacteristic = pService->createCharacteristic(
        BLE_CHAR_CMD_UUID,
        BLECharacteristic::PROPERTY_WRITE
    );
    g_pCmdCharacteristic->setCallbacks(new BleCmdCallbacks());

    pService->start();
    BLEAdvertising* pAdvertising = BLEDevice::getAdvertising();
    pAdvertising->addServiceUUID(BLE_SERVICE_UUID);
    pAdvertising->setScanResponse(true);
    pAdvertising->setMinPreferred(0x06);
    BLEDevice::startAdvertising();
    Serial.println("[BLE] VIRA-WEARABLE Advertising aktif.");
}

// ── LORA RX & TX ──────────────────────────────────────────────────────────────
void handleLoRaRx() {
    int packetSize = LoRa.parsePacket();
    if (packetSize <= 0) return;

    uint8_t buffer[64];
    int len = 0;
    while (LoRa.available() && len < sizeof(buffer)) {
        buffer[len++] = LoRa.read();
    }

    if (len >= TELEMETRY_PACKET_LEN && buffer[2] == MSG_TYPE_TELEMETRY) {
        if (parseTelemetryPacket(buffer, len, g_telem)) {
            g_telem.rssi = LoRa.packetRssi();
            g_telem.snr = LoRa.packetSnr();
            g_totalRxPackets++;

            // Blink LED indicator
            digitalWrite(LED_PIN, HIGH);
            delayMicroseconds(500);
            digitalWrite(LED_PIN, LOW);

            // Forward to BLE client jika terhubung
            if (g_bleConnected && g_pTelemCharacteristic != nullptr) {
                g_pTelemCharacteristic->setValue(buffer, TELEMETRY_PACKET_LEN);
                g_pTelemCharacteristic->notify();
            }
        }
    } else if (len >= ACK_PACKET_LEN && buffer[2] == MSG_TYPE_ACK) {
        if (verifyPacketCrc(buffer, ACK_PACKET_LEN)) {
            uint8_t result = buffer[3];
            uint16_t cmdId = (uint16_t)buffer[4] | ((uint16_t)buffer[5] << 8);
            g_lastAckTimeMs = millis();
            g_lastAckMessage = (result == 0) ? String("ACK: CMD ") + cmdId + " OK" : String("DENIED: CMD ") + cmdId;
            Serial.println(g_lastAckMessage);
        }
    }
}

void sendLoRaCommand(uint16_t cmdId, int16_t param) {
    uint8_t cmdPacket[COMMAND_PACKET_LEN];
    buildCommandPacket(cmdId, param, cmdPacket);

    LoRa.beginPacket();
    LoRa.write(cmdPacket, COMMAND_PACKET_LEN);
    LoRa.endPacket();

    g_totalTxCommands++;
    g_lastTxMs = millis();
    g_lastAckMessage = "SENT: CMD #" + String(cmdId);
    g_lastAckTimeMs = millis();

    // Flash LED on transmit
    digitalWrite(LED_PIN, HIGH);
    delay(40);
    digitalWrite(LED_PIN, LOW);

    Serial.printf("[TX-CMD] Dikirim ke Drone: ID=%d, Param=%d\n", cmdId, param);
}

// ── BUTTON HANDLER ────────────────────────────────────────────────────────────
void handleButton() {
    bool currentReading = digitalRead(BUTTON_PIN);

    // Deteksi tekan (Active LOW)
    if (g_buttonLastState == HIGH && currentReading == LOW) {
        g_buttonPressStartMs = millis();
        g_isHolding = false;
        g_holdActionTriggered = false;
        delay(DEBOUNCE_MS);
    }
    else if (g_buttonLastState == LOW && currentReading == LOW) {
        // Sedang ditahan
        uint32_t pressDuration = millis() - g_buttonPressStartMs;
        if (pressDuration >= LONG_PRESS_MS && !g_holdActionTriggered) {
            g_isHolding = true;
            g_holdActionTriggered = true;

            // Jika di Screen Actions, eksekusi aksi yang dipilih!
            if (g_currentScreen == SCREEN_ACTIONS) {
                uint16_t cmd = CMD_ARM;
                int16_t param = 0;
                switch (g_selectedAction) {
                    case 0: cmd = CMD_ARM; break;
                    case 1: cmd = CMD_DISARM; break;
                    case 2: cmd = CMD_RTL; break;
                    case 3: cmd = CMD_TAKEOFF; param = 15; break;
                    case 4: cmd = CMD_LAND; break;
                    case 5: cmd = CMD_SET_MODE; param = MODE_ID_AUTO; break;
                    case 6: cmd = CMD_SET_MODE; param = MODE_ID_LOITER; break;
                    case 7: cmd = CMD_START_MISSION; break;
                    case 8: cmd = CMD_PAUSE_MISSION; break;
                    case 9: cmd = CMD_FORCE_DISARM; break;
                }
                sendLoRaCommand(cmd, param);
            } else {
                // Di layar lain: Long press toggle Auto-cycle
                g_autoCycle = !g_autoCycle;
                g_lastAckMessage = g_autoCycle ? "AUTO-CYCLE ON" : "MANUAL MODE";
                g_lastAckTimeMs = millis();
            }
        }
    }
    else if (g_buttonLastState == LOW && currentReading == HIGH) {
        // Tombol dilepas
        uint32_t pressDuration = millis() - g_buttonPressStartMs;
        if (pressDuration < LONG_PRESS_MS) {
            // Single Short Click
            if (g_currentScreen == SCREEN_ACTIONS) {
                // Scroll menu aksi
                g_selectedAction = (g_selectedAction + 1) % TOTAL_ACTIONS;
            } else {
                // Pindah ke layar berikutnya
                g_currentScreen = (g_currentScreen + 1) % TOTAL_SCREENS;
                g_lastScreenSwitchMs = millis();
            }
        }
        g_isHolding = false;
        delay(DEBOUNCE_MS);
    }

    g_buttonLastState = currentReading;
}

// ── UI RENDERING ──────────────────────────────────────────────────────────────
void drawCurrentScreen() {
    display.clearDisplay();

    switch (g_currentScreen) {
        case SCREEN_HUD:      drawScreenHud(); break;
        case SCREEN_DYNAMICS: drawScreenDynamics(); break;
        case SCREEN_NAV:      drawScreenNav(); break;
        case SCREEN_ACTIONS:  drawScreenActions(); break;
        case SCREEN_SYSTEM:   drawScreenSystem(); break;
    }

    // Bottom Navigation Dots
    for (int i = 0; i < TOTAL_SCREENS; i++) {
        if (i == g_currentScreen) {
            display.fillCircle(50 + (i * 7), 61, 2, SSD1306_WHITE);
        } else {
            display.drawPixel(50 + (i * 7), 61, SSD1306_WHITE);
        }
    }

    display.display();
}

// Screen 0: Tactical HUD & Link
void drawScreenHud() {
    bool linkAlive = (millis() - g_telem.lastReceivedMs < 5000) && (g_telem.lastReceivedMs > 0);

    // Top Bar: Arm Status & Battery
    if (g_telem.armed) {
        display.fillRect(0, 0, 52, 10, SSD1306_WHITE);
        display.setTextColor(SSD1306_BLACK, SSD1306_WHITE);
        display.setCursor(3, 1);
        display.print("ARMED");
    } else {
        display.drawRect(0, 0, 52, 10, SSD1306_WHITE);
        display.setTextColor(SSD1306_WHITE);
        display.setCursor(3, 1);
        display.print("DISARM");
    }

    display.setTextColor(SSD1306_WHITE);
    display.setCursor(60, 1);
    if (g_telem.batteryPercent >= 0) {
        display.printf("%d%% %.1fV", g_telem.batteryPercent, g_telem.batteryVoltage);
    } else {
        display.print("--% 0.0V");
    }

    // Flight Mode Box
    display.drawRoundRect(0, 13, 128, 22, 3, SSD1306_WHITE);
    display.setTextSize(2);
    display.setCursor(10, 17);
    display.print(flightModeToString(g_telem.flightModeId));

    // Link & RSSI
    display.setTextSize(1);
    display.setCursor(0, 38);
    if (linkAlive) {
        display.printf("LINK OK  RSSI:%ddBm", g_telem.rssi);
    } else {
        display.print("LINK LOST / STANDBY");
    }

    // Status / Ack feedback
    display.setCursor(0, 49);
    if (millis() - g_lastAckTimeMs < 4000) {
        display.print(g_lastAckMessage);
    } else {
        display.printf("GPS:%s Sats:%d", gpsFixToString(g_telem.gpsFixCode), g_telem.satellites);
    }
}

// Screen 1: Flight Dynamics (Alt, Speed, Climb, Thr)
void drawScreenDynamics() {
    display.setTextSize(1);
    display.setCursor(0, 0);
    display.println("--- FLIGHT DYNAMICS ---");

    display.setTextSize(1);
    display.setCursor(0, 14);
    display.printf("ALT : %5.1f m (MSL %1.0fm)", g_telem.altitudeRel, g_telem.altitudeMsl);

    display.setCursor(0, 26);
    float speedKmh = g_telem.groundSpeed * 3.6f;
    display.printf("SPD : %5.1f km/h", speedKmh);

    display.setCursor(0, 38);
    display.printf("CLB : %+5.1f m/s", g_telem.climbRate);

    display.setCursor(0, 50);
    display.printf("THR : %3d%%  WP: #%d", g_telem.throttle, g_telem.waypoint);
}

// Screen 2: Navigation & GPS
void drawScreenNav() {
    display.setTextSize(1);
    display.setCursor(0, 0);
    display.println("--- NAVIGATION & GPS --");

    display.setCursor(0, 13);
    display.printf("HDG: %3d deg (%s)", g_telem.heading, headingToCompass(g_telem.heading));

    display.setCursor(0, 24);
    display.printf("FIX: %s (%dSats)", gpsFixToString(g_telem.gpsFixCode), g_telem.satellites);

    display.setCursor(0, 36);
    display.printf("LAT: %10.6f", g_telem.latitude);

    display.setCursor(0, 48);
    display.printf("LON: %10.6f", g_telem.longitude);
}

// Screen 3: Quick Actions Control Menu
void drawScreenActions() {
    display.setTextSize(1);
    display.setCursor(0, 0);
    display.println(">> QUICK ACTIONS <<");

    // Display 3 visible items with scroll window
    int startIdx = max(0, g_selectedAction - 1);
    if (startIdx + 3 > TOTAL_ACTIONS) startIdx = TOTAL_ACTIONS - 3;
    if (startIdx < 0) startIdx = 0;

    for (int i = 0; i < 3 && (startIdx + i) < TOTAL_ACTIONS; i++) {
        int idx = startIdx + i;
        int y = 13 + (i * 12);

        if (idx == g_selectedAction) {
            display.fillRect(0, y - 1, 128, 11, SSD1306_WHITE);
            display.setTextColor(SSD1306_BLACK, SSD1306_WHITE);
            display.setCursor(2, y);
            display.printf("> %s", ACTION_LABELS[idx]);
        } else {
            display.setTextColor(SSD1306_WHITE);
            display.setCursor(2, y);
            display.printf("  %s", ACTION_LABELS[idx]);
        }
    }

    display.setTextColor(SSD1306_WHITE);
    display.setCursor(0, 50);
    if (g_isHolding) {
        display.print("[HOLDING TO SEND...]");
    } else {
        display.print("[Click]:Next [Hold]:Run");
    }
}

// Screen 4: Wearable System & LoRa Link Info
void drawScreenSystem() {
    display.setTextSize(1);
    display.setCursor(0, 0);
    display.println("--- WEARABLE STATS ---");

    display.setCursor(0, 13);
    display.printf("Freq: %.1fMHz SF%d", LORA_BAND / 1E6, LORA_SPREADING);

    display.setCursor(0, 24);
    display.printf("RX Pkts: %u  TX: %u", g_totalRxPackets, g_totalTxCommands);

    display.setCursor(0, 36);
    float lilyBat = readLilyGoBatteryVoltage();
    display.printf("LilyBat: %.2fV", lilyBat);

    display.setCursor(0, 48);
    uint32_t upSec = millis() / 1000;
    display.printf("Up: %02d:%02d BLE:%s", upSec / 60, upSec % 60, g_bleConnected ? "ON" : "OFF");
}

// ── UTILITIES ─────────────────────────────────────────────────────────────────
float readLilyGoBatteryVoltage() {
    // Divider 100k / 100k = factor 2.0
    int raw = analogRead(BATTERY_ADC_PIN);
    return (raw / 4095.0f) * 3.3f * 2.0f;
}

const char* headingToCompass(uint16_t hdg) {
    if (hdg >= 337 || hdg < 23)   return "N";
    if (hdg >= 23 && hdg < 68)    return "NE";
    if (hdg >= 68 && hdg < 113)   return "E";
    if (hdg >= 113 && hdg < 158)  return "SE";
    if (hdg >= 158 && hdg < 203)  return "S";
    if (hdg >= 203 && hdg < 248)  return "SW";
    if (hdg >= 248 && hdg < 293)  return "W";
    return "NW";
}
