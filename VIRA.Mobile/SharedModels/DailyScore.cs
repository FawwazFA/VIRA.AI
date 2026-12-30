namespace VIRA.Mobile.SharedModels;

/// <summary>
/// Skor produktivitas harian user — adaptasi dari PerformanceScore PIA.
/// Formula: Produktivitas (30%) + Konsistensi (25%) + Keseimbangan (25%) + Pencapaian (20%)
/// </summary>
public class DailyScore
{
    public DateTime Date { get; set; } = DateTime.Today;

    // Komponen skor (0–100)
    public double ProductivityScore { get; set; }   // 30%
    public double ConsistencyScore { get; set; }    // 25%
    public double BalanceScore { get; set; }        // 25%
    public double AchievementScore { get; set; }    // 20%

    // Total weighted
    public double TotalScore =>
        ProductivityScore * 0.30 +
        ConsistencyScore  * 0.25 +
        BalanceScore      * 0.25 +
        AchievementScore  * 0.20;

    public string Grade => TotalScore switch
    {
        >= 90 => "A+",
        >= 85 => "A",
        >= 80 => "B+",
        >= 75 => "B",
        >= 65 => "C",
        _     => "D"
    };

    public string GradeMessage => Grade switch
    {
        "A+" => "Hari yang luar biasa produktif! 🌟",
        "A"  => "Performa sangat baik hari ini 💪",
        "B+" => "Hari yang baik, ada ruang untuk improvement",
        "B"  => "Cukup produktif, pertahankan",
        "C"  => "Hari biasa, coba tingkatkan besok",
        _    => "Hari yang berat, istirahat yang cukup 😴"
    };

    public string AiFeedback { get; set; } = string.Empty;
}
