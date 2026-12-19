using System.Text.Json.Serialization;

namespace Sohbet.Models;

public enum RecordingMode
{
    PushToTalk = 0,
    Toggle = 1
}

public enum TextInjectionMethod
{
    ClipboardPaste = 0,
    DirectUnicodeTyping = 1
}

[Flags]
public enum HotkeyModifiers
{
    None = 0,
    Alt = 1,
    Control = 2,
    Shift = 4,
    Win = 8
}

public sealed class AppSettings
{
    // Hotkey (Standard: Strg + Umschalt + Leertaste — kollisionsfrei mit Office, VS Code & Windows)
    public HotkeyModifiers HotkeyModifiers { get; set; } = HotkeyModifiers.Control | HotkeyModifiers.Shift;
    public int HotkeyVirtualKey { get; set; } = 0x20; // VK_SPACE
    public RecordingMode RecordingMode { get; set; } = RecordingMode.PushToTalk;

    // Mikrofon & Aufnahme
    public int SelectedMicrophoneIndex { get; set; } = -1; // -1 = Windows-Standardmikrofon
    public string SelectedMicrophoneName { get; set; } = string.Empty;
    public float SilenceRmsThreshold { get; set; } = 0.006f;
    public int MinRecordingDurationMs { get; set; } = 250;
    public bool PlayFeedbackSounds { get; set; } = true;

    // Sprache & Modell
    public string SelectedModelId { get; set; } = "large-v3-turbo-q5_0";
    /// <summary>
    /// "auto" für automatische Erkennung (DE/TR/EN/etc.), oder fester ISO-Code wie "de", "tr", "en".
    /// Es erfolgt niemals eine ungefragte Übersetzung.
    /// </summary>
    public string LanguageMode { get; set; } = "auto";
    public string InitialPrompt { get; set; } = string.Empty;

    // Performance & Hardware (RTX 4080 Vulkan + CPU Fallback)
    public bool UseGpuAcceleration { get; set; } = true;
    public int CpuThreads { get; set; } = 0; // 0 = automatisch optimal
    public bool KeepModelInMemory { get; set; } = true;
    /// <summary>
    /// Entlädt das Modell nach X Minuten Inaktivität aus VRAM/RAM (0 = deaktiviert).
    /// Ideal beim Gaming, damit 0 MB VRAM im Hintergrund belegt werden.
    /// </summary>
    public int AutoUnloadMinutes { get; set; } = 5;

    // Text-Einfügung
    public TextInjectionMethod InjectionMethod { get; set; } = TextInjectionMethod.ClipboardPaste;
    public bool RestoreClipboard { get; set; } = true;
    public int ClipboardRestoreDelayMs { get; set; } = 220;
    public bool ShowPreviewBeforeInsert { get; set; } = false;
    public bool AppendTrailingSpace { get; set; } = false;

    // Oberfläche & System
    public bool ShowRecordingOverlay { get; set; } = true;
    public string OverlayPosition { get; set; } = "BottomCenter"; // BottomCenter | TopCenter
    public bool StartWithWindows { get; set; } = false;
    public bool StartMinimizedToTray { get; set; } = true;

    public AppSettings Clone() => new()
    {
        HotkeyModifiers = HotkeyModifiers,
        HotkeyVirtualKey = HotkeyVirtualKey,
        RecordingMode = RecordingMode,
        SelectedMicrophoneIndex = SelectedMicrophoneIndex,
        SelectedMicrophoneName = SelectedMicrophoneName,
        SilenceRmsThreshold = SilenceRmsThreshold,
        MinRecordingDurationMs = MinRecordingDurationMs,
        PlayFeedbackSounds = PlayFeedbackSounds,
        SelectedModelId = SelectedModelId,
        LanguageMode = LanguageMode,
        InitialPrompt = InitialPrompt,
        UseGpuAcceleration = UseGpuAcceleration,
        CpuThreads = CpuThreads,
        KeepModelInMemory = KeepModelInMemory,
        AutoUnloadMinutes = AutoUnloadMinutes,
        InjectionMethod = InjectionMethod,
        RestoreClipboard = RestoreClipboard,
        ClipboardRestoreDelayMs = ClipboardRestoreDelayMs,
        ShowPreviewBeforeInsert = ShowPreviewBeforeInsert,
        AppendTrailingSpace = AppendTrailingSpace,
        ShowRecordingOverlay = ShowRecordingOverlay,
        OverlayPosition = OverlayPosition,
        StartWithWindows = StartWithWindows,
        StartMinimizedToTray = StartMinimizedToTray
    };
}
