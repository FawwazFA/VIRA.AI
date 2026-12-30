namespace VIRA.Mobile.SharedServices;

public enum ViraMode { Harian, Sehat, Gcs }

/// <summary>Mode kerja VIRA: Harian (asisten umum), Sehat (kebugaran/olahraga), GCS (operasi drone).</summary>
public sealed class ViraModeService
{
    public static ViraModeService Instance { get; } = new();

    public ViraMode Mode { get; private set; } = ViraMode.Harian;
    public event Action<ViraMode>? Changed;

    public void Set(ViraMode m)
    {
        if (Mode == m) return;
        Mode = m;
        Changed?.Invoke(m);
    }

    /// <summary>Pulihkan dari penyimpanan tanpa memicu event.</summary>
    public void Restore(string? name)
    {
        if (Enum.TryParse<ViraMode>(name, out var m) && Enum.IsDefined(m)) Mode = m;
    }

    public static bool TryParse(string? word, out ViraMode mode)
    {
        switch ((word ?? "").Trim().ToLowerInvariant())
        {
            case "sehat": case "kesehatan": case "olahraga": mode = ViraMode.Sehat; return true;
            case "gcs": case "drone": case "uav": mode = ViraMode.Gcs; return true;
            case "harian": case "biasa": case "normal": mode = ViraMode.Harian; return true;
        }
        mode = ViraMode.Harian; return false;
    }

    public static string Describe(ViraMode m) => m switch
    {
        ViraMode.Sehat => "❤️ Mode Sehat aktif.\nCoba: “cek detak jantung”, “laporan kesehatan”, “olahraga terakhir”, “olahraga minggu ini”, “catat langkah 5000”.",
        ViraMode.Gcs => "🛸 Mode GCS aktif.\nCoba: “status drone”, “buka dashboard eagle”, “kesiapan pilot”.\nPerintah berbahaya (arm, disarm, takeoff, mulai misi, mode auto, reboot) selalu meminta konfirmasi.",
        _ => "📅 Mode Harian aktif — asisten harian: tugas, jadwal, cuaca, dan berita."
    };

    /// <summary>Tambahan system prompt sesuai mode (tidak berisi data pribadi).</summary>
    private const string Honesty = "\n\nATURAN DATA: Anda TIDAK punya akses data real-time (cuaca, berita, lalu lintas, harga, skor) kecuali yang diberikan eksplisit di prompt ini. Jangan mengarang angka atau kejadian; bila tidak punya datanya, katakan terus terang dan sarankan sumber (aplikasi cuaca/peta/berita).";

    public string PromptAddon() => Honesty + Mode switch
    {
        ViraMode.Sehat => "\n\nMODE SEHAT: Fokus pada kebugaran, olahraga, tidur, dan pemulihan. Beri saran praktis dan aman; bukan diagnosis medis.",
        ViraMode.Gcs => "\n\nMODE GCS: Fokus pada operasi drone. Jangan pernah mengklaim perintah drone sudah dijalankan sebelum ada hasil dari sistem. Perintah arm/disarm/takeoff/mulai misi hanya boleh lewat tag aksi — sistem akan meminta konfirmasi pilot; jangan meminta pilot melewati konfirmasi. Utamakan keselamatan.",
        _ => ""
    };
}
