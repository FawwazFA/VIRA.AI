#if __ANDROID__
using Android.Content;
using Android.Graphics;
using Android.Views;
using Android.Widget;
using VIRA.Mobile.SharedServices;

namespace VIRA.Mobile.Views;

/// <summary>
/// Rencana harian prediktif dari DailyPlanningService.
/// Menampilkan prediksi, waktu fokus optimal, dan saran AI.
/// </summary>
public class DailyPlanView : LinearLayout
{
    private readonly DailyPlanningService _planningService;
    private readonly LinearLayout _predictionsContainer;
    private readonly TextView _focusHoursText;
    private readonly TextView _aiSuggestionText;
    private readonly TextView _breakText;

    public DailyPlanView(Context context, DailyPlanningService planningService) : base(context)
    {
        Orientation = Orientation.Vertical;
        SetPadding(20, 16, 20, 16);
        SetBackgroundColor(Color.ParseColor("#1A1A2E"));

        var title = new TextView(context) { Text = "📅 Rencana Harian", TextSize = 15f };
        title.SetTypeface(null, Android.Graphics.TypefaceStyle.Bold);
        title.SetTextColor(Color.White);
        AddView(title);

        // Focus hours
        _focusHoursText = new TextView(context) { TextSize = 12f };
        _focusHoursText.SetTextColor(Color.ParseColor("#22C55E"));
        _focusHoursText.SetPadding(0, 8, 0, 4);
        AddView(_focusHoursText);

        // Break recommendation
        _breakText = new TextView(context) { TextSize = 12f };
        _breakText.SetTextColor(Color.ParseColor("#F59E0B"));
        _breakText.SetPadding(0, 0, 0, 8);
        AddView(_breakText);

        // Predictions
        var predTitle = new TextView(context) { Text = "Prediksi", TextSize = 12f };
        predTitle.SetTextColor(Color.ParseColor("#888888"));
        AddView(predTitle);

        _predictionsContainer = new LinearLayout(context) { Orientation = Orientation.Vertical };
        AddView(_predictionsContainer);

        // AI suggestion
        var aiTitle = new TextView(context) { Text = "Saran Vira", TextSize = 12f };
        aiTitle.SetTextColor(Color.ParseColor("#888888"));
        aiTitle.SetPadding(0, 12, 0, 4);
        AddView(aiTitle);

        _aiSuggestionText = new TextView(context) { TextSize = 13f };
        _aiSuggestionText.SetTextColor(Color.ParseColor("#CCCCCC"));
        AddView(_aiSuggestionText);

        _planningService = planningService;
        ShowPlaceholder();
    }

    public void UpdatePlan(DailyPlan plan)
    {
        var focusHours = plan.OptimalFocusHours.Count > 0
            ? string.Join(", ", plan.OptimalFocusHours.Select(h => $"{h:00}:00"))
            : "Belum tersedia";
        _focusHoursText.Text = $"⏰ Waktu fokus optimal: {focusHours}";
        _breakText.Text = $"☕ Istirahat disarankan: {plan.RecommendedBreakMinutes} menit/jam";

        _predictionsContainer.RemoveAllViews();
        foreach (var pred in plan.Predictions)
        {
            var (icon, color) = pred.Severity switch
            {
                "critical" => ("🔴", "#EF4444"),
                "warning"  => ("🟡", "#F59E0B"),
                _          => ("🔵", "#256AF4")
            };

            var card = new LinearLayout(Context!) { Orientation = Orientation.Vertical };
            card.SetPadding(12, 8, 12, 8);
            card.SetBackgroundColor(Color.ParseColor(color + "22"));

            var lp = new LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.WrapContent);
            lp.SetMargins(0, 4, 0, 4);
            card.LayoutParameters = lp;

            var compLabel = new TextView(Context!) { Text = $"{icon} {pred.Component}", TextSize = 12f };
            compLabel.SetTypeface(null, Android.Graphics.TypefaceStyle.Bold);
            compLabel.SetTextColor(Color.ParseColor(color));

            var predText = new TextView(Context!) { Text = pred.Prediction, TextSize = 11f };
            predText.SetTextColor(Color.ParseColor("#AAAAAA"));

            var recText = new TextView(Context!) { Text = $"→ {pred.Recommendation}", TextSize = 11f };
            recText.SetTextColor(Color.White);

            card.AddView(compLabel);
            card.AddView(predText);
            card.AddView(recText);
            _predictionsContainer.AddView(card);
        }

        _aiSuggestionText.Text = string.IsNullOrEmpty(plan.AiSuggestion)
            ? "Analisis sedang disiapkan..."
            : plan.AiSuggestion;
    }

    private void ShowPlaceholder()
    {
        _focusHoursText.Text = "⏰ Memuat rencana harian...";
        _breakText.Text = "";
        _aiSuggestionText.Text = "Saran akan muncul setelah analisis selesai.";
    }
}
#endif
