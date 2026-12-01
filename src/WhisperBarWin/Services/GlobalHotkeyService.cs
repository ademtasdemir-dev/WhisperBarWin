using System.Diagnostics;
using System.Runtime.InteropServices;
using WhisperBarWin.Models;

namespace WhisperBarWin.Services;

public sealed record CapturedHotkeyEventArgs(HotkeyModifiers Modifiers, int VirtualKey);

public static class HotkeyFormatter
{
    public const int VkControl = 0x11;
    public const int VkLControl = 0xA2;
    public const int VkRControl = 0xA3;
    public const int VkShift = 0x10;
    public const int VkLShift = 0xA0;
    public const int VkRShift = 0xA1;
    public const int VkMenu = 0x12;
    public const int VkLMenu = 0xA4;
    public const int VkRMenu = 0xA5;
    public const int VkLWin = 0x5B;
    public const int VkRWin = 0x5C;
    public const int VkEscape = 0x1B;

    public static bool IsModifierVirtualKey(int vk) => vk is
        VkControl or VkLControl or VkRControl or
        VkShift or VkLShift or VkRShift or
        VkMenu or VkLMenu or VkRMenu or
        VkLWin or VkRWin;

    public static string Format(HotkeyModifiers modifiers, int virtualKey)
    {
        var parts = new List<string>(5);
        if (modifiers.HasFlag(HotkeyModifiers.Control)) parts.Add("Strg");
        if (modifiers.HasFlag(HotkeyModifiers.Alt)) parts.Add("Alt");
        if (modifiers.HasFlag(HotkeyModifiers.Shift)) parts.Add("Umschalt");
        if (modifiers.HasFlag(HotkeyModifiers.Win)) parts.Add("Win");

        parts.Add(FormatVirtualKey(virtualKey));
        return string.Join(" + ", parts);
    }

    public static string FormatVirtualKey(int vk)
    {
        return vk switch
        {
            0x20 => "Leertaste",
            0x09 => "Tab",
            0x0D => "Eingabe",
            0x08 => "Rücktaste",
            0x14 => "Feststelltaste",
            0x13 => "Pause",
            0x2D => "Einfg",
            0x2E => "Entf",
            0x24 => "Pos1",
            0x23 => "Ende",
            0x21 => "Bild ↑",
            0x22 => "Bild ↓",
            0xA5 => "Rechte Alt (AltGr)",
            0xA3 => "Rechte Strg",
            0xA1 => "Rechte Umschalt",
            >= 0x70 and <= 0x87 => $"F{vk - 0x6F}",
            >= 0x30 and <= 0x39 => ((char)vk).ToString(),
            >= 0x41 and <= 0x5A => ((char)vk).ToString(),
            0xBA => "Ü",
            0xBB => "+",
            0xBC => ",",
            0xBD => "-",
            0xBE => ".",
            0xBF => "#",
            0xC0 => "Ö",
            0xDB => "ß",
            0xDC => "^",
            0xDD => "´",
            0xDE => "Ä",
            0xE2 => "<",
            _ => $"Taste 0x{vk:X2}"
        };
    }
}

public sealed class GlobalHotkeyService : IDisposable
{
    private const int WhKeyboardLl = 13;
    private const int WmKeyDown = 0x0100;
    private const int WmKeyUp = 0x0101;
    private const int WmSysKeyDown = 0x0104;
    private const int WmSysKeyUp = 0x0105;

    private delegate IntPtr LowLevelKeyboardProc(int nCode, IntPtr wParam, IntPtr lParam);

    private readonly LowLevelKeyboardProc _hookCallback;
    private IntPtr _hookHandle = IntPtr.Zero;

    private HotkeyModifiers _configuredModifiers = HotkeyModifiers.Control | HotkeyModifiers.Shift;
    private int _configuredVirtualKey = 0x20;
    private RecordingMode _recordingMode = RecordingMode.PushToTalk;

    private volatile bool _isHotkeyHeld;
    private volatile bool _isRecordingActive;
    private volatile bool _isCapturingHotkey;
    private bool _disposed;

    public event EventHandler? HotkeyPressed;
    public event EventHandler? HotkeyReleased;
    public event EventHandler? CancelRequested;
    public event EventHandler<CapturedHotkeyEventArgs>? HotkeyCaptured;

    public GlobalHotkeyService()
    {
        _hookCallback = HookProc;
    }

    public void Start()
    {
        if (_hookHandle != IntPtr.Zero)
        {
            return;
        }

        using var process = Process.GetCurrentProcess();
        using var module = process.MainModule;
        var moduleHandle = module is not null ? GetModuleHandle(module.ModuleName) : IntPtr.Zero;

        _hookHandle = SetWindowsHookEx(WhKeyboardLl, _hookCallback, moduleHandle, 0);
        if (_hookHandle == IntPtr.Zero)
        {
            throw new InvalidOperationException($"Globaler Tastatur-Hook konnte nicht registriert werden (Win32-Fehler {Marshal.GetLastWin32Error()}).");
        }
    }

    public void UpdateConfiguration(HotkeyModifiers modifiers, int virtualKey, RecordingMode mode)
    {
        _configuredModifiers = modifiers;
        _configuredVirtualKey = virtualKey;
        _recordingMode = mode;
        _isHotkeyHeld = false;
    }

    public void SetRecordingActive(bool active)
    {
        _isRecordingActive = active;
    }

    public void BeginHotkeyCapture()
    {
        _isCapturingHotkey = true;
    }

    public void EndHotkeyCapture()
    {
        _isCapturingHotkey = false;
    }

    private IntPtr HookProc(int nCode, IntPtr wParam, IntPtr lParam)
    {
        if (nCode >= 0)
        {
            var msg = wParam.ToInt32();
            var isKeyDown = msg == WmKeyDown || msg == WmSysKeyDown;
            var isKeyUp = msg == WmKeyUp || msg == WmSysKeyUp;

            if (isKeyDown || isKeyUp)
            {
                var hookStruct = Marshal.PtrToStructure<KbdLlHookStruct>(lParam);

                // Ignoriere eigene synthetische Tasteneingaben (z. B. SendInput Strg+V!)
                const uint LlkhfInjected = 0x10;
                if ((hookStruct.Flags & LlkhfInjected) != 0)
                {
                    return CallNextHookEx(_hookHandle, nCode, wParam, lParam);
                }

                var vk = (int)hookStruct.VkCode;

                // Interaktiver Hotkey-Aufnahmemodus in den Einstellungen
                if (_isCapturingHotkey)
                {
                    if (isKeyDown)
                    {
                        if (vk == HotkeyFormatter.VkEscape)
                        {
                            _isCapturingHotkey = false;
                            return (IntPtr)1;
                        }

                        // Erlaube entweder reguläre Taste (+ optionale Modifier) ODER reine Rechte Alt/Strg Taste
                        if (!HotkeyFormatter.IsModifierVirtualKey(vk))
                        {
                            var mods = ReadCurrentModifiers();
                            _isCapturingHotkey = false;
                            var captured = new CapturedHotkeyEventArgs(mods, vk);
                            ThreadPool.QueueUserWorkItem(_ => HotkeyCaptured?.Invoke(this, captured));
                            return (IntPtr)1;
                        }
                    }

                    return CallNextHookEx(_hookHandle, nCode, wParam, lParam);
                }

                // ESC bricht laufende Aufnahme jederzeit sauber ab
                if (isKeyDown && vk == HotkeyFormatter.VkEscape && _isRecordingActive)
                {
                    _isHotkeyHeld = false;
                    ThreadPool.QueueUserWorkItem(_ => CancelRequested?.Invoke(this, EventArgs.Empty));
                    return (IntPtr)1;
                }

                // Prüfung auf konfigurierte globale Tastenkombination
                if (vk == _configuredVirtualKey)
                {
                    if (isKeyDown)
                    {
                        var currentMods = ReadCurrentModifiers();
                        if (ModifiersMatch(_configuredModifiers, currentMods, _configuredVirtualKey))
                        {
                            if (!_isHotkeyHeld)
                            {
                                _isHotkeyHeld = true;
                                ThreadPool.QueueUserWorkItem(_ => HotkeyPressed?.Invoke(this, EventArgs.Empty));
                            }

                            // Konsumiere die Auslösetaste, damit z. B. kein Leerzeichen im Editor landet
                            return (IntPtr)1;
                        }
                    }
                    else if (isKeyUp && _isHotkeyHeld)
                    {
                        _isHotkeyHeld = false;
                        if (_recordingMode == RecordingMode.PushToTalk)
                        {
                            ThreadPool.QueueUserWorkItem(_ => HotkeyReleased?.Invoke(this, EventArgs.Empty));
                        }

                        return (IntPtr)1;
                    }
                }
                else if (isKeyUp && _isHotkeyHeld && _recordingMode == RecordingMode.PushToTalk)
                {
                    // Falls der Nutzer bei Push-to-Talk zuerst den Modifier (z. B. Strg) loslässt
                    if (HotkeyFormatter.IsModifierVirtualKey(vk) && _configuredModifiers != HotkeyModifiers.None)
                    {
                        var remainingMods = ReadCurrentModifiersExcluding(vk);
                        if (!ModifiersMatch(_configuredModifiers, remainingMods, _configuredVirtualKey))
                        {
                            _isHotkeyHeld = false;
                            ThreadPool.QueueUserWorkItem(_ => HotkeyReleased?.Invoke(this, EventArgs.Empty));
                        }
                    }
                }
            }
        }

        return CallNextHookEx(_hookHandle, nCode, wParam, lParam);
    }

    public static bool ModifiersMatch(HotkeyModifiers required, HotkeyModifiers actual, int mainVirtualKey)
    {
        // Wenn Haupttaste selbst ein einzelner Modifier ist (z. B. Rechte Alt), Modifier nicht doppelt fordern
        if (HotkeyFormatter.IsModifierVirtualKey(mainVirtualKey) && required == HotkeyModifiers.None)
        {
            return true;
        }

        return required == actual;
    }

    private static HotkeyModifiers ReadCurrentModifiers()
    {
        var mods = HotkeyModifiers.None;
        if (IsKeyDown(HotkeyFormatter.VkControl)) mods |= HotkeyModifiers.Control;
        if (IsKeyDown(HotkeyFormatter.VkMenu)) mods |= HotkeyModifiers.Alt;
        if (IsKeyDown(HotkeyFormatter.VkShift)) mods |= HotkeyModifiers.Shift;
        if (IsKeyDown(HotkeyFormatter.VkLWin) || IsKeyDown(HotkeyFormatter.VkRWin)) mods |= HotkeyModifiers.Win;
        return mods;
    }

    private static HotkeyModifiers ReadCurrentModifiersExcluding(int releasedVk)
    {
        var mods = ReadCurrentModifiers();
        if (releasedVk is HotkeyFormatter.VkControl or HotkeyFormatter.VkLControl or HotkeyFormatter.VkRControl)
            mods &= ~HotkeyModifiers.Control;
        if (releasedVk is HotkeyFormatter.VkMenu or HotkeyFormatter.VkLMenu or HotkeyFormatter.VkRMenu)
            mods &= ~HotkeyModifiers.Alt;
        if (releasedVk is HotkeyFormatter.VkShift or HotkeyFormatter.VkLShift or HotkeyFormatter.VkRShift)
            mods &= ~HotkeyModifiers.Shift;
        if (releasedVk is HotkeyFormatter.VkLWin or HotkeyFormatter.VkRWin)
            mods &= ~HotkeyModifiers.Win;
        return mods;
    }

    private static bool IsKeyDown(int vk) => (GetAsyncKeyState(vk) & 0x8000) != 0;

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        if (_hookHandle != IntPtr.Zero)
        {
            UnhookWindowsHookEx(_hookHandle);
            _hookHandle = IntPtr.Zero;
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct KbdLlHookStruct
    {
        public uint VkCode;
        public uint ScanCode;
        public uint Flags;
        public uint Time;
        public IntPtr ExtraInfo;
    }

    [DllImport("user32.dll", SetLastError = true)]
    private static extern IntPtr SetWindowsHookEx(int idHook, LowLevelKeyboardProc lpfn, IntPtr hMod, uint dwThreadId);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool UnhookWindowsHookEx(IntPtr hhk);

    [DllImport("user32.dll")]
    private static extern IntPtr CallNextHookEx(IntPtr hhk, int nCode, IntPtr wParam, IntPtr lParam);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr GetModuleHandle(string? lpModuleName);

    [DllImport("user32.dll")]
    private static extern short GetAsyncKeyState(int vKey);
}
