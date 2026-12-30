using System.Threading;
namespace VIRA.Mobile.SharedServices;

public interface IVoiceService
{
    Task<string> RecognizeSpeechAsync(CancellationToken cancellationToken);
    Task SpeakAsync(string text, CancellationToken cancellationToken);
    Task PlayAudioAsync(byte[] audioData, CancellationToken cancellationToken);
    void StopAudio();
    bool IsAvailable { get; }
}
