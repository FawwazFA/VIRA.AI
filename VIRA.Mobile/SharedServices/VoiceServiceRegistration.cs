using Microsoft.Extensions.DependencyInjection;

namespace VIRA.Mobile.SharedServices;

/// <summary>
/// Extension methods to register UnifiedVoiceService + the correct IAudioRecorder
/// for the current platform. Call this from App.cs / MauiProgram.cs / your DI setup.
///
/// Usage:
///   services.AddViraVoice();
///
/// Then inject IVoiceService or UnifiedVoiceService wherever needed.
/// </summary>
public static class VoiceServiceRegistration
{
    public static IServiceCollection AddViraVoice(this IServiceCollection services)
    {
        // Register the platform-specific audio recorder
#if __ANDROID__
        services.AddSingleton<IAudioRecorder, VIRA.Mobile.Services.AndroidAudioRecorder>();
#else
        services.AddSingleton<IAudioRecorder, VIRA.Mobile.Services.DesktopAudioRecorder>();
#endif

        // Register the single unified voice service (same class on all platforms)
        services.AddSingleton<UnifiedVoiceService>();
        services.AddSingleton<IVoiceService>(sp => sp.GetRequiredService<UnifiedVoiceService>());

        return services;
    }
}
