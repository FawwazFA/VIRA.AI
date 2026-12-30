#if __ANDROID__
using Android.Content;
using Android.Graphics;
using Android.Views;
using Android.Widget;
using VIRA.Mobile.SharedModels;
using VIRA.Mobile.SharedServices;

namespace VIRA.Mobile.Views;

/// <summary>
/// Panel ringkasan harian dari ContextAnalysisService.
/// Menampilkan status (PRODUKTIF/SIBUK/SANTAI/STRES), insights, dan saran.
/// Auto-refresh setiap 30 menit via ContextAnalysisService.OnAnalysisComplete.
/// </summary>
public class DailyInsightsPanel : LinearLayout
{
    private readonly ContextAnalysisService _analysisService;
    private readonly TextView _statusBadge;
    private readonly TextView _insightText;
    private readonly LinearLayout _suggestionsContainer;
    private readonly TextView _lastUpdatedText;

    public DailyInsightsPanel(Context context, ContextAnalysisService analysisService) : base(context)
    {
        Orientation = Orientation.Vertical;
        SetPadding(20, 16, 20, 16);
        SetBackgroundColor(Color.ParseColor("#16213E"));

        _statusBadge = new TextView(context) { TextSize = 16f, Gravity = GravityFlags.Center };
        _statusBadge.SetPadding(16, 8, 16, 8);

        _insightText = new TextView(context) { TextSize = 13f };
        _insightText.SetTextColor(Color.ParseColor("#CCCCCC"));
        _insightText.SetPadding(0, 8, 0, 8);

        _suggestionsContainer = new LinearLayout(context) { Orientation = Orientation.Vertical };

        _lastUpdatedText = new TextView(context) { TextSize = 10f };
        _lastUpdatedText.SetTextColor(Color.ParseColor("#555555"));

        AddView(_statusBadge);
        AddView(_insightText);
        AddView(_suggestionsContainer);
        AddView(_lastUpdatedText);

        // Subscribe to analysis updates
        _analysisService = analysisService;
        _analysisService.OnAnalysisComplete += result =>
            Post(() => UpdateUI(result));

        // Show last result if available
        if (_analysisService.LastResult != null)
            UpdateUI(_analysisService.LastResult);
        else
            ShowPlaceholder();
    }

    private void UpdateUI(ContextAnalysisResult result)
    {
        var (color, emoji) = result.OverallStatus switch
        {
            UserStatus.Productive => ("#22C55E", "🚀"),
            UserStatus.Busy       => ("#F59E0B", "⚡"),
            UserStatus.Stressed   => ("#EF4444", "😓"),
            _                     => ("#256AF4", "😌")
        };

        _statusBadge.Text = $"{emoji} {result.StatusLabel}";
        _statusBadge.SetTextColor(Color.ParseColor(color));

        _insightText.Text = result.KeyInsights;

        _suggestionsContainer.RemoveAllViews();
        foreach (var suggestion in result.Suggestions.Take(3))
        {
            var tv = new TextView(Context!) { Text = $"• {suggestion}", TextSize = 12f };
            tv.SetTextColor(Color.ParseColor("#AAAAAA"));
            tv.SetPadding(0, 4, 0, 4);
            _suggestionsContainer.AddView(tv);
        }

        _lastUpdatedText.Text = $"Diperbarui: {result.AnalyzedAt:HH:mm}";
    }

    private void ShowPlaceholder()
    {
        _statusBadge.Text = "💤 Memuat insights...";
        _statusBadge.SetTextColor(Color.ParseColor("#666666"));
        _insightText.Text = "Analisis konteks sedang disiapkan...";
    }
}
#endif
