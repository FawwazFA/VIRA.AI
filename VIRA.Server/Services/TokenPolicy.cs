using System.Security.Cryptography;
using System.Text;

namespace VIRA.Server.Services;

/// <summary>Validasi token: perbandingan waktu-konstan dan menolak nilai bawaan "CHANGE-ME" kecuali diizinkan eksplisit.</summary>
public static class TokenPolicy
{
    public static bool IsPlaceholder(string? v) => string.IsNullOrWhiteSpace(v) || v.Contains("CHANGE-ME", StringComparison.OrdinalIgnoreCase);

    public static bool Matches(string? given, string? configured, string fallbackDefault, bool allowDefaults)
    {
        var valid = string.IsNullOrWhiteSpace(configured) ? fallbackDefault : configured;
        if (IsPlaceholder(valid) && !allowDefaults) return false; // fail-closed
        if (string.IsNullOrEmpty(given)) return false;
        return CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(given), Encoding.UTF8.GetBytes(valid));
    }
}
