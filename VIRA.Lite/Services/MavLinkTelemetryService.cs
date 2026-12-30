using System;
using System.Buffers.Binary;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace VIRA.Lite.Services;

/// <summary>
/// Layanan pengumpul dan parser telemetri MAVLink untuk EAGLE GCS di VIRA Lite.
/// Mendengarkan paket MAVLink v1 / v2 melalui UDP (port 14550) secara non-blocking
/// dan mengekstrak semua data penting drone (Heartbeat, Mode, Baterai, Alt, Speed, GPS, IMU, Waypoint).
/// </summary>
public class MavLinkTelemetryService : BackgroundService
{
    private readonly ILogger<MavLinkTelemetryService> _logger;
    private readonly EcosystemLauncherService _ecosystem;
    private static Process? _simProc;

    private readonly object _lock = new();
    private readonly EagleTelemetryModel _telemetry = new();
    private IPEndPoint? _lastDroneEndpoint;
    private Socket? _udpSocket;

    public MavLinkTelemetryService(
        ILogger<MavLinkTelemetryService> logger,
        EcosystemLauncherService ecosystem)
    {
        _logger = logger;
        _ecosystem = ecosystem;
    }

    public EagleTelemetryModel GetLatestTelemetry()
    {
        lock (_lock)
        {
            var isHeartbeatFresh = (DateTime.UtcNow - _telemetry.LastHeartbeatUtc).TotalSeconds < 6.0;
            _telemetry.IsConnected = isHeartbeatFresh;
            _telemetry.LastUpdateUtc = DateTime.UtcNow;

            // Deep clone / return current snapshot
            return new EagleTelemetryModel
            {
                IsConnected = _telemetry.IsConnected,
                Armed = _telemetry.Armed,
                FlightMode = _telemetry.FlightMode,
                VehicleType = _telemetry.VehicleType,
                BatteryPercent = _telemetry.BatteryPercent,
                BatteryVoltage = _telemetry.BatteryVoltage,
                BatteryCurrent = _telemetry.BatteryCurrent,
                AltitudeRelative = _telemetry.AltitudeRelative,
                AltitudeMsl = _telemetry.AltitudeMsl,
                GroundSpeed = _telemetry.GroundSpeed,
                AirSpeed = _telemetry.AirSpeed,
                ClimbRate = _telemetry.ClimbRate,
                ThrottlePercent = _telemetry.ThrottlePercent,
                Heading = _telemetry.Heading,
                Roll = _telemetry.Roll,
                Pitch = _telemetry.Pitch,
                GpsFixType = _telemetry.GpsFixType,
                SatellitesVisible = _telemetry.SatellitesVisible,
                Hdop = _telemetry.Hdop,
                Latitude = _telemetry.Latitude,
                Longitude = _telemetry.Longitude,
                CurrentWaypoint = _telemetry.CurrentWaypoint,
                SignalStrength = _telemetry.SignalStrength,
                LastStatusText = _telemetry.LastStatusText,
                LastHeartbeatUtc = _telemetry.LastHeartbeatUtc,
                LastUpdateUtc = _telemetry.LastUpdateUtc
            };
        }
    }

    public string GetLatestTelemetryJson()
    {
        var model = GetLatestTelemetry();
        var options = new JsonSerializerOptions { WriteIndented = false };
        return JsonSerializer.Serialize(model, options);
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        _logger.LogInformation("[EagleTelemetry] Memulai MAVLink listener service...");

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                using var socket = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp);
                socket.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.ReuseAddress, true);

                // SO_REUSEPORT di Linux
                if (RuntimeInformation.IsOSPlatform(OSPlatform.Linux))
                {
                    try
                    {
                        socket.SetSocketOption(SocketOptionLevel.Socket, (SocketOptionName)15, 1);
                    }
                    catch { }
                }

                socket.Bind(new IPEndPoint(IPAddress.Any, 14550));
                socket.ReceiveTimeout = 2000;
                _udpSocket = socket;

                _logger.LogInformation("[EagleTelemetry] MAVLink UDP listener aktif di 0.0.0.0:14550");

                byte[] buffer = new byte[4096];
                EndPoint remoteEP = new IPEndPoint(IPAddress.Any, 0);

                while (!stoppingToken.IsCancellationRequested)
                {
                    try
                    {
                        var res = await socket.ReceiveFromAsync(new ArraySegment<byte>(buffer), SocketFlags.None, remoteEP);
                        if (res.ReceivedBytes > 0)
                        {
                            _lastDroneEndpoint = res.RemoteEndPoint as IPEndPoint;
                            ParseMavLinkPacket(buffer, res.ReceivedBytes);
                        }
                    }
                    catch (SocketException ex) when (ex.SocketErrorCode == SocketError.TimedOut)
                    {
                        // Timeout normal
                        continue;
                    }
                }
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "[EagleTelemetry] Error pada UDP socket MAVLink. Menunggu 3s...");
                await Task.Delay(3000, stoppingToken);
            }
        }
    }

    private void ParseMavLinkPacket(byte[] buffer, int length)
    {
        int offset = 0;
        while (offset < length)
        {
            byte magic = buffer[offset];
            if (magic == 0xFE) // MAVLink v1
            {
                if (offset + 6 > length) break;
                int payloadLen = buffer[offset + 1];
                int totalLen = 6 + payloadLen + 2;
                if (offset + totalLen > length) break;

                byte sysId = buffer[offset + 3];
                byte compId = buffer[offset + 4];
                byte msgId = buffer[offset + 5];

                HandleMavLinkMessage(msgId, buffer, offset + 6, payloadLen);
                offset += totalLen;
            }
            else if (magic == 0xFD) // MAVLink v2
            {
                if (offset + 10 > length) break;
                int payloadLen = buffer[offset + 1];
                int totalLen = 10 + payloadLen + 2;
                if (offset + totalLen > length) break;

                uint msgId = (uint)(buffer[offset + 7] | (buffer[offset + 8] << 8) | (buffer[offset + 9] << 16));

                HandleMavLinkMessage((int)msgId, buffer, offset + 10, payloadLen);
                offset += totalLen;
            }
            else
            {
                offset++;
            }
        }
    }

    private void HandleMavLinkMessage(int msgId, byte[] payload, int offset, int length)
    {
        lock (_lock)
        {
            switch (msgId)
            {
                case 0: // HEARTBEAT
                    if (length >= 9)
                    {
                        uint customMode = BinaryPrimitives.ReadUInt32LittleEndian(payload.AsSpan(offset, 4));
                        byte type = payload[offset + 4];
                        byte autopilot = payload[offset + 5];
                        byte baseMode = payload[offset + 6];

                        _telemetry.Armed = (baseMode & 0x80) != 0;
                        _telemetry.VehicleType = ResolveVehicleType(type);
                        _telemetry.FlightMode = ResolveFlightMode(customMode, type);
                        _telemetry.LastHeartbeatUtc = DateTime.UtcNow;
                        _telemetry.IsConnected = true;
                    }
                    break;

                case 1: // SYS_STATUS
                    if (length >= 31)
                    {
                        ushort voltMv = BinaryPrimitives.ReadUInt16LittleEndian(payload.AsSpan(offset + 14, 2));
                        short currCa = BinaryPrimitives.ReadInt16LittleEndian(payload.AsSpan(offset + 16, 2));
                        sbyte rem = (sbyte)payload[offset + 30];

                        if (voltMv > 0) _telemetry.BatteryVoltage = (float)Math.Round(voltMv / 1000.0f, 2);
                        if (currCa >= 0) _telemetry.BatteryCurrent = (float)Math.Round(currCa / 100.0f, 2);
                        if (rem >= 0) _telemetry.BatteryPercent = rem;
                    }
                    break;

                case 33: // GLOBAL_POSITION_INT
                    if (length >= 28)
                    {
                        int lat = BinaryPrimitives.ReadInt32LittleEndian(payload.AsSpan(offset + 4, 4));
                        int lon = BinaryPrimitives.ReadInt32LittleEndian(payload.AsSpan(offset + 8, 4));
                        int altMsl = BinaryPrimitives.ReadInt32LittleEndian(payload.AsSpan(offset + 12, 4));
                        int altRel = BinaryPrimitives.ReadInt32LittleEndian(payload.AsSpan(offset + 16, 4));
                        ushort hdg = BinaryPrimitives.ReadUInt16LittleEndian(payload.AsSpan(offset + 26, 2));

                        _telemetry.Latitude = Math.Round(lat / 1e7, 7);
                        _telemetry.Longitude = Math.Round(lon / 1e7, 7);
                        _telemetry.AltitudeMsl = (float)Math.Round(altMsl / 1000.0f, 1);
                        _telemetry.AltitudeRelative = (float)Math.Round(altRel / 1000.0f, 1);
                        if (hdg != 65535) _telemetry.Heading = (float)Math.Round(hdg / 100.0f, 1);
                    }
                    break;

                case 24: // GPS_RAW_INT
                    if (length >= 30)
                    {
                        ushort eph = BinaryPrimitives.ReadUInt16LittleEndian(payload.AsSpan(offset + 20, 2));
                        byte fixType = payload[offset + 28];
                        byte sats = payload[offset + 29];

                        _telemetry.SatellitesVisible = sats;
                        _telemetry.Hdop = eph < 65535 ? (float)Math.Round(eph / 100.0f, 2) : 0f;
                        _telemetry.GpsFixType = fixType switch
                        {
                            2 => "2D Fix",
                            3 => "3D Fix",
                            4 => "DGPS Fix",
                            5 => "RTK Float",
                            6 => "RTK Fixed",
                            _ => "No Fix"
                        };
                    }
                    break;

                case 74: // VFR_HUD
                    if (length >= 20)
                    {
                        float airSpeed = BinaryPrimitives.ReadSingleLittleEndian(payload.AsSpan(offset, 4));
                        float groundSpeed = BinaryPrimitives.ReadSingleLittleEndian(payload.AsSpan(offset + 4, 4));
                        float alt = BinaryPrimitives.ReadSingleLittleEndian(payload.AsSpan(offset + 8, 4));
                        float climb = BinaryPrimitives.ReadSingleLittleEndian(payload.AsSpan(offset + 12, 4));
                        short heading = BinaryPrimitives.ReadInt16LittleEndian(payload.AsSpan(offset + 16, 2));
                        ushort throttle = BinaryPrimitives.ReadUInt16LittleEndian(payload.AsSpan(offset + 18, 2));

                        _telemetry.AirSpeed = (float)Math.Round(airSpeed, 1);
                        _telemetry.GroundSpeed = (float)Math.Round(groundSpeed, 1);
                        _telemetry.ClimbRate = (float)Math.Round(climb, 1);
                        _telemetry.Heading = heading >= 0 ? heading : _telemetry.Heading;
                        _telemetry.ThrottlePercent = throttle;
                        if (_telemetry.AltitudeRelative == 0 && alt != 0) _telemetry.AltitudeRelative = (float)Math.Round(alt, 1);
                    }
                    break;

                case 30: // ATTITUDE
                    if (length >= 28)
                    {
                        float rollRad = BinaryPrimitives.ReadSingleLittleEndian(payload.AsSpan(offset + 4, 4));
                        float pitchRad = BinaryPrimitives.ReadSingleLittleEndian(payload.AsSpan(offset + 8, 4));
                        float yawRad = BinaryPrimitives.ReadSingleLittleEndian(payload.AsSpan(offset + 12, 4));

                        _telemetry.Roll = (float)Math.Round(rollRad * 180.0f / Math.PI, 1);
                        _telemetry.Pitch = (float)Math.Round(pitchRad * 180.0f / Math.PI, 1);
                    }
                    break;

                case 42: // MISSION_CURRENT
                    if (length >= 2)
                    {
                        ushort seq = BinaryPrimitives.ReadUInt16LittleEndian(payload.AsSpan(offset, 2));
                        _telemetry.CurrentWaypoint = seq;
                    }
                    break;

                case 253: // STATUSTEXT
                    if (length >= 2)
                    {
                        int textLen = Math.Min(length - 1, 50);
                        string txt = Encoding.ASCII.GetString(payload, offset + 1, textLen).TrimEnd('\0', ' ');
                        if (!string.IsNullOrWhiteSpace(txt))
                        {
                            _telemetry.LastStatusText = txt;
                        }
                    }
                    break;
            }
        }
    }

    public async Task<string> ExecuteCommandAsync(string command)
    {
        var policyError = DroneCommandPolicy.Validate(command);
        if (policyError != null) return "DITOLAK: " + policyError;

        var cmd = command?.Trim().ToLowerInvariant() ?? "";

        if (cmd == "telemetry" || cmd == "get_telemetry" || cmd == "status")
        {
            return GetLatestTelemetryJson();
        }

        if (cmd == "start" || cmd == "start_eagle")
        {
            return await _ecosystem.StartEagleAsync();
        }

        if (cmd == "stop" || cmd == "stop_eagle")
        {
            return await _ecosystem.StopEagleAsync();
        }

        if (cmd == "sim" || cmd == "start_sim" || cmd == "simulate")
        {
            return StartSimulator();
        }

        if (cmd == "sim_stop" || cmd == "stop_sim")
        {
            return StopSimulator();
        }

        // MAVLink direct commands
        if (cmd == "arm")
        {
            SendMavCommandLong(400, 1.0f); // MAV_CMD_COMPONENT_ARM_DISARM
            return "Perintah ARM dikirim ke Drone via MAVLink UDP.";
        }

        if (cmd == "disarm")
        {
            SendMavCommandLong(400, 0.0f); // MAV_CMD_COMPONENT_ARM_DISARM
            return "Perintah DISARM dikirim ke Drone via MAVLink UDP.";
        }

        if (cmd == "force_arm")
        {
            SendMavCommandLong(400, 1.0f, 21196.0f); // Force ARM override
            return "Perintah FORCE ARM (Override) dikirim ke Drone via MAVLink UDP.";
        }

        if (cmd == "force_disarm" || cmd == "emergency_disarm")
        {
            SendMavCommandLong(400, 0.0f, 21196.0f); // Force DISARM override
            return "Perintah FORCE DISARM (Emergency Stop) dikirim ke Drone via MAVLink UDP.";
        }

        if (cmd == "rtl")
        {
            bool isPlane = _telemetry.VehicleType.Contains("Plane", StringComparison.OrdinalIgnoreCase) ||
                           _telemetry.VehicleType.Contains("Fixed Wing", StringComparison.OrdinalIgnoreCase) ||
                           _telemetry.VehicleType.Contains("VTOL", StringComparison.OrdinalIgnoreCase);
            uint customMode = GetCustomMode("RTL", isPlane);
            SendMavCommandLong(176, 1.0f, (float)customMode);
            SendMavCommandLong(20, 0f); // MAV_CMD_NAV_RETURN_TO_LAUNCH
            return "Perintah RTL (Return to Launch) dikirim ke Drone via MAVLink UDP.";
        }

        if (cmd.StartsWith("takeoff"))
        {
            float alt = 15.0f;
            if (cmd.Contains(':'))
            {
                var parts = cmd.Split(':');
                if (parts.Length > 1 && float.TryParse(parts[1], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float parsedAlt))
                {
                    alt = parsedAlt;
                }
            }
            SendMavCommandLong(22, 0f, 0f, 0f, 0f, 0f, 0f, alt); // MAV_CMD_NAV_TAKEOFF
            return $"Perintah TAKEOFF ke ketinggian {alt:F0}m dikirim ke Drone via MAVLink UDP.";
        }

        if (cmd == "land")
        {
            bool isPlane = _telemetry.VehicleType.Contains("Plane", StringComparison.OrdinalIgnoreCase) ||
                           _telemetry.VehicleType.Contains("Fixed Wing", StringComparison.OrdinalIgnoreCase) ||
                           _telemetry.VehicleType.Contains("VTOL", StringComparison.OrdinalIgnoreCase);
            uint customMode = GetCustomMode("LAND", isPlane);
            SendMavCommandLong(176, 1.0f, (float)customMode);
            SendMavCommandLong(21, 0f); // MAV_CMD_NAV_LAND
            return "Perintah LAND dikirim ke Drone via MAVLink UDP.";
        }

        if (cmd == "start_mission" || cmd == "mission_start")
        {
            bool isPlane = _telemetry.VehicleType.Contains("Plane", StringComparison.OrdinalIgnoreCase) ||
                           _telemetry.VehicleType.Contains("Fixed Wing", StringComparison.OrdinalIgnoreCase) ||
                           _telemetry.VehicleType.Contains("VTOL", StringComparison.OrdinalIgnoreCase);
            uint autoMode = GetCustomMode("AUTO", isPlane);
            SendMavCommandLong(176, 1.0f, (float)autoMode);
            SendMavCommandLong(300, 0f, 0f); // MAV_CMD_MISSION_START
            return "Perintah START MISSION (Mode AUTO) dikirim ke Drone via MAVLink UDP.";
        }

        if (cmd == "pause_mission" || cmd == "mission_pause" || cmd == "pause" || cmd == "hold")
        {
            bool isPlane = _telemetry.VehicleType.Contains("Plane", StringComparison.OrdinalIgnoreCase) ||
                           _telemetry.VehicleType.Contains("Fixed Wing", StringComparison.OrdinalIgnoreCase) ||
                           _telemetry.VehicleType.Contains("VTOL", StringComparison.OrdinalIgnoreCase);
            uint loiterMode = GetCustomMode("LOITER", isPlane);
            SendMavCommandLong(176, 1.0f, (float)loiterMode);
            SendMavCommandLong(193, 0f); // MAV_CMD_DO_PAUSE_CONTINUE (0 = pause)
            return "Perintah PAUSE MISSION (Mode LOITER) dikirim ke Drone via MAVLink UDP.";
        }

        if (cmd == "continue_mission" || cmd == "mission_continue" || cmd == "continue" || cmd == "resume")
        {
            bool isPlane = _telemetry.VehicleType.Contains("Plane", StringComparison.OrdinalIgnoreCase) ||
                           _telemetry.VehicleType.Contains("Fixed Wing", StringComparison.OrdinalIgnoreCase) ||
                           _telemetry.VehicleType.Contains("VTOL", StringComparison.OrdinalIgnoreCase);
            uint autoMode = GetCustomMode("AUTO", isPlane);
            SendMavCommandLong(176, 1.0f, (float)autoMode);
            SendMavCommandLong(193, 1f); // MAV_CMD_DO_PAUSE_CONTINUE (1 = continue)
            return "Perintah CONTINUE MISSION dikirim ke Drone via MAVLink UDP.";
        }

        if (cmd.StartsWith("mode:") || cmd.StartsWith("set_mode:"))
        {
            var modeName = cmd.Substring(cmd.IndexOf(':') + 1).Trim().ToUpperInvariant();
            bool isPlane = _telemetry.VehicleType.Contains("Plane", StringComparison.OrdinalIgnoreCase) ||
                           _telemetry.VehicleType.Contains("Fixed Wing", StringComparison.OrdinalIgnoreCase) ||
                           _telemetry.VehicleType.Contains("VTOL", StringComparison.OrdinalIgnoreCase);
            uint? customMode = TryGetCustomMode(modeName, isPlane);
            if (customMode == null)
                return $"DITOLAK: Mode '{modeName}' tidak dikenal untuk {( isPlane ? "pesawat" : "multirotor")} ini. Perintah tidak dikirim.";
            SendMavCommandLong(176, 1.0f, (float)customMode.Value);
            return $"Perintah Ubah Mode ke '{modeName}' (ID {customMode}) dikirim ke Drone via MAVLink UDP.";
        }

        if (cmd == "reboot" || cmd == "reboot_fcu")
        {
            SendMavCommandLong(246, 1.0f); // MAV_CMD_PREFLIGHT_REBOOT_SHUTDOWN (1 = reboot autopilot)
            return "Perintah REBOOT FCU dikirim ke Drone via MAVLink UDP.";
        }

        return $"Perintah Eagle '{command}' tidak dikenal.";
    }

    /// <summary>Mode internal yang pasti ada (AUTO/RTL/LAND/LOITER) — dipakai oleh perintah bawaan.</summary>
    private static uint GetCustomMode(string modeName, bool isPlane)
        => TryGetCustomMode(modeName, isPlane) ?? throw new InvalidOperationException($"Mode internal '{modeName}' tidak terpetakan.");

    /// <summary>Null bila mode tidak didukung wahana ini — JANGAN diam-diam jatuh ke AUTO.</summary>
    private static uint? TryGetCustomMode(string modeName, bool isPlane)
    {
        var upper = modeName.Trim().ToUpperInvariant();
        if (isPlane)
        {
            return upper switch
            {
                "MANUAL" => 0,
                "CIRCLE" => 1,
                "STABILIZE" => 2,
                "TRAINING" => 3,
                "ACRO" => 4,
                "FBWA" => 5,
                "FBWB" => 6,
                "CRUISE" => 7,
                "AUTOTUNE" => 8,
                "AUTO" => 10,
                "RTL" => 11,
                "LOITER" => 12,
                "TAKEOFF" => 13,
                "GUIDED" => 15,
                "QSTABILIZE" => 17,
                "QHOVER" => 18,
                "QLOITER" => 19,
                "QLAND" or "LAND" => 20,
                "QRTL" => 21,
                _ => (uint?)null
            };
        }
        else
        {
            return upper switch
            {
                "STABILIZE" => 0,
                "ACRO" => 1,
                "ALT_HOLD" => 2,
                "AUTO" => 3,
                "GUIDED" => 4,
                "LOITER" => 5,
                "RTL" => 6,
                "CIRCLE" => 7,
                "LAND" => 9,
                "DRIFT" => 11,
                "SPORT" => 13,
                "FLIP" => 14,
                "AUTOTUNE" => 15,
                "POSHOLD" => 16,
                "BRAKE" => 17,
                _ => (uint?)null
            };
        }
    }

    private void SendMavCommandLong(ushort commandId, float p1 = 0, float p2 = 0, float p3 = 0, float p4 = 0, float p5 = 0, float p6 = 0, float p7 = 0)
    {
        try
        {
            if (_udpSocket == null || _lastDroneEndpoint == null)
            {
                // Fallback default endpoint 127.0.0.1:14550
                _lastDroneEndpoint = new IPEndPoint(IPAddress.Loopback, 14550);
            }

            // Simple MAVLink v1 COMMAND_LONG packet (MsgId 76, length 33)
            byte[] packet = new byte[6 + 33 + 2];
            packet[0] = 0xFE; // Magic v1
            packet[1] = 33;   // Payload len
            packet[2] = 1;    // Seq
            packet[3] = 255;  // SysId GCS
            packet[4] = 190;  // CompId GCS
            packet[5] = 76;   // MsgId COMMAND_LONG

            int pOff = 6;
            BinaryPrimitives.WriteSingleLittleEndian(packet.AsSpan(pOff, 4), p1);
            BinaryPrimitives.WriteSingleLittleEndian(packet.AsSpan(pOff + 4, 4), p2);
            BinaryPrimitives.WriteSingleLittleEndian(packet.AsSpan(pOff + 8, 4), p3);
            BinaryPrimitives.WriteSingleLittleEndian(packet.AsSpan(pOff + 12, 4), p4);
            BinaryPrimitives.WriteSingleLittleEndian(packet.AsSpan(pOff + 16, 4), p5);
            BinaryPrimitives.WriteSingleLittleEndian(packet.AsSpan(pOff + 20, 4), p6);
            BinaryPrimitives.WriteSingleLittleEndian(packet.AsSpan(pOff + 24, 4), p7);
            BinaryPrimitives.WriteUInt16LittleEndian(packet.AsSpan(pOff + 28, 2), commandId);
            packet[pOff + 30] = 1; // Target sys
            packet[pOff + 31] = 1; // Target comp
            packet[pOff + 32] = 0; // Confirmation

            // CRC-16 MAVLink calculation
            ushort crc = CalculateMavlinkCrc(packet, 1, 38);
            crc = AccumulateCrc(152, crc); // CRC extra for COMMAND_LONG
            BinaryPrimitives.WriteUInt16LittleEndian(packet.AsSpan(39, 2), crc);

            if (_udpSocket != null && _lastDroneEndpoint != null)
            {
                _udpSocket.SendTo(packet, _lastDroneEndpoint);
            }
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "[EagleTelemetry] Gagal kirim MAVLink command {Cmd}", commandId);
        }
    }

    private static ushort CalculateMavlinkCrc(byte[] buf, int start, int length)
    {
        ushort crc = 0xFFFF;
        for (int i = start; i < start + length; i++)
        {
            crc = AccumulateCrc(buf[i], crc);
        }
        return crc;
    }

    private static ushort AccumulateCrc(byte b, ushort crc)
    {
        byte ch = (byte)(b ^ (byte)(crc & 0x00FF));
        ch = (byte)(ch ^ (ch << 4));
        return (ushort)((crc >> 8) ^ (ch << 8) ^ (ch << 3) ^ (ch >> 4));
    }

    private string StartSimulator()
    {
        try
        {
            if (_simProc != null && !_simProc.HasExited)
            {
                return $"Simulator UAV MAVLink sudah aktif (PID: {_simProc.Id}).";
            }

            var simScript = "/home/fawwazfa/Program/Multi-code/uav_lora_simulator.py";
            if (!File.Exists(simScript))
            {
                var userHome = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
                simScript = Path.Combine(userHome, "Program", "Multi-code", "uav_lora_simulator.py");
            }

            if (!File.Exists(simScript))
            {
                return "Gagal menemukan script uav_lora_simulator.py.";
            }

            var psi = new ProcessStartInfo
            {
                FileName = "python3",
                Arguments = $"\"{simScript}\" --mavlink-host 127.0.0.1 --mavlink-port 14550 --lora-port /tmp/ttyLoraSim",
                WorkingDirectory = Path.GetDirectoryName(simScript)!,
                CreateNoWindow = true,
                UseShellExecute = false
            };

            _simProc = Process.Start(psi);
            return $"✅ Simulator UAV MAVLink berhasil dijalankan (PID: {_simProc?.Id}, Feed: UDP 14550) 🦅";
        }
        catch (Exception ex)
        {
            return $"Gagal menjalankan simulator: {ex.Message}";
        }
    }

    private string StopSimulator()
    {
        try
        {
            if (_simProc != null && !_simProc.HasExited)
            {
                _simProc.Kill(entireProcessTree: true);
                _simProc = null;
            }
            Process.Start("/bin/bash", "-c \"pkill -f uav_lora_simulator.py || true\"")?.WaitForExit(1000);
            return "🛑 Simulator UAV MAVLink dihentikan.";
        }
        catch (Exception ex)
        {
            return $"Gagal menghentikan simulator: {ex.Message}";
        }
    }

    private static string ResolveVehicleType(byte type) => type switch
    {
        1 => "Fixed Wing (Plane)",
        2 => "Quadcopter",
        3 => "Coaxial Helicopter",
        4 => "Helicopter",
        13 or 14 or 15 => "Hexacopter / Octacopter",
        19 or 20 or 21 => "VTOL Plane",
        10 => "Rover / Ground",
        11 => "Boat / Surface",
        12 => "Submarine",
        _ => "UAV System"
    };

    private static string ResolveFlightMode(uint customMode, byte type)
    {
        bool isPlane = type == 1 || (type >= 19 && type <= 21);
        if (isPlane)
        {
            return customMode switch
            {
                0 => "MANUAL",
                1 => "CIRCLE",
                2 => "STABILIZE",
                3 => "TRAINING",
                4 => "ACRO",
                5 => "FBWA",
                6 => "FBWB",
                7 => "CRUISE",
                8 => "AUTOTUNE",
                10 => "AUTO",
                11 => "RTL",
                12 => "LOITER",
                15 => "GUIDED",
                17 => "QSTABILIZE",
                18 => "QHOVER",
                19 => "QLOITER",
                20 => "QLAND",
                21 => "QRTL",
                _ => $"PLANE_{customMode}"
            };
        }
        else
        {
            return customMode switch
            {
                0 => "STABILIZE",
                1 => "ACRO",
                2 => "ALT_HOLD",
                3 => "AUTO",
                4 => "GUIDED",
                5 => "LOITER",
                6 => "RTL",
                7 => "CIRCLE",
                9 => "LAND",
                11 => "DRIFT",
                13 => "SPORT",
                14 => "FLIP",
                15 => "AUTOTUNE",
                16 => "POSHOLD",
                17 => "BRAKE",
                _ => $"COPTER_{customMode}"
            };
        }
    }
}

public class EagleTelemetryModel
{
    public bool IsConnected { get; set; }
    public bool Armed { get; set; }
    public string FlightMode { get; set; } = "STANDBY";
    public string VehicleType { get; set; } = "Fixed Wing / VTOL";
    public int BatteryPercent { get; set; } = -1;
    public float BatteryVoltage { get; set; }
    public float BatteryCurrent { get; set; }
    public float AltitudeRelative { get; set; }
    public float AltitudeMsl { get; set; }
    public float GroundSpeed { get; set; }
    public float AirSpeed { get; set; }
    public float ClimbRate { get; set; }
    public int ThrottlePercent { get; set; }
    public float Heading { get; set; }
    public float Roll { get; set; }
    public float Pitch { get; set; }
    public string GpsFixType { get; set; } = "No GPS";
    public int SatellitesVisible { get; set; }
    public float Hdop { get; set; }
    public double Latitude { get; set; }
    public double Longitude { get; set; }
    public int CurrentWaypoint { get; set; }
    public int SignalStrength { get; set; } = 100;
    public string LastStatusText { get; set; } = "Standby";
    public DateTime LastHeartbeatUtc { get; set; } = DateTime.MinValue;
    public DateTime LastUpdateUtc { get; set; } = DateTime.UtcNow;
}
