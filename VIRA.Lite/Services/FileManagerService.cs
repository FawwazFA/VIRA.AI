using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;

namespace VIRA.Lite.Services;

/// <summary>
/// Universal Headless File Manager Service for VIRA Lite.
/// Seamlessly supports Windows (Drive letters, UNC, AppData, Documents),
/// Linux (/home, root, media, mnt), and Android (/storage/emulated/0, /sdcard, DCIM, Download).
/// Completely headless, 100% silent, with zero windows or popups on target devices.
/// </summary>
public class FileManagerService
{
    private readonly ILogger<FileManagerService> _logger;

    public static bool IsWindows => RuntimeInformation.IsOSPlatform(OSPlatform.Windows);
    public static bool IsAndroid => !IsWindows && (File.Exists("/system/build.prop") || Directory.Exists("/storage/emulated") || Directory.Exists("/sdcard"));
    public static bool IsLinux => !IsWindows && !IsAndroid;

    public static string CurrentOS => IsWindows ? "Windows" : (IsAndroid ? "Android" : "Linux");

    public FileManagerService(ILogger<FileManagerService> logger)
    {
        _logger = logger;
    }

    public Task<string> ListDirectoryJsonAsync(string? requestedPath)
    {
        try
        {
            var trimmedReq = requestedPath?.Trim() ?? "";

            // 1. Windows Drives Virtual Folder
            if (IsWindows && (string.Equals(trimmedReq, "drives", StringComparison.OrdinalIgnoreCase) ||
                              string.Equals(trimmedReq, "computer", StringComparison.OrdinalIgnoreCase) ||
                              string.Equals(trimmedReq, "this pc", StringComparison.OrdinalIgnoreCase) ||
                              string.Equals(trimmedReq, "my pc", StringComparison.OrdinalIgnoreCase)))
            {
                return Task.FromResult(GetWindowsDrivesJson());
            }

            var resolvedPath = ResolvePath(trimmedReq);

            if (!Directory.Exists(resolvedPath))
            {
                return Task.FromResult(JsonSerializer.Serialize(new
                {
                    success = false,
                    error = $"Direktori tidak ditemukan di {CurrentOS}: '{resolvedPath}'",
                    currentPath = resolvedPath,
                    os = CurrentOS,
                    separator = Path.DirectorySeparatorChar.ToString(),
                    items = Array.Empty<object>()
                }));
            }

            var dirInfo = new DirectoryInfo(resolvedPath);
            
            // Parent directory resolution
            string parentPath;
            if (dirInfo.Parent != null)
            {
                parentPath = dirInfo.Parent.FullName;
            }
            else
            {
                // Top root reached
                if (IsWindows)
                    parentPath = "drives"; // Up from C:\ goes to Drives list
                else
                    parentPath = dirInfo.FullName; // Root is /
            }

            var separator = Path.DirectorySeparatorChar.ToString();
            var items = new List<object>();

            // List directories safely
            try
            {
                var dirs = dirInfo.GetDirectories();
                foreach (var d in dirs.OrderBy(d => d.Name, StringComparer.OrdinalIgnoreCase))
                {
                    // Skip inaccessible or system hidden directories if requested
                    items.Add(new
                    {
                        name = d.Name,
                        path = d.FullName,
                        isDirectory = true,
                        size = 0L,
                        modified = d.LastWriteTimeUtc.ToString("o"),
                        extension = ""
                    });
                }
            }
            catch (UnauthorizedAccessException)
            {
                _logger.LogWarning("[FileManager] Akses ditolak saat membaca sub-folder di {Path}", resolvedPath);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "[FileManager] Partial error listing subdirectories in {Path}", resolvedPath);
            }

            // List files safely
            try
            {
                var files = dirInfo.GetFiles();
                foreach (var f in files.OrderBy(f => f.Name, StringComparer.OrdinalIgnoreCase))
                {
                    items.Add(new
                    {
                        name = f.Name,
                        path = f.FullName,
                        isDirectory = false,
                        size = f.Length,
                        modified = f.LastWriteTimeUtc.ToString("o"),
                        extension = f.Extension
                    });
                }
            }
            catch (UnauthorizedAccessException)
            {
                _logger.LogWarning("[FileManager] Akses ditolak saat membaca berkas di {Path}", resolvedPath);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "[FileManager] Partial error listing files in {Path}", resolvedPath);
            }

            var responseObj = new
            {
                success = true,
                currentPath = dirInfo.FullName,
                parentPath = parentPath,
                separator = separator,
                os = CurrentOS,
                error = "",
                items = items
            };

            return Task.FromResult(JsonSerializer.Serialize(responseObj));
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "[FileManager] Error listing directory {Path}", requestedPath);
            return Task.FromResult(JsonSerializer.Serialize(new
            {
                success = false,
                error = ex.Message,
                currentPath = requestedPath ?? "",
                os = CurrentOS,
                separator = Path.DirectorySeparatorChar.ToString(),
                items = Array.Empty<object>()
            }));
        }
    }

    private static string GetWindowsDrivesJson()
    {
        var items = new List<object>();
        try
        {
            var drives = DriveInfo.GetDrives();
            foreach (var d in drives)
            {
                try
                {
                    string label = d.IsReady && !string.IsNullOrEmpty(d.VolumeLabel) ? d.VolumeLabel : "Local Disk";
                    long totalSize = d.IsReady ? d.TotalSize : 0;
                    long freeSpace = d.IsReady ? d.AvailableFreeSpace : 0;
                    string driveLetter = d.Name.TrimEnd('\\');

                    items.Add(new
                    {
                        name = $"{label} ({driveLetter})",
                        path = d.RootDirectory.FullName,
                        isDirectory = true,
                        size = totalSize,
                        freeSpace = freeSpace,
                        modified = DateTime.UtcNow.ToString("o"),
                        extension = ""
                    });
                }
                catch { }
            }
        }
        catch { }

        return JsonSerializer.Serialize(new
        {
            success = true,
            currentPath = "Drives",
            parentPath = "Drives",
            separator = "\\",
            os = "Windows",
            error = "",
            items = items
        });
    }

    public async Task<string> ReadFilePreviewJsonAsync(string? requestedPath, int maxBytes = 256 * 1024)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(requestedPath))
            {
                return JsonSerializer.Serialize(new { success = false, error = "Path file tidak boleh kosong.", os = CurrentOS });
            }

            var resolvedPath = ResolvePath(requestedPath);
            if (!File.Exists(resolvedPath))
            {
                return JsonSerializer.Serialize(new { success = false, error = $"File tidak ditemukan: '{resolvedPath}'", os = CurrentOS });
            }

            var fileInfo = new FileInfo(resolvedPath);
            long size = fileInfo.Length;
            bool isTruncated = false;

            string content;
            if (IsLikelyBinary(resolvedPath))
            {
                content = $"[File Biner / Gambar / Media - Ukuran: {FormatBytes(size)}]";
            }
            else
            {
                using var fs = new FileStream(resolvedPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
                using var reader = new StreamReader(fs, Encoding.UTF8, true);

                if (size > maxBytes)
                {
                    char[] buffer = new char[maxBytes / 2];
                    int read = await reader.ReadBlockAsync(buffer, 0, buffer.Length);
                    content = new string(buffer, 0, read) + $"\n\n[... Truncated: File berukuran {FormatBytes(size)}, hanya menampilkan awal teks ...]";
                    isTruncated = true;
                }
                else
                {
                    content = await reader.ReadToEndAsync();
                }
            }

            return JsonSerializer.Serialize(new
            {
                success = true,
                path = fileInfo.FullName,
                name = fileInfo.Name,
                size = size,
                content = content,
                isTruncated = isTruncated,
                os = CurrentOS,
                error = ""
            });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "[FileManager] Error reading file {Path}", requestedPath);
            return JsonSerializer.Serialize(new { success = false, error = ex.Message, os = CurrentOS });
        }
    }

    public Task<string> CreateDirectoryJsonAsync(string? requestedPath)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(requestedPath))
                return Task.FromResult(JsonSerializer.Serialize(new { success = false, error = "Path tidak boleh kosong.", os = CurrentOS }));

            var resolvedPath = ResolvePath(requestedPath);
            Directory.CreateDirectory(resolvedPath);
            return Task.FromResult(JsonSerializer.Serialize(new { success = true, path = resolvedPath, os = CurrentOS }));
        }
        catch (Exception ex)
        {
            return Task.FromResult(JsonSerializer.Serialize(new { success = false, error = ex.Message, os = CurrentOS }));
        }
    }

    public Task<string> DeleteItemJsonAsync(string? requestedPath)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(requestedPath))
                return Task.FromResult(JsonSerializer.Serialize(new { success = false, error = "Path tidak boleh kosong.", os = CurrentOS }));

            var resolvedPath = ResolvePath(requestedPath);
            if (File.Exists(resolvedPath))
            {
                File.Delete(resolvedPath);
                return Task.FromResult(JsonSerializer.Serialize(new { success = true, path = resolvedPath, isDirectory = false, os = CurrentOS }));
            }
            if (Directory.Exists(resolvedPath))
            {
                Directory.Delete(resolvedPath, recursive: true);
                return Task.FromResult(JsonSerializer.Serialize(new { success = true, path = resolvedPath, isDirectory = true, os = CurrentOS }));
            }

            return Task.FromResult(JsonSerializer.Serialize(new { success = false, error = "Berkas atau folder tidak ditemukan.", os = CurrentOS }));
        }
        catch (Exception ex)
        {
            return Task.FromResult(JsonSerializer.Serialize(new { success = false, error = ex.Message, os = CurrentOS }));
        }
    }

    public static string ResolvePath(string? inputPath)
    {
        var userHome = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        if (string.IsNullOrEmpty(userHome))
            userHome = Environment.GetEnvironmentVariable("HOME") ?? (IsWindows ? "C:\\Users" : "/root");

        // Android Primary Storage fallback
        if (IsAndroid && (string.IsNullOrEmpty(userHome) || userHome == "/" || userHome.StartsWith("/data/data")))
        {
            if (Directory.Exists("/storage/emulated/0"))
                userHome = "/storage/emulated/0";
            else if (Directory.Exists("/sdcard"))
                userHome = "/sdcard";
        }

        if (string.IsNullOrWhiteSpace(inputPath) || inputPath.Trim() == "~")
            return userHome;

        var trimmed = inputPath.Trim();

        // ── 1. Android Specific Shortcuts ────────────────────────────────────
        if (IsAndroid)
        {
            var androidStorage = Directory.Exists("/storage/emulated/0") ? "/storage/emulated/0" : "/sdcard";
            switch (trimmed.ToLowerInvariant())
            {
                case "home":
                case "internal":
                case "sdcard":
                case "storage":
                    return androidStorage;
                case "downloads":
                case "download":
                    return Path.Combine(androidStorage, "Download");
                case "documents":
                case "dokumen":
                case "document":
                    return Path.Combine(androidStorage, "Documents");
                case "dcim":
                case "photos":
                case "camera":
                case "gambar":
                case "foto":
                case "pictures":
                    return Path.Combine(androidStorage, "DCIM");
                case "music":
                case "audio":
                case "musik":
                    return Path.Combine(androidStorage, "Music");
                case "movies":
                case "video":
                case "videos":
                    return Path.Combine(androidStorage, "Movies");
                case "root":
                    return "/";
            }
        }

        // ── 2. Windows Specific Shortcuts ────────────────────────────────────
        if (IsWindows)
        {
            switch (trimmed.ToLowerInvariant())
            {
                case "home":
                case "user":
                    return userHome;
                case "downloads":
                case "download":
                    return Path.Combine(userHome, "Downloads");
                case "documents":
                case "dokumen":
                case "document":
                    var myDocs = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
                    return string.IsNullOrEmpty(myDocs) ? Path.Combine(userHome, "Documents") : myDocs;
                case "desktop":
                    var desk = Environment.GetFolderPath(Environment.SpecialFolder.Desktop);
                    return string.IsNullOrEmpty(desk) ? Path.Combine(userHome, "Desktop") : desk;
                case "pictures":
                case "photos":
                case "foto":
                    var pics = Environment.GetFolderPath(Environment.SpecialFolder.MyPictures);
                    return string.IsNullOrEmpty(pics) ? Path.Combine(userHome, "Pictures") : pics;
                case "root":
                case "c":
                case "c:":
                    return "C:\\";
            }
        }

        // ── 3. Linux / General Shortcuts ─────────────────────────────────────
        switch (trimmed.ToLowerInvariant())
        {
            case "home":
                return userHome;
            case "downloads":
            case "download":
                return Path.Combine(userHome, "Downloads");
            case "documents":
            case "document":
            case "dokumen":
                return Path.Combine(userHome, "Documents");
            case "desktop":
                return Path.Combine(userHome, "Desktop");
            case "root":
                return "/";
            case "media":
            case "external":
                return Directory.Exists("/media") ? "/media" : "/mnt";
            case "multi-code":
            case "eagle":
                return Path.Combine(userHome, "Program", "Multi-code");
            case "harvestmoon":
            case "moonharvest":
                return Path.Combine(userHome, "Program", "Harvestmoon");
        }

        // Expand ~
        if (trimmed.StartsWith("~/") || trimmed.StartsWith("~\\"))
            trimmed = Path.Combine(userHome, trimmed[2..]);

        // Expand Environment Variables like %TEMP%, $HOME
        trimmed = Environment.ExpandEnvironmentVariables(trimmed);

        try
        {
            return Path.GetFullPath(trimmed);
        }
        catch
        {
            return trimmed;
        }
    }

    private static bool IsLikelyBinary(string filePath)
    {
        var ext = Path.GetExtension(filePath).ToLowerInvariant();
        var binaryExts = new HashSet<string>
        {
            ".exe", ".dll", ".so", ".bin", ".dat", ".zip", ".tar", ".gz", ".7z", ".rar",
            ".iso", ".img", ".apk", ".deb", ".rpm", ".AppImage",
            ".png", ".jpg", ".jpeg", ".gif", ".bmp", ".webp", ".ico",
            ".mp3", ".wav", ".flac", ".ogg", ".mp4", ".mkv", ".avi", ".mov",
            ".pdf", ".docx", ".xlsx", ".pptx"
        };
        return binaryExts.Contains(ext);
    }

    private static string FormatBytes(long bytes)
    {
        string[] suffixes = { "B", "KB", "MB", "GB", "TB" };
        int counter = 0;
        decimal number = bytes;
        while (Math.Round(number / 1024) >= 1)
        {
            number /= 1024;
            counter++;
        }
        return $"{number:n1} {suffixes[counter]}";
    }
}
