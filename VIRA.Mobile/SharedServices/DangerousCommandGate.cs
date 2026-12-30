namespace VIRA.Mobile.SharedServices;

/// <summary>
/// Gerbang konfirmasi untuk perintah drone yang berbahaya. Perintah ditahan sampai pilot
/// mengucapkan/mengetik “konfirmasi” (maks 30 detik) — berlaku untuk suara, chat, dan tag aksi dari AI.
/// Perintah yang meningkatkan keselamatan (RTL, land, pause) tidak ditahan.
/// </summary>
public static class DangerousCommandGate
{
    public static readonly TimeSpan Ttl = TimeSpan.FromSeconds(30);
    public const int MaxTakeoffMeters = 120;

    /// <summary>Hanya untuk tes.</summary>
    public static Func<DateTime> Now { get; set; } = () => DateTime.UtcNow;

    private static readonly object L = new();
    private static (string Device, string Command, DateTime Expires)? _pending;

    /// <summary>
    /// Perintah yang BOLEH dikirim tanpa konfirmasi karena menambah keselamatan atau tidak menggerakkan wahana.
    /// Daftar putih (allowlist): apa pun di luar ini dianggap berbahaya, termasuk alias yang belum dikenal.
    /// </summary>
    private static readonly HashSet<string> SafeCommands = new(StringComparer.Ordinal)
    {
        // menambah keselamatan
        "rtl", "return_to_launch", "land", "pause_mission", "mission_pause", "pause", "hold",
        // hanya membaca / simulator / mengelola aplikasi GCS, bukan wahana
        "telemetry", "get_telemetry", "status", "sim", "start_sim", "simulate", "sim_stop", "stop_sim",
        "start", "start_eagle", "stop", "stop_eagle",
    };

    /// <summary>Mode terbang yang aman diminta tanpa konfirmasi (menahan posisi / pulang / mendarat).</summary>
    private static readonly HashSet<string> SafeModes = new(StringComparer.Ordinal)
    {
        "LOITER", "RTL", "LAND", "QLAND", "QRTL", "POSHOLD", "BRAKE", "ALT_HOLD", "CIRCLE",
    };

    /// <summary>Bentuk kanonis: huruf kecil, spasi dalam dibuang, agar "mode: auto" = "mode:auto".</summary>
    public static string Canonicalize(string? command)
    {
        var c = (command ?? "").Trim().ToLowerInvariant();
        return string.Concat(c.Where(ch => !char.IsWhiteSpace(ch)));
    }

    /// <summary>
    /// True bila perintah perlu konfirmasi pilot. Default-nya aman: perintah yang tidak dikenal
    /// (termasuk alias Lite seperti emergency_disarm, mission_start, reboot_fcu, set_mode:AUTO,
    /// dan continue_mission yang memindahkan wahana ke AUTO) ikut dikonfirmasi.
    /// </summary>
    public static bool RequiresConfirmation(string? command)
    {
        var c = Canonicalize(command);
        if (c.Length == 0) return false; // kosong ditolak oleh Validate, bukan dikonfirmasi

        if (SafeCommands.Contains(c)) return false;

        // mode:X / set_mode:X — hanya mode yang menahan/mendaratkan yang bebas konfirmasi
        var colon = c.IndexOf(':');
        if (colon > 0)
        {
            var head = c[..colon];
            if (head is "mode" or "set_mode")
                return !SafeModes.Contains(c[(colon + 1)..].ToUpperInvariant());
        }

        return true;
    }

    /// <summary>Null bila perintah valid    /// <summary>Null bila perintah valid; selain itu pesan kesalahan (mis. ketinggian takeoff di luar batas).</summary>
    public static string? Validate(string? command)
    {
        var c = Canonicalize(command);
        if (c.Length == 0) return "Perintah kosong.";
        if (!c.StartsWith("takeoff", StringComparison.Ordinal)) return null;
        var i = c.IndexOf(':');
        if (i < 0) return null; // default 15 m
        if (!int.TryParse(c[(i + 1)..], out var alt) || alt < 1 || alt > MaxTakeoffMeters)
            return $"Ketinggian takeoff harus 1–{MaxTakeoffMeters} meter.";
        return null;
    }

    public static bool HasPending { get { lock (L) return _pending != null && _pending.Value.Expires > Now(); } }

    public static string Describe(string command)
    {
        var c = Canonicalize(command);
        if (c.StartsWith("takeoff", StringComparison.Ordinal))
            return $"TAKEOFF ({(c.Contains(':') ? c[(c.IndexOf(':') + 1)..] : "15")} m)";
        if (c.StartsWith("mode:", StringComparison.Ordinal) || c.StartsWith("set_mode:", StringComparison.Ordinal))
            return $"UBAH MODE TERBANG → MODE {c[(c.IndexOf(':') + 1)..].ToUpperInvariant()}";
        return c switch
        {
            "arm" => "ARM (motor akan menyala)",
            "force_arm" => "FORCE ARM (melewati pemeriksaan pra-terbang!)",
            "disarm" => "DISARM (motor mati — berbahaya bila drone di udara)",
            "force_disarm" or "emergency_disarm" => "FORCE DISARM (motor langsung mati!)",
            "start_mission" or "mission_start" => "MULAI MISI (drone terbang otomatis)",
            "continue_mission" or "mission_continue" or "resume" or "continue" => "LANJUTKAN MISI (wahana kembali ke mode AUTO)",
            "reboot" or "reboot_fcu" => "REBOOT autopilot",
            _ => c.ToUpperInvariant()
        };
    }

    /// <summary>Simpan perintah dan kembalikan teks permintaan konfirmasi. Perintah baru menggantikan yang lama.</summary>
    public static string Request(string deviceId, string command, string? note = null)
    {
        lock (L) _pending = (deviceId, command, Now() + Ttl);
        var extra = string.IsNullOrWhiteSpace(note) ? "" : $"\n⚠️ Catatan pilot: {note}";
        return $"⚠️ Perintah berbahaya: {Describe(command)} → perangkat “{deviceId}”.{extra}\n" +
               $"Pastikan area aman. Katakan “konfirmasi” dalam {(int)Ttl.TotalSeconds} detik untuk menjalankan, atau “batal”.";
    }

    public static async Task<string> ConfirmAsync(Func<string, string, Task<string>> send)
    {
        (string Device, string Command, DateTime Expires)? p;
        lock (L) { p = _pending; _pending = null; }
        if (p == null) return "Tidak ada perintah yang menunggu konfirmasi.";
        if (p.Value.Expires <= Now()) return "Konfirmasi kedaluwarsa (lebih dari 30 detik). Ulangi perintahnya.";
        var res = await send(p.Value.Device, p.Value.Command);
        // Jangan klaim sukses bila lapisan transport melaporkan gagal/tidak pasti.
        var failed = res != null && (res.Contains("[GAGAL", StringComparison.OrdinalIgnoreCase)
                                  || res.Contains("[TIDAK PASTI", StringComparison.OrdinalIgnoreCase)
                                  || res.Contains("[TIMEOUT", StringComparison.OrdinalIgnoreCase)
                                  || res.Contains("DITOLAK", StringComparison.Ordinal)
                                  || res.StartsWith("Error:", StringComparison.OrdinalIgnoreCase));
        return failed
            ? $"⚠️ {Describe(p.Value.Command)} TIDAK dikonfirmasi terkirim: {res}"
            : $"✅ {Describe(p.Value.Command)} dikirim: {res}";
    }

    public static string Cancel()
    {
        lock (L)
        {
            if (_pending == null) return "Tidak ada perintah yang menunggu.";
            _pending = null;
        }
        return "Perintah dibatalkan.";
    }

    public static void Reset() { lock (L) _pending = null; }
}
