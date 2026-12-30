#!/usr/bin/env python3
"""
VIRA Wearable LilyGO T3 LoRa Emulator & Testing Tool
===================================================
Mensimulasikan perangkat keras LilyGO T3 / LoRa32 di terminal:
1. Mendengarkan stream paket biner 32-byte dari VIRA.Lite (UDP 14555).
2. Memverifikasi CRC16-CCITT dan mendekode telemetri drone.
3. Merender visualisasi tampilan layar OLED 128x64 secara ASCII di konsol.
4. Memungkinkan pengiriman paket perintah 10-byte (ARM, DISARM, RTL, TAKEOFF, AUTO) langsung ke VIRA.
"""

import socket
import struct
import sys
import time
import threading
import os

PORT = 14555
MAGIC_1 = 0xAA
MAGIC_2 = 0x55
MSG_TYPE_TELEMETRY = 0x01
MSG_TYPE_COMMAND = 0x02
MSG_TYPE_ACK = 0x03

# Command IDs
CMD_ARM = 1
CMD_DISARM = 2
CMD_RTL = 3
CMD_TAKEOFF = 4
CMD_LAND = 5
CMD_SET_MODE = 6
CMD_START_MISSION = 7
CMD_PAUSE_MISSION = 8
CMD_CONTINUE_MISSION = 9
CMD_FORCE_ARM = 10
CMD_FORCE_DISARM = 11
CMD_REBOOT = 12

MODE_NAMES = {
    0: "STANDBY", 1: "MANUAL", 2: "STABILIZE", 3: "ALT_HOLD",
    4: "AUTO", 5: "LOITER", 6: "RTL", 7: "GUIDED", 8: "LAND",
    9: "CRUISE", 10: "FBWA", 11: "FBWB", 12: "QHOVER", 13: "POSHOLD", 14: "BRAKE"
}

GPS_FIX_NAMES = {
    0: "No GPS", 1: "No Fix", 2: "2D Fix", 3: "3D Fix", 4: "DGPS", 5: "RTK Fix"
}

def compute_crc16(data: bytes) -> int:
    crc = 0xFFFF
    for b in data:
        crc ^= (b << 8)
        for _ in range(8):
            if crc & 0x8000:
                crc = ((crc << 1) ^ 0x1021) & 0xFFFF
            else:
                crc = (crc << 1) & 0xFFFF
    return crc

def verify_crc(packet: bytes) -> bool:
    if len(packet) < 4:
        return False
    expected = struct.unpack("<H", packet[-2:])[0]
    computed = compute_crc16(packet[:-2])
    return expected == computed

def build_command_packet(cmd_id: int, param: int = 0) -> bytes:
    # 10 bytes: MAGIC_1, MAGIC_2, MSG_TYPE, TargetSys, CmdId (uint16), Param (int16), CRC16 (uint16)
    payload = struct.pack("<BBBBHh", MAGIC_1, MAGIC_2, MSG_TYPE_COMMAND, 1, cmd_id, param)
    crc = compute_crc16(payload)
    return payload + struct.pack("<H", crc)

class WearableEmulator:
    def __init__(self):
        self.sock = socket.socket(socket.AF_INET, socket.SOCK_DGRAM)
        self.sock.setsockopt(socket.SOL_SOCKET, socket.SO_REUSEADDR, 1)
        try:
            self.sock.setsockopt(socket.SOL_SOCKET, 15, 1) # SO_REUSEPORT
        except:
            pass
        self.sock.bind(("", PORT))
        self.running = True
        self.latest_telemetry = None
        self.packets_rx = 0
        self.cmds_tx = 0
        self.last_ack = "Standby"
        self.target_addr = ("127.0.0.1", PORT)

    def listen_loop(self):
        while self.running:
            try:
                data, addr = self.sock.recvfrom(512)
                if not data:
                    continue

                if len(data) >= 32 and data[0] == MAGIC_1 and data[1] == MAGIC_2 and data[2] == MSG_TYPE_TELEMETRY:
                    if verify_crc(data[:32]):
                        self.packets_rx += 1
                        self.target_addr = addr
                        self.parse_telemetry(data[:32])
                elif len(data) >= 10 and data[0] == MAGIC_1 and data[1] == MAGIC_2 and data[2] == MSG_TYPE_ACK:
                    if verify_crc(data[:10]):
                        res_code, cmd_id = data[3], struct.unpack("<H", data[4:6])[0]
                        res_str = "SUCCESS" if res_code == 0 else f"ERROR({res_code})"
                        self.last_ack = f"ACK Received: CMD #{cmd_id} -> {res_str}"
            except Exception as e:
                time.sleep(0.1)

    def parse_telemetry(self, buf: bytes):
        flags = buf[3]
        armed = bool(flags & 0x01)
        connected = bool(flags & 0x02)
        gps_code = (flags >> 2) & 0x07

        mode_id = buf[4]
        bat_pct = struct.unpack("b", buf[5:6])[0]
        bat_mv = struct.unpack("<H", buf[6:8])[0]
        alt_rel_dm = struct.unpack("<h", buf[8:10])[0]
        alt_msl_dm = struct.unpack("<h", buf[10:12])[0]
        speed_cms = struct.unpack("<H", buf[12:14])[0]
        climb_cms = struct.unpack("<h", buf[14:16])[0]
        heading = struct.unpack("<H", buf[16:18])[0]
        lat_e7 = struct.unpack("<i", buf[18:22])[0]
        lon_e7 = struct.unpack("<i", buf[22:26])[0]
        sats = buf[26]
        seq = buf[27]
        wp = buf[28]
        throttle = buf[29]

        self.latest_telemetry = {
            "armed": armed,
            "connected": connected,
            "gps": GPS_FIX_NAMES.get(gps_code, "No GPS"),
            "mode": MODE_NAMES.get(mode_id, f"MODE_{mode_id}"),
            "bat_pct": bat_pct,
            "bat_v": bat_mv / 1000.0,
            "alt_rel": alt_rel_dm / 10.0,
            "alt_msl": alt_msl_dm / 10.0,
            "speed_kmh": (speed_cms / 100.0) * 3.6,
            "climb": climb_cms / 100.0,
            "heading": heading,
            "lat": lat_e7 / 1e7,
            "lon": lon_e7 / 1e7,
            "sats": sats,
            "seq": seq,
            "wp": wp,
            "throttle": throttle,
            "time": time.time()
        }

    def send_command(self, cmd_id: int, param: int = 0):
        packet = build_command_packet(cmd_id, param)
        self.sock.sendto(packet, ("127.0.0.1", PORT))
        self.cmds_tx += 1
        self.last_ack = f"Command #{cmd_id} Sent..."

    def render_oled(self):
        t = self.latest_telemetry
        os.system('clear' if os.name == 'posix' else 'cls')
        print("═" * 56)
        print("   ⌚ VIRA LILYGO T3 WEARABLE CONTROLLER (EMULATOR)")
        print("═" * 56)

        if not t or (time.time() - t["time"] > 5.0):
            print("  ┌──────────────────────────────────────────────────┐")
            print("  │            WAITING FOR LORA TELEMETRY...        │")
            print("  │     Pastikan VIRA.Lite sedang berjalan di PC     │")
            print("  │               (UDP Port: 14555)                  │")
            print("  └──────────────────────────────────────────────────┘")
        else:
            arm_str = "● ARMED" if t["armed"] else "○ DISARM"
            link_str = "LINK: OK" if t["connected"] else "LINK: LOST"

            print(f"  ┌──────────────────────────────────────────────────┐")
            print(f"  │ {arm_str:<12} {t['bat_pct']:>3}% {t['bat_v']:.1f}V       {link_str:>16} │")
            print(f"  │ ┌──────────────────────────────────────────────┐ │")
            print(f"  │ │              [ {t['mode']:^12} ]             │ │")
            print(f"  │ └──────────────────────────────────────────────┘ │")
            print(f"  │  ALT: {t['alt_rel']:>5.1f}m (MSL {t['alt_msl']:>4.0f}m)    SPD: {t['speed_kmh']:>5.1f} km/h   │")
            print(f"  │  CLB: {t['climb']:>+5.1f}m/s             THR: {t['throttle']:>3}%  WP: #{t['wp']}      │")
            print(f"  │  GPS: {t['gps']} ({t['sats']} Sats)       HDG: {t['heading']:>3}°            │")
            print(f"  │  POS: {t['lat']:.6f}, {t['lon']:.6f}                 │")
            print(f"  └──────────────────────────────────────────────────┘")

        print(f"  RX Packets : {self.packets_rx:<8} | TX Commands: {self.cmds_tx}")
        print(f"  Status/Ack : {self.last_ack}")
        print("─" * 56)
        print("  QUICK ACTION KEYS:")
        print("  [1] ARM Drone          [2] DISARM Drone")
        print("  [3] Return Home (RTL)  [4] Takeoff (15m)")
        print("  [5] Land Now           [6] Mode AUTO")
        print("  [7] Mode LOITER        [8] Start Mission")
        print("  [9] Pause Mission      [0] Emergency Motor Cut")
        print("  [q] Keluar Emulator")
        print("─" * 56)

def main():
    emu = WearableEmulator()
    listener = threading.Thread(target=emu.listen_loop, daemon=True)
    listener.start()

    print("Memulai VIRA Wearable Emulator di port 14555...")
    time.sleep(0.5)

    try:
        import tty, termios
        fd = sys.stdin.fileno()
        old_settings = termios.tcgetattr(fd)
        tty.setcbreak(fd)
        is_raw = True
    except:
        is_raw = False

    last_render = 0
    try:
        while True:
            now = time.time()
            if now - last_render >= 0.3:
                emu.render_oled()
                last_render = now

            if is_raw:
                import select
                r, _, _ = select.select([sys.stdin], [], [], 0.05)
                if r:
                    ch = sys.stdin.read(1)
                    if ch == '1': emu.send_command(CMD_ARM)
                    elif ch == '2': emu.send_command(CMD_DISARM)
                    elif ch == '3': emu.send_command(CMD_RTL)
                    elif ch == '4': emu.send_command(CMD_TAKEOFF, 15)
                    elif ch == '5': emu.send_command(CMD_LAND)
                    elif ch == '6': emu.send_command(CMD_SET_MODE, 4) # AUTO
                    elif ch == '7': emu.send_command(CMD_SET_MODE, 5) # LOITER
                    elif ch == '8': emu.send_command(CMD_START_MISSION)
                    elif ch == '9': emu.send_command(CMD_PAUSE_MISSION)
                    elif ch == '0': emu.send_command(CMD_FORCE_DISARM)
                    elif ch == 'q': break
            else:
                time.sleep(0.2)
    finally:
        if is_raw:
            termios.tcsetattr(fd, termios.TCSADRAIN, old_settings)
        emu.running = False
        print("\nEmulator selesai.")

if __name__ == "__main__":
    main()
