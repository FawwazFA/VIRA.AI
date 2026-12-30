#pragma once
#include <Arduino.h>

// ══════════════════════════════════════════════════════════════════════════════
// VIRA & EAGLE GCS COMPACT WEARABLE PROTOCOL (32-BYTE TELEMETRY / 10-BYTE CMD)
// ══════════════════════════════════════════════════════════════════════════════

#define WEARABLE_MAGIC_1            0xAA
#define WEARABLE_MAGIC_2            0x55

#define MSG_TYPE_TELEMETRY          0x01
#define MSG_TYPE_COMMAND            0x02
#define MSG_TYPE_ACK                0x03

#define TELEMETRY_PACKET_LEN        32
#define COMMAND_PACKET_LEN          10
#define ACK_PACKET_LEN              10

// Command IDs
#define CMD_ARM                     1
#define CMD_DISARM                  2
#define CMD_RTL                     3
#define CMD_TAKEOFF                 4
#define CMD_LAND                    5
#define CMD_SET_MODE                6
#define CMD_START_MISSION           7
#define CMD_PAUSE_MISSION           8
#define CMD_CONTINUE_MISSION        9
#define CMD_FORCE_ARM               10
#define CMD_FORCE_DISARM            11
#define CMD_REBOOT                  12

// Flight Mode IDs
#define MODE_ID_STANDBY             0
#define MODE_ID_MANUAL              1
#define MODE_ID_STABILIZE           2
#define MODE_ID_ALT_HOLD            3
#define MODE_ID_AUTO                4
#define MODE_ID_LOITER              5
#define MODE_ID_RTL                 6
#define MODE_ID_GUIDED              7
#define MODE_ID_LAND                8
#define MODE_ID_CRUISE              9
#define MODE_ID_FBWA                10
#define MODE_ID_FBWB                11
#define MODE_ID_QHOVER              12
#define MODE_ID_POSHOLD             13
#define MODE_ID_BRAKE               14

// Decoded Telemetry Struct
struct DroneTelemetry {
    bool armed;
    bool connected;
    uint8_t gpsFixCode;        // 0=No GPS, 1=No Fix, 2=2D, 3=3D, 4=DGPS, 5=RTK
    uint8_t flightModeId;
    int8_t batteryPercent;     // -1 to 100
    float batteryVoltage;      // Volts
    float altitudeRel;         // Meters
    float altitudeMsl;         // Meters
    float groundSpeed;         // m/s
    float climbRate;           // m/s
    uint16_t heading;          // 0-359 deg
    double latitude;           // Dec degrees
    double longitude;          // Dec degrees
    uint8_t satellites;
    uint8_t sequenceNum;
    uint8_t waypoint;
    uint8_t throttle;
    uint32_t lastReceivedMs;
    int rssi;
    float snr;
};

// ── CRC-16 CCITT (Poly: 0x1021, Init: 0xFFFF) ────────────────────────────────
inline uint16_t computeCrc16(const uint8_t *data, size_t len) {
    uint16_t crc = 0xFFFF;
    for (size_t i = 0; i < len; i++) {
        crc ^= ((uint16_t)data[i] << 8);
        for (uint8_t j = 0; j < 8; j++) {
            if (crc & 0x8000)
                crc = (crc << 1) ^ 0x1021;
            else
                crc = (crc << 1);
        }
    }
    return crc;
}

inline bool verifyPacketCrc(const uint8_t *packet, size_t len) {
    if (len < 4) return false;
    uint16_t expected = (uint16_t)packet[len - 2] | ((uint16_t)packet[len - 1] << 8);
    uint16_t computed = computeCrc16(packet, len - 2);
    return expected == computed;
}

// ── Parse 32-Byte Telemetry Frame ─────────────────────────────────────────────
inline bool parseTelemetryPacket(const uint8_t *buf, size_t len, DroneTelemetry &out) {
    if (len < TELEMETRY_PACKET_LEN) return false;
    if (buf[0] != WEARABLE_MAGIC_1 || buf[1] != WEARABLE_MAGIC_2 || buf[2] != MSG_TYPE_TELEMETRY) return false;
    if (!verifyPacketCrc(buf, TELEMETRY_PACKET_LEN)) return false;

    uint8_t flags = buf[3];
    out.armed = (flags & 0x01) != 0;
    out.connected = (flags & 0x02) != 0;
    out.gpsFixCode = (flags >> 2) & 0x07;

    out.flightModeId = buf[4];
    out.batteryPercent = (int8_t)buf[5];

    uint16_t batMv = (uint16_t)buf[6] | ((uint16_t)buf[7] << 8);
    out.batteryVoltage = batMv / 1000.0f;

    int16_t altRelDm = (int16_t)((uint16_t)buf[8] | ((uint16_t)buf[9] << 8));
    out.altitudeRel = altRelDm / 10.0f;

    int16_t altMslDm = (int16_t)((uint16_t)buf[10] | ((uint16_t)buf[11] << 8));
    out.altitudeMsl = altMslDm / 10.0f;

    uint16_t speedCms = (uint16_t)buf[12] | ((uint16_t)buf[13] << 8);
    out.groundSpeed = speedCms / 100.0f;

    int16_t climbCms = (int16_t)((uint16_t)buf[14] | ((uint16_t)buf[15] << 8));
    out.climbRate = climbCms / 100.0f;

    out.heading = (uint16_t)buf[16] | ((uint16_t)buf[17] << 8);

    int32_t latE7 = (int32_t)((uint32_t)buf[18] | ((uint32_t)buf[19] << 8) | ((uint32_t)buf[20] << 16) | ((uint32_t)buf[21] << 24));
    out.latitude = latE7 / 10000000.0;

    int32_t lonE7 = (int32_t)((uint32_t)buf[22] | ((uint32_t)buf[23] << 8) | ((uint32_t)buf[24] << 16) | ((uint32_t)buf[25] << 24));
    out.longitude = lonE7 / 10000000.0;

    out.satellites = buf[26];
    out.sequenceNum = buf[27];
    out.waypoint = buf[28];
    out.throttle = buf[29];
    out.lastReceivedMs = millis();

    return true;
}

// ── Build 10-Byte Command Frame ──────────────────────────────────────────────
inline size_t buildCommandPacket(uint16_t cmdId, int16_t param, uint8_t *outBuf, uint8_t targetSys = 1) {
    outBuf[0] = WEARABLE_MAGIC_1;
    outBuf[1] = WEARABLE_MAGIC_2;
    outBuf[2] = MSG_TYPE_COMMAND;
    outBuf[3] = targetSys;

    outBuf[4] = (uint8_t)(cmdId & 0xFF);
    outBuf[5] = (uint8_t)((cmdId >> 8) & 0xFF);

    outBuf[6] = (uint8_t)(param & 0xFF);
    outBuf[7] = (uint8_t)((param >> 8) & 0xFF);

    uint16_t crc = computeCrc16(outBuf, 8);
    outBuf[8] = (uint8_t)(crc & 0xFF);
    outBuf[9] = (uint8_t)((crc >> 8) & 0xFF);

    return COMMAND_PACKET_LEN;
}

// ── Helper Strings ────────────────────────────────────────────────────────────
inline const char* flightModeToString(uint8_t modeId) {
    switch (modeId) {
        case MODE_ID_STANDBY:   return "STANDBY";
        case MODE_ID_MANUAL:    return "MANUAL";
        case MODE_ID_STABILIZE: return "STABILIZE";
        case MODE_ID_ALT_HOLD:  return "ALT-HOLD";
        case MODE_ID_AUTO:      return "AUTO";
        case MODE_ID_LOITER:    return "LOITER";
        case MODE_ID_RTL:       return "RTL";
        case MODE_ID_GUIDED:    return "GUIDED";
        case MODE_ID_LAND:      return "LAND";
        case MODE_ID_CRUISE:    return "CRUISE";
        case MODE_ID_FBWA:      return "FBWA";
        case MODE_ID_FBWB:      return "FBWB";
        case MODE_ID_QHOVER:    return "QHOVER";
        case MODE_ID_POSHOLD:   return "POSHOLD";
        case MODE_ID_BRAKE:     return "BRAKE";
        default:                return "UNKNOWN";
    }
}

inline const char* gpsFixToString(uint8_t fixCode) {
    switch (fixCode) {
        case 5: return "RTK FIX";
        case 4: return "DGPS";
        case 3: return "3D FIX";
        case 2: return "2D FIX";
        case 1: return "NO FIX";
        default: return "NO GPS";
    }
}
