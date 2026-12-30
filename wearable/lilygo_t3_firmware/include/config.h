#pragma once
#include <Arduino.h>

// ══════════════════════════════════════════════════════════════════════════════
// LILYGO T3 / T-BEAM HARDWARE & RADIO CONFIGURATION
// ══════════════════════════════════════════════════════════════════════════════

// Display: 0.96" SSD1306 OLED 128x64 I2C
#define OLED_SDA            21
#define OLED_SCL            22
#define OLED_RST            -1   // Shared with ESP32 reset
#define SCREEN_WIDTH        128
#define SCREEN_HEIGHT       64
#define OLED_ADDR           0x3C

// LoRa SX1276 / SX1278 SPI Pins (LilyGO T3 LoRa32 V2.1.6)
#define LORA_SCK            5
#define LORA_MISO           19
#define LORA_MOSI           27
#define LORA_SS             18
#define LORA_RST            23   // Atau 14 pada beberapa revisi T3
#define LORA_DIO0           26

// LoRa RF Parameters
#ifndef LORA_BAND
  #define LORA_BAND         915E6 // Pilihan: 433E6, 868E6, atau 915E6
#endif
#define LORA_SPREADING      7     // SF7 (Fastest reliable airtime < 70ms)
#define LORA_BANDWIDTH      125E3 // 125 kHz
#define LORA_CODING_RATE    5     // 4/5
#define LORA_SYNC_WORD      0x12  // VIRA Private LoRa Sync Word
#define LORA_TX_POWER       17    // 17 dBm (50 mW)

// User Input & Indicators
#define BUTTON_PIN          0     // Pin 0 pada T3 LoRa32, atau 38 pada T-Beam
#define LED_PIN             25    // LED biru/merah onboard (25 pada T3, 2 pada DevKit)
#define BATTERY_ADC_PIN     35    // ADC pembagi tegangan baterai 18650 / LiPo

// Bluetooth Low Energy (BLE)
#define BLE_DEVICE_NAME     "VIRA-WEARABLE"
#define BLE_SERVICE_UUID    "4fafc201-1fb5-459e-8fcc-c5c9c331914b"
#define BLE_CHAR_TELEM_UUID "beb5483e-36e1-4688-b7f5-ea07361b26a8"
#define BLE_CHAR_CMD_UUID   "1c95d5e3-d8f7-413a-bf3d-7a2e5d7be87e"

// WiFi Direct / UDP Gateway Fallback (Opsional jika ingin terhubung hotspot GCS)
#define WIFI_SSID           "VIRA-DRONE-NET"
#define WIFI_PASS           "vira123456"
#define UDP_GATEWAY_PORT    14555

// UI Carousel Screens
#define SCREEN_HUD          0
#define SCREEN_DYNAMICS     1
#define SCREEN_NAV          2
#define SCREEN_ACTIONS      3
#define SCREEN_SYSTEM       4
#define TOTAL_SCREENS       5

// Button Timing Constants
#define DEBOUNCE_MS         35
#define LONG_PRESS_MS       1200
#define AUTO_CYCLE_MS       6000
