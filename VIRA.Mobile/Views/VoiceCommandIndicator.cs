#if __ANDROID__
using Android.Content;
using Android.Graphics;
using Android.Views;
using Android.Widget;
using Android.Animation;
using VIRA.Mobile.SharedModels;

namespace VIRA.Mobile.Views;

/// <summary>
/// Voice command status indicator — shows IDLE/LISTENING/PROCESSING/DONE/ERROR
/// with live transcription text and animated waveform.
/// </summary>
public class VoiceCommandIndicator : LinearLayout
{
    public enum VoiceStatus { Idle, Listening, Processing, Done, Error }

    private readonly TextView _statusLabel;
    private readonly TextView _transcriptText;
    private readonly TextView _confidenceText;
    private readonly View _waveformBar;
    private ValueAnimator? _pulseAnimator;

    public VoiceCommandIndicator(Context context) : base(context)
    {
        Orientation = Orientation.Vertical;
        SetPadding(24, 16, 24, 16);
        SetBackgroundColor(Color.ParseColor("#1A1A2E"));

        _statusLabel = new TextView(context)
        {
            TextSize = 12f,
            Typeface = Typeface.DefaultBold
        };
        _statusLabel.SetTextColor(Color.White);

        _transcriptText = new TextView(context)
        {
            TextSize = 14f,
            Text = "Ucapkan perintah Anda..."
        };
        _transcriptText.SetTextColor(Color.ParseColor("#AAAAAA"));

        _confidenceText = new TextView(context)
        {
            TextSize = 11f,
            Text = ""
        };
        _confidenceText.SetTextColor(Color.ParseColor("#666666"));

        _waveformBar = new View(context);
        _waveformBar.SetBackgroundColor(Color.ParseColor("#256AF4"));
        var waveParams = new LayoutParams(ViewGroup.LayoutParams.MatchParent, 4);
        waveParams.SetMargins(0, 8, 0, 0);
        _waveformBar.LayoutParameters = waveParams;

        AddView(_statusLabel);
        AddView(_transcriptText);
        AddView(_confidenceText);
        AddView(_waveformBar);

        SetStatus(VoiceStatus.Idle);
    }

    public void SetStatus(VoiceStatus status, string transcript = "", float confidence = 0f)
    {
        var (label, color) = status switch
        {
            VoiceStatus.Listening   => ("🎙️ MENDENGARKAN", "#22C55E"),
            VoiceStatus.Processing  => ("⚙️ MEMPROSES",    "#F59E0B"),
            VoiceStatus.Done        => ("✅ SELESAI",       "#256AF4"),
            VoiceStatus.Error       => ("❌ ERROR",         "#EF4444"),
            _                       => ("💤 SIAP",          "#666666")
        };

        _statusLabel.Text = label;
        _statusLabel.SetTextColor(Color.ParseColor(color));
        _waveformBar.SetBackgroundColor(Color.ParseColor(color));

        if (!string.IsNullOrEmpty(transcript))
            _transcriptText.Text = transcript;

        if (confidence > 0)
            _confidenceText.Text = $"Confidence: {confidence:P0}";

        // Pulse animation when listening
        _pulseAnimator?.Cancel();
        if (status == VoiceStatus.Listening)
        {
            _pulseAnimator = ValueAnimator.OfFloat(0.3f, 1f)!;
            _pulseAnimator.SetDuration(800);
            _pulseAnimator.RepeatCount = ValueAnimator.Infinite;
            _pulseAnimator.RepeatMode = ValueAnimatorRepeatMode.Reverse;
            _pulseAnimator.Update += (s, e) =>
                _waveformBar.Alpha = (float)(e.Animation?.AnimatedValue ?? 1f);
            _pulseAnimator.Start();
        }
        else
        {
            _waveformBar.Alpha = 1f;
        }
    }

    public void UpdateTranscript(string text) => _transcriptText.Text = text;
}
#endif
