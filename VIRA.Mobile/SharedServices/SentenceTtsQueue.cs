#if !__ANDROID__
using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace VIRA.Mobile.SharedServices
{
    /// <summary>
    /// Manages per-sentence TTS synthesis with concurrent synthesis and sequential playback.
    /// </summary>
    public class SentenceTtsQueue
    {
        private readonly UnifiedVoiceService _voiceService;
        private readonly IAudioRecorder _audioRecorder;
        private readonly SemaphoreSlim _rateLimiter;

        public SentenceTtsQueue(UnifiedVoiceService voiceService, IAudioRecorder audioRecorder)
        {
            _voiceService = voiceService ?? throw new ArgumentNullException(nameof(voiceService));
            _audioRecorder = audioRecorder ?? throw new ArgumentNullException(nameof(audioRecorder));
            _rateLimiter = new SemaphoreSlim(1, 1); // Max 1 concurrent TTS call
        }

        /// <summary>
        /// Synthesizes and plays sentences concurrently (synthesis) and sequentially (playback).
        /// </summary>
        public async Task EnqueueAsync(List<string> sentences, CancellationToken cancellationToken = default)
        {
            if (sentences == null || sentences.Count == 0)
                return;

            // Synthesize all sentences concurrently (but rate-limited to 1 at a time)
            var synthesisTasks = new List<Task<byte[]>>();
            foreach (var sentence in sentences)
            {
                synthesisTasks.Add(SynthesizeSentenceAsync(sentence, cancellationToken));
            }

            // Wait for all synthesis to complete
            var audioResults = await Task.WhenAll(synthesisTasks);

            // Play sequentially in order
            for (int i = 0; i < audioResults.Length; i++)
            {
                cancellationToken.ThrowIfCancellationRequested();

                var audio = audioResults[i];
                if (audio != null && audio.Length > 0)
                {
                    try
                    {
                        await _audioRecorder.PlayAsync(audio, cancellationToken);
                    }
                    catch (Exception ex)
                    {
                        // Console.WriteLine($"[SentenceTtsQueue] Playback error for sentence {i}: {ex.Message}");
                        // Continue with next sentence even if playback fails
                    }
                }
            }
        }

        private async Task<byte[]> SynthesizeSentenceAsync(string sentence, CancellationToken cancellationToken)
        {
            await _rateLimiter.WaitAsync(cancellationToken);
            try
            {
                return await _voiceService.SynthesizeAsync(sentence, cancellationToken);
            }
            catch (Exception ex)
            {
                // Console.WriteLine($"[SentenceTtsQueue] Synthesis error: {ex.Message}");
                return null; // Return null to skip this sentence
            }
            finally
            {
                _rateLimiter.Release();
            }
        }
    }
}
#endif
