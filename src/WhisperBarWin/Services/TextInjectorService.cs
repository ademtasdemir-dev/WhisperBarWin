using System.Collections.Specialized;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Media.Imaging;
using WhisperBarWin.Models;

namespace WhisperBarWin.Services;

public sealed class TextInjectorService
{
    private sealed class ClipboardSnapshot
    {
        public bool HasContent { get; set; }
        public string? Text { get; set; }
        public string? Html { get; set; }
        public string? Rtf { get; set; }
        public StringCollection? FileDropList { get; set; }
        public BitmapSource? Image { get; set; }
    }

    public IntPtr CaptureForegroundWindow() => GetForegroundWindow();

    public async Task InjectTextAsync(
        string text,
        AppSettings settings,
        IntPtr? restoreTargetWindow = null)
    {
        if (string.IsNullOrEmpty(text))
        {
            return;
        }

        // Falls zuvor das Vorschaufenster aktiv war, Fokus exakt an Ziel-App zurückgeben
        if (restoreTargetWindow.HasValue && restoreTargetWindow.Value != IntPtr.Zero)
        {
            TryRestoreForegroundWindow(restoreTargetWindow.Value);
            await Task.Delay(70);
        }

        // Kurz warten, bis der Nutzer physische Hotkey-Tasten (Strg/Alt/Umschalt) losgelassen hat
        await WaitForModifiersReleaseAsync(maxWaitMs: 320);

        if (settings.InjectionMethod == TextInjectionMethod.DirectUnicodeTyping)
        {
            SendUnicodeText(text);
            return;
        }

        await InjectViaClipboardAsync(
            text,
            settings.RestoreClipboard,
            settings.ClipboardRestoreDelayMs);
    }

    private static async Task InjectViaClipboardAsync(
        string text,
        bool restoreClipboard,
        int restoreDelayMs)
    {
        ClipboardSnapshot? snapshot = null;

        if (restoreClipboard)
        {
            snapshot = await RunOnUiStaAsync(CaptureClipboardSnapshot);
        }

        var clipboardSet = await RunOnUiStaAsync(() => SetClipboardTextExcludedFromHistory(text));
        if (!clipboardSet)
        {
            // Zuverlässiger Fallback auf direkte Unicode-Tastatureingabe, falls Zwischenablage dauerhaft gesperrt ist
            SendUnicodeText(text);
            return;
        }

        await Task.Delay(35);
        SendCtrlV();

        if (restoreClipboard && snapshot is not null)
        {
            await Task.Delay(Math.Clamp(restoreDelayMs, 80, 1500));
            await RunOnUiStaAsync(() => RestoreClipboardSnapshot(snapshot));
        }
    }

    private static async Task<T> RunOnUiStaAsync<T>(Func<T> action)
    {
        var dispatcher = System.Windows.Application.Current?.Dispatcher;
        if (dispatcher is not null)
        {
            return await dispatcher.InvokeAsync(action);
        }

        var tcs = new TaskCompletionSource<T>();
        var thread = new Thread(() =>
        {
            try
            {
                tcs.SetResult(action());
            }
            catch (Exception ex)
            {
                tcs.SetException(ex);
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.IsBackground = true;
        thread.Start();
        return await tcs.Task;
    }

    private static Task RunOnUiStaAsync(Action action) =>
        RunOnUiStaAsync(() =>
        {
            action();
            return true;
        });

    private static ClipboardSnapshot CaptureClipboardSnapshot()
    {
        var snapshot = new ClipboardSnapshot();

        for (var attempt = 0; attempt < 6; attempt++)
        {
            try
            {
                if (System.Windows.Clipboard.ContainsText(System.Windows.TextDataFormat.UnicodeText))
                {
                    snapshot.Text = System.Windows.Clipboard.GetText(System.Windows.TextDataFormat.UnicodeText);
                    snapshot.HasContent = true;
                }

                if (System.Windows.Clipboard.ContainsText(System.Windows.TextDataFormat.Html))
                {
                    snapshot.Html = System.Windows.Clipboard.GetText(System.Windows.TextDataFormat.Html);
                    snapshot.HasContent = true;
                }

                if (System.Windows.Clipboard.ContainsText(System.Windows.TextDataFormat.Rtf))
                {
                    snapshot.Rtf = System.Windows.Clipboard.GetText(System.Windows.TextDataFormat.Rtf);
                    snapshot.HasContent = true;
                }

                if (System.Windows.Clipboard.ContainsFileDropList())
                {
                    snapshot.FileDropList = System.Windows.Clipboard.GetFileDropList();
                    snapshot.HasContent = true;
                }
                else if (System.Windows.Clipboard.ContainsImage())
                {
                    var img = System.Windows.Clipboard.GetImage();
                    if (img is not null)
                    {
                        var frozen = img.Clone();
                        frozen.Freeze();
                        snapshot.Image = frozen;
                        snapshot.HasContent = true;
                    }
                }

                return snapshot;
            }
            catch (COMException)
            {
                Thread.Sleep(25);
            }
            catch
            {
                return snapshot;
            }
        }

        return snapshot;
    }

    private static bool SetClipboardTextExcludedFromHistory(string text)
    {
        for (var attempt = 0; attempt < 8; attempt++)
        {
            try
            {
                var dataObj = new System.Windows.DataObject();
                dataObj.SetData(System.Windows.DataFormats.UnicodeText, text);
                dataObj.SetData(System.Windows.DataFormats.Text, text);

                // Verhindert, dass Windows 11 Zwischenablageverlauf (Win+V) und Cloud-Sync mit jedem Diktat gefüllt werden
                var zeroDword = new MemoryStream(BitConverter.GetBytes(0));
                dataObj.SetData("CanIncludeInClipboardHistory", zeroDword);
                dataObj.SetData("CanUploadToCloudClipboard", new MemoryStream(BitConverter.GetBytes(0)));
                dataObj.SetData("ExcludeClipboardContentFromMonitorProcessing", new MemoryStream(BitConverter.GetBytes(1)));

                System.Windows.Clipboard.SetDataObject(dataObj, copy: true);
                return true;
            }
            catch (COMException)
            {
                Thread.Sleep(25);
            }
            catch
            {
                return false;
            }
        }

        return false;
    }

    private static void RestoreClipboardSnapshot(ClipboardSnapshot snapshot)
    {
        for (var attempt = 0; attempt < 6; attempt++)
        {
            try
            {
                if (!snapshot.HasContent)
                {
                    System.Windows.Clipboard.Clear();
                    return;
                }

                var dataObj = new System.Windows.DataObject();
                var added = false;

                if (snapshot.Text is not null)
                {
                    dataObj.SetData(System.Windows.DataFormats.UnicodeText, snapshot.Text);
                    dataObj.SetData(System.Windows.DataFormats.Text, snapshot.Text);
                    added = true;
                }

                if (snapshot.Html is not null)
                {
                    dataObj.SetData(System.Windows.DataFormats.Html, snapshot.Html);
                    added = true;
                }

                if (snapshot.Rtf is not null)
                {
                    dataObj.SetData(System.Windows.DataFormats.Rtf, snapshot.Rtf);
                    added = true;
                }

                if (snapshot.FileDropList is { Count: > 0 })
                {
                    dataObj.SetFileDropList(snapshot.FileDropList);
                    added = true;
                }

                if (snapshot.Image is not null)
                {
                    dataObj.SetImage(snapshot.Image);
                    added = true;
                }

                if (added)
                {
                    System.Windows.Clipboard.SetDataObject(dataObj, copy: true);
                }

                return;
            }
            catch (COMException)
            {
                Thread.Sleep(25);
            }
            catch
            {
                return;
            }
        }
    }

    private static async Task WaitForModifiersReleaseAsync(int maxWaitMs)
    {
        var waited = 0;
        while (waited < maxWaitMs && AnyModifierPressed())
        {
            await Task.Delay(20);
            waited += 20;
        }

        // Sicherheitshalber hängende Modifier vor Strg+V logisch freigeben
        ReleaseStuckModifiers();
    }

    private static bool AnyModifierPressed() =>
        IsKeyDown(0x11) || IsKeyDown(0x12) || IsKeyDown(0x10) || IsKeyDown(0x5B) || IsKeyDown(0x5C);

    private static bool IsKeyDown(int vk) => (GetAsyncKeyState(vk) & 0x8000) != 0;

    private static void ReleaseStuckModifiers()
    {
        var toRelease = new List<ushort>(6);
        if (IsKeyDown(0xA4)) toRelease.Add(0xA4); // LAlt
        if (IsKeyDown(0xA5)) toRelease.Add(0xA5); // RAlt
        if (IsKeyDown(0xA0)) toRelease.Add(0xA0); // LShift
        if (IsKeyDown(0xA1)) toRelease.Add(0xA1); // RShift
        if (IsKeyDown(0x5B)) toRelease.Add(0x5B); // LWin
        if (IsKeyDown(0x5C)) toRelease.Add(0x5C); // RWin

        if (toRelease.Count == 0)
        {
            return;
        }

        var inputs = new INPUT[toRelease.Count];
        for (var i = 0; i < toRelease.Count; i++)
        {
            inputs[i] = CreateVirtualKeyInput(toRelease[i], keyUp: true);
        }

        SendInput((uint)inputs.Length, inputs, Marshal.SizeOf<INPUT>());
    }

    private static void SendCtrlV()
    {
        const ushort vkControl = 0x11;
        const ushort vkV = 0x56;

        var inputs = new INPUT[]
        {
            CreateVirtualKeyInput(vkControl, keyUp: false),
            CreateVirtualKeyInput(vkV, keyUp: false),
            CreateVirtualKeyInput(vkV, keyUp: true),
            CreateVirtualKeyInput(vkControl, keyUp: true)
        };

        SendInput((uint)inputs.Length, inputs, Marshal.SizeOf<INPUT>());
    }

    public static void SendUnicodeText(string text)
    {
        if (string.IsNullOrEmpty(text))
        {
            return;
        }

        var inputs = new List<INPUT>(text.Length * 2);
        foreach (var ch in text)
        {
            if (ch == '\r')
            {
                continue;
            }

            if (ch == '\n')
            {
                inputs.Add(CreateVirtualKeyInput(0x0D, keyUp: false));
                inputs.Add(CreateVirtualKeyInput(0x0D, keyUp: true));
                continue;
            }

            inputs.Add(new INPUT
            {
                type = InputKeyboard,
                U = new InputUnion
                {
                    ki = new KEYBDINPUT
                    {
                        wVk = 0,
                        wScan = ch,
                        dwFlags = KeyEventfUnicode,
                        time = 0,
                        dwExtraInfo = IntPtr.Zero
                    }
                }
            });
            inputs.Add(new INPUT
            {
                type = InputKeyboard,
                U = new InputUnion
                {
                    ki = new KEYBDINPUT
                    {
                        wVk = 0,
                        wScan = ch,
                        dwFlags = KeyEventfUnicode | KeyEventfKeyUp,
                        time = 0,
                        dwExtraInfo = IntPtr.Zero
                    }
                }
            });
        }

        if (inputs.Count > 0)
        {
            SendInput((uint)inputs.Count, inputs.ToArray(), Marshal.SizeOf<INPUT>());
        }
    }

    private static INPUT CreateVirtualKeyInput(ushort vk, bool keyUp)
    {
        var scan = (ushort)MapVirtualKey(vk, 0);
        return new INPUT
        {
            type = InputKeyboard,
            U = new InputUnion
            {
                ki = new KEYBDINPUT
                {
                    wVk = vk,
                    wScan = scan,
                    dwFlags = keyUp ? KeyEventfKeyUp : 0,
                    time = 0,
                    dwExtraInfo = IntPtr.Zero
                }
            }
        };
    }

    private static void TryRestoreForegroundWindow(IntPtr hwnd)
    {
        if (hwnd == IntPtr.Zero || !IsWindow(hwnd))
        {
            return;
        }

        var fgThread = GetWindowThreadProcessId(GetForegroundWindow(), out _);
        var currentThread = GetCurrentThreadId();
        var attached = false;
        try
        {
            if (fgThread != currentThread)
            {
                attached = AttachThreadInput(currentThread, fgThread, true);
            }

            SetForegroundWindow(hwnd);
        }
        finally
        {
            if (attached)
            {
                AttachThreadInput(currentThread, fgThread, false);
            }
        }
    }

    private const uint InputKeyboard = 1;
    private const uint KeyEventfKeyUp = 0x0002;
    private const uint KeyEventfUnicode = 0x0004;

    [StructLayout(LayoutKind.Sequential)]
    private struct INPUT
    {
        public uint type;
        public InputUnion U;
    }

    [StructLayout(LayoutKind.Explicit)]
    private struct InputUnion
    {
        [FieldOffset(0)] public MOUSEINPUT mi;
        [FieldOffset(0)] public KEYBDINPUT ki;
        [FieldOffset(0)] public HARDWAREINPUT hi;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MOUSEINPUT
    {
        public int dx;
        public int dy;
        public uint mouseData;
        public uint dwFlags;
        public uint time;
        public IntPtr dwExtraInfo;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct KEYBDINPUT
    {
        public ushort wVk;
        public ushort wScan;
        public uint dwFlags;
        public uint time;
        public IntPtr dwExtraInfo;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct HARDWAREINPUT
    {
        public uint uMsg;
        public ushort wParamL;
        public ushort wParamH;
    }

    [DllImport("user32.dll", SetLastError = true)]
    private static extern uint SendInput(uint nInputs, INPUT[] pInputs, int cbSize);

    [DllImport("user32.dll")]
    private static extern uint MapVirtualKey(uint uCode, uint uMapType);

    [DllImport("user32.dll")]
    private static extern short GetAsyncKeyState(int vKey);

    [DllImport("user32.dll")]
    private static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetForegroundWindow(IntPtr hWnd);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool IsWindow(IntPtr hWnd);

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint lpdwProcessId);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool AttachThreadInput(uint idAttach, uint idAttachTo, bool fAttach);

    [DllImport("kernel32.dll")]
    private static extern uint GetCurrentThreadId();
}
