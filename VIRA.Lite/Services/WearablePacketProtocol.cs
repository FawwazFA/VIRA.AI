using System;
using System.Buffers.Binary;
using System.Text;

namespace VIRA.Lite.Services;

/// <summary>
/// Protokol Biner Kompak Ultra-Low-Bandwidth (32 Byte) untuk Wearable LilyGO T3 / LoRa &amp; BLE.
/// Dirancang untuk transmisi cepat (&lt;70ms pada SF7 125kHz LoRa) dan hemat RAM mikroprosesor ESP32.
/// </summary>
public static class WearablePacketProtocol
{
    public const byte MAGIC_1 = 0xAA;
    public const byte MAGIC_2 = 0x55;

    public const byte MSG_TYPE_TELEMETRY = 0x01; // 32 bytes
    public const byte MSG_TYPE_COMMAND   = 0x02; // 10 bytes
    public const byte MSG_TYPE_ACK       = 0x03; // 10 bytes

    public const int TELEMETRY_PACKET_LEN = 32;
    public const int COMMAND_PACKET_LEN   = 10;
    public const int ACK_PACKET_LEN       = 10;

    // Command IDs
    public const ushort CMD_ARM              = 1;
    public const ushort CMD_DISARM           = 2;
    public const ushort CMD_RTL              = 3;
    public const ushort CMD_TAKEOFF          = 4;
    public const ushort CMD_LAND             = 5;
    public const ushort CMD_SET_MODE         = 6;
    public const ushort CMD_START_MISSION    = 7;
    public const ushort CMD_PAUSE_MISSION    = 8;
    public const ushort CMD_CONTINUE_MISSION = 9;
    public const ushort CMD_FORCE_ARM        = 10;
    public const ushort CMD_FORCE_DISARM     = 11;
    public const ushort CMD_REBOOT           = 12;

    // Ack Result Codes
    public const byte ACK_SUCCESS = 0x00;
    public const byte ACK_DENIED  = 0x01;
    public const byte ACK_ERROR   = 0x02;

    /// <summary>
    /// Menghitung CRC16-CCITT (Poly: 0x1021, Init: 0xFFFF).
    /// </summary>
    public static ushort ComputeCrc16(ReadOnlySpan<byte> data)
    {
        ushort crc = 0xFFFF;
        for (int i = 0; i < data.Length; i++)
        {
            crc ^= (ushort)(data[i] << 8);
            for (int j = 0; j < 8; j++)
            {
                if ((crc & 0x8000) != 0)
                    crc = (ushort)((crc << 1) ^ 0x1021);
                else
                    crc = (ushort)(crc << 1);
            }
        }
        return crc;
    }

    /// <summary>
    /// Memverifikasi integritas checksum paket.
    /// </summary>
    public static bool VerifyCrc(ReadOnlySpan<byte> packet)
    {
        if (packet.Length < 4) return false;
        ushort expected = BinaryPrimitives.ReadUInt16LittleEndian(packet.Slice(packet.Length - 2, 2));
        ushort computed = ComputeCrc16(packet.Slice(0, packet.Length - 2));
        return expected == computed;
    }

    /// <summary>
    /// Mengonversi model EagleTelemetryModel menjadi paket biner 32-byte.
    /// </summary>
    public static byte[] PackTelemetry(EagleTelemetryModel model, byte seq)
    {
        byte[] buffer = new byte[TELEMETRY_PACKET_LEN];

        buffer[0] = MAGIC_1;
        buffer[1] = MAGIC_2;
        buffer[2] = MSG_TYPE_TELEMETRY;

        // Flags byte (bit 0: Armed, bit 1: Connected, bits 2..4: GpsFix)
        byte flags = 0;
        if (model.Armed) flags |= 0x01;
        if (model.IsConnected) flags |= 0x02;
        byte gpsFixCode = MapGpsFixToCode(model.GpsFixType);
        flags |= (byte)((gpsFixCode & 0x07) << 2);
        buffer[3] = flags;

        // Flight Mode (1 byte)
        buffer[4] = MapFlightModeToId(model.FlightMode);

        // Battery percent (1 byte, signed -1..100)
        buffer[5] = (byte)Math.Clamp(model.BatteryPercent, -1, 100);

        // Battery voltage mV (2 bytes, e.g. 12600mV = 12.6V)
        ushort batMv = (ushort)Math.Clamp((int)(model.BatteryVoltage * 1000f), 0, 65535);
        BinaryPrimitives.WriteUInt16LittleEndian(buffer.AsSpan(6, 2), batMv);

        // Altitude relative dm (2 bytes, decimeters: 155 = 15.5m)
        short altRelDm = (short)Math.Clamp((int)(model.AltitudeRelative * 10f), -32768, 32767);
        BinaryPrimitives.WriteInt16LittleEndian(buffer.AsSpan(8, 2), altRelDm);

        // Altitude MSL dm (2 bytes)
        short altMslDm = (short)Math.Clamp((int)(model.AltitudeMsl * 10f), -32768, 32767);
        BinaryPrimitives.WriteInt16LittleEndian(buffer.AsSpan(10, 2), altMslDm);

        // Groundspeed cm/s (2 bytes, 1500 = 15.0 m/s)
        ushort speedCms = (ushort)Math.Clamp((int)(model.GroundSpeed * 100f), 0, 65535);
        BinaryPrimitives.WriteUInt16LittleEndian(buffer.AsSpan(12, 2), speedCms);

        // Climb rate cm/s (2 bytes signed)
        short climbCms = (short)Math.Clamp((int)(model.ClimbRate * 100f), -32768, 32767);
        BinaryPrimitives.WriteInt16LittleEndian(buffer.AsSpan(14, 2), climbCms);

        // Heading deg (2 bytes, 0..359)
        ushort heading = (ushort)Math.Clamp((int)model.Heading, 0, 359);
        BinaryPrimitives.WriteUInt16LittleEndian(buffer.AsSpan(16, 2), heading);

        // Latitude * 1e7 (4 bytes signed)
        int latE7 = (int)(model.Latitude * 1e7);
        BinaryPrimitives.WriteInt32LittleEndian(buffer.AsSpan(18, 4), latE7);

        // Longitude * 1e7 (4 bytes signed)
        int lonE7 = (int)(model.Longitude * 1e7);
        BinaryPrimitives.WriteInt32LittleEndian(buffer.AsSpan(22, 4), lonE7);

        // Satellites (1 byte)
        buffer[26] = (byte)Math.Clamp(model.SatellitesVisible, 0, 255);

        // Sequence number (1 byte)
        buffer[27] = seq;

        // Current Waypoint (1 byte)
        buffer[28] = (byte)Math.Clamp(model.CurrentWaypoint, 0, 255);

        // Throttle percent (1 byte)
        buffer[29] = (byte)Math.Clamp(model.ThrottlePercent, 0, 100);

        // CRC16 over bytes 0..29
        ushort crc = ComputeCrc16(buffer.AsSpan(0, 30));
        BinaryPrimitives.WriteUInt16LittleEndian(buffer.AsSpan(30, 2), crc);

        return buffer;
    }

    /// <summary>
    /// Membongkar paket 32-byte menjadi objek EagleTelemetryModel.
    /// </summary>
    public static bool TryUnpackTelemetry(ReadOnlySpan<byte> packet, out EagleTelemetryModel telemetry, out byte sequence)
    {
        telemetry = new EagleTelemetryModel();
        sequence = 0;

        if (packet.Length < TELEMETRY_PACKET_LEN) return false;
        if (packet[0] != MAGIC_1 || packet[1] != MAGIC_2 || packet[2] != MSG_TYPE_TELEMETRY) return false;
        if (!VerifyCrc(packet.Slice(0, TELEMETRY_PACKET_LEN))) return false;

        byte flags = packet[3];
        telemetry.Armed = (flags & 0x01) != 0;
        telemetry.IsConnected = (flags & 0x02) != 0;
        byte gpsFixCode = (byte)((flags >> 2) & 0x07);
        telemetry.GpsFixType = MapCodeToGpsFix(gpsFixCode);

        telemetry.FlightMode = MapIdToFlightMode(packet[4]);
        telemetry.BatteryPercent = (sbyte)packet[5];

        ushort batMv = BinaryPrimitives.ReadUInt16LittleEndian(packet.Slice(6, 2));
        telemetry.BatteryVoltage = batMv / 1000f;

        short altRelDm = BinaryPrimitives.ReadInt16LittleEndian(packet.Slice(8, 2));
        telemetry.AltitudeRelative = altRelDm / 10f;

        short altMslDm = BinaryPrimitives.ReadInt16LittleEndian(packet.Slice(10, 2));
        telemetry.AltitudeMsl = altMslDm / 10f;

        ushort speedCms = BinaryPrimitives.ReadUInt16LittleEndian(packet.Slice(12, 2));
        telemetry.GroundSpeed = speedCms / 100f;

        short climbCms = BinaryPrimitives.ReadInt16LittleEndian(packet.Slice(14, 2));
        telemetry.ClimbRate = climbCms / 100f;

        telemetry.Heading = BinaryPrimitives.ReadUInt16LittleEndian(packet.Slice(16, 2));

        int latE7 = BinaryPrimitives.ReadInt32LittleEndian(packet.Slice(18, 4));
        telemetry.Latitude = latE7 / 1e7;

        int lonE7 = BinaryPrimitives.ReadInt32LittleEndian(packet.Slice(22, 4));
        telemetry.Longitude = lonE7 / 1e7;

        telemetry.SatellitesVisible = packet[26];
        sequence = packet[27];
        telemetry.CurrentWaypoint = packet[28];
        telemetry.ThrottlePercent = packet[29];
        telemetry.LastUpdateUtc = DateTime.UtcNow;

        return true;
    }

    /// <summary>
    /// Membuat paket perintah 10-byte dari Wearable menuju VIRA/Drone.
    /// </summary>
    public static byte[] PackCommand(ushort commandId, short param = 0, byte targetSys = 1)
    {
        byte[] buffer = new byte[COMMAND_PACKET_LEN];
        buffer[0] = MAGIC_1;
        buffer[1] = MAGIC_2;
        buffer[2] = MSG_TYPE_COMMAND;
        buffer[3] = targetSys;

        BinaryPrimitives.WriteUInt16LittleEndian(buffer.AsSpan(4, 2), commandId);
        BinaryPrimitives.WriteInt16LittleEndian(buffer.AsSpan(6, 2), param);

        ushort crc = ComputeCrc16(buffer.AsSpan(0, 8));
        BinaryPrimitives.WriteUInt16LittleEndian(buffer.AsSpan(8, 2), crc);

        return buffer;
    }

    /// <summary>
    /// Membongkar paket perintah 10-byte dari Wearable.
    /// </summary>
    public static bool TryUnpackCommand(ReadOnlySpan<byte> packet, out ushort commandId, out short param, out byte targetSys)
    {
        commandId = 0;
        param = 0;
        targetSys = 0;

        if (packet.Length < COMMAND_PACKET_LEN) return false;
        if (packet[0] != MAGIC_1 || packet[1] != MAGIC_2 || packet[2] != MSG_TYPE_COMMAND) return false;
        if (!VerifyCrc(packet.Slice(0, COMMAND_PACKET_LEN))) return false;

        targetSys = packet[3];
        commandId = BinaryPrimitives.ReadUInt16LittleEndian(packet.Slice(4, 2));
        param = BinaryPrimitives.ReadInt16LittleEndian(packet.Slice(6, 2));

        return true;
    }

    /// <summary>
    /// Membuat paket konfirmasi ACK 10-byte untuk dikirimkan kembali ke Wearable.
    /// </summary>
    public static byte[] PackAck(ushort commandId, byte resultCode, short param = 0)
    {
        byte[] buffer = new byte[ACK_PACKET_LEN];
        buffer[0] = MAGIC_1;
        buffer[1] = MAGIC_2;
        buffer[2] = MSG_TYPE_ACK;
        buffer[3] = resultCode;

        BinaryPrimitives.WriteUInt16LittleEndian(buffer.AsSpan(4, 2), commandId);
        BinaryPrimitives.WriteInt16LittleEndian(buffer.AsSpan(6, 2), param);

        ushort crc = ComputeCrc16(buffer.AsSpan(0, 8));
        BinaryPrimitives.WriteUInt16LittleEndian(buffer.AsSpan(8, 2), crc);

        return buffer;
    }

    /// <summary>
    /// Membongkar paket ACK 10-byte.
    /// </summary>
    public static bool TryUnpackAck(ReadOnlySpan<byte> packet, out ushort commandId, out byte resultCode, out short param)
    {
        commandId = 0;
        resultCode = 0;
        param = 0;

        if (packet.Length < ACK_PACKET_LEN) return false;
        if (packet[0] != MAGIC_1 || packet[1] != MAGIC_2 || packet[2] != MSG_TYPE_ACK) return false;
        if (!VerifyCrc(packet.Slice(0, ACK_PACKET_LEN))) return false;

        resultCode = packet[3];
        commandId = BinaryPrimitives.ReadUInt16LittleEndian(packet.Slice(4, 2));
        param = BinaryPrimitives.ReadInt16LittleEndian(packet.Slice(6, 2));

        return true;
    }

    public static byte MapFlightModeToId(string? mode)
    {
        var m = mode?.Trim().ToUpperInvariant() ?? "";
        return m switch
        {
            "STANDBY" => 0,
            "MANUAL" => 1,
            "STABILIZE" or "QSTABILIZE" => 2,
            "ALT_HOLD" or "ALT-HOLD" or "ALTHOLD" => 3,
            "AUTO" => 4,
            "LOITER" or "QLOITER" => 5,
            "RTL" or "QRTL" => 6,
            "GUIDED" => 7,
            "LAND" or "QLAND" => 8,
            "CRUISE" => 9,
            "FBWA" => 10,
            "FBWB" => 11,
            "QHOVER" => 12,
            "POSHOLD" => 13,
            "BRAKE" => 14,
            _ => 255
        };
    }

    public static string MapIdToFlightMode(byte id)
    {
        return id switch
        {
            0 => "STANDBY",
            1 => "MANUAL",
            2 => "STABILIZE",
            3 => "ALT_HOLD",
            4 => "AUTO",
            5 => "LOITER",
            6 => "RTL",
            7 => "GUIDED",
            8 => "LAND",
            9 => "CRUISE",
            10 => "FBWA",
            11 => "FBWB",
            12 => "QHOVER",
            13 => "POSHOLD",
            14 => "BRAKE",
            _ => "UNKNOWN"
        };
    }

    public static byte MapGpsFixToCode(string? fix)
    {
        var f = fix?.ToLowerInvariant() ?? "";
        if (f.Contains("rtk")) return 5;
        if (f.Contains("dgps")) return 4;
        if (f.Contains("3d")) return 3;
        if (f.Contains("2d")) return 2;
        if (f.Contains("no fix")) return 1;
        return 0; // No GPS
    }

    public static string MapCodeToGpsFix(byte code)
    {
        return code switch
        {
            5 => "RTK Fix",
            4 => "DGPS Fix",
            3 => "3D Fix",
            2 => "2D Fix",
            1 => "No Fix",
            _ => "No GPS"
        };
    }

    /// <summary>
    /// Mengubah CommandId &amp; Param menjadi format string perintah Eagle MAVLink VIRA.
    /// </summary>
    public static string CommandToString(ushort commandId, short param)
    {
        return commandId switch
        {
            CMD_ARM => "arm",
            CMD_DISARM => "disarm",
            CMD_RTL => "rtl",
            CMD_TAKEOFF => param > 0 ? $"takeoff:{param}" : "takeoff",
            CMD_LAND => "land",
            CMD_SET_MODE => $"mode:{MapIdToFlightMode((byte)param)}",
            CMD_START_MISSION => "start_mission",
            CMD_PAUSE_MISSION => "pause_mission",
            CMD_CONTINUE_MISSION => "continue_mission",
            CMD_FORCE_ARM => "force_arm",
            CMD_FORCE_DISARM => "force_disarm",
            CMD_REBOOT => "reboot",
            _ => "unknown"
        };
    }
}
