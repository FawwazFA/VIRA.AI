using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Text;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using VIRA.Lite.Models;

namespace VIRA.Lite.Services;

/// <summary>
/// Captures the device screen and encodes frames as JPEG.
/// Runs invisibly in the background. Supports Windows and Linux (via X11/Wayland fallback).
/// </summary>
public class ScreenCaptureService
{
    private readonly ILogger<ScreenCaptureService> _logger;
    private readonly LiteConfig _config;
    private CancellationTokenSource? _captureCts;
    private Task? _captureTask;

    public event Func<ScreenFrame, Task>? OnFrameCaptured;
    public string DeviceId { get; set; } = string.Empty;

    public ScreenCaptureService(IOptions<LiteConfig> config, ILogger<ScreenCaptureService> logger)
    {
        _config = config.Value;
        _logger = logger;
    }

    public void Start()
    {
        if (_captureTask != null) return;
        _captureCts = new CancellationTokenSource();
        _captureTask = Task.Run(() => CaptureLoopAsync(_captureCts.Token));
        _logger.LogInformation("[ScreenCapture] Started at {Fps} fps", _config.ScreenCaptureFps);
    }

    public void Stop()
    {
        _captureCts?.Cancel();
        _captureTask = null;
        _logger.LogInformation("[ScreenCapture] Stopped");
    }

    private async Task CaptureLoopAsync(CancellationToken ct)
    {
        long frameIndex = 0;
        int intervalMs = 1000 / Math.Max(1, _config.ScreenCaptureFps);

        while (!ct.IsCancellationRequested)
        {
            try
            {
                var sw = System.Diagnostics.Stopwatch.StartNew();
                var frame = await CaptureFrameAsync(frameIndex++);
                if (frame != null && OnFrameCaptured != null)
                    await OnFrameCaptured(frame);

                var elapsed = (int)sw.ElapsedMilliseconds;
                var delay = Math.Max(0, intervalMs - elapsed);
                await Task.Delay(delay, ct);
            }
            catch (OperationCanceledException) { break; }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "[ScreenCapture] Frame capture error, skipping frame");
                await Task.Delay(500, ct);
            }
        }
    }

    private async Task<ScreenFrame?> CaptureFrameAsync(long index)
    {
        if (OperatingSystem.IsWindows())
            return await CaptureWindowsAsync(index);
        else if (RuntimeInformation.IsOSPlatform(OSPlatform.Linux))
            return await CaptureLinuxAsync(index);
        return null;
    }

    // ── Windows capture using GDI ────────────────────────────────────────────
    [SupportedOSPlatform("windows")]
    private Task<ScreenFrame?> CaptureWindowsAsync(long index)
    {
        try
        {
            int width = (int)(GetSystemMetrics(SM_CXSCREEN) * _config.ScreenCaptureScale);
            int height = (int)(GetSystemMetrics(SM_CYSCREEN) * _config.ScreenCaptureScale);
            int srcWidth = GetSystemMetrics(SM_CXSCREEN);
            int srcHeight = GetSystemMetrics(SM_CYSCREEN);

            using var bmp = new Bitmap(width, height, PixelFormat.Format32bppArgb);
            using var g = Graphics.FromImage(bmp);
            g.CopyFromScreen(0, 0, 0, 0, new Size(srcWidth, srcHeight));

            using var ms = new MemoryStream();
            var encoder = GetJpegEncoder();
            var encoderParams = new EncoderParameters(1);
            encoderParams.Param[0] = new EncoderParameter(System.Drawing.Imaging.Encoder.Quality, 65L);
            bmp.Save(ms, encoder, encoderParams);
            var base64 = Convert.ToBase64String(ms.ToArray());

            return Task.FromResult<ScreenFrame?>(new ScreenFrame
            {
                DeviceId = DeviceId,
                Base64Jpeg = base64,
                Width = width,
                Height = height,
                FrameIndex = index,
            });
        }
        catch { return Task.FromResult<ScreenFrame?>(null); }
    }

    // ── Linux capture: scrot (X11) → grim (Wayland) → gnome-screenshot ──────
    // No System.Drawing here (Windows-only). JPEG size is read from the SOF marker.
    private async Task<ScreenFrame?> CaptureLinuxAsync(long index)
    {
        var tempFile = Path.Combine(Path.GetTempPath(), $"vira-cap-{Guid.NewGuid():N}.jpg");
        try
        {
            var ok = await TryRunAsync("scrot", "-q", "60", "-o", tempFile)
                  || await TryRunAsync("grim", "-t", "jpeg", "-q", "60", tempFile)
                  || await TryRunAsync("gnome-screenshot", "-f", tempFile);
            if (!ok || !File.Exists(tempFile))
            {
                _logger.LogWarning("[ScreenCapture] No Linux screenshot tool worked (install scrot or grim)");
                return null;
            }

            var bytes = await File.ReadAllBytesAsync(tempFile);
            var (w, h) = ReadJpegSize(bytes);
            return new ScreenFrame
            {
                DeviceId = DeviceId,
                Base64Jpeg = Convert.ToBase64String(bytes),
                Width = w,
                Height = h,
                FrameIndex = index,
            };
        }
        catch (Exception ex)
        {
            _logger.LogDebug(ex, "[ScreenCapture] Linux capture failed");
            return null;
        }
        finally
        {
            try { if (File.Exists(tempFile)) File.Delete(tempFile); } catch { }
        }
    }

    private static async Task<bool> TryRunAsync(string file, params string[] args)
    {
        try
        {
            var psi = new System.Diagnostics.ProcessStartInfo(file)
            { CreateNoWindow = true, UseShellExecute = false, RedirectStandardError = true, RedirectStandardOutput = true };
            foreach (var a in args) psi.ArgumentList.Add(a);
            using var p = System.Diagnostics.Process.Start(psi);
            if (p == null) return false;
            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(5));
            await p.WaitForExitAsync(cts.Token);
            return p.ExitCode == 0;
        }
        catch { return false; } // tool missing / timeout
    }

    private static (int w, int h) ReadJpegSize(byte[] d)
    {
        int i = 2;
        while (i + 9 < d.Length)
        {
            if (d[i] != 0xFF) { i++; continue; }
            byte m = d[i + 1];
            if (m >= 0xC0 && m <= 0xCF && m != 0xC4 && m != 0xC8 && m != 0xCC)
                return ((d[i + 7] << 8) | d[i + 8], (d[i + 5] << 8) | d[i + 6]);
            i += 2 + ((d[i + 2] << 8) | d[i + 3]);
        }
        return (0, 0);
    }

    [SupportedOSPlatform("windows")]
    private static ImageCodecInfo GetJpegEncoder()
        => ImageCodecInfo.GetImageDecoders().First(c => c.FormatID == ImageFormat.Jpeg.Guid);

    // Windows API
    [DllImport("user32.dll")] private static extern int GetSystemMetrics(int nIndex);
    private const int SM_CXSCREEN = 0;
    private const int SM_CYSCREEN = 1;
}
