using System.IO;
using System.Text.Json;
using Microsoft.Win32;
using Sohbet.Models;

namespace Sohbet.Services;

public sealed class SettingsService
{
    private const string AutostartRegistryPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string AutostartValueName = "Sohbet";

    /// <summary>Früherer App-Name (bis v1.0.0). Wird für die einmalige Datenübernahme benötigt.</summary>
    private const string LegacyAppName = "WhisperBarWin";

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
        var localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        AppDataDirectory = customAppDataDir ?? Path.Combine(localAppData, "Sohbet");
        if (customAppDataDir is null)
        {
            MigrateLegacyAppData(Path.Combine(localAppData, LegacyAppName), AppDataDirectory);
        }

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

            RemoveLegacyAutostartEntry(key);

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

    /// <summary>
    /// Übernimmt Einstellungen und heruntergeladene Modelle aus dem früheren Datenordner
    /// (%LocalAppData%\WhisperBarWin), damit nach der Umbenennung nichts neu geladen werden muss.
    /// </summary>
    internal static void MigrateLegacyAppData(string legacyDirectory, string targetDirectory)
    {
        try
        {
            if (!Directory.Exists(legacyDirectory) || Directory.Exists(targetDirectory))
            {
                return;
            }

            try
            {
                // Gleiches Laufwerk: sofortiges Verschieben ohne Kopieren der (großen) Modelldateien
                Directory.Move(legacyDirectory, targetDirectory);
            }
            catch (IOException)
            {
                CopyDirectory(legacyDirectory, targetDirectory);
            }
        }
        catch
        {
            // Datenübernahme darf den Start niemals verhindern – im Zweifel mit Standardwerten starten
        }
    }

    private static void CopyDirectory(string source, string target)
    {
        Directory.CreateDirectory(target);
        foreach (var file in Directory.GetFiles(source))
        {
            File.Copy(file, Path.Combine(target, Path.GetFileName(file)), overwrite: false);
        }

        foreach (var dir in Directory.GetDirectories(source))
        {
            CopyDirectory(dir, Path.Combine(target, Path.GetFileName(dir)));
        }
    }

    private static void RemoveLegacyAutostartEntry(RegistryKey runKey)
    {
        if (runKey.GetValue(LegacyAppName) is not null)
        {
            runKey.DeleteValue(LegacyAppName, throwOnMissingValue: false);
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
