using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Animation;
using System;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using VIRA.Shared.Models;
using VIRA.Shared.Services;

namespace VIRA.Shared.Views
{
    public sealed partial class VoiceModeView : Page, INotifyPropertyChanged
    {
        private string _transcript = "Tap the microphone to start speaking...";
        private string _statusMessage = "Ready";
        private bool _isListening;
        private bool _isSpeaking;
        private readonly IVoiceService? _voiceService;
        private readonly IMessageProcessor? _processor;
        private readonly ConversationContext _context = new();
        private CancellationTokenSource? _turnCts;
        private int _volumeStep = 2; // 0=senyap, 1=pelan, 2=sedang, 3=keras
        private static readonly string[] VolumeIcons = { "🔇", "🔈", "🔉", "🔊" };
        private static readonly string[] VolumeNames = { "Senyap", "Pelan", "Sedang", "Keras" };

        public event PropertyChangedEventHandler? PropertyChanged;

        public string Transcript
        {
            get => _transcript;
            set
            {
                if (_transcript != value)
                {
                    _transcript = value;
                    OnPropertyChanged();
                }
            }
        }

        public string StatusMessage
        {
            get => _statusMessage;
            set
            {
                if (_statusMessage != value)
                {
                    _statusMessage = value;
                    OnPropertyChanged();
                }
            }
        }

        public bool IsListening
        {
            get => _isListening;
            set
            {
                if (_isListening != value)
                {
                    _isListening = value;
                    UpdateVoiceButtonState();
                    OnPropertyChanged();
                }
            }
        }

        public bool IsSpeaking
        {
            get => _isSpeaking;
            set
            {
                if (_isSpeaking != value)
                {
                    _isSpeaking = value;
                    UpdateVoiceButtonState();
                    OnPropertyChanged();
                }
            }
        }

        public VoiceModeView()
        {
            this.InitializeComponent();
            
            // Get voice service from dependency injection
            // For now, we'll handle the case where it might not be available
            try
            {
                _voiceService = App.Current.Services?.GetService(typeof(IVoiceService)) as IVoiceService;
                _processor = App.Current.Services?.GetService(typeof(IMessageProcessor)) as IMessageProcessor;
            }
            catch
            {
                _voiceService = null;
                _processor = null;
            }
        }

        private void OnCloseClick(object sender, RoutedEventArgs e)
        {
            // Navigate back to main chat
            if (Frame.CanGoBack)
            {
                Frame.GoBack();
            }
        }

        private void OnVoiceButtonClick(object sender, RoutedEventArgs e)
        {
            if (IsListening)
            {
                StopListening();
            }
            else
            {
                StartListening();
            }
        }

        private async void StartListening()
        {
            // Satu giliran dalam satu waktu; tekan lagi saat AI bicara = potong.
            _turnCts?.Cancel();
            _turnCts = new CancellationTokenSource();
            var ct = _turnCts.Token;

            if (IsSpeaking) { _voiceService?.StopAudio(); IsSpeaking = false; }

            IsListening = true;
            StatusMessage = "Listening...";
            Transcript = "";

            if (Waveform != null) { Waveform.IsActive = true; Waveform.IsSpeaking = false; }

            if (_voiceService == null || !_voiceService.IsAvailable)
            {
                // Jujur: jangan berpura-pura mengenali suara.
                Transcript = "Layanan suara belum siap. Periksa izin mikrofon dan API key di Pengaturan.";
                StatusMessage = "Voice unavailable";
                IsListening = false;
                return;
            }

            try
            {
                var recognized = await _voiceService.RecognizeSpeechAsync();
                if (ct.IsCancellationRequested) return;

                if (string.IsNullOrWhiteSpace(recognized))
                {
                    Transcript = "No speech detected. Please try again.";
                    StatusMessage = "Ready";
                    IsListening = false;
                    return;
                }

                Transcript = recognized.Trim();
                await ProcessTranscriptAsync(Transcript, ct);
            }
            catch (OperationCanceledException) { /* dibatalkan pengguna */ }
            catch (Exception ex)
            {
                Transcript = $"Error: {ex.Message}";
                StatusMessage = "Error occurred";
            }
            finally
            {
                if (!ct.IsCancellationRequested)
                {
                    IsListening = false;
                    IsSpeaking = false;
                }
            }
        }

        /// <summary>Kirim transkrip ke prosesor pesan yang sama dengan layar chat, tampilkan & bacakan jawabannya.</summary>
        private async Task ProcessTranscriptAsync(string text, CancellationToken ct)
        {
            IsListening = false;
            if (Waveform != null) Waveform.IsActive = false;
            StatusMessage = "Processing...";

            if (_processor == null)
            {
                Transcript = text + "\n\n(Pemroses pesan belum tersedia — atur API key di Pengaturan.)";
                StatusMessage = "Ready";
                return;
            }

            string reply;
            try
            {
                _context.PreviousMessages.Add(new ChatMessage { Content = text, Role = ChatMessageRole.User, Timestamp = DateTime.Now });
                var result = await _processor.ProcessMessageAsync(text, _context);
                ct.ThrowIfCancellationRequested();
                reply = string.IsNullOrWhiteSpace(result?.Response) ? "Maaf, saya tidak punya jawaban untuk itu." : result.Response;
                _context.PreviousMessages.Add(new ChatMessage { Content = reply, Role = ChatMessageRole.Assistant, Timestamp = DateTime.Now });
                if (_context.PreviousMessages.Count > 20) _context.PreviousMessages.RemoveRange(0, _context.PreviousMessages.Count - 20);
            }
            catch (OperationCanceledException) { throw; }
            catch (Exception ex)
            {
                reply = "Maaf, terjadi kesalahan saat memproses permintaan Anda.";
                Transcript = $"{text}\n\n{reply} ({ex.Message})";
                StatusMessage = "Error occurred";
                return;
            }

            Transcript = $"{text}\n\n{reply}";

            if (_volumeStep == 0 || _voiceService == null)
            {
                StatusMessage = "Ready"; // senyap: tampilkan teks saja
                return;
            }

            IsSpeaking = true;
            StatusMessage = "Speaking...";
            try { await _voiceService.SpeakAsync(reply); }
            catch (Exception ex) { StatusMessage = $"Speech error: {ex.Message}"; return; }
            finally { IsSpeaking = false; }
            StatusMessage = "Ready";
        }

        private void StopListening()
        {
            _turnCts?.Cancel();
            _voiceService?.StopAudio();
            IsListening = false;
            IsSpeaking = false;
            StatusMessage = "Ready";
            if (Waveform != null) { Waveform.IsActive = false; Waveform.IsSpeaking = false; }
        }

        private void UpdateVoiceButtonState()
        {
            if (VoiceButton == null) return;

            var brush = new SolidColorBrush();
            
            if (IsListening)
            {
                // Red when recording
                brush.Color = Windows.UI.Color.FromArgb(255, 239, 68, 68);
                StartPulseAnimation();
            }
            else if (IsSpeaking)
            {
                // Purple when AI is speaking
                brush.Color = Windows.UI.Color.FromArgb(255, 139, 92, 246);
                
                // Update waveform
                if (Waveform != null)
                {
                    Waveform.IsSpeaking = true;
                }
            }
            else
            {
                // Purple when idle
                brush.Color = Windows.UI.Color.FromArgb(255, 139, 92, 246);
                StopPulseAnimation();
                
                // Update waveform
                if (Waveform != null)
                {
                    Waveform.IsActive = false;
                    Waveform.IsSpeaking = false;
                }
            }
            
            VoiceButton.Background = brush;
        }

        private Storyboard _pulseStoryboard;

        private void StartPulseAnimation()
        {
            if (_pulseStoryboard != null)
            {
                _pulseStoryboard.Stop();
            }

            var scaleTransform = new ScaleTransform
            {
                CenterX = 40,
                CenterY = 40
            };
            VoiceButton.RenderTransform = scaleTransform;

            var scaleXAnimation = new DoubleAnimation
            {
                From = 1.0,
                To = 1.1,
                Duration = TimeSpan.FromMilliseconds(500),
                AutoReverse = true,
                RepeatBehavior = RepeatBehavior.Forever,
                EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut }
            };

            var scaleYAnimation = new DoubleAnimation
            {
                From = 1.0,
                To = 1.1,
                Duration = TimeSpan.FromMilliseconds(500),
                AutoReverse = true,
                RepeatBehavior = RepeatBehavior.Forever,
                EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut }
            };

            Storyboard.SetTarget(scaleXAnimation, scaleTransform);
            Storyboard.SetTargetProperty(scaleXAnimation, "ScaleX");
            Storyboard.SetTarget(scaleYAnimation, scaleTransform);
            Storyboard.SetTargetProperty(scaleYAnimation, "ScaleY");

            _pulseStoryboard = new Storyboard();
            _pulseStoryboard.Children.Add(scaleXAnimation);
            _pulseStoryboard.Children.Add(scaleYAnimation);
            _pulseStoryboard.Begin();
        }

        private void StopPulseAnimation()
        {
            if (_pulseStoryboard != null)
            {
                _pulseStoryboard.Stop();
                _pulseStoryboard = null;
            }

            VoiceButton.RenderTransform = null;
        }

        private void OnMessageClick(object sender, RoutedEventArgs e)
        {
            // Navigate back to message view with transcript
            if (Frame.CanGoBack)
            {
                // Store transcript for retrieval by MainChatView
                if (!string.IsNullOrWhiteSpace(Transcript) && 
                    Transcript != "Tap the microphone to start speaking...")
                {
                    // Use navigation parameter to pass transcript back
                    Frame.GoBack();
                    // Note: In a production app, we'd use a proper navigation service
                    // or event aggregator to pass data between views
                }
                else
                {
                    Frame.GoBack();
                }
            }
        }

        /// <summary>Siklus tingkat suara: Sedang → Keras → Senyap → Pelan → Sedang. Senyap = jawaban hanya teks.</summary>
        private void OnVolumeClick(object sender, RoutedEventArgs e)
        {
            _volumeStep = (_volumeStep + 1) % VolumeIcons.Length;
            if (_volumeStep == 0) _voiceService?.StopAudio(); // senyap: hentikan yang sedang diputar
            if (VolumeButton?.Content is TextBlock tb) tb.Text = VolumeIcons[_volumeStep];
            StatusMessage = $"Suara: {VolumeNames[_volumeStep]}";
        }

        private void OnPropertyChanged([CallerMemberName] string propertyName = null)
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
        }
    }
}
