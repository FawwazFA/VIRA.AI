#if __ANDROID__
using Android.AccessibilityServices;
using Android.App;
using Android.Content;
using Android.OS;
using Android.Views.Accessibility;

namespace VIRA.Mobile.Services;

/// <summary>
/// Accessibility Service VIRA: mengetuk dan mengetik di aplikasi lain atas perintah pemilik,
/// mis. menekan tombol kirim di WhatsApp setelah pesan terisi.
///
/// Batasan yang disengaja:
/// • Harus diaktifkan manual oleh pengguna di Pengaturan → Aksesibilitas (tidak bisa dinyalakan dari kode).
/// • Selalu memasang notifikasi persisten selama aktif, jadi tidak pernah bekerja diam-diam.
/// • Hanya melayani permintaan dari dalam aplikasi VIRA sendiri, dan hanya satu aksi
///   per permintaan dengan batas waktu — bukan perekam layar atau pemantau terus-menerus.
/// • Tidak menyimpan isi layar ke mana pun.
/// </summary>
[Service(Label = "VIRA — Bantuan Ketuk & Ketik", Exported = false,
         Permission = "android.permission.BIND_ACCESSIBILITY_SERVICE")]
[IntentFilter(new[] { "android.accessibilityservice.AccessibilityService" })]
[MetaData("android.accessibilityservice", Resource = "@xml/vira_accessibility")]
public class ViraAccessibilityService : AccessibilityService
{
    private const string Tag = "VIRA_A11y";
    private const string Channel = "vira_a11y";
    private const int NotifId = 2101;

    private static ViraAccessibilityService? _instance;

    /// <summary>True bila layanan sedang terhubung dan siap dipakai.</summary>
    public static bool IsRunning => _instance != null;

    protected override void OnServiceConnected()
    {
        base.OnServiceConnected();
        _instance = this;
        PostPersistentNotice();
        Android.Util.Log.Info(Tag, "Accessibility Service VIRA aktif");
    }

    public override void OnDestroy()
    {
        _instance = null;
        ((NotificationManager?)GetSystemService(NotificationService))?.Cancel(NotifId);
        base.OnDestroy();
    }

    // Sengaja kosong: VIRA tidak memantau, membaca, atau menyimpan isi layar Anda.
    public override void OnAccessibilityEvent(AccessibilityEvent? e) { }
    public override void OnInterrupt() { }

    // ─── Aksi yang bisa diminta aplikasi VIRA ─────────────────────────────────

    /// <summary>
    /// Tekan tombol berlabel <paramref name="labels"/>, tetapi HANYA bila jendela yang
    /// sedang aktif milik <paramref name="expectedPackage"/>.
    ///
    /// Pembatasan paket itu penting: tanpa itu, jeda sambil menunggu layar termuat bisa
    /// membuat VIRA menekan tombol bernama sama di aplikasi lain yang kebetulan berpindah
    /// ke depan. Mengembalikan false bila layanan mati, paket tidak cocok, atau tombol
    /// tidak ditemukan.
    /// </summary>
    public static bool TapButtonIn(string expectedPackage, params string[] labels)
    {
        var s = _instance;
        if (s == null) return false;
        AccessibilityNodeInfo? root = null;
        try
        {
            root = s.RootInActiveWindow;
            if (root == null) return false;

            var active = root.PackageName;
            if (string.IsNullOrEmpty(active) ||
                !string.Equals(active, expectedPackage, StringComparison.Ordinal))
            {
                Android.Util.Log.Info(Tag, $"Lewati ketuk: jendela aktif “{active}”, diharapkan “{expectedPackage}”");
                return false;
            }
            foreach (var label in labels)
            {
                var nodes = root.FindAccessibilityNodeInfosByText(label);
                if (nodes == null) continue;
                foreach (var n in nodes)
                {
                    var target = FirstClickable(n);
                    if (target != null && target.PerformAction(Android.Views.Accessibility.Action.Click))
                        return true;
                }
            }
            // Beberapa tombol kirim hanya punya contentDescription, bukan teks.
            foreach (var label in labels)
                if (ClickByDescription(root, label)) return true;
            return false;
        }
        catch (Exception ex) { Android.Util.Log.Warn(Tag, $"TapButtonIn: {ex.Message}"); return false; }
        finally { root?.Recycle(); }
    }

    /// <summary>Paket aplikasi yang jendelanya sedang aktif, atau null.</summary>
    public static string? ActivePackage()
    {
        var s = _instance;
        if (s == null) return null;
        AccessibilityNodeInfo? root = null;
        try { root = s.RootInActiveWindow; return root?.PackageName; }
        catch { return null; }
        finally { root?.Recycle(); }
    }

    private static AccessibilityNodeInfo? FirstClickable(AccessibilityNodeInfo? n)
    {
        for (int depth = 0; n != null && depth < 8; depth++)
        {
            if (n.Clickable) return n;
            n = n.Parent;
        }
        return null;
    }

    private static bool ClickByDescription(AccessibilityNodeInfo node, string label, int depth = 0)
    {
        if (depth > 24) return false;
        var desc = node.ContentDescription;
        if (!string.IsNullOrEmpty(desc) && desc!.Contains(label, StringComparison.OrdinalIgnoreCase))
        {
            var t = FirstClickable(node);
            if (t != null && t.PerformAction(Android.Views.Accessibility.Action.Click)) return true;
        }
        for (int i = 0; i < node.ChildCount; i++)
        {
            var child = node.GetChild(i);
            if (child == null) continue;
            try { if (ClickByDescription(child, label, depth + 1)) return true; }
            finally { child.Recycle(); }
        }
        return false;
    }

    /// <summary>Isi kolom teks yang sedang fokus. False bila layanan mati atau tidak ada kolom fokus.</summary>
    public static bool TypeIntoFocusedField(string text)
    {
        var s = _instance;
        if (s == null || Build.VERSION.SdkInt < BuildVersionCodes.Lollipop) return false;
        AccessibilityNodeInfo? node = null;
        try
        {
            node = s.FindFocus(Android.Views.Accessibility.NodeFocus.Input);
            if (node == null) return false;
            var args = new Bundle();
            args.PutCharSequence(AccessibilityNodeInfo.ActionArgumentSetTextCharsequence, text);
            return node.PerformAction(Android.Views.Accessibility.Action.SetText, args);
        }
        catch (Exception ex) { Android.Util.Log.Warn(Tag, $"TypeIntoFocusedField: {ex.Message}"); return false; }
        finally { node?.Recycle(); }
    }

    // ─── Notifikasi persisten: layanan tidak pernah bekerja diam-diam ─────────

    private void PostPersistentNotice()
    {
        try
        {
            var m = (NotificationManager?)GetSystemService(NotificationService);
            if (m == null) return;
            if (Build.VERSION.SdkInt >= BuildVersionCodes.O)
            {
                var ch = new NotificationChannel(Channel, "Bantuan ketuk & ketik VIRA", NotificationImportance.Low);
                ch.Description = "Aktif selama VIRA boleh mengetuk/mengetik di aplikasi lain.";
                m.CreateNotificationChannel(ch);
            }
            var open = PendingIntent.GetActivity(this, 0,
                new Intent(Android.Provider.Settings.ActionAccessibilitySettings)
                    .AddFlags(ActivityFlags.NewTask),
                PendingIntentFlags.UpdateCurrent | PendingIntentFlags.Immutable);
            var b = (Build.VERSION.SdkInt >= BuildVersionCodes.O
                    ? new Notification.Builder(this, Channel)
                    : new Notification.Builder(this))
                .SetContentTitle("VIRA dapat mengetuk & mengetik")
                .SetContentText("Aktif. Ketuk untuk mematikan di Pengaturan Aksesibilitas.")
                .SetSmallIcon(Android.Resource.Drawable.IcDialogInfo)
                .SetContentIntent(open)
                .SetOngoing(true);
            m.Notify(NotifId, b.Build());
        }
        catch (Exception ex) { Android.Util.Log.Warn(Tag, $"Notifikasi: {ex.Message}"); }
    }

    /// <summary>Buka halaman Pengaturan Aksesibilitas agar pengguna mengaktifkan/mematikan sendiri.</summary>
    public static void OpenSettings(Context ctx)
    {
        try
        {
            ctx.StartActivity(new Intent(Android.Provider.Settings.ActionAccessibilitySettings)
                .AddFlags(ActivityFlags.NewTask));
        }
        catch (Exception ex) { Android.Util.Log.Warn(Tag, $"OpenSettings: {ex.Message}"); }
    }
}
#endif
