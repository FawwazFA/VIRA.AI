using Android.Content;
using VIRA.Mobile.SharedServices;

namespace VIRA.Mobile.Services;

/// <summary>
/// BroadcastReceiver yang menerima update level baterai dari Android system
/// dan meneruskannya ke UserContextCollector.
/// </summary>
[BroadcastReceiver]
public class BatteryUpdateReceiver : BroadcastReceiver
{
    private UserContextCollector? _collector;

    // Default constructor required by Android
    public BatteryUpdateReceiver() { }

    public BatteryUpdateReceiver(UserContextCollector collector)
    {
        _collector = collector;
    }

    public override void OnReceive(Context? context, Intent? intent)
    {
        if (_collector == null) return;
        if (intent?.Action != Intent.ActionBatteryChanged) return;

        var level = intent.GetIntExtra(Android.OS.BatteryManager.ExtraLevel, -1);
        var scale = intent.GetIntExtra(Android.OS.BatteryManager.ExtraScale, 100);

        if (scale > 0 && level >= 0)
        {
            var percent = (int)((level / (float)scale) * 100);
            _collector.UpdateBattery(percent);
        }
    }
}
