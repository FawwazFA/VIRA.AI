using System.Globalization;

namespace VIRA.Lite.Services;

/// <summary>
/// Pemeriksaan terakhir di sisi drone/Lite, berlaku untuk SEMUA jalur (hub, wearable UDP, micro-JSON).
/// Konfirmasi pilot dilakukan di aplikasi; di sini hanya menolak perintah yang cacat atau di luar batas aman.
/// </summary>
public static class DroneCommandPolicy
{
    public const int MaxTakeoffMeters = 120;
    public const int MaxCommandLength = 64;

    /// <summary>
    /// Perintah yang aman dijalankan dari jalur tanpa autentikasi (UDP wearable, micro-JSON):
    /// hanya yang membuat wahana lebih aman atau sekadar membaca data. Selain ini wajib lewat
    /// hub beserta konfirmasi pilot di aplikasi.
    /// </summary>
    private static readonly HashSet<string> UnauthenticatedSafe = new(StringComparer.Ordinal)
    {
        "rtl", "return_to_launch", "land", "pause_mission", "mission_pause", "pause", "hold",
        "telemetry", "get_telemetry", "status",
        "mode:loiter", "mode:rtl", "mode:land", "mode:qland", "mode:qrtl", "mode:poshold", "mode:brake",
    };

    /// <summary>Null bila perintah boleh dijalankan tanpa autentikasi; selain itu alasan penolakan.</summary>
    public static string? ValidateUnauthenticated(string? command)
    {
        var basic = Validate(command);
        if (basic != null) return basic;
        var c = (command ?? "").Trim().ToLowerInvariant().Replace(" ", "");
        if (c.StartsWith("set_mode:", StringComparison.Ordinal)) c = "mode:" + c["set_mode:".Length..];
        return UnauthenticatedSafe.Contains(c)
            ? null
            : $"Perintah “{c}” butuh konfirmasi pilot — kirim lewat aplikasi VIRA, bukan jalur wearable.";
    }

    /// <summary>Null bila perintah boleh dieksekusi; selain itu alasan penolakan.</summary>
    public static string? Validate(string? command)
    {
        var c = (command ?? "").Trim().ToLowerInvariant();
        if (c.Length == 0) return "Perintah kosong.";
        if (c.Length > MaxCommandLength) return "Perintah terlalu panjang.";

        if (c.StartsWith("takeoff", StringComparison.Ordinal))
        {
            if (c == "takeoff") return null; // default 15 m
            if (!c.StartsWith("takeoff:", StringComparison.Ordinal)) return "Format takeoff tidak valid.";
            if (!float.TryParse(c["takeoff:".Length..], NumberStyles.Float, CultureInfo.InvariantCulture, out var alt)
                || !float.IsFinite(alt) || alt < 1 || alt > MaxTakeoffMeters)
                return $"Ketinggian takeoff harus 1–{MaxTakeoffMeters} meter.";
        }
        return null;
    }
}
