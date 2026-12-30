using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Android.App;
using Android.Content;
using Android.Content.PM;
using Android.Graphics;
using Android.Graphics.Drawables;
using Android.OS;
using Android.Views;
using Android.Widget;
using VIRA.Mobile.Services;
using VIRA.Mobile.SharedServices;

namespace VIRA.Mobile.Activities;

[Activity(
    Label = "Command Center",
    Exported = true,
    ConfigurationChanges = ConfigChanges.Orientation | ConfigChanges.ScreenSize,
    Theme = "@style/AppTheme")]
public class CommandCenterActivity : Activity
{
    private LinearLayout? _devicesContainer;
    private TextView? _serverStatusText;
    private ProgressBar? _loadingBar;
    private RemoteDeviceManagerService _manager = new();
    private DroneEcosystemService _drone = new();
    private TextView? _eagleStatusView;
    private TextView? _moonharvestStatusView;
    private string _serverUrl = "http://103.142.21.178:5153"; // Dedicated Cloud Server
    private string _ownerToken = "VIRA-OWNER-CHANGE-ME";

    protected override void OnCreate(Bundle? savedInstanceState)
    {
        base.OnCreate(savedInstanceState);

        var prefs = GetSharedPreferences("vira_settings", FileCreationMode.Private);
        var savedUrl = prefs?.GetString("vira_server_url", null);
        if (string.IsNullOrEmpty(savedUrl) || savedUrl.Contains("10.0.2.2") || savedUrl.Contains("192.168.") || savedUrl.Contains("localhost") || savedUrl.Contains("127.0.0.1"))
        {
            _serverUrl = "http://103.142.21.178:5153";
            prefs?.Edit()?.PutString("vira_server_url", _serverUrl)?.Apply();
        }
        else
        {
            _serverUrl = savedUrl;
        }

        _ownerToken = prefs?.GetString("vira_owner_token", "VIRA-OWNER-CHANGE-ME") ?? "VIRA-OWNER-CHANGE-ME";
        _manager.Configure(_serverUrl, _ownerToken);

        BuildUI();
        LoadDevices();
    }

    private void BuildUI()
    {
        var root = new LinearLayout(this)
        {
            Orientation = Orientation.Vertical,
            LayoutParameters = new ViewGroup.LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.MatchParent)
        };
        root.SetBackgroundColor(Color.ParseColor("#0B0F19"));
        root.SetPadding(32, 48, 32, 32);

        // Header
        var header = new LinearLayout(this)
        {
            Orientation = Orientation.Horizontal,
            LayoutParameters = new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.WrapContent)
        };
        header.SetGravity(GravityFlags.CenterVertical);

        var title = new TextView(this)
        {
            Text = "🛡️ VIRA Node Center",
            TextSize = 22,
            Typeface = Typeface.DefaultBold
        };
        title.SetTextColor(Color.ParseColor("#38BDF8")); // Cyan
        header.AddView(title, new LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WrapContent) { Weight = 1 });

        var closeBtn = new Button(this)
        {
            Text = "✕",
            TextSize = 18
        };
        closeBtn.SetBackgroundColor(Color.Transparent);
        closeBtn.SetTextColor(Color.ParseColor("#94A3B8"));
        closeBtn.Click += (s, e) => Finish();
        header.AddView(closeBtn, new LinearLayout.LayoutParams(90, 90));
        root.AddView(header);

        // Server Info Bar
        _serverStatusText = new TextView(this)
        {
            Text = $"🌐 Relay: {_serverUrl} ✎ (Tap untuk Ganti)",
            TextSize = 12
        };
        _serverStatusText.SetTextColor(Color.ParseColor("#38BDF8"));
        _serverStatusText.SetPadding(0, 10, 0, 10);
        _serverStatusText.Clickable = true;
        _serverStatusText.Click += (s, e) => ShowServerConfigDialog();
        root.AddView(_serverStatusText);

        // Drone Ecosystem Quick Control Card
        root.AddView(CreateDroneEcosystemCard());

        // Loading bar
        _loadingBar = new ProgressBar(this)
        {
            Indeterminate = true,
            Visibility = ViewStates.Visible
        };
        root.AddView(_loadingBar);

        // Scrollview with devices
        var scroll = new ScrollView(this)
        {
            LayoutParameters = new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, 0) { Weight = 1 }
        };
        _devicesContainer = new LinearLayout(this)
        {
            Orientation = Orientation.Vertical,
            LayoutParameters = new ViewGroup.LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.WrapContent)
        };
        scroll.AddView(_devicesContainer);
        root.AddView(scroll);

        // Refresh Button
        var refreshBtn = new Button(this)
        {
            Text = "🔄 Refresh Node List",
            TextSize = 14
        };
        var btnBg = new GradientDrawable();
        btnBg.SetColor(Color.ParseColor("#1E293B"));
        btnBg.SetCornerRadius(16);
        refreshBtn.Background = btnBg;
        refreshBtn.SetTextColor(Color.White);
        refreshBtn.Click += (s, e) => LoadDevices();
        root.AddView(refreshBtn, new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.WrapContent)
        {
            TopMargin = 20
        });

        SetContentView(root);
    }

    private void ShowServerConfigDialog()
    {
        var builder = new AlertDialog.Builder(this);
        builder.SetTitle("🌐 Pengaturan Relay Server VIRA");

        var layout = new LinearLayout(this)
        {
            Orientation = Orientation.Vertical
        };
        layout.SetPadding(40, 20, 40, 20);

        var input = new EditText(this)
        {
            Text = _serverUrl,
            Hint = "http://192.168.31.34:5153",
            TextSize = 14
        };
        layout.AddView(input);

        var helpText = new TextView(this)
        {
            Text = "Pilihan Cepat:\n• Cloud Server: http://103.142.21.178:5153\n• Wi-Fi PC Lokal: http://192.168.31.34:5153",
            TextSize = 11
        };
        helpText.SetTextColor(Color.ParseColor("#94A3B8"));
        helpText.SetPadding(0, 16, 0, 0);
        layout.AddView(helpText);

        builder.SetView(layout);
        builder.SetPositiveButton("Simpan", (s, e) =>
        {
            var newUrl = input.Text?.Trim();
            if (!string.IsNullOrEmpty(newUrl))
            {
                if (!newUrl.StartsWith("http://") && !newUrl.StartsWith("https://"))
                    newUrl = "http://" + newUrl;

                _serverUrl = newUrl;
                var prefs = GetSharedPreferences("vira_settings", FileCreationMode.Private);
                prefs?.Edit()?.PutString("vira_server_url", _serverUrl)?.Apply();
                _manager.Configure(_serverUrl, _ownerToken);
                if (_serverStatusText != null) _serverStatusText.Text = $"🌐 Relay: {_serverUrl} ✎ (Tap untuk Ganti)";
                LoadDevices();
            }
        });
        builder.SetNeutralButton("Server Cloud", (s, e) =>
        {
            _serverUrl = "http://103.142.21.178:5153";
            var prefs = GetSharedPreferences("vira_settings", FileCreationMode.Private);
            prefs?.Edit()?.PutString("vira_server_url", _serverUrl)?.Apply();
            _manager.Configure(_serverUrl, _ownerToken);
            if (_serverStatusText != null) _serverStatusText.Text = $"🌐 Relay: {_serverUrl} ✎ (Tap untuk Ganti)";
            LoadDevices();
        });
        builder.SetNegativeButton("Batal", (s, e) => { });
        builder.Show();
    }

    private async void LoadDevices()
    {
        if (_loadingBar != null) _loadingBar.Visibility = ViewStates.Visible;
        if (_devicesContainer != null) _devicesContainer.RemoveAllViews();

        var devices = await _manager.GetConnectedDevicesAsync();

        // Auto fallback probe if 0 devices found
        if (devices.Count == 0)
        {
            string[] probeUrls = { "http://103.142.21.178:5153", "http://192.168.31.34:5153", "http://127.0.0.1:5153" };
            foreach (var probe in probeUrls)
            {
                if (probe.Equals(_serverUrl, StringComparison.OrdinalIgnoreCase)) continue;
                _manager.Configure(probe, _ownerToken);
                var test = await _manager.GetConnectedDevicesAsync();
                if (test.Count > 0)
                {
                    _serverUrl = probe;
                    devices = test;
                    var prefs = GetSharedPreferences("vira_settings", FileCreationMode.Private);
                    prefs?.Edit()?.PutString("vira_server_url", _serverUrl)?.Apply();
                    if (_serverStatusText != null) _serverStatusText.Text = $"🌐 Relay: {_serverUrl} ✎ (Tap untuk Ganti)";
                    break;
                }
            }
            if (devices.Count == 0)
            {
                _manager.Configure(_serverUrl, _ownerToken);
            }
        }

        if (_loadingBar != null) _loadingBar.Visibility = ViewStates.Gone;

        if (devices.Count == 0)
        {
            var emptyText = new TextView(this)
            {
                Text = $"Belum ada VIRA Lite node yang terhubung ke {_serverUrl}.\nPastikan service vira-server & vira-lite berjalan di PC.",
                TextSize = 14
            };
            emptyText.SetTextColor(Color.ParseColor("#94A3B8"));
            emptyText.SetPadding(20, 40, 20, 20);
            emptyText.Gravity = GravityFlags.Center;
            _devicesContainer?.AddView(emptyText);

            var configBtn = new Button(this) { Text = "⚙️ Ubah Alamat Server / Relay", TextSize = 13 };
            configBtn.SetTextColor(Color.White);
            var cBg = new GradientDrawable();
            cBg.SetColor(Color.ParseColor("#0284C7"));
            cBg.SetCornerRadius(14);
            configBtn.Background = cBg;
            configBtn.Click += (s, e) => ShowServerConfigDialog();
            _devicesContainer?.AddView(configBtn);
            return;
        }

        foreach (var device in devices)
        {
            var card = CreateDeviceCard(device);
            _devicesContainer?.AddView(card);
        }
    }

    private View CreateDeviceCard(RemoteDeviceItem device)
    {
        var card = new LinearLayout(this)
        {
            Orientation = Orientation.Vertical,
            LayoutParameters = new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.WrapContent)
            {
                BottomMargin = 24
            }
        };
        var bg = new GradientDrawable();
        bg.SetColor(Color.ParseColor("#1E293B"));
        bg.SetStroke(2, Color.ParseColor(device.IsOnline ? "#22C55E" : "#475569"));
        bg.SetCornerRadius(18);
        card.Background = bg;
        card.SetPadding(28, 28, 28, 28);

        // Header status
        var row = new LinearLayout(this)
        {
            Orientation = Orientation.Horizontal,
            LayoutParameters = new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.WrapContent)
        };

        var nameText = new TextView(this)
        {
            Text = $"💻 {device.Alias}",
            TextSize = 16,
            Typeface = Typeface.DefaultBold
        };
        nameText.SetTextColor(Color.White);
        row.AddView(nameText, new LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WrapContent) { Weight = 1 });

        var statusBadge = new TextView(this)
        {
            Text = device.IsOnline ? "ONLINE" : "OFFLINE",
            TextSize = 11,
            Typeface = Typeface.DefaultBold
        };
        statusBadge.SetTextColor(Color.ParseColor(device.IsOnline ? "#22C55E" : "#EF4444"));
        row.AddView(statusBadge);
        card.AddView(row);

        // Details
        var detailsText = new TextView(this)
        {
            Text = $"OS: {device.OS}\nID: {device.DeviceId[..Math.Min(12, device.DeviceId.Length)]}...",
            TextSize = 12
        };
        detailsText.SetTextColor(Color.ParseColor("#94A3B8"));
        detailsText.SetPadding(0, 12, 0, 18);
        card.AddView(detailsText);

        // Action Buttons Row (Terminal CLI & File Explorer)
        var actionRow = new LinearLayout(this)
        {
            Orientation = Orientation.Horizontal,
            LayoutParameters = new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.WrapContent)
        };

        var termBtn = new Button(this) { Text = "💻 Run CLI", TextSize = 12 };
        termBtn.SetTextColor(Color.White);
        var tBg = new GradientDrawable();
        tBg.SetColor(Color.ParseColor("#0F172A"));
        tBg.SetCornerRadius(12);
        termBtn.Background = tBg;
        termBtn.Click += (s, e) => ShowCliDialog(device);
        actionRow.AddView(termBtn, new LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WrapContent) { Weight = 1, RightMargin = 10 });

        var fileBtn = new Button(this) { Text = "📁 File Manager", TextSize = 12 };
        fileBtn.SetTextColor(Color.White);
        var fBg = new GradientDrawable();
        fBg.SetColor(Color.ParseColor("#0F172A"));
        fBg.SetCornerRadius(12);
        fileBtn.Background = fBg;
        fileBtn.Click += (s, e) => ShowFileDialog(device);
        actionRow.AddView(fileBtn, new LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WrapContent) { Weight = 1, LeftMargin = 10 });

        card.AddView(actionRow);

        // Ecosystem Quick Buttons Row (Eagle GCS & Moonharvest)
        var ecoRow = new LinearLayout(this)
        {
            Orientation = Orientation.Horizontal,
            LayoutParameters = new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.WrapContent)
            {
                TopMargin = 14
            }
        };

        var eagleBtn = new Button(this) { Text = "🦅 Eagle GCS", TextSize = 12 };
        eagleBtn.SetTextColor(Color.White);
        var eBg = new GradientDrawable();
        eBg.SetColor(Color.ParseColor("#0369A1"));
        eBg.SetCornerRadius(12);
        eagleBtn.Background = eBg;
        eagleBtn.Click += (s, e) => ShowEagleDeviceDialog(device);
        ecoRow.AddView(eagleBtn, new LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WrapContent) { Weight = 1, RightMargin = 10 });

        var moonBtn = new Button(this) { Text = "🌾 Moonharvest", TextSize = 12 };
        moonBtn.SetTextColor(Color.White);
        var mBg = new GradientDrawable();
        mBg.SetColor(Color.ParseColor("#15803D"));
        mBg.SetCornerRadius(12);
        moonBtn.Background = mBg;
        moonBtn.Click += (s, e) => ShowMoonharvestDeviceDialog(device);
        ecoRow.AddView(moonBtn, new LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WrapContent) { Weight = 1, LeftMargin = 10 });

        card.AddView(ecoRow);
        return card;
    }

    private void ShowCliDialog(RemoteDeviceItem device)
    {
        var intent = new Intent(this, typeof(RemoteTerminalActivity));
        intent.PutExtra("deviceId", device.DeviceId);
        intent.PutExtra("deviceAlias", device.Alias);
        intent.PutExtra("deviceOS", device.OS);
        StartActivity(intent);
    }

    private void ShowEagleDeviceDialog(RemoteDeviceItem device)
    {
        var options = new string[] 
        { 
            "⚡ Quick Actions Eagle (Mode, Arm, Mission, RTL)",
            "📊 Buka Live Telemetry HUD (Alt, Speed, Bat, GPS)",
            "▶️ Jalankan Eagle GCS", 
            "⏹️ Hentikan Eagle GCS", 
            "🎮 Jalankan Simulator MAVLink SITL",
            "ℹ️ Cek Status Eagle GCS" 
        };
        var builder = new AlertDialog.Builder(this);
        builder.SetTitle($"🦅 Eagle GCS - {device.Alias}");
        builder.SetItems(options, async (s, e) =>
        {
            if (e.Which == 0)
            {
                ShowEagleQuickActionsSheet(device);
                return;
            }

            if (e.Which == 1)
            {
                var intent = new Intent(this, typeof(EagleDashboardActivity));
                intent.PutExtra("deviceId", device.DeviceId);
                intent.PutExtra("deviceAlias", device.Alias);
                StartActivity(intent);
                return;
            }

            string res = "";
            Toast.MakeText(this, "Memproses perintah Eagle GCS...", ToastLength.Short)?.Show();
            if (e.Which == 2)
                res = await _manager.LaunchRemoteEagleAsync(device.DeviceId);
            else if (e.Which == 3)
                res = await _manager.StopRemoteEagleAsync(device.DeviceId);
            else if (e.Which == 4)
                res = await _manager.SendEagleCommandAsync(device.DeviceId, "sim");
            else if (e.Which == 5)
                res = await _manager.GetRemoteEagleStatusAsync(device.DeviceId);

            var resultDialog = new AlertDialog.Builder(this);
            resultDialog.SetTitle($"Eagle GCS ({device.Alias})");
            resultDialog.SetMessage(res);
            resultDialog.SetPositiveButton("Tutup", (ds, de) => { });
            resultDialog.Show();
        });
        builder.SetNegativeButton("Batal", (s, e) => { });
        builder.Show();
    }

    private void ShowEagleQuickActionsSheet(RemoteDeviceItem device)
    {
        var actions = new string[]
        {
            "✈️ Ubah Flight Mode (AUTO, LOITER, RTL, STABILIZE, LAND)",
            "⚔️ ARM Wahana (Aktifkan Motor)",
            "🛡️ DISARM Wahana (Matikan Motor)",
            "🚀 Start Mission (Misi Waypoint AUTO)",
            "⏸️ Pause Mission (Hold di Tempat)",
            "🛫 Takeoff Otomatis (15 Meter)",
            "🛬 Land Otomatis (Mendarat)",
            "🏠 RTL (Return To Launch / Pulang)",
            "▶️ Resume Mission (Lanjutkan Rute)",
            "⚠️ Force ARM (Override Pre-arm Check)",
            "🛑 Emergency Motor Cut (Matikan Paksa)",
            "🔄 Reboot FCU Autopilot",
            "📊 Buka Live Telemetry HUD Lengkap"
        };

        var builder = new AlertDialog.Builder(this);
        builder.SetTitle($"⚡ Quick Actions - {device.Alias}");
        builder.SetItems(actions, async (s, e) =>
        {
            if (e.Which == 0)
            {
                var modes = new string[] { "AUTO", "LOITER", "RTL", "STABILIZE", "LAND", "GUIDED", "FBWA" };
                var mB = new AlertDialog.Builder(this);
                mB.SetTitle("Pilih Flight Mode");
                mB.SetItems(modes, async (ms, me) =>
                {
                    var chosen = modes[me.Which];
                    Toast.MakeText(this, $"Mengubah mode ke {chosen}...", ToastLength.Short)?.Show();
                    await DangerousUi.RunAsync(this, device.Alias ?? device.DeviceId, $"mode:{chosen}", async () =>
                    {
                        var r = await _manager.SendEagleCommandAsync(device.DeviceId, $"mode:{chosen}");
                        Toast.MakeText(this, r, ToastLength.Long)?.Show();
                    });
                });
                mB.SetNegativeButton("Batal", (ms, me) => { });
                mB.Show();
                return;
            }

            if (e.Which == 12)
            {
                var intent = new Intent(this, typeof(EagleDashboardActivity));
                intent.PutExtra("deviceId", device.DeviceId);
                intent.PutExtra("deviceAlias", device.Alias);
                StartActivity(intent);
                return;
            }

            string cmd = e.Which switch
            {
                1 => "arm",
                2 => "disarm",
                3 => "start_mission",
                4 => "pause_mission",
                5 => "takeoff:15",
                6 => "land",
                7 => "rtl",
                8 => "continue_mission",
                9 => "force_arm",
                10 => "force_disarm",
                11 => "reboot",
                _ => ""
            };

            if (!string.IsNullOrEmpty(cmd))
            {
                await DangerousUi.RunAsync(this, device.Alias ?? device.DeviceId, cmd, async () =>
                {
                    Toast.MakeText(this, $"Mengirim perintah '{cmd}'...", ToastLength.Short)?.Show();
                    var r = await _manager.SendEagleCommandAsync(device.DeviceId, cmd);
                    Toast.MakeText(this, r, ToastLength.Long)?.Show();
                });
            }
        });
        builder.SetNegativeButton("Tutup", (s, e) => { });
        builder.Show();
    }

    private void ShowMoonharvestDeviceDialog(RemoteDeviceItem device)
    {
        var options = new string[] { "▶️ Jalankan Moonharvest", "⏹️ Hentikan Moonharvest", "ℹ️ Cek Status Moonharvest" };
        var builder = new AlertDialog.Builder(this);
        builder.SetTitle($"🌾 Moonharvest - {device.Alias}");
        builder.SetItems(options, async (s, e) =>
        {
            string res = "";
            Toast.MakeText(this, "Memproses perintah Moonharvest...", ToastLength.Short)?.Show();
            if (e.Which == 0)
                res = await _manager.LaunchRemoteMoonharvestAsync(device.DeviceId);
            else if (e.Which == 1)
                res = await _manager.StopRemoteMoonharvestAsync(device.DeviceId);
            else if (e.Which == 2)
                res = await _manager.GetRemoteMoonharvestStatusAsync(device.DeviceId);

            var resultDialog = new AlertDialog.Builder(this);
            resultDialog.SetTitle($"Moonharvest ({device.Alias})");
            resultDialog.SetMessage(res);
            resultDialog.SetPositiveButton("Tutup", (ds, de) => { });
            resultDialog.Show();
        });
        builder.SetNegativeButton("Batal", (s, e) => { });
        builder.Show();
    }

    private void ShowFileDialog(RemoteDeviceItem device)
    {
        var intent = new Intent(this, typeof(RemoteFileManagerActivity));
        intent.PutExtra("deviceId", device.DeviceId);
        intent.PutExtra("deviceAlias", device.Alias);
        intent.PutExtra("deviceOS", device.OS);
        intent.PutExtra("initialPath", "~");
        StartActivity(intent);
    }

    private View CreateDroneEcosystemCard()
    {
        var card = new LinearLayout(this)
        {
            Orientation = Orientation.Vertical,
            LayoutParameters = new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.WrapContent)
            {
                BottomMargin = 16,
                TopMargin = 8
            }
        };
        var bg = new GradientDrawable();
        bg.SetColor(Color.ParseColor("#111827"));
        bg.SetStroke(2, Color.ParseColor("#38BDF8"));
        bg.SetCornerRadius(18);
        card.Background = bg;
        card.SetPadding(24, 20, 24, 20);

        var title = new TextView(this)
        {
            Text = "🚁 Drone & AI Ecosystem (Full Access)",
            TextSize = 15,
            Typeface = Typeface.DefaultBold
        };
        title.SetTextColor(Color.ParseColor("#38BDF8"));
        card.AddView(title);

        // Eagle GCS Row
        _eagleStatusView = new TextView(this)
        {
            Text = "🦅 Eagle GCS: Checking...",
            TextSize = 12
        };
        _eagleStatusView.SetTextColor(Color.ParseColor("#E2E8F0"));
        _eagleStatusView.SetPadding(0, 10, 0, 8);
        card.AddView(_eagleStatusView);

        var eagleBtnRow = new LinearLayout(this)
        {
            Orientation = Orientation.Horizontal,
            LayoutParameters = new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.WrapContent)
            {
                BottomMargin = 14
            }
        };

        var startEagleBtn = new Button(this) { Text = "▶ Start Eagle", TextSize = 11 };
        startEagleBtn.SetTextColor(Color.White);
        var eb1 = new GradientDrawable();
        eb1.SetColor(Color.ParseColor("#0284C7"));
        eb1.SetCornerRadius(10);
        startEagleBtn.Background = eb1;
        startEagleBtn.Click += async (s, e) =>
        {
            Toast.MakeText(this, "Memulai Eagle GCS (Web & MAVLink)...", ToastLength.Short)?.Show();
            var res = await _drone.StartEagleGcsAsync();
            UpdateEcosystemStatus();
            Toast.MakeText(this, res.Message, ToastLength.Long)?.Show();
        };
        eagleBtnRow.AddView(startEagleBtn, new LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WrapContent) { Weight = 1, RightMargin = 8 });

        var stopEagleBtn = new Button(this) { Text = "⏹ Stop", TextSize = 11 };
        stopEagleBtn.SetTextColor(Color.White);
        var eb2 = new GradientDrawable();
        eb2.SetColor(Color.ParseColor("#475569"));
        eb2.SetCornerRadius(10);
        stopEagleBtn.Background = eb2;
        stopEagleBtn.Click += async (s, e) =>
        {
            await _drone.StopEagleGcsAsync();
            UpdateEcosystemStatus();
            Toast.MakeText(this, "Eagle GCS dihentikan.", ToastLength.Short)?.Show();
        };
        eagleBtnRow.AddView(stopEagleBtn, new LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WrapContent) { Weight = 1, RightMargin = 8 });

        var openWebBtn = new Button(this) { Text = "🌐 Web (5000)", TextSize = 11 };
        openWebBtn.SetTextColor(Color.White);
        var eb3 = new GradientDrawable();
        eb3.SetColor(Color.ParseColor("#1E293B"));
        eb3.SetCornerRadius(10);
        openWebBtn.Background = eb3;
        openWebBtn.Click += (s, e) =>
        {
            try
            {
                var intent = new Intent(Intent.ActionView, Android.Net.Uri.Parse("http://localhost:5000"));
                StartActivity(intent);
            }
            catch (Exception ex)
            {
                Toast.MakeText(this, $"Buka http://localhost:5000: {ex.Message}", ToastLength.Short)?.Show();
            }
        };
        eagleBtnRow.AddView(openWebBtn, new LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WrapContent) { Weight = 1 });
        card.AddView(eagleBtnRow);

        // Moonharvest Row
        _moonharvestStatusView = new TextView(this)
        {
            Text = "🌾 Moonharvest: Checking...",
            TextSize = 12
        };
        _moonharvestStatusView.SetTextColor(Color.ParseColor("#E2E8F0"));
        _moonharvestStatusView.SetPadding(0, 4, 0, 8);
        card.AddView(_moonharvestStatusView);

        var moonBtnRow = new LinearLayout(this)
        {
            Orientation = Orientation.Horizontal,
            LayoutParameters = new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.WrapContent)
        };

        var startMoonBtn = new Button(this) { Text = "▶ Start Demo", TextSize = 11 };
        startMoonBtn.SetTextColor(Color.White);
        var mb1 = new GradientDrawable();
        mb1.SetColor(Color.ParseColor("#16A34A"));
        mb1.SetCornerRadius(10);
        startMoonBtn.Background = mb1;
        startMoonBtn.Click += async (s, e) =>
        {
            Toast.MakeText(this, "Memulai Moonharvest Detection...", ToastLength.Short)?.Show();
            var res = await _drone.StartMoonharvestDemoAsync();
            UpdateEcosystemStatus();
            Toast.MakeText(this, res.Message, ToastLength.Long)?.Show();
        };
        moonBtnRow.AddView(startMoonBtn, new LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WrapContent) { Weight = 1, RightMargin = 8 });

        var stopMoonBtn = new Button(this) { Text = "⏹ Stop", TextSize = 11 };
        stopMoonBtn.SetTextColor(Color.White);
        var mb2 = new GradientDrawable();
        mb2.SetColor(Color.ParseColor("#475569"));
        mb2.SetCornerRadius(10);
        stopMoonBtn.Background = mb2;
        stopMoonBtn.Click += async (s, e) =>
        {
            await _drone.StopMoonharvestAsync();
            UpdateEcosystemStatus();
            Toast.MakeText(this, "Moonharvest dihentikan.", ToastLength.Short)?.Show();
        };
        moonBtnRow.AddView(stopMoonBtn, new LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WrapContent) { Weight = 1 });

        card.AddView(moonBtnRow);

        // Trigger initial check
        UpdateEcosystemStatus();

        return card;
    }

    private async void UpdateEcosystemStatus()
    {
        try
        {
            var eagle = await _drone.GetEagleStatusAsync();
            if (_eagleStatusView != null)
            {
                _eagleStatusView.Text = $"🦅 Eagle GCS: {(eagle.IsRunning ? "ONLINE (Port 5000)" : "OFFLINE")}";
                _eagleStatusView.SetTextColor(Color.ParseColor(eagle.IsRunning ? "#22C55E" : "#94A3B8"));
            }

            var moon = await _drone.GetMoonharvestStatusAsync();
            if (_moonharvestStatusView != null)
            {
                string fhiStr = moon.FieldHealthIndex.HasValue ? $" (FHI: {moon.FieldHealthIndex.Value:F1}%)" : "";
                _moonharvestStatusView.Text = $"🌾 Moonharvest: {(moon.IsRunning ? $"RUNNING{fhiStr}" : "OFFLINE")}";
                _moonharvestStatusView.SetTextColor(Color.ParseColor(moon.IsRunning ? "#22C55E" : "#94A3B8"));
            }
        }
        catch { }
    }
}
