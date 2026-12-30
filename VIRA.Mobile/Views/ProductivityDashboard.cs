#if __ANDROID__
using Android.Content;
using Android.Graphics;
using Android.Views;
using Android.Widget;
using VIRA.Mobile.SharedModels;
using VIRA.Mobile.SharedServices;

namespace VIRA.Mobile.Views;

/// <summary>
/// Dashboard skor produktivitas harian.
/// Menampilkan skor 0-100, grade, breakdown 4 komponen, dan AI feedback.
/// </summary>
public class ProductivityDashboard : LinearLayout
{
    private readonly ProductivityScoringService _scoringService;
    private readonly TextView _gradeLabel;
    private readonly TextView _scoreLabel;
    private readonly TextView _gradeMessage;
    private readonly LinearLayout _componentsContainer;
    private readonly TextView _aiFeedbackText;
    private readonly LinearLayout _trendContainer;

    public ProductivityDashboard(Context context, ProductivityScoringService scoringService) : base(context)
    {
        Orientation = Orientation.Vertical;
        SetPadding(20, 16, 20, 16);
        SetBackgroundColor(Color.ParseColor("#0F3460"));

        // Header: Grade + Score
        var header = new LinearLayout(context) { Orientation = Orientation.Horizontal };

        _gradeLabel = new TextView(context) { TextSize = 48f };
        _gradeLabel.SetTextColor(Color.White);
        _gradeLabel.SetPadding(0, 0, 16, 0);

        var scoreBlock = new LinearLayout(context) { Orientation = Orientation.Vertical };
        _scoreLabel = new TextView(context) { TextSize = 24f };
        _scoreLabel.SetTextColor(Color.White);
        _gradeMessage = new TextView(context) { TextSize = 12f };
        _gradeMessage.SetTextColor(Color.ParseColor("#AAAAAA"));
        scoreBlock.AddView(_scoreLabel);
        scoreBlock.AddView(_gradeMessage);

        header.AddView(_gradeLabel);
        header.AddView(scoreBlock);
        AddView(header);

        // Component breakdown
        var componentsTitle = new TextView(context) { Text = "Breakdown", TextSize = 12f };
        componentsTitle.SetTextColor(Color.ParseColor("#888888"));
        componentsTitle.SetPadding(0, 12, 0, 4);
        AddView(componentsTitle);

        _componentsContainer = new LinearLayout(context) { Orientation = Orientation.Vertical };
        AddView(_componentsContainer);

        // AI Feedback
        var feedbackTitle = new TextView(context) { Text = "Feedback Vira", TextSize = 12f };
        feedbackTitle.SetTextColor(Color.ParseColor("#888888"));
        feedbackTitle.SetPadding(0, 12, 0, 4);
        AddView(feedbackTitle);

        _aiFeedbackText = new TextView(context) { TextSize = 13f };
        _aiFeedbackText.SetTextColor(Color.ParseColor("#CCCCCC"));
        AddView(_aiFeedbackText);

        // 7-day trend (simple text for now)
        var trendTitle = new TextView(context) { Text = "Trend 7 Hari", TextSize = 12f };
        trendTitle.SetTextColor(Color.ParseColor("#888888"));
        trendTitle.SetPadding(0, 12, 0, 4);
        AddView(trendTitle);

        _trendContainer = new LinearLayout(context) { Orientation = Orientation.Horizontal };
        AddView(_trendContainer);

        _scoringService = scoringService;
        RefreshUI();
    }

    public void RefreshUI()
    {
        var today = _scoringService.GetTodayScore();
        if (today == null)
        {
            _gradeLabel.Text = "--";
            _scoreLabel.Text = "Belum ada data";
            _gradeMessage.Text = "Selesaikan beberapa task untuk melihat skor";
            return;
        }

        var gradeColor = today.Grade switch
        {
            "A+" or "A" => "#22C55E",
            "B+" or "B" => "#256AF4",
            "C"         => "#F59E0B",
            _           => "#EF4444"
        };

        _gradeLabel.Text = today.Grade;
        _gradeLabel.SetTextColor(Color.ParseColor(gradeColor));
        _scoreLabel.Text = $"{today.TotalScore:F0}/100";
        _gradeMessage.Text = today.GradeMessage;

        // Component bars
        _componentsContainer.RemoveAllViews();
        AddComponentBar("Produktivitas", today.ProductivityScore, "#256AF4");
        AddComponentBar("Konsistensi",   today.ConsistencyScore,  "#A855F7");
        AddComponentBar("Keseimbangan",  today.BalanceScore,      "#22C55E");
        AddComponentBar("Pencapaian",    today.AchievementScore,  "#F59E0B");

        _aiFeedbackText.Text = string.IsNullOrEmpty(today.AiFeedback)
            ? today.GradeMessage
            : today.AiFeedback;

        // Trend
        _trendContainer.RemoveAllViews();
        var trend = _scoringService.GetWeeklyTrend();
        foreach (var score in trend)
        {
            var dot = new TextView(Context!) { Text = score.Grade, TextSize = 11f, Gravity = GravityFlags.Center };
            dot.SetTextColor(Color.ParseColor(score.Grade is "A+" or "A" ? "#22C55E" : score.Grade is "B+" or "B" ? "#256AF4" : "#F59E0B"));
            dot.SetPadding(8, 4, 8, 4);
            _trendContainer.AddView(dot);
        }
    }

    private void AddComponentBar(string label, double score, string color)
    {
        var row = new LinearLayout(Context!) { Orientation = Orientation.Horizontal };
        row.SetPadding(0, 3, 0, 3);

        var lbl = new TextView(Context!) { Text = label, TextSize = 11f };
        lbl.SetTextColor(Color.ParseColor("#AAAAAA"));
        var lblLp = new LayoutParams(0, ViewGroup.LayoutParams.WrapContent, 1f);
        lbl.LayoutParameters = lblLp;

        var bar = new View(Context!);
        bar.SetBackgroundColor(Color.ParseColor(color));
        var barWidth = (int)(score / 100.0 * 120); // max 120dp
        bar.LayoutParameters = new LayoutParams(barWidth, 8);

        var val = new TextView(Context!) { Text = $"{score:F0}", TextSize = 11f };
        val.SetTextColor(Color.ParseColor(color));
        val.SetPadding(8, 0, 0, 0);

        row.AddView(lbl);
        row.AddView(bar);
        row.AddView(val);
        _componentsContainer.AddView(row);
    }
}
#endif
