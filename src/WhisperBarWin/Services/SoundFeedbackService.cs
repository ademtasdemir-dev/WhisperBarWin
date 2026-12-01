using NAudio.Wave;

namespace WhisperBarWin.Services;

public sealed class SoundFeedbackService
{
    public void PlayStartCue() => PlayToneAsync(520, 740, durationMs: 75, volume: 0.14f);
    public void PlayStopCue() => PlayToneAsync(680, 480, durationMs: 75, volume: 0.12f);
    public void PlayCancelCue() => PlayToneAsync(340, 240, durationMs: 90, volume: 0.12f);

    private static void PlayToneAsync(double startFreqHz, double endFreqHz, int durationMs, float volume)
    {
        _ = Task.Run(() =>
        {
            try
            {
                const int sampleRate = 24000;
                var totalSamples = sampleRate * durationMs / 1000;
                var pcmBytes = new byte[totalSamples * 2];
                double phase = 0;

                for (var i = 0; i < totalSamples; i++)
                {
                    var progress = i / (double)totalSamples;
                    var freq = startFreqHz + (endFreqHz - startFreqHz) * progress;
                    phase += 2.0 * Math.PI * freq / sampleRate;

                    // Sanftes Fade-In / Fade-Out gegen Knacksen
                    var envelope = Math.Sin(Math.PI * progress);
                    var sample = (short)(Math.Sin(phase) * envelope * volume * short.MaxValue);
                    pcmBytes[i * 2] = (byte)(sample & 0xFF);
                    pcmBytes[i * 2 + 1] = (byte)((sample >> 8) & 0xFF);
                }

                using var ms = new RawSourceWaveStream(pcmBytes, 0, pcmBytes.Length, new WaveFormat(sampleRate, 16, 1));
                using var output = new WaveOutEvent();
                using var stopped = new ManualResetEventSlim(false);
                output.PlaybackStopped += (_, _) => stopped.Set();
                output.Init(ms);
                output.Play();
                stopped.Wait(durationMs + 250);
            }
            catch
            {
                // Fehlende Audiogeräte dürfen niemals einen Fehler auslösen
            }
        });
    }
}
