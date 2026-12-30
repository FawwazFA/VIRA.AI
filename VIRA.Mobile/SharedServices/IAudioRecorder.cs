namespace VIRA.Mobile.SharedServices;

/// <summary>
/// Platform-specific audio capture abstraction.
/// Implementations: AndroidAudioRecorder, DesktopAudioRecorder.
/// UnifiedVoiceService depends only on this interface — no #if needed there.
/// </summary>
public interface IAudioRecorder
{
    /// <summary>
    /// Records audio from the microphone until silence is detected or maxSeconds elapsed.
    /// Returns raw WAV bytes ready to send to Gemini STT API.
    /// </summary>
    Task<byte[]> RecordAsync(int maxSeconds = 10, CancellationToken cancellationToken = default);

    /// <summary>
    /// Plays back raw MP3/WAV bytes through the default audio output.
    /// </summary>
    Task PlayAsync(byte[] audioData, CancellationToken cancellationToken = default);

    /// <summary>Stops any in-progress recording or playback.</summary>
    void Stop();

    bool IsAvailable { get; }
}
