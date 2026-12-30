using Android.App;
using Android.Bluetooth;
using Android.Bluetooth.LE;
using Android.Content;
using Android.Content.PM;
using Android.OS;
using Android.Views;
using Android.Widget;
using VIRA.Mobile.Services;
using VIRA.Mobile.SharedServices;

namespace VIRA.Mobile.Activities;

/// <summary>Layar pairing band: pindai perangkat BLE (utamanya yang menyiarkan detak jantung), pilih, sambungkan.</summary>
[Activity(Label = "Band & Kesehatan", Exported = false, Theme = "@style/AppTheme")]
public class HealthBandActivity : Activity
{
    private const int ReqPerms = 4101;
    private LinearLayout? _list;
    private TextView? _status;
    private BluetoothLeScanner? _scanner;
    private ScanCb? _cb;
    private bool _scanning, _showAll;
    private Java.Lang.IRunnable? _scanTimeout;
    private TextView? _a11yStatus;
    private readonly Dictionary<string, (string Name, bool Hr, int Rssi)> _found = new();
    private Handler? _ui;

    protected override void OnCreate(Bundle? b)
    {
        base.OnCreate(b);
        _ui = new Handler(Looper.MainLooper!);
        HealthAndroidSetup.Init(this);
        var root = new LinearLayout(this) { Orientation = Orientation.Vertical };
        root.SetPadding(40, 60, 40, 40);

        root.AddView(new TextView(this) { Text = "⌚ Band & Kesehatan", TextSize = 22 });
        _status = new TextView(this) { TextSize = 14 };
        _status.SetPadding(0, 16, 0, 16);
        root.AddView(_status);

        root.AddView(new TextView(this)
        {
            TextSize = 13,
            Text = "Cara memasangkan band Huawei / lainnya:\n" +
                   "1. Di band/jam, aktifkan “Siarkan detak jantung” (Huawei: Pengaturan › Bagikan data detak jantung ke perangkat lain; Xiaomi/Amazfit/Honor: menu serupa).\n" +
                   "2. Tekan Pindai di bawah dan pilih perangkat Anda.\n" +
                   "Band yang tidak menyiarkan detak jantung tidak bisa dibaca langsung — gunakan pencatatan manual (“catat langkah 5000”)."
        });

        var row = new LinearLayout(this) { Orientation = Orientation.Horizontal };
        var scan = new Button(this) { Text = "Pindai" };
        scan.Click += (s, e) => StartScan();
        var all = new CheckBox(this) { Text = "Tampilkan semua perangkat" };
        all.CheckedChange += (s, e) => { _showAll = e.IsChecked; Render(); };
        var disc = new Button(this) { Text = "Putuskan" };
        disc.Click += (s, e) => { BandConnectionService.Stop(this); HealthService.Instance.BandName = null; RefreshStatus(); };
        row.AddView(scan); row.AddView(disc);
        root.AddView(row);
        root.AddView(all);

        AddStravaSection(root);
        AddDeviceControlSection(root);
        AddInfoKeysSection(root);

        _list = new LinearLayout(this) { Orientation = Orientation.Vertical };
        var sv = new ScrollView(this);
        sv.AddView(_list);
        root.AddView(sv);
        SetContentView(root);
        RefreshStatus();
    }

    protected override void OnPause() { StopScan(); base.OnPause(); }
    protected override void OnResume() { base.OnResume(); RefreshStatus(); RefreshStrava(); RefreshA11yStatus(); }



    /// <summary>
    /// Kontrol perangkat: izin agar VIRA boleh menekan tombol kirim di aplikasi lain.
    /// Hanya pintu ke Pengaturan Android — aplikasi tidak bisa menyalakannya sendiri.
    /// </summary>
    private void AddDeviceControlSection(LinearLayout root)
    {
        root.AddView(new TextView(this) { Text = "🤖 Bantuan ketuk & ketik (opsional)", TextSize = 15 });
        root.AddView(new TextView(this)
        {
            TextSize = 12,
            Text = "Izinkan VIRA menekan tombol “Kirim” di WhatsApp setelah pesan terisi. " +
                   "Harus dinyalakan sendiri di Pengaturan → Aksesibilitas, dan selama aktif " +
                   "selalu ada notifikasi pengingat. VIRA tidak memantau atau menyimpan isi layar Anda."
        });

        _a11yStatus = new TextView(this) { TextSize = 13 };
        root.AddView(_a11yStatus);

        var btn = new Button(this) { Text = "Buka Pengaturan Aksesibilitas" };
        btn.Click += (s, e) => Services.ViraAccessibilityService.OpenSettings(this);
        root.AddView(btn);

        RefreshA11yStatus();
    }

    private void RefreshA11yStatus()
    {
        if (_a11yStatus == null) return;
        _a11yStatus.Text = Services.ViraAccessibilityService.IsRunning
            ? "Status: aktif ✅ — VIRA bisa menekan kirim untuk Anda (selalu minta persetujuan tiap pesan)."
            : "Status: tidak aktif — pesan tetap bisa disiapkan, Anda yang menekan kirim.";
    }

    private void AddInfoKeysSection(LinearLayout root)
    {
        root.AddView(new TextView(this) { Text = "🔑 Kunci data cuaca & berita (opsional, gratis)", TextSize = 15 });
        root.AddView(new TextView(this) { TextSize = 12, Text = "OpenWeather (openweathermap.org) untuk cuaca; NewsAPI (newsapi.org) untuk berita. Tanpa kunci, VIRA tidak menampilkan data cuaca/berita." });
        var w = new EditText(this) { Hint = "OpenWeather API key" }; w.SetSingleLine(true);
        var n = new EditText(this) { Hint = "NewsAPI key" }; n.SetSingleLine(true);
        var save = new Button(this) { Text = "Simpan kunci" };
        save.Click += (s, e) =>
        {
            HealthAndroidSetup.SaveInfoKeys(this, w.Text, n.Text);
            Toast.MakeText(this, "Kunci disimpan", ToastLength.Short)?.Show();
        };
        root.AddView(w); root.AddView(n); root.AddView(save);
    }

    private TextView? _stravaStatus;

    private void AddStravaSection(LinearLayout root)
    {
        root.AddView(new TextView(this) { Text = "🏃 Strava (olahraga; data Huawei Health ikut bila disinkronkan ke Strava)", TextSize = 15 });
        root.AddView(new TextView(this)
        {
            TextSize = 12,
            Text = "Buat aplikasi di strava.com/settings/api. Isi “Authorization Callback Domain” dengan: localhost\n" +
                   "Lalu isi Client ID dan Client Secret di bawah. Data disimpan hanya di HP ini."
        });
        var id = new EditText(this) { Hint = "Client ID", Text = StravaService.Instance.ClientId ?? "" };
        id.SetSingleLine(true);
        var sec = new EditText(this) { Hint = "Client Secret" };
        sec.SetSingleLine(true);
        sec.InputType = Android.Text.InputTypes.ClassText | Android.Text.InputTypes.TextVariationPassword;
        if (!string.IsNullOrEmpty(StravaService.Instance.ClientSecret)) sec.Hint = "Client Secret (tersimpan)";
        root.AddView(id); root.AddView(sec);

        var row = new LinearLayout(this) { Orientation = Orientation.Horizontal };
        var connect = new Button(this) { Text = "Hubungkan" };
        connect.Click += (s, e) =>
        {
            var newId = id.Text?.Trim() ?? "";
            var newSec = sec.Text?.Trim() ?? "";
            if (newId.Length > 0 && newSec.Length > 0) HealthAndroidSetup.SaveStravaCredentials(this, newId, newSec);
            else if (!StravaService.Instance.IsConfigured) { Toast.MakeText(this, "Isi Client ID dan Client Secret dulu", ToastLength.Long)?.Show(); return; }
            else HealthAndroidSetup.SaveStravaCredentials(this, newId.Length > 0 ? newId : StravaService.Instance.ClientId!, StravaService.Instance.ClientSecret!);
            if (!HealthAndroidSetup.BeginStravaAuth(this)) Toast.MakeText(this, "Strava belum diatur", ToastLength.Long)?.Show();
        };
        var sync = new Button(this) { Text = "Sinkron" };
        sync.Click += async (s, e) =>
        {
            var (ok, msg) = await StravaService.Instance.SyncAsync(force: true);
            Toast.MakeText(this, ok ? $"Strava: {msg}" : msg, ToastLength.Long)?.Show();
            RefreshStrava();
        };
        var off = new Button(this) { Text = "Putuskan" };
        off.Click += async (s, e) => { await StravaService.Instance.DisconnectAsync(); RefreshStrava(); };
        row.AddView(connect); row.AddView(sync); row.AddView(off);
        root.AddView(row);
        _stravaStatus = new TextView(this) { TextSize = 13 };
        _stravaStatus.SetPadding(0, 8, 0, 24);
        root.AddView(_stravaStatus);
        RefreshStrava();
    }

    private void RefreshStrava()
    {
        if (_stravaStatus == null) return;
        var s = StravaService.Instance;
        _stravaStatus.Text = s.IsConnected ? $"Strava: terhubung ({s.Cached.Count} aktivitas 30 hari)" : "Strava: belum terhubung";
    }

    private void RefreshStatus()
    {
        var p = GetSharedPreferences(BandConnectionService.PrefsName, FileCreationMode.Private)!;
        var name = p.GetString(BandConnectionService.PrefName, null);
        if (_status != null) _status.Text = name == null ? "Belum ada band dipasangkan." :
            $"Band: {name} — {(HealthService.Instance.BandConnected ? "terhubung" : "menyambung/terputus")}";
    }

    private string[] NeededPermissions() => Build.VERSION.SdkInt >= BuildVersionCodes.S
        ? new[] { Android.Manifest.Permission.BluetoothScan, Android.Manifest.Permission.BluetoothConnect }
        : new[] { Android.Manifest.Permission.AccessFineLocation };

    private bool HasPermissions() => NeededPermissions().All(p => CheckSelfPermission(p) == Permission.Granted);

    private void StartScan()
    {
        if (!HasPermissions()) { RequestPermissions(NeededPermissions(), ReqPerms); return; }
        var adapter = ((BluetoothManager?)GetSystemService(BluetoothService))?.Adapter;
        if (adapter == null) { Toast.MakeText(this, "Perangkat ini tidak punya Bluetooth", ToastLength.Long)?.Show(); return; }
        if (!adapter.IsEnabled) { Toast.MakeText(this, "Nyalakan Bluetooth dulu", ToastLength.Long)?.Show(); return; }
        StopScan(); // hentikan pemindaian sebelumnya agar callback lama tidak bocor
        _scanner = adapter.BluetoothLeScanner;
        if (_scanner == null) return;
        _found.Clear(); Render();
        _cb = new ScanCb(this);
        _scanner.StartScan(_cb);
        _scanning = true;
        if (_status != null) _status.Text = "Memindai 15 detik…";
        _scanTimeout = new Java.Lang.Runnable(() => { _scanTimeout = null; StopScan(); RefreshStatus(); });
        _ui?.PostDelayed(_scanTimeout, 15_000);
    }

    private void StopScan()
    {
        if (_scanTimeout != null) { _ui?.RemoveCallbacks(_scanTimeout); _scanTimeout = null; }
        if (!_scanning) return;
        _scanning = false;
        try { if (_cb != null) _scanner?.StopScan(_cb); } catch { }
        _cb = null;
    }

    protected override void OnDestroy() { StopScan(); base.OnDestroy(); }

    public override void OnRequestPermissionsResult(int requestCode, string[] permissions, Permission[] grantResults)
    {
        base.OnRequestPermissionsResult(requestCode, permissions, grantResults);
        if (requestCode != ReqPerms) return;
        if (grantResults.Length > 0 && grantResults.All(g => g == Permission.Granted)) StartScan();
        else Toast.MakeText(this, "Izin Bluetooth diperlukan untuk memindai band", ToastLength.Long)?.Show();
    }

    private void OnFound(ScanResult r)
    {
        var dev = r.Device; if (dev == null) return;
        string name; try { name = dev.Name ?? r.ScanRecord?.DeviceName ?? ""; } catch { name = ""; }
        var hr = r.ScanRecord?.ServiceUuids?.Any(u => u.ToString()!.Equals(BleHealthParsers.HeartRateService, StringComparison.OrdinalIgnoreCase)) == true;
        _found[dev.Address!] = (name, hr, r.Rssi);
        Render();
    }

    private void Render()
    {
        if (_list == null) return;
        _list.RemoveAllViews();
        var items = _found.Where(kv => _showAll || kv.Value.Hr)
                          .OrderByDescending(kv => kv.Value.Hr).ThenByDescending(kv => kv.Value.Rssi).ToList();
        if (items.Count == 0)
        {
            _list.AddView(new TextView(this) { Text = _scanning ? "Mencari…" : "Tidak ada band yang menyiarkan detak jantung. Pastikan fitur siaran aktif di band." });
            return;
        }
        foreach (var kv in items)
        {
            var label = (string.IsNullOrEmpty(kv.Value.Name) ? "(tanpa nama)" : kv.Value.Name) + (kv.Value.Hr ? "  ❤️" : "") + $"\n{kv.Key}  •  {kv.Value.Rssi} dBm";
            var btn = new Button(this) { Text = label, Gravity = GravityFlags.Start };
            var addr = kv.Key; var nm = string.IsNullOrEmpty(kv.Value.Name) ? addr : kv.Value.Name;
            btn.Click += (s, e) => Pair(addr, nm);
            _list.AddView(btn);
        }
    }

    private void Pair(string address, string name)
    {
        StopScan();
        GetSharedPreferences(BandConnectionService.PrefsName, FileCreationMode.Private)!.Edit()!
            .PutString(BandConnectionService.PrefAddress, address)!.PutString(BandConnectionService.PrefName, name)!.Apply();
        HealthService.Instance.BandName = name;
        BandConnectionService.Start(this);
        Toast.MakeText(this, $"Menyambung ke {name}…", ToastLength.Short)?.Show();
        RefreshStatus();
    }

    private sealed class ScanCb : ScanCallback
    {
        private readonly HealthBandActivity _a;
        public ScanCb(HealthBandActivity a) { _a = a; }
        public override void OnScanResult(ScanCallbackType callbackType, ScanResult? result)
        { if (result != null) _a.RunOnUiThread(() => _a.OnFound(result)); }
        public override void OnScanFailed(ScanFailure errorCode)
            => _a.RunOnUiThread(() => Toast.MakeText(_a, $"Pemindaian gagal: {errorCode}", ToastLength.Long)?.Show());
    }
}
