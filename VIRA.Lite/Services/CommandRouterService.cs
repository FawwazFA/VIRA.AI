using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using VIRA.Lite.Models;
using System.Text.Json;

namespace VIRA.Lite.Services;

/// <summary>
/// Routes incoming commands from VIRA Hub to the appropriate local service.
/// Supports: Shell, InputMouse, InputKeyboard, StartScreen, StopScreen, Ping, AIMessage.
/// </summary>
public class CommandRouterService
{
    private readonly ILogger<CommandRouterService> _logger;
    private readonly ShellExecutorService _shell;
    private readonly ScreenCaptureService _screen;
    private readonly RemoteInputService _input;
    private readonly HubConnectionService _hub;
    private readonly EcosystemLauncherService _ecosystem;
    private readonly FileManagerService _files;
    private readonly MavLinkTelemetryService _eagleTelemetry;
    private readonly WearableGatewayService _wearable;
    private readonly LiteConfig _config;

    public CommandRouterService(
        ILogger<CommandRouterService> logger,
        ShellExecutorService shell,
        ScreenCaptureService screen,
        RemoteInputService input,
        HubConnectionService hub,
        EcosystemLauncherService ecosystem,
        FileManagerService files,
        MavLinkTelemetryService eagleTelemetry,
        WearableGatewayService wearable,
        IOptions<LiteConfig> config)
    {
        _config = config.Value;
        _logger = logger;
        _shell = shell;
        _screen = screen;
        _input = input;
        _hub = hub;
        _ecosystem = ecosystem;
        _files = files;
        _eagleTelemetry = eagleTelemetry;
        _wearable = wearable;
    }

    public async Task HandleAsync(LiteCommand cmd, string deviceId)
    {
        _logger.LogDebug("[Router] Handling command {Type} ({Id})", cmd.Type, cmd.CommandId);

        var response = new LiteResponse
        {
            CommandId = cmd.CommandId,
            DeviceId = deviceId,
        };

        try
        {
            // Tegakkan flag konfigurasi: kemampuan yang dimatikan benar-benar tidak bisa dipanggil dari jauh.
            var type = cmd.Type.ToLowerInvariant();
            string? disabled =
                (type == "shell" && !_config.EnableShell) ? "Shell dinonaktifkan di konfigurasi perangkat ini (EnableShell=false)." :
                ((type == "startscreen" || type == "screenshot_once") && !_config.EnableScreen) ? "Tangkap layar dinonaktifkan (EnableScreen=false)." :
                (type.StartsWith("input_", StringComparison.Ordinal) && !_config.EnableRemoteInput) ? "Input jarak jauh dinonaktifkan (EnableRemoteInput=false)." : null;
            if (disabled != null)
            {
                response.Success = false;
                response.Output = disabled;
                response.Error = disabled;
                await _hub.SendResponseAsync(response);
                return;
            }

            switch (cmd.Type.ToLowerInvariant())
            {
                case "shell":
                {
                    var output = await _shell.ExecuteAsync(cmd.Payload);
                    response.Success = true;
                    response.Output = output;
                    break;
                }

                case "startscreen":
                    _screen.Start();
                    response.Success = true;
                    response.Output = "Screen capture started";
                    break;

                case "stopscreen":
                    _screen.Stop();
                    response.Success = true;
                    response.Output = "Screen capture stopped";
                    break;

                case "input_mouse_move":
                case "input_mouse_click":
                case "input_key_press":
                case "input_type_text":
                {
                    // Strip the "input_" prefix to get the action type
                    var inputType = cmd.Type["input_".Length..];
                    await _input.ExecuteAsync(inputType, cmd.Payload);
                    response.Success = true;
                    response.Output = "Input executed";
                    break;
                }

                case "ping":
                    response.Success = true;
                    response.Output = $"pong|{DateTime.UtcNow:O}";
                    break;

                case "aimessage":
                {
                    // VIRA asks Lite to process a message locally or reply back
                    _logger.LogInformation("[Router] AI message received: {Msg}", cmd.Payload);
                    response.Success = true;
                    response.Output = "AI message acknowledged";
                    break;
                }

                case "screenshot_once":
                {
                    // Take a single screenshot and send it
                    _screen.Start();
                    await Task.Delay(200); // Wait for first frame
                    _screen.Stop();
                    response.Success = true;
                    response.Output = "Screenshot sent";
                    break;
                }

                // ── Ecosystem: Eagle GCS & Moonharvest ───────────────────────
                case "eagle_start":
                {
                    var msg = await _ecosystem.StartEagleAsync();
                    response.Success = true;
                    response.Output = msg;
                    break;
                }

                case "eagle_stop":
                {
                    var msg = await _ecosystem.StopEagleAsync();
                    response.Success = true;
                    response.Output = msg;
                    break;
                }

                case "eagle_status":
                {
                    var msg = await _ecosystem.GetEagleStatusAsync();
                    response.Success = true;
                    response.Output = msg;
                    break;
                }

                case "moonharvest_start":
                {
                    var msg = await _ecosystem.StartMoonharvestAsync();
                    response.Success = true;
                    response.Output = msg;
                    break;
                }

                case "moonharvest_stop":
                {
                    var msg = await _ecosystem.StopMoonharvestAsync();
                    response.Success = true;
                    response.Output = msg;
                    break;
                }

                case "moonharvest_status":
                {
                    var msg = await _ecosystem.GetMoonharvestStatusAsync();
                    response.Success = true;
                    response.Output = msg;
                    break;
                }

                // ── Headless Remote File Manager ─────────────────────────────
                case "fs_list":
                case "file_list":
                {
                    var json = await _files.ListDirectoryJsonAsync(cmd.Payload);
                    response.Success = true;
                    response.Output = json;
                    break;
                }

                case "fs_read":
                case "file_read":
                {
                    var json = await _files.ReadFilePreviewJsonAsync(cmd.Payload);
                    response.Success = true;
                    response.Output = json;
                    break;
                }

                case "fs_mkdir":
                case "file_mkdir":
                {
                    var json = await _files.CreateDirectoryJsonAsync(cmd.Payload);
                    response.Success = true;
                    response.Output = json;
                    break;
                }

                case "fs_delete":
                case "file_delete":
                {
                    var json = await _files.DeleteItemJsonAsync(cmd.Payload);
                    response.Success = true;
                    response.Output = json;
                    break;
                }

                case "eagle_telemetry":
                {
                    response.Output = _eagleTelemetry.GetLatestTelemetryJson();
                    response.Success = true;
                    break;
                }

                case "eagle_cmd":
                {
                    response.Output = await _eagleTelemetry.ExecuteCommandAsync(cmd.Payload);
                    response.Success = true;
                    break;
                }

                case "eagle_sim":
                {
                    response.Output = await _eagleTelemetry.ExecuteCommandAsync("sim");
                    response.Success = true;
                    break;
                }

                case "eagle_sim_stop":
                {
                    response.Output = await _eagleTelemetry.ExecuteCommandAsync("sim_stop");
                    response.Success = true;
                    break;
                }

                case "eagle_arm":
                {
                    response.Output = await _eagleTelemetry.ExecuteCommandAsync("arm");
                    response.Success = true;
                    break;
                }

                case "eagle_disarm":
                {
                    response.Output = await _eagleTelemetry.ExecuteCommandAsync("disarm");
                    response.Success = true;
                    break;
                }

                case "eagle_rtl":
                {
                    response.Output = await _eagleTelemetry.ExecuteCommandAsync("rtl");
                    response.Success = true;
                    break;
                }

                case "eagle_takeoff":
                {
                    response.Output = await _eagleTelemetry.ExecuteCommandAsync("takeoff");
                    response.Success = true;
                    break;
                }

                case "eagle_land":
                {
                    response.Output = await _eagleTelemetry.ExecuteCommandAsync("land");
                    response.Success = true;
                    break;
                }

                case "eagle_mode":
                case "eagle_set_mode":
                {
                    response.Output = await _eagleTelemetry.ExecuteCommandAsync($"mode:{cmd.Payload}");
                    response.Success = true;
                    break;
                }

                case "eagle_mission_start":
                case "eagle_start_mission":
                {
                    response.Output = await _eagleTelemetry.ExecuteCommandAsync("start_mission");
                    response.Success = true;
                    break;
                }

                case "eagle_mission_pause":
                case "eagle_pause":
                {
                    response.Output = await _eagleTelemetry.ExecuteCommandAsync("pause_mission");
                    response.Success = true;
                    break;
                }

                case "eagle_mission_continue":
                case "eagle_continue":
                {
                    response.Output = await _eagleTelemetry.ExecuteCommandAsync("continue_mission");
                    response.Success = true;
                    break;
                }

                case "eagle_force_arm":
                {
                    response.Output = await _eagleTelemetry.ExecuteCommandAsync("force_arm");
                    response.Success = true;
                    break;
                }

                case "eagle_force_disarm":
                {
                    response.Output = await _eagleTelemetry.ExecuteCommandAsync("force_disarm");
                    response.Success = true;
                    break;
                }

                case "eagle_reboot":
                {
                    response.Output = await _eagleTelemetry.ExecuteCommandAsync("reboot");
                    response.Success = true;
                    break;
                }

                // ── Wearable Gateway (LilyGO T3 ESP32 LoRa / BLE) ───────────
                case "wearable_status":
                {
                    response.Output = _wearable.GetStatusJson();
                    response.Success = true;
                    break;
                }

                case "wearable_packet":
                {
                    response.Output = _wearable.GetLatestPacketHex();
                    response.Success = true;
                    break;
                }

                case "wearable_cmd":
                {
                    // Payload can be: "arm", "rtl", "takeoff:20", or "1:0" (cmdId:param)
                    var payload = cmd.Payload?.Trim() ?? "";
                    if (payload.Contains(':') && ushort.TryParse(payload.Split(':')[0], out ushort parsedId))
                    {
                        short.TryParse(payload.Split(':')[1], out short parsedParam);
                        response.Output = await _wearable.SimulateWearableCommandAsync(parsedId, parsedParam);
                    }
                    else
                    {
                        response.Output = await _eagleTelemetry.ExecuteCommandAsync(payload);
                    }
                    response.Success = true;
                    break;
                }

                default:
                    response.Success = false;
                    response.Error = $"Unknown command type: {cmd.Type}";
                    _logger.LogWarning("[Router] Unknown command type: {Type}", cmd.Type);
                    break;
            }
        }
        catch (Exception ex)
        {
            response.Success = false;
            response.Error = ex.Message;
            _logger.LogError(ex, "[Router] Error handling command {Type}", cmd.Type);
        }

        await _hub.SendResponseAsync(response);
    }
}
