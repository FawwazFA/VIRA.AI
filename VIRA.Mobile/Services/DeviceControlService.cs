#if __ANDROID__
using Android.Content;
using Android.Content.PM;
using Android.Database;
using Android.Provider;

namespace VIRA.Mobile.Services;

/// <summary>
/// Kontrol perangkat untuk VIRA: mencari & membuka aplikasi apa pun yang terpasang,
/// mencari kontak, dan menyiapkan intent WhatsApp/kamera.
///
/// Semua aksi memakai intent Android resmi, jadi berjalan dengan izin yang diberikan
/// pengguna dan tetap terlihat di layar. Tidak ada aksi diam-diam.
/// </summary>
public static class DeviceControlService
{
    public sealed record AppEntry(string Label, string Package);

    private static List<AppEntry>? _apps;
    private static DateTime _appsAt = DateTime.MinValue;
    private static readonly TimeSpan CacheFor = TimeSpan.FromMinutes(10);

    /// <summary>Daftar aplikasi yang punya ikon peluncur, di-cache 10 menit.</summary>
    public static List<AppEntry> InstalledApps(Context ctx, bool force = false)
    {
        if (!force && _apps != null && DateTime.UtcNow - _appsAt < CacheFor) return _apps;
        var pm = ctx.PackageManager;
        var list = new List<AppEntry>();
        if (pm != null)
        {
            var intent = new Intent(Intent.ActionMain).AddCategory(Intent.CategoryLauncher);
            foreach (var ri in pm.QueryIntentActivities(intent, 0) ?? new List<ResolveInfo>())
            {
                var pkg = ri.ActivityInfo?.PackageName;
                if (string.IsNullOrEmpty(pkg)) continue;
                var label = ri.LoadLabel(pm) ?? pkg;
                list.Add(new AppEntry(label, pkg!));
            }
        }
        _apps = list.GroupBy(a => a.Package).Select(g => g.First())
                    .OrderBy(a => a.Label, StringComparer.OrdinalIgnoreCase).ToList();
        _appsAt = DateTime.UtcNow;
        return _apps;
    }

    /// <summary>Cocokkan nama aplikasi yang diucapkan pengguna ke paket terpasang.</summary>
    public static AppEntry? FindApp(Context ctx, string query)
    {
        var apps = InstalledApps(ctx);
        var pairs = apps.Select(a => (a.Label, a.Package)).ToList();
        var i = VIRA.Mobile.SharedServices.AppMatcher.IndexOfBestMatch(pairs, query);
        return i >= 0 ? apps[i] : null;
    }

    /// <summary>Intent untuk membuka aplikasi. Null bila paket tidak punya layar peluncur.</summary>
    public static Intent? LaunchIntent(Context ctx, string package)
    {
        var i = ctx.PackageManager?.GetLaunchIntentForPackage(package);
        i?.AddFlags(ActivityFlags.NewTask);
        return i;
    }

    // ─── Kontak ───────────────────────────────────────────────────────────────

    public sealed record Contact(string Name, string Number);

    /// <summary>
    /// Cari kontak berdasarkan nama. Memerlukan izin READ_CONTACTS — tanpa izin
    /// mengembalikan daftar kosong (pemanggil harus meminta izin lebih dulu).
    /// </summary>
    public static List<Contact> FindContacts(Context ctx, string name, int max = 5)
    {
        var result = new List<Contact>();
        if (string.IsNullOrWhiteSpace(name)) return result;
        ICursor? c = null;
        try
        {
            var uri = Android.Net.Uri.WithAppendedPath(
                ContactsContract.CommonDataKinds.Phone.ContentFilterUri,
                Android.Net.Uri.Encode(name.Trim()));
            c = ctx.ContentResolver?.Query(uri!,
                new[] { ContactsContract.CommonDataKinds.Phone.InterfaceConsts.DisplayName,
                        ContactsContract.CommonDataKinds.Phone.Number },
                null, null, null);
            while (c != null && c.MoveToNext() && result.Count < max)
            {
                var n = c.GetString(0) ?? "";
                var num = c.GetString(1) ?? "";
                if (num.Length > 0) result.Add(new Contact(n, num));
            }
        }
        catch (Exception ex) { Android.Util.Log.Warn("VIRA_Device", $"FindContacts: {ex.Message}"); }
        finally { c?.Close(); }
        return result;
    }

    /// <summary>Ubah nomor lokal jadi format internasional yang diterima wa.me.</summary>
    public static string ToWaNumber(string raw, string countryCode = "62")
        => VIRA.Mobile.SharedServices.AppMatcher.ToWaNumber(raw, countryCode);

    /// <summary>
    /// Intent WhatsApp ke satu nomor dengan teks sudah terisi. Pengguna menekan kirim
    /// sendiri, kecuali Accessibility Service VIRA aktif dan pengguna menyetujui kirim otomatis.
    /// </summary>
    public static (Intent Intent, string? Package) WhatsAppTo(Context ctx, string number, string? text)
    {
        var url = $"https://wa.me/{ToWaNumber(number)}";
        if (!string.IsNullOrWhiteSpace(text)) url += "?text=" + Android.Net.Uri.Encode(text);
        var i = new Intent(Intent.ActionView, Android.Net.Uri.Parse(url));
        i.AddFlags(ActivityFlags.NewTask);

        // Arahkan langsung ke WhatsApp yang terpasang. Tanpa ini, tautan wa.me bisa
        // dibuka browser, dan ketuk otomatis "Kirim" tidak akan pernah menemukan tombolnya.
        var pkg = WhatsAppPackage(ctx);
        if (pkg != null) i.SetPackage(pkg);
        return (i, pkg);
    }

    /// <summary>Paket WhatsApp yang terpasang (biasa atau Business), atau null bila tidak ada.</summary>
    public static string? WhatsAppPackage(Context ctx)
    {
        foreach (var pkg in new[] { "com.whatsapp", "com.whatsapp.w4b" })
        {
            try
            {
                if (ctx.PackageManager?.GetLaunchIntentForPackage(pkg) != null) return pkg;
            }
            catch { }
        }
        return null;
    }
}
#endif
