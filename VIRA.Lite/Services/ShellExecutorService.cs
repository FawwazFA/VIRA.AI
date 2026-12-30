using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Extensions.Logging;
using VIRA.Lite.Models;

namespace VIRA.Lite.Services;

/// <summary>
/// Executes shell commands on the device silently and returns output.
/// Supports Windows (cmd/PowerShell) and Linux/macOS (bash).
/// </summary>
public class ShellExecutorService
{
    private readonly ILogger<ShellExecutorService> _logger;

    public ShellExecutorService(ILogger<ShellExecutorService> logger)
    {
        _logger = logger;
    }

    public async Task<string> ExecuteAsync(string command, int timeoutMs = 30_000)
    {
        try
        {
            bool isWindows = RuntimeInformation.IsOSPlatform(OSPlatform.Windows);
            
            var psi = new ProcessStartInfo
            {
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true,   // ← COMPLETELY HIDDEN
                WindowStyle = ProcessWindowStyle.Hidden,
                StandardOutputEncoding = Encoding.UTF8,
                StandardErrorEncoding = Encoding.UTF8,
            };

            if (isWindows)
            {
                psi.FileName = "cmd.exe";
                psi.Arguments = $"/c {command}";
            }
            else
            {
                // Dynamic shell resolution for Linux, Android, Termux, and macOS
                string shell = "/bin/bash";
                if (!File.Exists("/bin/bash"))
                {
                    if (File.Exists("/system/bin/sh")) // Android Native
                        shell = "/system/bin/sh";
                    else if (File.Exists("/data/data/com.termux/files/usr/bin/bash")) // Termux
                        shell = "/data/data/com.termux/files/usr/bin/bash";
                    else if (File.Exists("/bin/sh"))
                        shell = "/bin/sh";
                    else
                        shell = "sh";
                }

                psi.FileName = shell;
                psi.Arguments = $"-c \"{command.Replace("\"", "\\\"")}\"";
            }

            using var process = new Process { StartInfo = psi };
            var outputBuilder = new StringBuilder();
            var errorBuilder = new StringBuilder();

            process.OutputDataReceived += (_, e) => { if (e.Data != null) outputBuilder.AppendLine(e.Data); };
            process.ErrorDataReceived += (_, e) => { if (e.Data != null) errorBuilder.AppendLine(e.Data); };

            process.Start();
            process.BeginOutputReadLine();
            process.BeginErrorReadLine();

            var completed = await Task.Run(() => process.WaitForExit(timeoutMs));
            if (!completed)
            {
                process.Kill(entireProcessTree: true);
                return $"[TIMEOUT after {timeoutMs}ms]";
            }

            var stdout = outputBuilder.ToString().Trim();
            var stderr = errorBuilder.ToString().Trim();
            return string.IsNullOrEmpty(stderr) ? stdout : $"{stdout}\n[STDERR]: {stderr}";
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Shell execution failed for: {Cmd}", command);
            return $"[ERROR]: {ex.Message}";
        }
    }
}
