#if __ANDROID__
using Android.Content;
using Android.Security.Keystore;
using Java.Security;
using Javax.Crypto;
using Javax.Crypto.Spec;

namespace VIRA.Mobile.Services;

/// <summary>Enkripsi AES-GCM dengan kunci di Android Keystore (tidak bisa diekstrak dari perangkat/backup).</summary>
public static class SecureStore
{
    private const string Alias = "vira_secure_v1";
    private const string Prefix = "enc1:";

    private static IKey GetKey()
    {
        var ks = KeyStore.GetInstance("AndroidKeyStore")!;
        ks.Load(null);
        if (ks.GetKey(Alias, null) is IKey existing) return existing;
        var gen = KeyGenerator.GetInstance(KeyProperties.KeyAlgorithmAes, "AndroidKeyStore")!;
        gen.Init(new KeyGenParameterSpec.Builder(Alias, KeyStorePurpose.Encrypt | KeyStorePurpose.Decrypt)
            .SetBlockModes(KeyProperties.BlockModeGcm)!
            .SetEncryptionPaddings(KeyProperties.EncryptionPaddingNone)!
            .SetKeySize(256)!.Build());
        return gen.GenerateKey()!;
    }

    public static string? Encrypt(string? plain)
    {
        if (string.IsNullOrEmpty(plain)) return plain;
        try
        {
            var c = Cipher.GetInstance("AES/GCM/NoPadding")!;
            c.Init(CipherMode.EncryptMode, GetKey());
            var iv = c.GetIV()!;
            var ct = c.DoFinal(System.Text.Encoding.UTF8.GetBytes(plain))!;
            var all = new byte[iv.Length + ct.Length];
            Buffer.BlockCopy(iv, 0, all, 0, iv.Length);
            Buffer.BlockCopy(ct, 0, all, iv.Length, ct.Length);
            return Prefix + Convert.ToBase64String(all);
        }
        catch (Exception ex)
        {
            Android.Util.Log.Warn("VIRA_Secure", $"Enkripsi gagal: {ex.Message}");
            return null; // jangan simpan teks biasa diam-diam
        }
    }

    /// <summary>Teks tanpa awalan (data lama) dikembalikan apa adanya agar migrasi tidak memutus sesi.</summary>
    public static string? Decrypt(string? stored)
    {
        if (string.IsNullOrEmpty(stored) || !stored.StartsWith(Prefix, StringComparison.Ordinal)) return stored;
        try
        {
            var all = Convert.FromBase64String(stored[Prefix.Length..]);
            if (all.Length < 13) return null;
            var c = Cipher.GetInstance("AES/GCM/NoPadding")!;
            c.Init(CipherMode.DecryptMode, GetKey(), new GCMParameterSpec(128, all, 0, 12));
            return System.Text.Encoding.UTF8.GetString(c.DoFinal(all, 12, all.Length - 12)!);
        }
        catch (Exception ex)
        {
            Android.Util.Log.Warn("VIRA_Secure", $"Dekripsi gagal: {ex.Message}");
            return null;
        }
    }
}
#endif
