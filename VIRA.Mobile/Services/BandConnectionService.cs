#if __ANDROID__
#pragma warning disable CA1422, CS0618 // API GATT lama dipakai untuk Android < 13
using Android.App;
using Android.Bluetooth;
using Android.Content;
using Android.OS;
using VIRA.Mobile.SharedModels;
using VIRA.Mobile.SharedServices;

namespace VIRA.Mobile.Services;

/// <summary>
/// Foreground service yang menyambung ke band lewat BLE GATT standar (Heart Rate 0x180D,
/// Pulse Oximeter 0x1822, Battery 0x180F), menyimpan data ke HealthService, dan
/// menyambung ulang otomatis bila terputus. Juga mengirim laporan harian (21:00) dan peringatan.
/// </summary>
[Service(Exported = false, ForegroundServiceType = Android.Content.PM.ForegroundService.TypeConnectedDevice)]
public class BandConnectionService : Service
{
    private const string Tag = "VIRA_Band";
    private const string ChannelStatus = "vira_band_status";
    private const string ChannelAlert = "vira_health_alert";
    private const int NotifStatus = 2001, NotifAlert = 2002, NotifReport = 2003;
    public const string PrefsName = "vira_settings";
    public const string PrefAddress = "band_address";
    public const string PrefName = "band_name";
    private const string PrefLastReport = "health_last_report_date";
    private const string ActionStop = "com.vira.assistant.BAND_STOP";

    private static readonly Java.Util.UUID CccdUuid = Java.Util.UUID.FromString("00002902-0000-1000-8000-00805f9b34fb")!;

    private BluetoothGatt? _gatt;
    private Handler? _handler;
    private bool _stopping;
    private int _retry;
    private readonly Queue<Action<BluetoothGatt>> _steps = new();
    private bool _stepBusy;
    private bool _reconnectPending;
    private Java.Lang.IRunnable? _reportTick;
    private Java.Lang.IRunnable? _stepWatchdog;
    private const long StepTimeoutMs = 8000;

    public override IBinder? OnBind(Intent? intent) => null;

    public override void OnCreate()
    {
        base.OnCreate();
        _handler = new Handler(Looper.MainLooper!);
        var health = HealthService.Instance;
        health.UsePersistence(System.IO.Path.Combine(FilesDir!.AbsolutePath, "health.json"));
        health.OnAlert += PostAlert;
        CreateChannels();
    }

    public override StartCommandResult OnStartCommand(Intent? intent, StartCommandFlags flags, int startId)
    {
        if (intent?.Action == ActionStop) { StopSelf(); return StartCommandResult.NotSticky; }

        var prefs = GetSharedPreferences(PrefsName, FileCreationMode.Private)!;
        var address = prefs.GetString(PrefAddress, null);
        var name = prefs.GetString(PrefName, null);
        if (string.IsNullOrEmpty(address)) { StopSelf(); return StartCommandResult.NotSticky; }
        if (!HasConnectPermission())
        {
            Android.Util.Log.Warn(Tag, "Izin BLUETOOTH_CONNECT belum diberikan");
            StopSelf();
            return StartCommandResult.NotSticky;
        }
        try { StartForeground(NotifStatus, BuildStatus($"Menyambung ke {name ?? "band"}…")); }
        catch (Exception ex)
        {
            Android.Util.Log.Error(Tag, $"StartForeground ditolak: {ex.Message}");
            StopSelf();
            return StartCommandResult.NotSticky;
        }

        HealthService.Instance.BandName = name;
        ConnectTo(address);
        ScheduleReportTick();
        return StartCommandResult.Sticky;
    }

    public override void OnDestroy()
    {
        _stopping = true;
        HealthService.Instance.OnAlert -= PostAlert;
        HealthService.Instance.BandConnected = false;
        HealthService.Instance.Flush();
        CancelStepWatchdog();
        if (_reportTick != null) _handler?.RemoveCallbacks(_reportTick);
        _handler?.RemoveCallbacksAndMessages(null);
        CloseGatt();
        base.OnDestroy();
    }

    // ─── Koneksi ──────────────────────────────────────────────────────────────

    private bool HasConnectPermission() =>
        Build.VERSION.SdkInt < BuildVersionCodes.S ||
        CheckSelfPermission(Android.Manifest.Permission.BluetoothConnect) == Android.Content.PM.Permission.Granted;

    private void ConnectTo(string address)
    {
        CloseGatt();
        try
        {
            var adapter = ((BluetoothManager?)GetSystemService(BluetoothService))?.Adapter;
            if (adapter == null || !adapter.IsEnabled)
            {
                UpdateStatus("Bluetooth mati — nyalakan Bluetooth");
                ScheduleReconnect(address);
                return;
            }
            var device = adapter.GetRemoteDevice(address);
            _steps.Clear(); _stepBusy = false;
            _gatt = device!.ConnectGatt(this, false, new Callback(this, address), BluetoothTransports.Le);
        }
        catch (Exception ex)
        {
            Android.Util.Log.Error(Tag, $"ConnectTo gagal: {ex.Message}");
            ScheduleReconnect(address);
        }
    }

    private void CloseGatt()
    {
        CancelStepWatchdog();
        _stepBusy = false;
        _steps.Clear();
        try { _gatt?.Disconnect(); _gatt?.Close(); } catch { }
        _gatt = null;
    }

    private void ScheduleReconnect(string address)
    {
        if (_stopping || _reconnectPending) return;
        var delay = Math.Min(60, 2 << Math.Min(_retry++, 5)) * 1000; // 2,4,8,…,60 detik
        _reconnectPending = true;
        _handler?.PostDelayed(() =>
        {
            _reconnectPending = false;
            if (!_stopping) ConnectTo(address);
        }, delay);
    }

    private void UpdateStatus(string text)
        => ((NotificationManager?)GetSystemService(NotificationService))?.Notify(NotifStatus, BuildStatus(text));

    // ─── Antrian langkah GATT (Android hanya mengizinkan 1 operasi sekaligus) ──

    private void Enqueue(Action<BluetoothGatt> step) { _steps.Enqueue(step); if (!_stepBusy) Next(); }

    private void Next()
    {
        CancelStepWatchdog();
        if (_gatt == null) { _steps.Clear(); _stepBusy = false; return; }
        if (_steps.Count == 0) { _stepBusy = false; return; }
        _stepBusy = true;
        try
        {
            _steps.Dequeue()(_gatt);
            ArmStepWatchdog();
        }
        catch (Exception ex) { Android.Util.Log.Warn(Tag, $"Langkah GATT gagal: {ex.Message}"); Next(); }
    }

    /// <summary>Bila callback GATT tidak datang dalam 8 detik, lanjutkan antrean agar tidak macet selamanya.</summary>
    private void ArmStepWatchdog()
    {
        if (_handler == null) return;
        _stepWatchdog = new Java.Lang.Runnable(() =>
        {
            _stepWatchdog = null;
            if (_stopping || !_stepBusy) return;
            Android.Util.Log.Warn(Tag, "Callback GATT tidak datang — lanjut ke langkah berikutnya");
            _stepBusy = false;
            Next();
        });
        _handler.PostDelayed(_stepWatchdog, StepTimeoutMs);
    }

    private void CancelStepWatchdog()
    {
        if (_stepWatchdog != null) { _handler?.RemoveCallbacks(_stepWatchdog); _stepWatchdog = null; }
    }

    private void Subscribe(BluetoothGatt g, string svc, string chr)
    {
        var c = g.GetService(Java.Util.UUID.FromString(svc))?.GetCharacteristic(Java.Util.UUID.FromString(chr));
        var d = c?.GetDescriptor(CccdUuid);
        if (c == null || d == null) { Next(); return; } // band tidak punya karakteristik ini
        g.SetCharacteristicNotification(c, true);
        var useIndicate = (c.Properties & GattProperty.Indicate) != 0 && (c.Properties & GattProperty.Notify) == 0;
        var value = useIndicate ? BluetoothGattDescriptor.EnableIndicationValue!.ToArray() : BluetoothGattDescriptor.EnableNotificationValue!.ToArray();
        if (Build.VERSION.SdkInt >= BuildVersionCodes.Tiramisu) g.WriteDescriptor(d, value);
        else { d.SetValue(value); g.WriteDescriptor(d); }
    }

    private void ReadBattery(BluetoothGatt g)
    {
        var c = g.GetService(Java.Util.UUID.FromString(BleHealthParsers.BatteryService))?.GetCharacteristic(Java.Util.UUID.FromString(BleHealthParsers.BatteryLevel));
        if (c == null) { Next(); return; }
        g.ReadCharacteristic(c);
    }

    private void HandleValue(string uuid, byte[]? v)
    {
        var h = HealthService.Instance;
        uuid = uuid.ToLowerInvariant();
        if (uuid == BleHealthParsers.HeartRateMeasurement)
        {
            var bpm = BleHealthParsers.ParseHeartRate(v);
            if (bpm != null) h.RecordHeartRate(bpm.Value);
        }
        else if (uuid == BleHealthParsers.PlxSpotCheck || uuid == BleHealthParsers.PlxContinuous)
        {
            var (spo2, _) = BleHealthParsers.ParsePlx(v);
            if (spo2 != null) h.RecordSpO2(spo2.Value);
        }
        else if (uuid == BleHealthParsers.BatteryLevel)
        {
            var b = BleHealthParsers.ParseBattery(v);
            if (b != null) h.RecordBandBattery(b.Value);
        }
    }

    private sealed class Callback : BluetoothGattCallback
    {
        private readonly BandConnectionService _s;
        private readonly string _address;
        public Callback(BandConnectionService s, string address) { _s = s; _address = address; }

        public override void OnConnectionStateChange(BluetoothGatt? gatt, GattStatus status, ProfileState newState)
        {
            _s._handler?.Post(() =>
            {
                if (_s._stopping) return;
                if (newState == ProfileState.Connected)
                {
                    _s._retry = 0;
                    HealthService.Instance.BandConnected = true;
                    _s.UpdateStatus($"Terhubung ke {HealthService.Instance.BandName ?? "band"} ❤️");
                    gatt?.DiscoverServices();
                }
                else
                {
                    HealthService.Instance.BandConnected = false;
                    HealthService.Instance.Flush();
                    _s.UpdateStatus("Band terputus — mencoba menyambung ulang…");
                    _s.CloseGatt();
                    _s.ScheduleReconnect(_address);
                }
            });
        }

        public override void OnServicesDiscovered(BluetoothGatt? gatt, GattStatus status)
        {
            _s._handler?.Post(() =>
            {
                if (status != GattStatus.Success || gatt == null) return;
                _s.Enqueue(g => _s.Subscribe(g, BleHealthParsers.HeartRateService, BleHealthParsers.HeartRateMeasurement));
                _s.Enqueue(g => _s.Subscribe(g, BleHealthParsers.PulseOxService, BleHealthParsers.PlxContinuous));
                _s.Enqueue(g => _s.Subscribe(g, BleHealthParsers.PulseOxService, BleHealthParsers.PlxSpotCheck));
                _s.Enqueue(g => _s.ReadBattery(g));
            });
        }

        public override void OnDescriptorWrite(BluetoothGatt? gatt, BluetoothGattDescriptor? descriptor, GattStatus status)
            => _s._handler?.Post(() => _s.Next());

        // Android 13+
        public override void OnCharacteristicRead(BluetoothGatt gatt, BluetoothGattCharacteristic characteristic, byte[] value, GattStatus status)
        {
            var uuid = characteristic.Uuid?.ToString() ?? "";
            _s._handler?.Post(() => { if (status == GattStatus.Success) _s.HandleValue(uuid, value); _s.Next(); });
        }

        public override void OnCharacteristicChanged(BluetoothGatt gatt, BluetoothGattCharacteristic characteristic, byte[] value)
        {
            var uuid = characteristic.Uuid?.ToString() ?? "";
            _s._handler?.Post(() => _s.HandleValue(uuid, value));
        }

        // Android 12 ke bawah (di 13+ callback di atas yang dipanggil)
        public override void OnCharacteristicRead(BluetoothGatt? gatt, BluetoothGattCharacteristic? characteristic, GattStatus status)
        {
            if (Build.VERSION.SdkInt >= BuildVersionCodes.Tiramisu || characteristic == null) return;
            var uuid = characteristic.Uuid?.ToString() ?? ""; var v = characteristic.GetValue();
            _s._handler?.Post(() => { if (status == GattStatus.Success) _s.HandleValue(uuid, v); _s.Next(); });
        }

        public override void OnCharacteristicChanged(BluetoothGatt? gatt, BluetoothGattCharacteristic? characteristic)
        {
            if (Build.VERSION.SdkInt >= BuildVersionCodes.Tiramisu || characteristic == null) return;
            var uuid = characteristic.Uuid?.ToString() ?? ""; var v = characteristic.GetValue();
            _s._handler?.Post(() => _s.HandleValue(uuid, v));
        }
    }

    // ─── Laporan harian & peringatan ─────────────────────────────────────────

    private void ScheduleReportTick()
    {
        if (_reportTick != null) return;
        _reportTick = new Java.Lang.Runnable(() =>
        {
            try { MaybeSendDailyReport(); } catch (Exception ex) { Android.Util.Log.Warn(Tag, ex.Message); }
            if (!_stopping) _handler?.PostDelayed(_reportTick!, 60_000);
        });
        _handler?.PostDelayed(_reportTick, 60_000);
    }

    private void MaybeSendDailyReport()
    {
        var now = DateTime.Now;
        if (now.Hour < 21) return;
        var prefs = GetSharedPreferences(PrefsName, FileCreationMode.Private)!;
        if (!prefs.GetBoolean("health_daily_report", true)) return;
        var today = now.ToString("yyyy-MM-dd");
        if (prefs.GetString(PrefLastReport, "") == today) return;
        var h = HealthService.Instance;
        if (!h.HasAnyData) return;
        prefs.Edit()!.PutString(PrefLastReport, today)!.Apply();
        Notify(NotifReport, ChannelAlert, "Laporan kesehatan harian", h.DailyReport());
    }

    private void PostAlert(string text) => Notify(NotifAlert, ChannelAlert, "Peringatan kesehatan", text);

    private void Notify(int id, string channel, string title, string text)
    {
        try
        {
            var open = PendingIntent.GetActivity(this, 0, new Intent(this, typeof(Activities.MainActivity)),
                PendingIntentFlags.UpdateCurrent | PendingIntentFlags.Immutable);
            var n = (Build.VERSION.SdkInt >= BuildVersionCodes.O
                    ? new Notification.Builder(this, channel)
                    : new Notification.Builder(this))
                .SetContentTitle(title)
                .SetContentText(text.Split('\n')[0])
                .SetStyle(new Notification.BigTextStyle().BigText(text))
                .SetSmallIcon(Android.Resource.Drawable.IcDialogInfo)
                .SetContentIntent(open)
                .SetAutoCancel(true)
                .Build();
            ((NotificationManager?)GetSystemService(NotificationService))?.Notify(id, n);
        }
        catch (Exception ex) { Android.Util.Log.Warn(Tag, $"Notify gagal: {ex.Message}"); }
    }

    private void CreateChannels()
    {
        if (Build.VERSION.SdkInt < BuildVersionCodes.O) return;
        var m = (NotificationManager?)GetSystemService(NotificationService);
        if (m == null) return;
        var st = new NotificationChannel(ChannelStatus, "Koneksi band", NotificationImportance.Low);
        st.SetShowBadge(false);
        m.CreateNotificationChannel(st);
        m.CreateNotificationChannel(new NotificationChannel(ChannelAlert, "Peringatan & laporan kesehatan", NotificationImportance.High));
    }

    private Notification BuildStatus(string text)
    {
        var stop = PendingIntent.GetService(this, 1,
            new Intent(this, typeof(BandConnectionService)).SetAction(ActionStop),
            PendingIntentFlags.UpdateCurrent | PendingIntentFlags.Immutable);
        return (Build.VERSION.SdkInt >= BuildVersionCodes.O
                ? new Notification.Builder(this, ChannelStatus)
                : new Notification.Builder(this))
            .SetContentTitle("VIRA — Pemantauan band")
            .SetContentText(text)
            .SetSmallIcon(Android.Resource.Drawable.IcDialogInfo)
            .SetOngoing(true)
            .AddAction(new Notification.Action.Builder(null, "Putuskan", stop).Build())
            .Build();
    }

    // ─── API statis ───────────────────────────────────────────────────────────

    public static void Start(Context ctx)
    {
        var i = new Intent(ctx, typeof(BandConnectionService));
        if (Build.VERSION.SdkInt >= BuildVersionCodes.O) ctx.StartForegroundService(i); else ctx.StartService(i);
    }

    public static void Stop(Context ctx)
    {
        ctx.StopService(new Intent(ctx, typeof(BandConnectionService)));
        ctx.GetSharedPreferences(PrefsName, FileCreationMode.Private)!.Edit()!
            .Remove(PrefAddress)!.Remove(PrefName)!.Apply();
    }

    public static bool HasSavedBand(Context ctx)
        => !string.IsNullOrEmpty(ctx.GetSharedPreferences(PrefsName, FileCreationMode.Private)?.GetString(PrefAddress, null));
}
#endif
