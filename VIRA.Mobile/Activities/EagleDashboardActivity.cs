using System;
using System.Threading;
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
    Label = "Eagle GCS Telemetry HUD",
    Exported = true,
    ConfigurationChanges = ConfigChanges.Orientation | ConfigChanges.ScreenSize,
    Theme = "@style/AppTheme",
    WindowSoftInputMode = SoftInput.AdjustResize)]
public class EagleDashboardActivity : Activity
{
    private string _deviceId = "";
    private string _deviceAlias = "";
    private readonly RemoteDeviceManagerService _manager = new();

    private TextView? _statusBadge;
    private TextView? _armBadge;
    private TextView? _modeText;
    private TextView? _batteryPercentText;
    private TextView? _batteryDetailText;
    private ProgressBar? _batteryBar;
    private TextView? _gpsFixText;
    private TextView? _gpsSatText;
    private TextView? _altRelText;
    private TextView? _altMslText;
    private TextView? _speedGroundText;
    private TextView? _speedAirText;
    private TextView? _climbText;
    private TextView? _throttleText;
    private TextView? _headingText;
    private TextView? _attitudeText;
    private TextView? _latLonText;
    private TextView? _wpText;
    private TextView? _statusLogText;
    private TextView? _lastUpdateText;
    private Button? _autoRefreshBtn;
    private ProgressBar? _loadingSpinner;

    // Quick Actions UI elements (Eagle GCS style)
    private Button? _btnQuickArmDisarm;
    private TextView? _quickConnectionDot;
    private TextView? _quickStatusText;
    private LinearLayout? _quickActionsContent;
    private TextView? _quickFeedbackText;
    private Button? _btnToggleQuickActions;
    private bool _isCurrentlyArmed = false;
    private string _currentFlightMode = "STANDBY";

    private bool _autoRefresh = true;
    private CancellationTokenSource? _refreshCts;
    private double _currentLat = 0;
    private double _currentLon = 0;

    protected override void OnCreate(Bundle? savedInstanceState)
    {
        base.OnCreate(savedInstanceState);

        _deviceId = Intent?.GetStringExtra("deviceId") ?? "";
        _deviceAlias = Intent?.GetStringExtra("deviceAlias") ?? "Eagle Node";

        var prefs = GetSharedPreferences("vira_settings", FileCreationMode.Private);
        var serverUrl = prefs?.GetString("vira_server_url", "http://103.142.21.178:5153") ?? "http://103.142.21.178:5153";
        var ownerToken = prefs?.GetString("vira_owner_token", "VIRA-OWNER-CHANGE-ME") ?? "VIRA-OWNER-CHANGE-ME";
        _manager.Configure(serverUrl, ownerToken);

        BuildUI();
        StartAutoRefreshLoop();
    }

    protected override void OnDestroy()
    {
        _refreshCts?.Cancel();
        base.OnDestroy();
    }

    private void BuildUI()
    {
        var root = new LinearLayout(this)
        {
            Orientation = Orientation.Vertical,
            LayoutParameters = new ViewGroup.LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.MatchParent)
        };
        root.SetBackgroundColor(Color.ParseColor("#0B132B"));

        // 1. Header Bar
        var header = new LinearLayout(this)
        {
            Orientation = Orientation.Horizontal,
            LayoutParameters = new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.WrapContent)
        };
        header.SetBackgroundColor(Color.ParseColor("#1C2541"));
        header.SetPadding(24, 26, 24, 26);
        header.SetGravity(GravityFlags.CenterVertical);

        var backBtn = new Button(this) { Text = "←", TextSize = 18 };
        backBtn.SetTextColor(Color.White);
        var bBg = new GradientDrawable();
        bBg.SetColor(Color.ParseColor("#3A506B"));
        bBg.SetCornerRadius(10);
        backBtn.Background = bBg;
        backBtn.Click += (s, e) => Finish();
        header.AddView(backBtn, new LinearLayout.LayoutParams(90, 85) { RightMargin = 16 });

        var titleLayout = new LinearLayout(this) { Orientation = Orientation.Vertical };
        var title = new TextView(this)
        {
            Text = "🦅 EAGLE GCS Telemetry HUD",
            TextSize = 16,
            Typeface = Typeface.DefaultBold
        };
        title.SetTextColor(Color.ParseColor("#38BDF8"));
        titleLayout.AddView(title);

        var subtitle = new TextView(this)
        {
            Text = $"Node: {_deviceAlias} • MAVLink 14550",
            TextSize = 11
        };
        subtitle.SetTextColor(Color.ParseColor("#94A3B8"));
        titleLayout.AddView(subtitle);
        header.AddView(titleLayout, new LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WrapContent) { Weight = 1 });

        // Auto Refresh Toggle Button
        _autoRefreshBtn = new Button(this) { Text = "⚡ Live", TextSize = 11 };
        _autoRefreshBtn.SetTextColor(Color.ParseColor("#38BDF8"));
        var arBg = new GradientDrawable();
        arBg.SetColor(Color.ParseColor("#0F172A"));
        arBg.SetStroke(2, Color.ParseColor("#38BDF8"));
        arBg.SetCornerRadius(10);
        _autoRefreshBtn.Background = arBg;
        _autoRefreshBtn.Click += (s, e) => ToggleAutoRefresh();
        header.AddView(_autoRefreshBtn, new LinearLayout.LayoutParams(130, 85) { RightMargin = 10 });

        // Refresh Button
        var refreshBtn = new Button(this) { Text = "🔄", TextSize = 14 };
        refreshBtn.SetTextColor(Color.White);
        var rBg = new GradientDrawable();
        rBg.SetColor(Color.ParseColor("#3A506B"));
        rBg.SetCornerRadius(10);
        refreshBtn.Background = rBg;
        refreshBtn.Click += (s, e) => _ = RefreshTelemetryAsync();
        header.AddView(refreshBtn, new LinearLayout.LayoutParams(90, 85));

        root.AddView(header);

        // Progress bar for active calls
        _loadingSpinner = new ProgressBar(this, null, Android.Resource.Attribute.ProgressBarStyleHorizontal)
        {
            Indeterminate = true,
            Visibility = ViewStates.Gone
        };
        root.AddView(_loadingSpinner);

        // 2. Scrollable Body
        var scroll = new ScrollView(this)
        {
            LayoutParameters = new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, 0) { Weight = 1 }
        };
        var body = new LinearLayout(this)
        {
            Orientation = Orientation.Vertical,
            LayoutParameters = new ViewGroup.LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.WrapContent)
        };
        body.SetPadding(20, 16, 20, 24);

        // A. Top Highlights Grid (Arm State, Flight Mode, Battery, GPS)
        var row1 = new LinearLayout(this)
        {
            Orientation = Orientation.Horizontal,
            LayoutParameters = new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.WrapContent)
            {
                BottomMargin = 12
            }
        };

        // Card 1: Arm & Mode
        var armCard = CreateCardLayout();
        _statusBadge = new TextView(this)
        {
            Text = "🔴 STANDBY / OFFLINE",
            TextSize = 11,
            Typeface = Typeface.DefaultBold
        };
        _statusBadge.SetTextColor(Color.ParseColor("#EF4444"));
        armCard.AddView(_statusBadge);

        _armBadge = new TextView(this)
        {
            Text = "DISARMED",
            TextSize = 18,
            Typeface = Typeface.DefaultBold
        };
        _armBadge.SetTextColor(Color.ParseColor("#22C55E"));
        _armBadge.SetPadding(0, 4, 0, 2);
        armCard.AddView(_armBadge);

        _modeText = new TextView(this)
        {
            Text = "MODE: STANDBY",
            TextSize = 12,
            Typeface = Typeface.Monospace
        };
        _modeText.SetTextColor(Color.ParseColor("#38BDF8"));
        armCard.AddView(_modeText);
        row1.AddView(armCard, new LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WrapContent) { Weight = 1, RightMargin = 8 });

        // Card 2: Battery HUD
        var batCard = CreateCardLayout();
        var batHeader = new TextView(this) { Text = "🔋 BATERAI UAV", TextSize = 11 };
        batHeader.SetTextColor(Color.ParseColor("#94A3B8"));
        batCard.AddView(batHeader);

        _batteryPercentText = new TextView(this)
        {
            Text = "-- %",
            TextSize = 20,
            Typeface = Typeface.DefaultBold
        };
        _batteryPercentText.SetTextColor(Color.ParseColor("#F59E0B"));
        batCard.AddView(_batteryPercentText);

        _batteryBar = new ProgressBar(this, null, Android.Resource.Attribute.ProgressBarStyleHorizontal)
        {
            Max = 100,
            Progress = 0,
            LayoutParameters = new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, 14)
            {
                TopMargin = 4,
                BottomMargin = 4
            }
        };
        batCard.AddView(_batteryBar);

        _batteryDetailText = new TextView(this)
        {
            Text = "0.0 V • 0.0 A",
            TextSize = 11,
            Typeface = Typeface.Monospace
        };
        _batteryDetailText.SetTextColor(Color.ParseColor("#CBD5E1"));
        batCard.AddView(_batteryDetailText);
        row1.AddView(batCard, new LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WrapContent) { Weight = 1 });

        body.AddView(row1);

        // B. Flight Dynamics Section (Altitude & Speed Gauges)
        var dynCard = CreateCardLayout();
        var dynHeader = new TextView(this)
        {
            Text = "🏔️ DINAMIKA PENERBANGAN (ALTITUDE & SPEED)",
            TextSize = 12,
            Typeface = Typeface.DefaultBold
        };
        dynHeader.SetTextColor(Color.ParseColor("#38BDF8"));
        dynCard.AddView(dynHeader);

        var dynGrid = new LinearLayout(this)
        {
            Orientation = Orientation.Horizontal,
            LayoutParameters = new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.WrapContent)
            {
                TopMargin = 8
            }
        };

        // Col 1: Altitude
        var altCol = new LinearLayout(this) { Orientation = Orientation.Vertical };
        var aLbl = new TextView(this) { Text = "Ketinggian (Alt):", TextSize = 11 };
        aLbl.SetTextColor(Color.ParseColor("#94A3B8"));
        altCol.AddView(aLbl);
        _altRelText = new TextView(this) { Text = "0.0 m (Rel)", TextSize = 15, Typeface = Typeface.DefaultBold };
        _altRelText.SetTextColor(Color.White);
        altCol.AddView(_altRelText);
        _altMslText = new TextView(this) { Text = "MSL: 0.0 m", TextSize = 11 };
        _altMslText.SetTextColor(Color.ParseColor("#64748B"));
        altCol.AddView(_altMslText);
        dynGrid.AddView(altCol, new LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WrapContent) { Weight = 1 });

        // Col 2: Speed
        var spdCol = new LinearLayout(this) { Orientation = Orientation.Vertical };
        var sLbl = new TextView(this) { Text = "Kecepatan (Speed):", TextSize = 11 };
        sLbl.SetTextColor(Color.ParseColor("#94A3B8"));
        spdCol.AddView(sLbl);
        _speedGroundText = new TextView(this) { Text = "0.0 m/s (Gnd)", TextSize = 15, Typeface = Typeface.DefaultBold };
        _speedGroundText.SetTextColor(Color.White);
        spdCol.AddView(_speedGroundText);
        _speedAirText = new TextView(this) { Text = "Air: 0.0 m/s", TextSize = 11 };
        _speedAirText.SetTextColor(Color.ParseColor("#64748B"));
        spdCol.AddView(_speedAirText);
        dynGrid.AddView(spdCol, new LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WrapContent) { Weight = 1 });

        // Col 3: Vertical & Throttle
        var vCol = new LinearLayout(this) { Orientation = Orientation.Vertical };
        var vLbl = new TextView(this) { Text = "Climb & Throttle:", TextSize = 11 };
        vLbl.SetTextColor(Color.ParseColor("#94A3B8"));
        vCol.AddView(vLbl);
        _climbText = new TextView(this) { Text = "+0.0 m/s", TextSize = 15, Typeface = Typeface.DefaultBold };
        _climbText.SetTextColor(Color.White);
        vCol.AddView(_climbText);
        _throttleText = new TextView(this) { Text = "Throttle: 0%", TextSize = 11 };
        _throttleText.SetTextColor(Color.ParseColor("#64748B"));
        vCol.AddView(_throttleText);
        dynGrid.AddView(vCol, new LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WrapContent) { Weight = 1 });

        dynCard.AddView(dynGrid);
        dynCard.LayoutParameters = new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.WrapContent) { BottomMargin = 12 };
        body.AddView(dynCard);

        // C. Navigation, GPS & Heading Section
        var navCard = CreateCardLayout();
        var navHeader = new TextView(this)
        {
            Text = "🧭 NAVIGASI, GPS & KOMPAS",
            TextSize = 12,
            Typeface = Typeface.DefaultBold
        };
        navHeader.SetTextColor(Color.ParseColor("#38BDF8"));
        navCard.AddView(navHeader);

        var navGrid = new LinearLayout(this)
        {
            Orientation = Orientation.Horizontal,
            LayoutParameters = new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.WrapContent)
            {
                TopMargin = 8,
                BottomMargin = 8
            }
        };

        // GPS Col
        var gpsCol = new LinearLayout(this) { Orientation = Orientation.Vertical };
        _gpsFixText = new TextView(this) { Text = "📡 GPS: No Fix", TextSize = 13, Typeface = Typeface.DefaultBold };
        _gpsFixText.SetTextColor(Color.ParseColor("#F59E0B"));
        gpsCol.AddView(_gpsFixText);
        _gpsSatText = new TextView(this) { Text = "0 Satelit • HDOP: 0.0", TextSize = 11 };
        _gpsSatText.SetTextColor(Color.ParseColor("#CBD5E1"));
        gpsCol.AddView(_gpsSatText);
        navGrid.AddView(gpsCol, new LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WrapContent) { Weight = 1 });

        // Compass & Attitude Col
        var attCol = new LinearLayout(this) { Orientation = Orientation.Vertical };
        _headingText = new TextView(this) { Text = "🧭 Heading: 0° N", TextSize = 13, Typeface = Typeface.DefaultBold };
        _headingText.SetTextColor(Color.White);
        attCol.AddView(_headingText);
        _attitudeText = new TextView(this) { Text = "Roll: 0.0° • Pitch: 0.0°", TextSize = 11 };
        _attitudeText.SetTextColor(Color.ParseColor("#CBD5E1"));
        attCol.AddView(_attitudeText);
        navGrid.AddView(attCol, new LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WrapContent) { Weight = 1 });

        navCard.AddView(navGrid);

        // Coordinates & Waypoint Bar
        var coordRow = new LinearLayout(this)
        {
            Orientation = Orientation.Horizontal,
            LayoutParameters = new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.WrapContent)
            {
                TopMargin = 6
            }
        };
        coordRow.SetGravity(GravityFlags.CenterVertical);

        _latLonText = new TextView(this)
        {
            Text = "📍 Lat: 0.0000000, Lon: 0.0000000",
            TextSize = 11,
            Typeface = Typeface.Monospace
        };
        _latLonText.SetTextColor(Color.ParseColor("#38BDF8"));
        coordRow.AddView(_latLonText, new LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WrapContent) { Weight = 1 });

        _wpText = new TextView(this)
        {
            Text = "🎯 WP: 0",
            TextSize = 11,
            Typeface = Typeface.DefaultBold
        };
        _wpText.SetTextColor(Color.ParseColor("#F59E0B"));
        _wpText.SetPadding(8, 0, 12, 0);
        coordRow.AddView(_wpText);

        var copyBtn = new Button(this) { Text = "📋 Salin", TextSize = 10 };
        copyBtn.SetTextColor(Color.White);
        var cpBg = new GradientDrawable();
        cpBg.SetColor(Color.ParseColor("#334155"));
        cpBg.SetCornerRadius(6);
        copyBtn.Background = cpBg;
        copyBtn.Click += (s, e) => CopyCoordinates();
        coordRow.AddView(copyBtn, new LinearLayout.LayoutParams(130, 65) { RightMargin = 8 });

        var mapBtn = new Button(this) { Text = "🗺️ Maps", TextSize = 10 };
        mapBtn.SetTextColor(Color.White);
        var mpBg = new GradientDrawable();
        mpBg.SetColor(Color.ParseColor("#0369A1"));
        mpBg.SetCornerRadius(6);
        mapBtn.Background = mpBg;
        mapBtn.Click += (s, e) => OpenInMaps();
        coordRow.AddView(mapBtn, new LinearLayout.LayoutParams(130, 65));

        navCard.AddView(coordRow);
        navCard.LayoutParameters = new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.WrapContent) { BottomMargin = 12 };
        body.AddView(navCard);

        // D. MAVLink Status & Alerts Log Card
        var logCard = CreateCardLayout();
        var logHeader = new TextView(this) { Text = "📜 STATUS & LOG TERAKHIR DRONE", TextSize = 11 };
        logHeader.SetTextColor(Color.ParseColor("#94A3B8"));
        logCard.AddView(logHeader);

        _statusLogText = new TextView(this)
        {
            Text = "Menunggu data paket MAVLink...",
            TextSize = 12,
            Typeface = Typeface.Monospace
        };
        _statusLogText.SetTextColor(Color.ParseColor("#E2E8F0"));
        _statusLogText.SetPadding(0, 6, 0, 4);
        logCard.AddView(_statusLogText);

        _lastUpdateText = new TextView(this)
        {
            Text = "Update: --:--:--",
            TextSize = 10
        };
        _lastUpdateText.SetTextColor(Color.ParseColor("#64748B"));
        logCard.AddView(_lastUpdateText);
        logCard.LayoutParameters = new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.WrapContent) { BottomMargin = 16 };
        body.AddView(logCard);

        // E. Eagle GCS Quick Actions Panel
        var quickCard = CreateCardLayout();

        // 1. Panel Header (Title, Connection Indicator, Toggle button)
        var quickHeader = new LinearLayout(this)
        {
            Orientation = Orientation.Horizontal,
            LayoutParameters = new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.WrapContent)
            {
                BottomMargin = 6
            }
        };

        var quickTitle = new TextView(this)
        {
            Text = "⚡ QUICK ACTIONS (EAGLE GCS)",
            TextSize = 13,
            Typeface = Typeface.DefaultBold
        };
        quickTitle.SetTextColor(Color.ParseColor("#38BDF8"));
        quickHeader.AddView(quickTitle, new LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WrapContent) { Weight = 1, Gravity = GravityFlags.CenterVertical });

        _quickConnectionDot = new TextView(this)
        {
            Text = "●",
            TextSize = 18,
            Gravity = GravityFlags.Center
        };
        _quickConnectionDot.SetTextColor(Color.ParseColor("#EF4444"));
        quickHeader.AddView(_quickConnectionDot, new LinearLayout.LayoutParams(ViewGroup.LayoutParams.WrapContent, ViewGroup.LayoutParams.WrapContent) { RightMargin = 8 });

        _btnToggleQuickActions = new Button(this)
        {
            Text = "▲",
            TextSize = 12,
            Typeface = Typeface.DefaultBold
        };
        _btnToggleQuickActions.SetTextColor(Color.ParseColor("#94A3B8"));
        var tBg = new GradientDrawable();
        tBg.SetColor(Color.ParseColor("#0F172A"));
        tBg.SetStroke(1, Color.ParseColor("#334155"));
        tBg.SetCornerRadius(6);
        _btnToggleQuickActions.Background = tBg;
        _btnToggleQuickActions.Click += (s, e) =>
        {
            if (_quickActionsContent != null)
            {
                bool isVisible = _quickActionsContent.Visibility == ViewStates.Visible;
                _quickActionsContent.Visibility = isVisible ? ViewStates.Gone : ViewStates.Visible;
                _btnToggleQuickActions.Text = isVisible ? "▼" : "▲";
            }
        };
        quickHeader.AddView(_btnToggleQuickActions, new LinearLayout.LayoutParams(65, 65));
        quickCard.AddView(quickHeader);

        _quickStatusText = new TextView(this)
        {
            Text = "Menghubungkan ke wahana MAVLink...",
            TextSize = 10
        };
        _quickStatusText.SetTextColor(Color.ParseColor("#94A3B8"));
        _quickStatusText.SetPadding(0, 0, 0, 10);
        quickCard.AddView(_quickStatusText);

        // Quick Actions Content (Collapsible)
        _quickActionsContent = new LinearLayout(this)
        {
            Orientation = Orientation.Vertical,
            LayoutParameters = new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.WrapContent)
        };

        // 2. Flight Mode Selector (Dropdown/Chips like Eagle GCS cb_flight_mode)
        var modeHeader = new TextView(this)
        {
            Text = "FLIGHT MODE SELECTOR:",
            TextSize = 10,
            Typeface = Typeface.DefaultBold
        };
        modeHeader.SetTextColor(Color.ParseColor("#CBD5E1"));
        modeHeader.SetPadding(0, 4, 0, 4);
        _quickActionsContent.AddView(modeHeader);

        var modeScroll = new HorizontalScrollView(this)
        {
            HorizontalScrollBarEnabled = false,
            LayoutParameters = new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.WrapContent)
            {
                BottomMargin = 12
            }
        };
        var modeChips = new LinearLayout(this) { Orientation = Orientation.Horizontal };
        string[] modes = { "AUTO", "LOITER", "RTL", "STABILIZE", "LAND", "GUIDED", "FBWA", "CRUISE", "MANUAL" };
        foreach (var m in modes)
        {
            var modeBtn = new Button(this)
            {
                Text = m,
                TextSize = 10,
                Typeface = Typeface.DefaultBold
            };
            modeBtn.SetTextColor(Color.White);
            var mBg = new GradientDrawable();
            mBg.SetColor(Color.ParseColor(m == "AUTO" ? "#0284C7" : (m == "RTL" ? "#D97706" : "#334155")));
            mBg.SetCornerRadius(6);
            modeBtn.Background = mBg;
            modeBtn.Click += async (s, e) => await PromptSetModeAsync(m);
            modeChips.AddView(modeBtn, new LinearLayout.LayoutParams(ViewGroup.LayoutParams.WrapContent, 70) { RightMargin = 8 });
        }
        modeScroll.AddView(modeChips);
        _quickActionsContent.AddView(modeScroll);

        // 3. Primary ARM / DISARM Dynamic Button (Matches btn_arm_disarm in Eagle GCS)
        _btnQuickArmDisarm = new Button(this)
        {
            Text = "⚔️ ARM WAHANA (MOTOR AKTIF)",
            TextSize = 13,
            Typeface = Typeface.DefaultBold
        };
        _btnQuickArmDisarm.SetTextColor(Color.White);
        var armBg = new GradientDrawable();
        armBg.SetColor(Color.ParseColor("#EF4444"));
        armBg.SetCornerRadius(8);
        _btnQuickArmDisarm.Background = armBg;
        _btnQuickArmDisarm.Click += async (s, e) =>
        {
            if (_isCurrentlyArmed)
            {
                await ConfirmAndExecuteAsync("disarm", "DISARM WAHANA", "Matikan putaran motor drone sekarang?");
            }
            else
            {
                await ConfirmAndExecuteAsync("arm", "ARM WAHANA", "PERINGATAN KESELAMATAN: Motor drone akan berputar kencang! Pastikan area aman.");
            }
        };
        _quickActionsContent.AddView(_btnQuickArmDisarm, new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, 90) { BottomMargin = 10 });

        // 4. Tactical Action Grid (Start Mission, Pause, Takeoff, Land, RTL, Resume)
        var actGrid1 = new LinearLayout(this)
        {
            Orientation = Orientation.Horizontal,
            LayoutParameters = new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.WrapContent)
            {
                BottomMargin = 8
            }
        };
        var btnStartMission = CreateTacticalButton("🚀 START MISSION", "#0284C7", async () =>
            await ConfirmAndExecuteAsync("start_mission", "START MISSION", "Mulai eksekusi waypoint misi otomatis (Mode AUTO)?"));
        var btnPauseMission = CreateTacticalButton("⏸️ PAUSE / HOLD", "#D97706", async () =>
            await ConfirmAndExecuteAsync("pause_mission", "PAUSE MISSION", "Jeda misi dan tahan posisi di tempat (Mode LOITER)?"));
        actGrid1.AddView(btnStartMission, new LinearLayout.LayoutParams(0, 80) { Weight = 1, RightMargin = 8 });
        actGrid1.AddView(btnPauseMission, new LinearLayout.LayoutParams(0, 80) { Weight = 1 });
        _quickActionsContent.AddView(actGrid1);

        var actGrid2 = new LinearLayout(this)
        {
            Orientation = Orientation.Horizontal,
            LayoutParameters = new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.WrapContent)
            {
                BottomMargin = 8
            }
        };
        var btnTakeoff = CreateTacticalButton("🛫 TAKEOFF", "#0D9488", () => ShowTakeoffAltitudeDialog());
        var btnLand = CreateTacticalButton("🛬 LAND", "#7C3AED", async () =>
            await ConfirmAndExecuteAsync("land", "LAND", "Mendaratkan wahana di posisi saat ini?"));
        actGrid2.AddView(btnTakeoff, new LinearLayout.LayoutParams(0, 80) { Weight = 1, RightMargin = 8 });
        actGrid2.AddView(btnLand, new LinearLayout.LayoutParams(0, 80) { Weight = 1 });
        _quickActionsContent.AddView(actGrid2);

        var actGrid3 = new LinearLayout(this)
        {
            Orientation = Orientation.Horizontal,
            LayoutParameters = new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.WrapContent)
            {
                BottomMargin = 12
            }
        };
        var btnRtl = CreateTacticalButton("🏠 RTL", "#0284C7", async () =>
            await ConfirmAndExecuteAsync("rtl", "MODE RTL", "Aktifkan Return To Launch (Kembali ke titik awal)?"));
        var btnResume = CreateTacticalButton("▶️ RESUME", "#16A34A", async () =>
            await ConfirmAndExecuteAsync("continue_mission", "RESUME MISSION", "Lanjutkan rute misi yang sedang berjalan?"));
        actGrid3.AddView(btnRtl, new LinearLayout.LayoutParams(0, 80) { Weight = 1, RightMargin = 8 });
        actGrid3.AddView(btnResume, new LinearLayout.LayoutParams(0, 80) { Weight = 1 });
        _quickActionsContent.AddView(actGrid3);

        // 5. Emergency & FCU Tools
        var emgHeader = new TextView(this)
        {
            Text = "DARURAT & FLIGHT CONTROLLER:",
            TextSize = 10,
            Typeface = Typeface.DefaultBold
        };
        emgHeader.SetTextColor(Color.ParseColor("#F87171"));
        emgHeader.SetPadding(0, 2, 0, 4);
        _quickActionsContent.AddView(emgHeader);

        var emgRow = new LinearLayout(this)
        {
            Orientation = Orientation.Horizontal,
            LayoutParameters = new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.WrapContent)
            {
                BottomMargin = 10
            }
        };
        var btnForceArm = CreateTacticalButton("⚠️ Force ARM", "#991B1B", async () => await ShowForceArmDialogAsync());
        var btnMotorCut = CreateTacticalButton("🛑 Motor Cut", "#7F1D1D", async () =>
            await ConfirmAndExecuteAsync("force_disarm", "EMERGENCY MOTOR CUT", "BAHAYA: Matikan motor paksa saat ini juga?"));
        var btnRebootFcu = CreateTacticalButton("🔄 Reboot FCU", "#334155", async () => await ShowRebootDialogAsync());
        emgRow.AddView(btnForceArm, new LinearLayout.LayoutParams(0, 75) { Weight = 1, RightMargin = 6 });
        emgRow.AddView(btnMotorCut, new LinearLayout.LayoutParams(0, 75) { Weight = 1, RightMargin = 6 });
        emgRow.AddView(btnRebootFcu, new LinearLayout.LayoutParams(0, 75) { Weight = 1 });
        _quickActionsContent.AddView(emgRow);

        // 6. Ecosystem Engine & Sim Controls
        var engRow = new LinearLayout(this)
        {
            Orientation = Orientation.Horizontal,
            LayoutParameters = new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.WrapContent)
            {
                BottomMargin = 6
            }
        };
        var simBtn = CreateTacticalButton("🎮 Sim MAVLink", "#0F766E", async () =>
        {
            Toast.MakeText(this, "Memulai Simulator MAVLink...", ToastLength.Short)?.Show();
            var res = await _manager.SendEagleCommandAsync(_deviceId, "sim");
            SetQuickFeedback(res);
            Toast.MakeText(this, res, ToastLength.Long)?.Show();
            _ = RefreshTelemetryAsync();
        });
        var startGcsBtn = CreateTacticalButton("🦅 Start Eagle GCS", "#1E293B", async () =>
        {
            Toast.MakeText(this, "Meluncurkan Eagle GCS...", ToastLength.Short)?.Show();
            var res = await _manager.SendEagleCommandAsync(_deviceId, "start");
            SetQuickFeedback(res);
            Toast.MakeText(this, res, ToastLength.Long)?.Show();
        });
        startGcsBtn.SetTextColor(Color.ParseColor("#38BDF8"));
        var stopGcsBtn = CreateTacticalButton("⏹ Stop Eagle", "#1E293B", async () =>
        {
            Toast.MakeText(this, "Menghentikan Eagle GCS...", ToastLength.Short)?.Show();
            var res = await _manager.SendEagleCommandAsync(_deviceId, "stop");
            SetQuickFeedback(res);
            Toast.MakeText(this, res, ToastLength.Long)?.Show();
        });
        stopGcsBtn.SetTextColor(Color.ParseColor("#EF4444"));

        engRow.AddView(simBtn, new LinearLayout.LayoutParams(0, 70) { Weight = 1, RightMargin = 6 });
        engRow.AddView(startGcsBtn, new LinearLayout.LayoutParams(0, 70) { Weight = 1, RightMargin = 6 });
        engRow.AddView(stopGcsBtn, new LinearLayout.LayoutParams(0, 70) { Weight = 1 });
        _quickActionsContent.AddView(engRow);

        // 7. Quick Feedback Line
        _quickFeedbackText = new TextView(this)
        {
            Text = "Feedback: Siap menerima aksi cepat.",
            TextSize = 10
        };
        _quickFeedbackText.SetTextColor(Color.ParseColor("#64748B"));
        _quickFeedbackText.SetPadding(0, 6, 0, 0);
        _quickActionsContent.AddView(_quickFeedbackText);

        quickCard.AddView(_quickActionsContent);
        body.AddView(quickCard);

        // F. LilyGO T3 Wearable Gateway Card
        var wearCard = CreateCardLayout();
        wearCard.LayoutParameters = new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.WrapContent) { TopMargin = 12, BottomMargin = 16 };

        var wearHeader = new LinearLayout(this)
        {
            Orientation = Orientation.Horizontal,
            LayoutParameters = new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.WrapContent)
            {
                BottomMargin = 4
            }
        };
        var wearTitle = new TextView(this)
        {
            Text = "⌚ WEARABLE LILYGO T3 / LORA BRIDGE",
            TextSize = 12,
            Typeface = Typeface.DefaultBold
        };
        wearTitle.SetTextColor(Color.ParseColor("#A855F7"));
        wearHeader.AddView(wearTitle, new LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WrapContent) { Weight = 1, Gravity = GravityFlags.CenterVertical });

        var wearBadge = new TextView(this)
        {
            Text = "32B LoRa • UDP:14555",
            TextSize = 10,
            Typeface = Typeface.Monospace
        };
        wearBadge.SetTextColor(Color.ParseColor("#10B981"));
        wearHeader.AddView(wearBadge);
        wearCard.AddView(wearHeader);

        var wearDesc = new TextView(this)
        {
            Text = "Jembatan telemetri kompak & kontrol pergelangan tangan (wrist controller) untuk pilot UAV di lapangan.",
            TextSize = 10
        };
        wearDesc.SetTextColor(Color.ParseColor("#94A3B8"));
        wearDesc.SetPadding(0, 0, 0, 8);
        wearCard.AddView(wearDesc);

        var wearBtnRow = new LinearLayout(this)
        {
            Orientation = Orientation.Horizontal,
            LayoutParameters = new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.WrapContent)
        };
        var btnWearStatus = CreateTacticalButton("📊 Cek Status Gateway", "#6B21A8", async () => await ShowWearableStatusDialogAsync());
        var btnWearSim = CreateTacticalButton("🎮 Uji Aksi Jam Tangan", "#4C1D95", async () => await ShowWearableActionSelectorAsync());
        wearBtnRow.AddView(btnWearStatus, new LinearLayout.LayoutParams(0, 75) { Weight = 1, RightMargin = 8 });
        wearBtnRow.AddView(btnWearSim, new LinearLayout.LayoutParams(0, 75) { Weight = 1 });
        wearCard.AddView(wearBtnRow);

        body.AddView(wearCard);

        scroll.AddView(body);
        root.AddView(scroll);

        SetContentView(root);
    }

    private LinearLayout CreateCardLayout()
    {
        var layout = new LinearLayout(this)
        {
            Orientation = Orientation.Vertical
        };
        layout.SetPadding(20, 18, 20, 18);
        var bg = new GradientDrawable();
        bg.SetColor(Color.ParseColor("#1E293B"));
        bg.SetCornerRadius(12);
        layout.Background = bg;
        return layout;
    }

    private Button CreateTacticalButton(string text, string colorHex, Action action)
    {
        var btn = new Button(this)
        {
            Text = text,
            TextSize = 11,
            Typeface = Typeface.DefaultBold
        };
        btn.SetTextColor(Color.White);
        var bg = new GradientDrawable();
        bg.SetColor(Color.ParseColor(colorHex));
        bg.SetCornerRadius(8);
        btn.Background = bg;
        btn.Click += (s, e) => action();
        return btn;
    }

    private void ToggleAutoRefresh()
    {
        _autoRefresh = !_autoRefresh;
        if (_autoRefresh)
        {
            _autoRefreshBtn!.Text = "⚡ Live";
            _autoRefreshBtn!.SetTextColor(Color.ParseColor("#38BDF8"));
            StartAutoRefreshLoop();
        }
        else
        {
            _autoRefreshBtn!.Text = "⏸️ Jeda";
            _autoRefreshBtn!.SetTextColor(Color.ParseColor("#94A3B8"));
            _refreshCts?.Cancel();
        }
    }

    private void StartAutoRefreshLoop()
    {
        _refreshCts?.Cancel();
        _refreshCts = new CancellationTokenSource();
        var token = _refreshCts.Token;

        _ = Task.Run(async () =>
        {
            while (!token.IsCancellationRequested && _autoRefresh)
            {
                await RefreshTelemetryAsync();
                try
                {
                    await Task.Delay(1500, token);
                }
                catch (TaskCanceledException) { break; }
            }
        }, token);
    }

    private async Task RefreshTelemetryAsync()
    {
        RunOnUiThread(() =>
        {
            if (_loadingSpinner != null) _loadingSpinner.Visibility = ViewStates.Visible;
        });

        var telem = await _manager.GetEagleTelemetryAsync(_deviceId);

        RunOnUiThread(() =>
        {
            if (_loadingSpinner != null) _loadingSpinner.Visibility = ViewStates.Gone;

            if (!telem.Success)
            {
                if (_statusBadge != null)
                {
                    _statusBadge.Text = "⚠️ GAGAL MENGHUBUNGI NODE";
                    _statusBadge.SetTextColor(Color.ParseColor("#F59E0B"));
                }
                return;
            }

            // Connection & Arm State
            if (_statusBadge != null)
            {
                if (telem.IsConnected)
                {
                    _statusBadge.Text = "🟢 MAVLINK ONLINE";
                    _statusBadge.SetTextColor(Color.ParseColor("#22C55E"));
                }
                else
                {
                    _statusBadge.Text = "🔴 STANDBY (MENUNGGU PAKET)";
                    _statusBadge.SetTextColor(Color.ParseColor("#EF4444"));
                }
            }

            if (_armBadge != null)
            {
                _armBadge.Text = telem.Armed ? "ARMED ⚡" : "DISARMED";
                _armBadge.SetTextColor(Color.ParseColor(telem.Armed ? "#EF4444" : "#22C55E"));
            }

            if (_modeText != null)
            {
                _modeText.Text = $"MODE: {telem.FlightMode}";
            }

            // Battery
            if (_batteryPercentText != null)
            {
                if (telem.BatteryPercent >= 0)
                {
                    _batteryPercentText.Text = $"{telem.BatteryPercent} %";
                    int p = telem.BatteryPercent;
                    _batteryPercentText.SetTextColor(Color.ParseColor(p > 40 ? "#22C55E" : (p > 20 ? "#F59E0B" : "#EF4444")));
                    if (_batteryBar != null) _batteryBar.Progress = p;
                }
                else
                {
                    _batteryPercentText.Text = "-- %";
                    if (_batteryBar != null) _batteryBar.Progress = 0;
                }
            }

            if (_batteryDetailText != null)
            {
                _batteryDetailText.Text = $"{telem.BatteryVoltage:F1} V • {telem.BatteryCurrent:F1} A";
            }

            // Flight Dynamics
            if (_altRelText != null) _altRelText.Text = $"{telem.AltitudeRelative:F1} m (Rel)";
            if (_altMslText != null) _altMslText.Text = $"MSL: {telem.AltitudeMsl:F1} m";
            if (_speedGroundText != null)
            {
                float kmh = telem.GroundSpeed * 3.6f;
                _speedGroundText.Text = $"{telem.GroundSpeed:F1} m/s ({kmh:F0} km/h)";
            }
            if (_speedAirText != null) _speedAirText.Text = $"Air: {telem.AirSpeed:F1} m/s";
            if (_climbText != null)
            {
                _climbText.Text = $"{(telem.ClimbRate >= 0 ? "+" : "")}{telem.ClimbRate:F1} m/s";
                _climbText.SetTextColor(Color.ParseColor(telem.ClimbRate > 0.3 ? "#22C55E" : (telem.ClimbRate < -0.3 ? "#EF4444" : "#FFFFFF")));
            }
            if (_throttleText != null) _throttleText.Text = $"Throttle: {telem.ThrottlePercent} %";

            // GPS & Attitude
            if (_gpsFixText != null)
            {
                _gpsFixText.Text = $"📡 GPS: {telem.GpsFixType}";
                _gpsFixText.SetTextColor(Color.ParseColor(telem.GpsFixType.Contains("3D") || telem.GpsFixType.Contains("RTK") ? "#22C55E" : "#F59E0B"));
            }
            if (_gpsSatText != null) _gpsSatText.Text = $"{telem.SatellitesVisible} Satelit • HDOP: {telem.Hdop:F2}";

            if (_headingText != null)
            {
                string dir = ResolveHeadingDirection(telem.Heading);
                _headingText.Text = $"🧭 Heading: {telem.Heading:F0}° {dir}";
            }
            if (_attitudeText != null) _attitudeText.Text = $"Roll: {telem.Roll:F1}° • Pitch: {telem.Pitch:F1}°";

            // Coordinates
            _currentLat = telem.Latitude;
            _currentLon = telem.Longitude;
            if (_latLonText != null) _latLonText.Text = $"📍 {telem.Latitude:F7}, {telem.Longitude:F7}";
            if (_wpText != null) _wpText.Text = $"🎯 WP: {telem.CurrentWaypoint}";

            // Status Text
            if (_statusLogText != null && !string.IsNullOrWhiteSpace(telem.LastStatusText))
            {
                _statusLogText.Text = telem.LastStatusText;
            }
            if (_lastUpdateText != null)
            {
                _lastUpdateText.Text = $"Update: {DateTime.Now:HH:mm:ss} • Tipe: {telem.VehicleType}";
            }

            // Update Quick Actions controls (Eagle GCS style)
            _isCurrentlyArmed = telem.Armed;
            _currentFlightMode = telem.FlightMode;

            if (_quickConnectionDot != null)
            {
                _quickConnectionDot.SetTextColor(Color.ParseColor(telem.IsConnected ? "#22C55E" : "#EF4444"));
            }
            if (_quickStatusText != null)
            {
                _quickStatusText.Text = telem.IsConnected
                    ? $"Wahana Aktif ({telem.FlightMode}) • {(telem.Armed ? "ARMED ⚡" : "DISARMED")}"
                    : "Menunggu koneksi wahana MAVLink...";
            }
            if (_btnQuickArmDisarm != null)
            {
                _btnQuickArmDisarm.Text = telem.Armed ? "🛡️ DISARM WAHANA (MATIKAN MOTOR)" : "⚔️ ARM WAHANA (MOTOR AKTIF)";
                var qArmBg = new GradientDrawable();
                qArmBg.SetColor(Color.ParseColor(telem.Armed ? "#16A34A" : "#EF4444"));
                qArmBg.SetCornerRadius(8);
                _btnQuickArmDisarm.Background = qArmBg;
            }
        });
    }

    private async Task ConfirmAndExecuteAsync(string cmd, string title, string message)
    {
        var builder = new AlertDialog.Builder(this);
        builder.SetTitle(title);
        builder.SetMessage(message);
        builder.SetPositiveButton("Lanjutkan", async (s, e) =>
        {
            await ExecuteQuickActionWithFeedbackAsync(cmd, title, null, confirmed: true);
        });
        builder.SetNegativeButton("Batal", (s, e) => { });
        builder.Show();
    }

    private async Task ExecuteQuickActionWithFeedbackAsync(string cmd, string title, string? confirmMessage, bool confirmed = false)
    {
        var cmdErr = DangerousCommandGate.Validate(cmd);
        if (cmdErr != null) { Toast.MakeText(this, cmdErr, ToastLength.Long)?.Show(); return; }

        if (!string.IsNullOrEmpty(confirmMessage))
        {
            await ConfirmAndExecuteAsync(cmd, title, confirmMessage);
            return;
        }
        // Perintah berbahaya tanpa dialog khusus (takeoff, force_arm, reboot, mode:AUTO) tetap wajib dikonfirmasi.
        if (!confirmed && DangerousCommandGate.RequiresConfirmation(cmd))
        {
            var note = HealthService.Instance.PilotReadinessNote();
            await ConfirmAndExecuteAsync(cmd, title,
                DangerousCommandGate.Describe(cmd) + "\n\nPastikan area aman." + (note == null ? "" : $"\n\n⚠️ {note}"));
            return;
        }

        Toast.MakeText(this, $"Mengirim '{cmd}'...", ToastLength.Short)?.Show();
        var res = await _manager.SendEagleCommandAsync(_deviceId, cmd);
        SetQuickFeedback($"[{DateTime.Now:HH:mm:ss}] {res}");
        Toast.MakeText(this, res, ToastLength.Long)?.Show();
        _ = RefreshTelemetryAsync();
    }

    private void SetQuickFeedback(string msg)
    {
        RunOnUiThread(() =>
        {
            if (_quickFeedbackText != null)
            {
                _quickFeedbackText.Text = $"Feedback: {msg}";
                _quickFeedbackText.SetTextColor(Color.ParseColor("#38BDF8"));
            }
        });
    }

    private async Task PromptSetModeAsync(string modeName)
    {
        var builder = new AlertDialog.Builder(this);
        builder.SetTitle($"✈️ UBAH FLIGHT MODE: {modeName}");
        builder.SetMessage($"Ubah mode terbang wahana ke {modeName} sekarang?");
        builder.SetPositiveButton("Ubah Mode", async (s, e) =>
        {
            await ExecuteQuickActionWithFeedbackAsync($"mode:{modeName}", $"MODE {modeName}", null);
        });
        builder.SetNegativeButton("Batal", (s, e) => { });
        builder.Show();
    }

    private void ShowTakeoffAltitudeDialog()
    {
        var alts = new string[] { "10 Meter (Rendah)", "15 Meter (Standar)", "25 Meter (Sedang)", "50 Meter (Tinggi)" };
        var altValues = new float[] { 10f, 15f, 25f, 50f };
        var builder = new AlertDialog.Builder(this);
        builder.SetTitle("🛫 PILIH KETINGGIAN TAKEOFF");
        builder.SetItems(alts, async (s, e) =>
        {
            var chosenAlt = altValues[e.Which];
            await ExecuteQuickActionWithFeedbackAsync($"takeoff:{chosenAlt:F0}", $"TAKEOFF {chosenAlt:F0}M", null);
        });
        builder.SetNegativeButton("Batal", (s, e) => { });
        builder.Show();
    }

    private async Task ShowForceArmDialogAsync()
    {
        var builder = new AlertDialog.Builder(this);
        builder.SetTitle("⚠️ FORCE ARM OVERRIDE");
        builder.SetMessage("Perintah ini akan MEMAKSA motor berputar dan MENGABAIKAN semua sensor pre-arm check (GPS, Compass, IMU)!\n\nHanya gunakan jika darurat. Pastikan area sekitar wahana benar-benar steril!");
        builder.SetPositiveButton("PAKSA ARM SEKARANG", async (s, e) =>
        {
            await ExecuteQuickActionWithFeedbackAsync("force_arm", "FORCE ARM", null);
        });
        builder.SetNegativeButton("Batal", (s, e) => { });
        builder.Show();
    }

    private async Task ShowRebootDialogAsync()
    {
        var builder = new AlertDialog.Builder(this);
        builder.SetTitle("🔄 REBOOT FLIGHT CONTROLLER");
        builder.SetMessage("Restart autopilot / FCU wahana sekarang? Komunikasi akan terputus sesaat.");
        builder.SetPositiveButton("Reboot", async (s, e) =>
        {
            await ExecuteQuickActionWithFeedbackAsync("reboot", "REBOOT FCU", null);
        });
        builder.SetNegativeButton("Batal", (s, e) => { });
        builder.Show();
    }

    private void CopyCoordinates()
    {
        var clipboard = (ClipboardManager?)GetSystemService(ClipboardService);
        if (clipboard != null)
        {
            var clip = ClipData.NewPlainText("UAV Coordinates", $"{_currentLat:F7}, {_currentLon:F7}");
            clipboard.PrimaryClip = clip;
            Toast.MakeText(this, "Koordinat berhasil disalin ke clipboard.", ToastLength.Short)?.Show();
        }
    }

    private void OpenInMaps()
    {
        try
        {
            var uri = Android.Net.Uri.Parse($"geo:{_currentLat},{_currentLon}?q={_currentLat},{_currentLon}(Drone+Eagle)");
            var intent = new Intent(Intent.ActionView, uri);
            StartActivity(intent);
        }
        catch (Exception ex)
        {
            Toast.MakeText(this, $"Gagal membuka peta: {ex.Message}", ToastLength.Short)?.Show();
        }
    }

    private static string ResolveHeadingDirection(float heading)
    {
        if (heading >= 337.5 || heading < 22.5) return "N";
        if (heading >= 22.5 && heading < 67.5) return "NE";
        if (heading >= 67.5 && heading < 112.5) return "E";
        if (heading >= 112.5 && heading < 157.5) return "SE";
        if (heading >= 157.5 && heading < 202.5) return "S";
        if (heading >= 202.5 && heading < 247.5) return "SW";
        if (heading >= 247.5 && heading < 292.5) return "W";
        return "NW";
    }

    private void SetLoading(bool loading)
    {
        RunOnUiThread(() =>
        {
            if (_loadingSpinner != null)
                _loadingSpinner.Visibility = loading ? ViewStates.Visible : ViewStates.Gone;
        });
    }

    private async Task ShowWearableStatusDialogAsync()
    {
        SetLoading(true);
        var status = await _manager.GetWearableGatewayStatusAsync(_deviceId);
        SetLoading(false);

        var builder = new AlertDialog.Builder(this);
        builder.SetTitle("⌚ STATUS WEARABLE GATEWAY");
        builder.SetMessage($"Status Jembatan Wearable (LilyGO T3 ESP32):\n\n{status}\n\n• Protocol: 32-Byte LoRa Packet / 10-Byte Command Frame\n• UDP Port: 14555\n• Status: Siap transmisi telemetri ke jam tangan.");
        builder.SetPositiveButton("Tutup", (s, e) => { });
        builder.Show();
    }

    private async Task ShowWearableActionSelectorAsync()
    {
        string[] options = {
            "⚡ ARM DRONE (Perintah Wrist #1)",
            "🛑 DISARM DRONE (Perintah Wrist #2)",
            "🏠 RETURN TO LAUNCH / RTL (Perintah Wrist #3)",
            "🛫 TAKEOFF 15M (Perintah Wrist #4)",
            "🛬 LAND NOW (Perintah Wrist #5)",
            "🧭 SET MODE AUTO (Perintah Wrist #6)",
            "🔄 SET MODE LOITER (Perintah Wrist #6)",
            "▶️ START MISSION (Perintah Wrist #7)",
            "⏸️ PAUSE MISSION (Perintah Wrist #8)"
        };

        var builder = new AlertDialog.Builder(this);
        builder.SetTitle("⌚ SIMULASI AKSI CEPAT JAM TANGAN");
        builder.SetItems(options, async (s, e) =>
        {
            string cmd = e.Which switch
            {
                0 => "arm",
                1 => "disarm",
                2 => "rtl",
                3 => "takeoff:15",
                4 => "land",
                5 => "mode:AUTO",
                6 => "mode:LOITER",
                7 => "start_mission",
                8 => "pause_mission",
                _ => "status"
            };

            await DangerousUi.RunAsync(this, _deviceId, cmd, async () =>
            {
                SetLoading(true);
                SetQuickFeedback($"Mengirim aksi wearable '{cmd}'...");
                var res = await _manager.SendWearableCommandAsync(_deviceId, cmd);
                SetLoading(false);
                SetQuickFeedback(res);
                Toast.MakeText(this, $"[Wearable] {res}", ToastLength.Long)?.Show();
                _ = RefreshTelemetryAsync();
            });
        });
        builder.SetNegativeButton("Batal", (s, e) => { });
        builder.Show();
    }
}
