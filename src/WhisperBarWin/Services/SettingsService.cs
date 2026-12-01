using System.IO;
using System.Text.Json;
using Microsoft.Win32;
using WhisperBarWin.Models;

namespace WhisperBarWin.Services;

public sealed class SettingsService
{
    private const string AutostartRegistryPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string AutostartValueName = "WhisperBarWin";

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true
    };

    public string AppDataDirectory { get; }
    public string SettingsFilePath { get; }
    public string ModelsDirectory { get; }

    public AppSettings Current { get; private set; }

    public event EventHandler<AppSettings>? SettingsChanged;

    public SettingsService(string? customAppDataDir = null)
    {
        AppDataDirectory = customAppDataDir ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "WhisperBarWin");
        SettingsFilePath = Path.Combine(AppDataDirectory, "settings.json");
        ModelsDirectory = Path.Combine(AppDataDirectory, "Models");

        Directory.CreateDirectory(AppDataDirectory);
        Directory.CreateDirectory(ModelsDirectory);

        Current = Load();
    }

    public AppSettings Load()
    {
        try
        {
            if (File.Exists(SettingsFilePath))
            {
                var json = File.ReadAllText(SettingsFilePath);
                var loaded = JsonSerializer.Deserialize<AppSettings>(json, JsonOptions);
                if (loaded is not null)
                {
                    Normalize(loaded);
                    return loaded;
                }
            }
        }
        catch
        {
            // Bei beschädigter Datei sauber auf Standardwerte zurückfallen
        }

        var defaults = new AppSettings();
        Normalize(defaults);
        return defaults;
    }

    public void Save(AppSettings settings)
    {
        Normalize(settings);
        Current = settings.Clone();

        Directory.CreateDirectory(AppDataDirectory);
        var tempPath = SettingsFilePath + ".tmp";
        File.WriteAllText(tempPath, JsonSerializer.Serialize(Current, JsonOptions));
        File.Move(tempPath, SettingsFilePath, overwrite: true);

        ApplyAutostart(Current.StartWithWindows);
        SettingsChanged?.Invoke(this, Current.Clone());
    }

    public bool IsAutostartEnabledInRegistry()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(AutostartRegistryPath, writable: false);
            return key?.GetValue(AutostartValueName) is string val && !string.IsNullOrWhiteSpace(val);
        }
        catch
        {
            return false;
        }
    }

    public void ApplyAutostart(bool enable)
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(AutostartRegistryPath, writable: true);
            if (key is null)
            {
                return;
            }

            if (enable)
            {
                var exePath = Environment.ProcessPath;
                if (!string.IsNullOrWhiteSpace(exePath) && File.Exists(exePath))
                {
                    key.SetValue(AutostartValueName, $"\"{exePath}\" --minimized");
                }
            }
            else if (key.GetValue(AutostartValueName) is not null)
            {
                key.DeleteValue(AutostartValueName, throwOnMissingValue: false);
            }
        }
        catch
        {
            // Registry-Zugriff niemals zum Absturz führen lassen
        }
    }

    private static void Normalize(AppSettings settings)
    {
        if (settings.HotkeyVirtualKey <= 0)
        {
            settings.HotkeyVirtualKey = 0x20;
            settings.HotkeyModifiers = HotkeyModifiers.Control | HotkeyModifiers.Shift;
        }

        if (string.IsNullOrWhiteSpace(settings.SelectedModelId))
        {
            settings.SelectedModelId = "large-v3-turbo-q5_0";
        }

        if (string.IsNullOrWhiteSpace(settings.LanguageMode))
        {
            settings.LanguageMode = "auto";
        }

        settings.ClipboardRestoreDelayMs = Math.Clamp(settings.ClipboardRestoreDelayMs, 50, 1500);
        settings.MinRecordingDurationMs = Math.Clamp(settings.MinRecordingDurationMs, 100, 3000);
        settings.SilenceRmsThreshold = Math.Clamp(settings.SilenceRmsThreshold, 0.0f, 0.2f);
        settings.AutoUnloadMinutes = Math.Clamp(settings.AutoUnloadMinutes, 0, 120);
        settings.CpuThreads = Math.Clamp(settings.CpuThreads, 0, Environment.ProcessorCount);
    }
}
