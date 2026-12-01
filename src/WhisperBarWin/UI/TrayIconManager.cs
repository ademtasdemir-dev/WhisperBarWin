using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using WhisperBarWin.Models;
using WhisperBarWin.Services;

namespace WhisperBarWin.UI;

public sealed class TrayIconManager : IDisposable
{
    private readonly NotifyIcon _notifyIcon;
    private readonly ToolStripMenuItem _toggleRecordItem;
    private readonly ToolStripMenuItem _modePushToTalkItem;
    private readonly ToolStripMenuItem _modeToggleItem;
    private readonly ToolStripMenuItem _copyLastItem;
    private readonly ToolStripMenuItem _statusItem;

    private readonly Icon _idleIcon;
    private readonly Icon _recordingIcon;
    private readonly Icon _transcribingIcon;
    private string? _lastTranscript;
    private bool _disposed;

    public event EventHandler? OpenSettingsRequested;
    public event EventHandler? ToggleRecordingRequested;
    public event EventHandler<RecordingMode>? RecordingModeChangeRequested;
    public event EventHandler? ExitRequested;

    public TrayIconManager()
    {
        _idleIcon = CreateStatusIcon(Color.FromArgb(20, 184, 166), Color.White);
        _recordingIcon = CreateStatusIcon(Color.FromArgb(239, 68, 68), Color.White);
        _transcribingIcon = CreateStatusIcon(Color.FromArgb(245, 158, 11), Color.White);

        _statusItem = new ToolStripMenuItem("Status: Bereit (Offline)") { Enabled = false };
        _toggleRecordItem = new ToolStripMenuItem("Aufnahme starten");
        _toggleRecordItem.Click += (_, _) => ToggleRecordingRequested?.Invoke(this, EventArgs.Empty);

        var openSettingsItem = new ToolStripMenuItem("Einstellungen öffnen");
        openSettingsItem.Font = new Font(openSettingsItem.Font, FontStyle.Bold);
        openSettingsItem.Click += (_, _) => OpenSettingsRequested?.Invoke(this, EventArgs.Empty);

        _copyLastItem = new ToolStripMenuItem("Letztes Diktat kopieren") { Enabled = false };
        _copyLastItem.Click += (_, _) => CopyLastTranscript();

        _modePushToTalkItem = new ToolStripMenuItem("Modus: Push-to-Talk (gedrückt halten)");
        _modePushToTalkItem.Click += (_, _) => RecordingModeChangeRequested?.Invoke(this, RecordingMode.PushToTalk);

        _modeToggleItem = new ToolStripMenuItem("Modus: Start / Stopp (umschalten)");
        _modeToggleItem.Click += (_, _) => RecordingModeChangeRequested?.Invoke(this, RecordingMode.Toggle);

        var exitItem = new ToolStripMenuItem("Beenden");
        exitItem.Click += (_, _) => ExitRequested?.Invoke(this, EventArgs.Empty);

        var menu = new ContextMenuStrip();
        menu.Items.Add(_statusItem);
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(_toggleRecordItem);
        menu.Items.Add(_copyLastItem);
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(_modePushToTalkItem);
        menu.Items.Add(_modeToggleItem);
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(openSettingsItem);
        menu.Items.Add(exitItem);

        _notifyIcon = new NotifyIcon
        {
            Icon = _idleIcon,
            Text = "WhisperBarWin – Lokales Offline-Diktat",
            Visible = true,
            ContextMenuStrip = menu
        };

        _notifyIcon.DoubleClick += (_, _) => OpenSettingsRequested?.Invoke(this, EventArgs.Empty);
    }

    public void UpdateSettings(AppSettings settings)
    {
        var hotkeyText = HotkeyFormatter.Format(settings.HotkeyModifiers, settings.HotkeyVirtualKey);
        _modePushToTalkItem.Checked = settings.RecordingMode == RecordingMode.PushToTalk;
        _modeToggleItem.Checked = settings.RecordingMode == RecordingMode.Toggle;

        var tip = $"WhisperBarWin ({hotkeyText})";
        _notifyIcon.Text = tip.Length > 63 ? tip[..63] : tip;
    }

    public void UpdateState(DictationState state, string statusText)
    {
        _statusItem.Text = $"Status: {statusText}";
        _toggleRecordItem.Text = state == DictationState.Recording ? "Aufnahme beenden" : "Aufnahme starten";
        _toggleRecordItem.Enabled = state != DictationState.Transcribing;

        _notifyIcon.Icon = state switch
        {
            DictationState.Recording => _recordingIcon,
            DictationState.Transcribing => _transcribingIcon,
            _ => _idleIcon
        };
    }

    public void SetLastTranscript(string text)
    {
        _lastTranscript = text;
        _copyLastItem.Enabled = !string.IsNullOrWhiteSpace(text);
    }

    public void ShowBalloon(string title, string message, ToolTipIcon icon = ToolTipIcon.Info)
    {
        try
        {
            _notifyIcon.ShowBalloonTip(3000, title, message, icon);
        }
        catch
        {
            // Ignorieren
        }
    }

    private void CopyLastTranscript()
    {
        if (string.IsNullOrWhiteSpace(_lastTranscript))
        {
            return;
        }

        try
        {
            System.Windows.Clipboard.SetText(_lastTranscript);
        }
        catch
        {
            // Ignorieren
        }
    }

    private static Icon CreateStatusIcon(Color backgroundColor, Color glyphColor)
    {
        using var bmp = new Bitmap(32, 32);
        using (var g = Graphics.FromImage(bmp))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Color.Transparent);

            using var bgBrush = new SolidBrush(backgroundColor);
            g.FillEllipse(bgBrush, 1, 1, 30, 30);

            using var fgBrush = new SolidBrush(glyphColor);
            using var fgPen = new Pen(glyphColor, 2.4f) { StartCap = LineCap.Round, EndCap = LineCap.Round };

            // Mikrofon-Kapsel
            g.FillRectangle(fgBrush, 12, 7, 8, 11);
            g.FillEllipse(fgBrush, 12, 5, 8, 6);
            g.FillEllipse(fgBrush, 12, 15, 8, 6);

            // U-Bügel & Fuß
            g.DrawArc(fgPen, 9, 10, 14, 13, 15, 150);
            g.DrawLine(fgPen, 16, 23, 16, 26);
            g.DrawLine(fgPen, 12, 26, 20, 26);
        }

        var hIcon = bmp.GetHicon();
        using var tempIcon = Icon.FromHandle(hIcon);
        var cloned = (Icon)tempIcon.Clone();
        DestroyIcon(hIcon);
        return cloned;
    }

    [System.Runtime.InteropServices.DllImport("user32.dll", SetLastError = true)]
    private static extern bool DestroyIcon(IntPtr hIcon);

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _notifyIcon.Visible = false;
        _notifyIcon.Dispose();
        _idleIcon.Dispose();
        _recordingIcon.Dispose();
        _transcribingIcon.Dispose();
    }
}
