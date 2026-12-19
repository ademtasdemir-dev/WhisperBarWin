using System.IO;
using Sohbet.Models;
using Sohbet.Services;
using Xunit;

namespace Sohbet.Tests;

public sealed class CoreLogicTests
{
    [Theory]
    [InlineData("Hallo Welt", false, "Hallo Welt")]
    [InlineData("  Merhaba dünya, nasılsın?  ", false, "Merhaba dünya, nasılsın?")]
    [InlineData("Hello   world  ", true, "Hello world ")]
    [InlineData("[BLANK_AUDIO]", false, "")]
    [InlineData("  [Silence]  ", false, "")]
    [InlineData("[Musik] Guten Tag [Noise]", false, "Guten Tag")]
    [InlineData("Übung macht den Meister – çalışmak güzeldir!", false, "Übung macht den Meister – çalışmak güzeldir!")]
    public void TranscriptPostProcessor_CleansAndPreservesMultilingualText(string input, bool trailingSpace, string expected)
    {
        var result = TranscriptPostProcessor.Clean(input, trailingSpace);
        Assert.Equal(expected, result);
    }

    [Fact]
    public void HotkeyFormatter_FormatsGermanLabelsCorrectly()
    {
        Assert.Equal("Strg + Umschalt + Leertaste",
            HotkeyFormatter.Format(HotkeyModifiers.Control | HotkeyModifiers.Shift, 0x20));
        Assert.Equal("Alt + Leertaste",
            HotkeyFormatter.Format(HotkeyModifiers.Alt, 0x20));
        Assert.Equal("F9",
            HotkeyFormatter.Format(HotkeyModifiers.None, 0x78));
    }

    [Fact]
    public void GlobalHotkeyService_ModifiersMatchWorksAccurately()
    {
        Assert.True(GlobalHotkeyService.ModifiersMatch(
            HotkeyModifiers.Control | HotkeyModifiers.Shift,
            HotkeyModifiers.Control | HotkeyModifiers.Shift,
            0x20));

        Assert.False(GlobalHotkeyService.ModifiersMatch(
            HotkeyModifiers.Control | HotkeyModifiers.Shift,
            HotkeyModifiers.Control,
            0x20));
    }

    [Fact]
    public void AudioRecorderService_CalculatesRmsAndConvertsPcm16Accurately()
    {
        // Stille -> RMS = 0
        var silence = new byte[3200];
        Assert.Equal(0f, AudioRecorderService.CalculateRmsPcm16(silence, silence.Length));

        // 440 Hz Sinuswelle mit halber Amplitude (~0.5 * 0.707 = 0.3535 RMS)
        const int sampleCount = 1600;
        var sineBytes = new byte[sampleCount * 2];
        for (var i = 0; i < sampleCount; i++)
        {
            var val = (short)(Math.Sin(2.0 * Math.PI * 440.0 * i / 16000.0) * 16384.0);
            sineBytes[i * 2] = (byte)(val & 0xFF);
            sineBytes[i * 2 + 1] = (byte)((val >> 8) & 0xFF);
        }

        var rms = AudioRecorderService.CalculateRmsPcm16(sineBytes, sineBytes.Length);
        Assert.InRange(rms, 0.33f, 0.37f);

        var floats = AudioRecorderService.ConvertPcm16ToFloat32(sineBytes);
        Assert.Equal(sampleCount, floats.Length);
        Assert.InRange(floats.Max(), 0.49f, 0.51f);
        Assert.InRange(floats.Min(), -0.51f, -0.49f);
    }

    [Fact]
    public void SettingsService_SavesLoadsAndNormalizesDefaults()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), "Sohbet_Test_" + Guid.NewGuid().ToString("N"));
        try
        {
            var svc = new SettingsService(tempDir);
            Assert.Equal("auto", svc.Current.LanguageMode);
            Assert.True(svc.Current.UseGpuAcceleration);
            Assert.True(svc.Current.RestoreClipboard);

            var modified = svc.Current.Clone();
            modified.LanguageMode = "tr";
            modified.ClipboardRestoreDelayMs = 99999; // sollte auf 1500 begrenzt werden
            modified.RecordingMode = RecordingMode.Toggle;
            svc.Save(modified);

            var reloaded = new SettingsService(tempDir);
            Assert.Equal("tr", reloaded.Current.LanguageMode);
            Assert.Equal(1500, reloaded.Current.ClipboardRestoreDelayMs);
            Assert.Equal(RecordingMode.Toggle, reloaded.Current.RecordingMode);
        }
        finally
        {
            if (Directory.Exists(tempDir))
            {
                Directory.Delete(tempDir, recursive: true);
            }
        }
    }

    [Fact]
    public void SettingsService_MigratesLegacyWhisperBarWinDataFolder()
    {
        var root = Path.Combine(Path.GetTempPath(), "Sohbet_Migration_" + Guid.NewGuid().ToString("N"));
        var legacy = Path.Combine(root, "WhisperBarWin");
        var target = Path.Combine(root, "Sohbet");
        try
        {
            Directory.CreateDirectory(Path.Combine(legacy, "Models"));
            File.WriteAllText(Path.Combine(legacy, "settings.json"), "{\"LanguageMode\":\"tr\"}");
            File.WriteAllBytes(Path.Combine(legacy, "Models", "ggml-tiny.bin"), new byte[16]);

            SettingsService.MigrateLegacyAppData(legacy, target);

            Assert.True(File.Exists(Path.Combine(target, "settings.json")));
            Assert.True(File.Exists(Path.Combine(target, "Models", "ggml-tiny.bin")));
            Assert.Equal("tr", new SettingsService(target).Current.LanguageMode);

            // Ein bereits vorhandener Sohbet-Ordner wird niemals überschrieben
            Directory.CreateDirectory(legacy);
            File.WriteAllText(Path.Combine(legacy, "settings.json"), "{\"LanguageMode\":\"en\"}");
            SettingsService.MigrateLegacyAppData(legacy, target);
            Assert.Equal("tr", new SettingsService(target).Current.LanguageMode);
        }
        finally
        {
            if (Directory.Exists(root)) Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void ModelManagerService_SupportsOfflineImportAndDeletion()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), "Sohbet_Models_" + Guid.NewGuid().ToString("N"));
        var sourceFile = Path.Combine(Path.GetTempPath(), "fake_tiny_" + Guid.NewGuid().ToString("N") + ".bin");
        try
        {
            // > 1 MB Dummy-Datei für Offline-Import-Verifizierung
            File.WriteAllBytes(sourceFile, new byte[2 * 1024 * 1024]);

            var manager = new ModelManagerService(tempDir);
            var tiny = WhisperModelInfo.FindById("tiny")!;
            Assert.False(manager.IsModelInstalled(tiny));

            manager.ImportLocalModelFile(sourceFile, tiny);
            Assert.True(manager.IsModelInstalled(tiny));
            Assert.Equal("tiny", manager.GetAnyInstalledModelId());

            manager.DeleteModel(tiny);
            Assert.False(manager.IsModelInstalled(tiny));
        }
        finally
        {
            if (File.Exists(sourceFile)) File.Delete(sourceFile);
            if (Directory.Exists(tempDir)) Directory.Delete(tempDir, recursive: true);
        }
    }

    [Fact]
    public void AudioRecorderService_EnumeratesWindowsInputDevices()
    {
        var devices = AudioRecorderService.GetInputDevices();
        Assert.NotEmpty(devices);
        Assert.Equal(-1, devices[0].DeviceNumber);
    }
}
