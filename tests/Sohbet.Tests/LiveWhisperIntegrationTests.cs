using System.IO;
using System.Speech.AudioFormat;
using System.Speech.Synthesis;
using Sohbet.Models;
using Sohbet.Services;
using Xunit;
using Xunit.Abstractions;

namespace Sohbet.Tests;

public sealed class LiveWhisperIntegrationTests
{
    private readonly ITestOutputHelper _output;

    public LiveWhisperIntegrationTests(ITestOutputHelper output)
    {
        _output = output;
    }

    [Fact]
    public async Task LocalWhisper_AutoDetectsGermanAndEnglish_OnVulkanGpuAndCpuFallback()
    {
        var localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        var modelsDir = Path.Combine(localAppData, "Sohbet", "Models");
        var legacyModelsDir = Path.Combine(localAppData, "WhisperBarWin", "Models");
        if (!Directory.Exists(modelsDir) && Directory.Exists(legacyModelsDir))
        {
            modelsDir = legacyModelsDir; // Noch nicht migrierte Installation (vor v1.1.0)
        }

        var modelManager = new ModelManagerService(modelsDir);
        var modelId = modelManager.GetAnyInstalledModelId();
        if (modelId is null)
        {
            _output.WriteLine("Übersprungen: Noch kein lokales GGML-Modell in %LocalAppData%\\Sohbet\\Models vorhanden.");
            return;
        }

        var modelPath = modelManager.GetInstalledModelPath(modelId)!;
        _output.WriteLine($"Teste lokales Modell: {modelPath}");

        var deSamples = SynthesizeSpeech16kHz("de-DE", "Guten Tag, dies ist ein lokaler Offline Sprachtest unter Windows elf.");
        var enSamples = SynthesizeSpeech16kHz("en-US", "Hello world, this is a local offline dictation test running on Windows.");

        using var service = new WhisperTranscriptionService();

        // 1. GPU-Modus (Vulkan auf RTX 4080) mit automatischer Spracherkennung (Deutsch)
        var gpuSettings = new AppSettings
        {
            LanguageMode = "auto",
            UseGpuAcceleration = true,
            KeepModelInMemory = true,
            AutoUnloadMinutes = 5
        };

        var deResult = await service.TranscribeAsync(deSamples, modelPath, gpuSettings);
        _output.WriteLine($"[GPU DE] Backend={deResult.BackendUsed}, Lang={deResult.DetectedLanguage}, Time={deResult.ElapsedMs} ms, Text=\"{deResult.Text}\"");

        Assert.False(string.IsNullOrWhiteSpace(deResult.Text));
        Assert.Equal("de", deResult.DetectedLanguage, ignoreCase: true);

        // 2. GPU-Modus (Vulkan) mit automatischer Spracherkennung (Englisch) — kein erneutes Modell-Laden!
        var enResult = await service.TranscribeAsync(enSamples, modelPath, gpuSettings);
        _output.WriteLine($"[GPU EN] Backend={enResult.BackendUsed}, Lang={enResult.DetectedLanguage}, Time={enResult.ElapsedMs} ms, Text=\"{enResult.Text}\"");

        Assert.False(string.IsNullOrWhiteSpace(enResult.Text));
        Assert.Equal("en", enResult.DetectedLanguage, ignoreCase: true);

        // 3. Gaming-Modus: VRAM/RAM explizit entladen
        await service.UnloadModelAsync();
        Assert.False(service.IsModelLoaded);
        _output.WriteLine($"[Unload] Status={service.ActiveBackendDescription}");

        // 4. Reiner CPU-Fallback-Modus (muss auch ohne GPU funktionieren!)
        var cpuSettings = new AppSettings
        {
            LanguageMode = "auto",
            UseGpuAcceleration = false,
            KeepModelInMemory = false
        };

        var cpuResult = await service.TranscribeAsync(deSamples, modelPath, cpuSettings);
        _output.WriteLine($"[CPU DE] Backend={cpuResult.BackendUsed}, Lang={cpuResult.DetectedLanguage}, Time={cpuResult.ElapsedMs} ms, Text=\"{cpuResult.Text}\"");

        Assert.False(string.IsNullOrWhiteSpace(cpuResult.Text));
        Assert.Equal("de", cpuResult.DetectedLanguage, ignoreCase: true);
        Assert.False(service.IsModelLoaded); // KeepModelInMemory = false -> sofort entladen
    }

    private static float[] SynthesizeSpeech16kHz(string culture, string text)
    {
        using var synth = new SpeechSynthesizer();
        var voice = synth.GetInstalledVoices()
            .FirstOrDefault(v => v.VoiceInfo.Culture.Name.Equals(culture, StringComparison.OrdinalIgnoreCase));

        if (voice is not null)
        {
            synth.SelectVoice(voice.VoiceInfo.Name);
        }

        using var ms = new MemoryStream();
        var fmt = new SpeechAudioFormatInfo(16000, AudioBitsPerSample.Sixteen, AudioChannel.Mono);
        synth.SetOutputToAudioStream(ms, fmt);
        synth.Speak(text);
        synth.SetOutputToNull();

        return AudioRecorderService.ConvertPcm16ToFloat32(ms.ToArray());
    }
}
