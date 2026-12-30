#if __ANDROID__
using Android.Content;
using Android.Graphics;
using Android.Views;
using Android.Widget;
using VIRA.Mobile.SharedModels;
using VIRA.Mobile.SharedServices;

namespace VIRA.Mobile.Views;

/// <summary>
/// Displays active SmartAlerts with severity colors, dismiss buttons,
/// and auto-dismiss for Info alerts.
/// </summary>
public class SmartAlertDisplay : LinearLayout
{
    private readonly SmartAlertService _alertService;
    private readonly List<View> _alertViews = new();

    public SmartAlertDisplay(Context context, SmartAlertService alertService) : base(context)
    {
        Orientation = Orientation.Vertical;
        _alertService = alertService;

        _alertService.OnAlertTriggered += alert =>
            Post(() => AddAlertView(alert));

        _alertService.OnAlertDismissed += id =>
            Post(() => RemoveAlertView(id));
    }

    public void Refresh()
    {
        RemoveAllViews();
        _alertViews.Clear();
        foreach (var alert in _alertService.ActiveAlerts)
            AddAlertView(alert);
    }

    private void AddAlertView(SmartAlert alert)
    {
        var (bgColor, icon) = alert.Severity switch
        {
            AlertSeverity.Critical => ("#EF4444", "🔴"),
            AlertSeverity.Warning  => ("#F59E0B", "🟡"),
            _                      => ("#256AF4", "🔵")
        };

        var card = new LinearLayout(Context!)
        {
            Orientation = Orientation.Horizontal,
            Tag = alert.Id
        };
        card.SetPadding(16, 12, 16, 12);
        card.SetBackgroundColor(Color.ParseColor(bgColor + "22")); // semi-transparent

        var textBlock = new LinearLayout(Context!) { Orientation = Orientation.Vertical };
        var lp = new LayoutParams(0, ViewGroup.LayoutParams.WrapContent, 1f);
        textBlock.LayoutParameters = lp;

        var title = new TextView(Context!) { Text = $"{icon} {alert.Title}", TextSize = 13f };
        title.SetTypeface(null, Android.Graphics.TypefaceStyle.Bold);
        title.SetTextColor(Color.ParseColor(bgColor));

        var msg = new TextView(Context!) { Text = alert.Message, TextSize = 12f };
        msg.SetTextColor(Color.White);

        textBlock.AddView(title);
        textBlock.AddView(msg);

        var dismissBtn = new Button(Context!) { Text = "✕", TextSize = 12f };
        dismissBtn.SetTextColor(Color.ParseColor(bgColor));
        dismissBtn.SetBackgroundColor(Color.Transparent);
        dismissBtn.Click += (s, e) => _alertService.DismissAlert(alert.Id);

        card.AddView(textBlock);
        card.AddView(dismissBtn);

        AddView(card);
        _alertViews.Add(card);

        // Auto-dismiss for Info alerts
        if (alert.AutoDismiss)
        {
            PostDelayed(() =>
            {
                _alertService.DismissAlert(alert.Id);
            }, alert.AutoDismissSeconds * 1000L);
        }
    }

    private void RemoveAlertView(string alertId)
    {
        var view = _alertViews.FirstOrDefault(v => v.Tag?.ToString() == alertId);
        if (view != null)
        {
            RemoveView(view);
            _alertViews.Remove(view);
        }
    }
}
#endif
