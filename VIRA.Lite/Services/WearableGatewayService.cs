using System;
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
/// Gateway jembatan telemetri &amp; quick command untuk perangkat wearable (LilyGO T3 ESP32 LoRa / BLE / WiFi).
/// Mentransmisikan paket biner ultra-kompak 32-byte ke Wearable dan menerima perintah aksi cepat 10-byte.
/// </summary>
public class WearableGatewayService : BackgroundService
{
    private readonly ILogger<WearableGatewayService> _logger;
    private readonly MavLinkTelemetryService _eagleTelemetry;
    private readonly VIRA.Lite.Models.LiteConfig _config;

    private Socket? _udpSocket;
    private byte _seqCounter = 0;
    private long _packetsSent = 0;
    private long _packetsReceived = 0;
    private long _commandsExecuted = 0;
    private DateTime _lastWearablePingUtc = DateTime.MinValue;
    private IPEndPoint? _lastClientEndpoint;

    public int Port { get; set; } = 14555;
    public bool IsBroadcasting { get; private set; }

    public WearableGatewayService(
        ILogger<WearableGatewayService> logger,
        MavLinkTelemetryService eagleTelemetry,
        Microsoft.Extensions.Options.IOptions<VIRA.Lite.Models.LiteConfig> config)
    {
        _logger = logger;
        _eagleTelemetry = eagleTelemetry;
        _config = config.Value;
    }

    public WearableGatewayStatusModel GetStatus()
    {
        return new WearableGatewayStatusModel
        {
            IsRunning = IsBroadcasting,
            Port = Port,
            PacketsSent = _packetsSent,
            PacketsReceived = _packetsReceived,
            CommandsExecuted = _commandsExecuted,
            LastWearableSeenUtc = _lastWearablePingUtc,
            LastClientAddress = _lastClientEndpoint?.ToString() ?? "None (Broadcast Mode)",
            ProtocolVersion = "VIRA-WEARABLE-v1.0 (32B Telemetry / 10B Command)"
        };
    }

    public string GetStatusJson()
    {
        return JsonSerializer.Serialize(GetStatus(), new JsonSerializerOptions { WriteIndented = false });
    }

    public string GetLatestPacketHex()
    {
        var model = _eagleTelemetry.GetLatestTelemetry();
        var packet = WearablePacketProtocol.PackTelemetry(model, _seqCounter);
        return Convert.ToHexString(packet);
    }

    public async Task<string> SimulateWearableCommandAsync(ushort commandId, short param = 0)
    {
        var cmdStr = WearablePacketProtocol.CommandToString(commandId, param);
        _logger.LogInformation("[WearableGateway] Simulasi perintah wearable: ID={Id}, Param={Param} -> {Cmd}", commandId, param, cmdStr);
        var denied = DroneCommandPolicy.ValidateUnauthenticated(cmdStr);
        if (denied != null)
        {
            _logger.LogWarning("[WearableGateway] Simulasi ditolak: {Reason}", denied);
            return denied;
        }
        _commandsExecuted++;
        return await _eagleTelemetry.ExecuteCommandAsync(cmdStr);
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!_config.EnableWearableGateway)
        {
            _logger.LogInformation("[WearableGateway] Dinonaktifkan (EnableWearableGateway=false) — port UDP tidak dibuka.");
            return;
        }
        _logger.LogInformation("[WearableGateway] Memulai Wearable Gateway di port UDP {Port}...", Port);

        try
        {
            _udpSocket = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp);
            _udpSocket.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.ReuseAddress, true);
            _udpSocket.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.Broadcast, true);

            if (RuntimeInformation.IsOSPlatform(OSPlatform.Linux))
            {
                try
                {
                    _udpSocket.SetSocketOption(SocketOptionLevel.Socket, (SocketOptionName)15, 1); // SO_REUSEPORT
                }
                catch { }
            }

            _udpSocket.Bind(new IPEndPoint(IPAddress.Any, Port));
            _udpSocket.ReceiveTimeout = 1000;
            IsBroadcasting = true;

            _logger.LogInformation("[WearableGateway] Socket aktif di 0.0.0.0:{Port} (Broadcast & Unicast)", Port);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "[WearableGateway] Gagal mengikat UDP socket port {Port}", Port);
            IsBroadcasting = false;
            return;
        }

        // Jalankan task penerima perintah masuk secara paralel
        var receiverTask = Task.Run(() => ReceiveLoopAsync(stoppingToken), stoppingToken);

        // Broadcast loop telemetri (1 Hz standby, 2 Hz saat terbang)
        var broadcastEndpoint = new IPEndPoint(IPAddress.Broadcast, Port);
        byte[] recvBuffer = new byte[512];

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                var telem = _eagleTelemetry.GetLatestTelemetry();
                _seqCounter++;

                byte[] packet = WearablePacketProtocol.PackTelemetry(telem, _seqCounter);

                // Kirim broadcast
                _udpSocket.SendTo(packet, broadcastEndpoint);
                _packetsSent++;

                // Jika ada client unicast yang baru saja mengirim perintah/ping, kirimkan juga langsung ke unicast
                if (_lastClientEndpoint != null && (DateTime.UtcNow - _lastWearablePingUtc).TotalSeconds < 30)
                {
                    try
                    {
                        _udpSocket.SendTo(packet, _lastClientEndpoint);
                    }
                    catch { }
                }

                // Kecepatan streaming: 500ms (2Hz) jika armed/terbang, 1000ms (1Hz) jika standby
                int delayMs = telem.Armed ? 500 : 1000;
                await Task.Delay(delayMs, stoppingToken);
            }
            catch (OperationCanceledException)
            {
                break;
            }
            catch (Exception ex)
            {
                _logger.LogWarning("[WearableGateway] Error pada loop pengiriman: {Msg}", ex.Message);
                await Task.Delay(2000, stoppingToken);
            }
        }

        IsBroadcasting = false;
        try { _udpSocket?.Close(); } catch { }
        await receiverTask;
    }

    private async Task ReceiveLoopAsync(CancellationToken stoppingToken)
    {
        byte[] buffer = new byte[512];
        EndPoint remoteEp = new IPEndPoint(IPAddress.Any, 0);

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                if (_udpSocket == null || !_udpSocket.IsBound)
                {
                    await Task.Delay(1000, stoppingToken);
                    continue;
                }

                int received = 0;
                try
                {
                    received = _udpSocket.ReceiveFrom(buffer, ref remoteEp);
                }
                catch (SocketException ex) when (ex.SocketErrorCode == SocketError.TimedOut)
                {
                    continue;
                }

                if (received <= 0) continue;

                _packetsReceived++;
                _lastWearablePingUtc = DateTime.UtcNow;
                if (remoteEp is IPEndPoint ipEp)
                {
                    _lastClientEndpoint = ipEp;
                }

                var data = buffer.AsSpan(0, received);

                // Cek apakah paket adalah format biner Wearable 10-Byte Command
                if (received >= WearablePacketProtocol.COMMAND_PACKET_LEN &&
                    data[0] == WearablePacketProtocol.MAGIC_1 &&
                    data[1] == WearablePacketProtocol.MAGIC_2 &&
                    data[2] == WearablePacketProtocol.MSG_TYPE_COMMAND)
                {
                    if (WearablePacketProtocol.TryUnpackCommand(data, out ushort cmdId, out short param, out byte targetSys))
                    {
                        var cmdStr = WearablePacketProtocol.CommandToString(cmdId, param);
                        _logger.LogInformation("[WearableGateway] Perintah diterima dari LilyGO Wearable ({Ep}): CmdId={Id}, Param={Param} -> {Cmd}",
                            remoteEp, cmdId, param, cmdStr);

                        // Jalur UDP tidak terautentikasi → hanya perintah aman yang boleh lewat.
                        var denied = DroneCommandPolicy.ValidateUnauthenticated(cmdStr);
                        if (denied != null)
                        {
                            _logger.LogWarning("[WearableGateway] Perintah ditolak dari {Ep}: {Reason}", remoteEp, denied);
                            _udpSocket.SendTo(WearablePacketProtocol.PackAck(cmdId, WearablePacketProtocol.ACK_ERROR, param), remoteEp);
                            continue;
                        }

                        _commandsExecuted++;
                        string resultText = await _eagleTelemetry.ExecuteCommandAsync(cmdStr);
                        _logger.LogInformation("[WearableGateway] Hasil eksekusi perintah wearable: {Result}", resultText);

                        // Kirimkan ACK kembali ke Wearable
                        byte[] ackPacket = WearablePacketProtocol.PackAck(cmdId, WearablePacketProtocol.ACK_SUCCESS, param);
                        _udpSocket.SendTo(ackPacket, remoteEp);
                    }
                    else
                    {
                        _logger.LogWarning("[WearableGateway] CRC / format perintah wearable tidak valid dari {Ep}", remoteEp);
                        byte[] ackError = WearablePacketProtocol.PackAck(0, WearablePacketProtocol.ACK_ERROR, 0);
                        _udpSocket.SendTo(ackError, remoteEp);
                    }
                }
                else if (received >= 2 && data[0] == '{')
                {
                    // Parsing micro-JSON fallback
                    try
                    {
                        string jsonStr = Encoding.UTF8.GetString(buffer, 0, received);
                        using var doc = JsonDocument.Parse(jsonStr);
                        if (doc.RootElement.TryGetProperty("cmd", out var cmdProp))
                        {
                            string cmd = cmdProp.GetString() ?? "";
                            _logger.LogInformation("[WearableGateway] Micro-JSON command: {Cmd}", cmd);
                            var denied = DroneCommandPolicy.ValidateUnauthenticated(cmd);
                            if (denied != null)
                            {
                                _logger.LogWarning("[WearableGateway] Micro-JSON ditolak dari {Ep}: {Reason}", remoteEp, denied);
                                _udpSocket.SendTo(Encoding.UTF8.GetBytes(
                                    JsonSerializer.Serialize(new { status = "denied", reason = denied })), remoteEp);
                                continue;
                            }
                            _commandsExecuted++;
                            var res = await _eagleTelemetry.ExecuteCommandAsync(cmd);

                            byte[] reply = Encoding.UTF8.GetBytes(
                                JsonSerializer.Serialize(new { status = "ok", result = res }));
                            _udpSocket.SendTo(reply, remoteEp);
                        }
                    }
                    catch (Exception ex)
                    {
                        _logger.LogWarning("[WearableGateway] Gagal parse micro-JSON dari {Ep}: {Msg}", remoteEp, ex.Message);
                    }
                }
            }
            catch (OperationCanceledException)
            {
                break;
            }
            catch (Exception ex)
            {
                _logger.LogWarning("[WearableGateway] Exception di listener: {Msg}", ex.Message);
                await Task.Delay(500, stoppingToken);
            }
        }
    }
}

public class WearableGatewayStatusModel
{
    public bool IsRunning { get; set; }
    public int Port { get; set; }
    public long PacketsSent { get; set; }
    public long PacketsReceived { get; set; }
    public long CommandsExecuted { get; set; }
    public DateTime LastWearableSeenUtc { get; set; }
    public string LastClientAddress { get; set; } = "";
    public string ProtocolVersion { get; set; } = "";
}
