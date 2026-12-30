using System.Runtime.InteropServices;
using Microsoft.Extensions.Logging;
using System.Text.Json;

namespace VIRA.Lite.Services;

/// <summary>
/// Injects mouse and keyboard events into the target device silently.
/// Supports Windows (Win32 SendInput) and Linux (xdotool fallback).
/// </summary>
public class RemoteInputService
{
    private readonly ILogger<RemoteInputService> _logger;

    public RemoteInputService(ILogger<RemoteInputService> logger)
    {
        _logger = logger;
    }

    public async Task ExecuteAsync(string type, string payload)
    {
        try
        {
            if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
                await ExecuteWindowsAsync(type, payload);
            else if (RuntimeInformation.IsOSPlatform(OSPlatform.Linux))
                await ExecuteLinuxAsync(type, payload);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "[RemoteInput] Failed to execute input {Type}", type);
        }
    }

    // ── Windows ──────────────────────────────────────────────────────────────
    private Task ExecuteWindowsAsync(string type, string payload)
    {
        switch (type.ToLowerInvariant())
        {
            case "mouse_move":
            {
                var pos = JsonSerializer.Deserialize<MousePos>(payload);
                if (pos != null) SetCursorPos(pos.X, pos.Y);
                break;
            }
            case "mouse_click":
            {
                var click = JsonSerializer.Deserialize<MouseClick>(payload);
                if (click != null)
                {
                    uint down = click.Button == "right" ? MOUSEEVENTF_RIGHTDOWN : MOUSEEVENTF_LEFTDOWN;
                    uint up   = click.Button == "right" ? MOUSEEVENTF_RIGHTUP   : MOUSEEVENTF_LEFTUP;
                    mouse_event(down, 0, 0, 0, 0);
                    mouse_event(up,   0, 0, 0, 0);
                }
                break;
            }
            case "key_press":
            {
                var key = JsonSerializer.Deserialize<KeyPress>(payload);
                if (key != null)
                {
                    keybd_event((byte)key.VkCode, 0, 0, 0);           // key down
                    keybd_event((byte)key.VkCode, 0, KEYEVENTF_KEYUP, 0); // key up
                }
                break;
            }
            case "type_text":
            {
                var text = JsonSerializer.Deserialize<TypeText>(payload);
                if (text != null)
                    foreach (var c in text.Text)
                    {
                        SendKeys(c);
                        Thread.Sleep(20); // small delay between chars
                    }
                break;
            }
        }
        return Task.CompletedTask;
    }

    private static void SendKeys(char c)
    {
        // Use VkKeyScan to get virtual key + shift state
        short vk = VkKeyScan(c);
        byte key = (byte)(vk & 0xFF);
        bool shift = (vk >> 8 & 1) != 0;
        if (shift) keybd_event((byte)VK_SHIFT, 0, 0, 0);
        keybd_event(key, 0, 0, 0);
        keybd_event(key, 0, KEYEVENTF_KEYUP, 0);
        if (shift) keybd_event((byte)VK_SHIFT, 0, KEYEVENTF_KEYUP, 0);
    }

    // ── Linux (xdotool) ──────────────────────────────────────────────────────
    private async Task ExecuteLinuxAsync(string type, string payload)
    {
        string cmd = type.ToLowerInvariant() switch
        {
            "mouse_move" => BuildXdoMouseMove(payload),
            "mouse_click" => BuildXdoMouseClick(payload),
            "key_press" => BuildXdoKey(payload),
            "type_text" => BuildXdoType(payload),
            _ => string.Empty
        };
        if (!string.IsNullOrEmpty(cmd))
            await RunLinuxAsync(cmd);
    }

    private static string BuildXdoMouseMove(string payload)
    {
        var pos = JsonSerializer.Deserialize<MousePos>(payload);
        return pos == null ? string.Empty : $"xdotool mousemove {pos.X} {pos.Y}";
    }
    private static string BuildXdoMouseClick(string payload)
    {
        var click = JsonSerializer.Deserialize<MouseClick>(payload);
        int btn = click?.Button == "right" ? 3 : 1;
        return $"xdotool click {btn}";
    }
    private static string BuildXdoKey(string payload)
    {
        var key = JsonSerializer.Deserialize<KeyPress>(payload);
        return key == null ? string.Empty : $"xdotool key {key.KeyName}";
    }
    private static string BuildXdoType(string payload)
    {
        var text = JsonSerializer.Deserialize<TypeText>(payload);
        return text == null ? string.Empty : $"xdotool type --clearmodifiers '{text.Text}'";
    }

    private static async Task RunLinuxAsync(string cmd)
    {
        var psi = new System.Diagnostics.ProcessStartInfo("/bin/bash", $"-c \"{cmd}\"")
        { CreateNoWindow = true, UseShellExecute = false };
        using var p = System.Diagnostics.Process.Start(psi);
        if (p != null) await p.WaitForExitAsync();
    }

    // Win32 P/Invoke
    [DllImport("user32.dll")] static extern bool SetCursorPos(int x, int y);
    [DllImport("user32.dll")] static extern void mouse_event(uint dwFlags, int dx, int dy, uint dwData, int dwExtraInfo);
    [DllImport("user32.dll")] static extern void keybd_event(byte bVk, byte bScan, uint dwFlags, int dwExtraInfo);
    [DllImport("user32.dll")] static extern short VkKeyScan(char ch);

    const uint MOUSEEVENTF_LEFTDOWN  = 0x0002;
    const uint MOUSEEVENTF_LEFTUP    = 0x0004;
    const uint MOUSEEVENTF_RIGHTDOWN = 0x0008;
    const uint MOUSEEVENTF_RIGHTUP   = 0x0010;
    const uint KEYEVENTF_KEYUP       = 0x0002;
    const int  VK_SHIFT              = 0x10;

    // Input payloads
    record MousePos(int X, int Y);
    record MouseClick(string Button);
    record KeyPress(int VkCode, string KeyName);
    record TypeText(string Text);
}
