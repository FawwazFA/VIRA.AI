namespace VIRA.Mobile.SharedModels;

public enum HealthMetric
{
    HeartRate,    // BPM
    SpO2,         // persen
    Steps,        // total langkah kumulatif pada hari tsb
    SleepMinutes, // total menit tidur malam terakhir (waktu = saat bangun)
    BandBattery   // persen baterai band
}

public enum HealthSource { Band, Manual }

public sealed class HealthSample
{
    public DateTime Time { get; set; }
    public HealthMetric Metric { get; set; }
    public double Value { get; set; }
    public HealthSource Source { get; set; } = HealthSource.Band;
}
