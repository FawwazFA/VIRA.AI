namespace VIRA.Mobile.SharedServices;

/// <summary>
/// Parser karakteristik GATT standar Bluetooth SIG (tanpa dependensi Android, bisa diuji).
/// Dipakai band apa pun yang mengekspos Heart Rate (0x180D), Pulse Oximeter (0x1822),
/// atau Battery (0x180F) — termasuk band Huawei/Honor/Xiaomi/Amazfit dalam mode
/// "siarkan detak jantung" (heart-rate broadcast).
/// </summary>
public static class BleHealthParsers
{
    public const string HeartRateService      = "0000180d-0000-1000-8000-00805f9b34fb";
    public const string HeartRateMeasurement  = "00002a37-0000-1000-8000-00805f9b34fb";
    public const string PulseOxService        = "00001822-0000-1000-8000-00805f9b34fb";
    public const string PlxSpotCheck          = "00002a5e-0000-1000-8000-00805f9b34fb";
    public const string PlxContinuous         = "00002a5f-0000-1000-8000-00805f9b34fb";
    public const string BatteryService        = "0000180f-0000-1000-8000-00805f9b34fb";
    public const string BatteryLevel          = "00002a19-0000-1000-8000-00805f9b34fb";

    /// <summary>Heart Rate Measurement (0x2A37). Null bila band tidak menempel / nilai 0.</summary>
    public static int? ParseHeartRate(byte[]? d)
    {
        if (d == null || d.Length < 2) return null;
        byte flags = d[0];
        bool is16 = (flags & 0x01) != 0;
        bool contactSupported = (flags & 0x04) != 0;
        bool contactDetected = (flags & 0x02) != 0;
        if (contactSupported && !contactDetected) return null; // band dilepas
        int bpm;
        if (is16) { if (d.Length < 3) return null; bpm = d[1] | (d[2] << 8); }
        else bpm = d[1];
        return bpm > 0 ? bpm : null;
    }

    /// <summary>PLX Spot-check / Continuous (0x2A5E / 0x2A5F): flags, SpO2 SFLOAT, PR SFLOAT.</summary>
    public static (double? SpO2, double? PulseRate) ParsePlx(byte[]? d)
    {
        if (d == null || d.Length < 5) return (null, null);
        return (ParseSFloat(d[1], d[2]), ParseSFloat(d[3], d[4]));
    }

    /// <summary>IEEE-11073 16-bit SFLOAT (little endian: lo, hi). Null untuk NaN/NRes/±Inf/reserved.</summary>
    public static double? ParseSFloat(byte lo, byte hi)
    {
        int raw = lo | (hi << 8);
        if (raw >= 0x07FE && raw <= 0x0802) return null;
        int mantissa = raw & 0x0FFF;
        if (mantissa >= 0x0800) mantissa -= 0x1000;
        int exponent = raw >> 12;
        if (exponent >= 0x08) exponent -= 0x10;
        return mantissa * Math.Pow(10, exponent);
    }

    /// <summary>Battery Level (0x2A19): 1 byte, 0–100.</summary>
    public static int? ParseBattery(byte[]? d)
        => d != null && d.Length >= 1 && d[0] <= 100 ? d[0] : null;
}
