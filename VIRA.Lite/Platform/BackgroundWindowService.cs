using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using VIRA.Lite.Models;

namespace VIRA.Lite.Platform;

/// <summary>
/// Menyembunyikan jendela konsol agar agen berjalan rapi di latar belakang.
///
/// Ini BUKAN mode tersembunyi: nama proses tetap "VIRA.Lite" sehingga selalu terlihat
/// di Task Manager / <c>ps</c>, dan agen tetap muncul di daftar proses pemiliknya.
/// Penyamaran proses (mis. menamai diri "kworker") sengaja dihapus — pemilik perangkat
/// harus selalu bisa melihat dan menghentikan agen yang berjalan di mesinnya.
/// </summary>
public class BackgroundWindowService
{
    private readonly ILogger<BackgroundWindowService> _logger;
    private readonly LiteConfig _config;

    public BackgroundWindowService(IOptions<LiteConfig> config, ILogger<BackgroundWindowService> logger)
    {
        _config = config.Value;
        _logger = logger;
    }

    public void Apply()
    {
        if (!_config.HideConsoleWindow)
        {
            _logger.LogInformation("[VIRA.Lite] Berjalan dengan jendela konsol terlihat (HideConsoleWindow=false).");
            return;
        }

        try
        {
            if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
                HideConsoleOnWindows();

            _logger.LogInformation(
                "[VIRA.Lite] Jendela konsol disembunyikan. Proses tetap bernama “{Proc}” dan dapat dihentikan dari Task Manager.",
                System.Diagnostics.Process.GetCurrentProcess().ProcessName);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "[VIRA.Lite] Gagal menyembunyikan jendela konsol");
        }
    }

    [SupportedOSPlatform("windows")]
    private static void HideConsoleOnWindows()
    {
        var hwnd = GetConsoleWindow();
        if (hwnd != IntPtr.Zero) ShowWindow(hwnd, SW_HIDE);
    }

    [DllImport("kernel32.dll")] static extern IntPtr GetConsoleWindow();
    [DllImport("user32.dll")] static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);

    private const int SW_HIDE = 0;
}
