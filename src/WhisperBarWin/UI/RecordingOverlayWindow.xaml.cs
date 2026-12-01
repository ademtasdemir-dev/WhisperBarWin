using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using WhisperBarWin.Services;

namespace WhisperBarWin.UI;

public partial class RecordingOverlayWindow : Window
{
    private const int GwlExStyle = -20;
    private const int WsExNoActivate = 0x08000000;
    private const int WsExToolWindow = 0x00000080;
    private const int WsExTransparent = 0x00000020;

    private readonly Border[] _bars;
    private readonly float[] _barHistory = new float[8];
    private readonly DispatcherTimer _durationTimer;
    private readonly DispatcherTimer _autoHideTimer;
    private DateTime _recordStartUtc;
    private string _position = "BottomCenter";

    public RecordingOverlayWindow()
    {
        InitializeComponent();

        _bars = [Bar0, Bar1, Bar2, Bar3, Bar4, Bar5, Bar6, Bar7];

        _durationTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(100) };
        _durationTimer.Tick += (_, _) =>
        {
            var elapsed = DateTime.UtcNow - _recordStartUtc;
            TimerText.Text = $"{(int)elapsed.TotalMinutes:00}:{elapsed.Seconds:00}";
        };

        _autoHideTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(1500) };
        _autoHideTimer.Tick += (_, _) =>
        {
            _autoHideTimer.Stop();
            Hide();
        };
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);

        // KRITISCH: Fenster darf niemals den Eingabefokus von Word, Outlook, Discord etc. stehlen!
        var hwnd = new WindowInteropHelper(this).Handle;
        var exStyle = GetWindowLong(hwnd, GwlExStyle);
        SetWindowLong(hwnd, GwlExStyle, exStyle | WsExNoActivate | WsExToolWindow | WsExTransparent);
    }

    public void SetPositionMode(string position)
    {
        _position = string.IsNullOrWhiteSpace(position) ? "BottomCenter" : position;
    }

    public void UpdateStatus(DictationState state, string message, string? detail, bool overlayEnabled)
    {
        if (!overlayEnabled && state != DictationState.Error)
        {
            Hide();
            return;
        }

        _autoHideTimer.Stop();

        switch (state)
        {
            case DictationState.Recording:
                _recordStartUtc = DateTime.UtcNow;
                TimerText.Text = "00:00";
                TimerText.Visibility = Visibility.Visible;
                WaveformPanel.Visibility = Visibility.Visible;
                StatusDot.Fill = new SolidColorBrush(System.Windows.Media.Color.FromRgb(239, 68, 68));
                PillBorder.BorderBrush = new SolidColorBrush(System.Windows.Media.Color.FromArgb(140, 239, 68, 68));
                TitleText.Text = message;
                SubtitleText.Text = detail ?? "ESC zum Abbrechen";
                _durationTimer.Start();
                ShowPositioned();
                break;

            case DictationState.Transcribing:
                _durationTimer.Stop();
                WaveformPanel.Visibility = Visibility.Collapsed;
                TimerText.Visibility = Visibility.Collapsed;
                StatusDot.Fill = new SolidColorBrush(System.Windows.Media.Color.FromRgb(245, 158, 11));
                PillBorder.BorderBrush = new SolidColorBrush(System.Windows.Media.Color.FromArgb(140, 245, 158, 11));
                TitleText.Text = message;
                SubtitleText.Text = detail ?? "Lokale Spracherkennung läuft…";
                ShowPositioned();
                break;

            case DictationState.Previewing:
                _durationTimer.Stop();
                Hide();
                break;

            case DictationState.Error:
                _durationTimer.Stop();
                WaveformPanel.Visibility = Visibility.Collapsed;
                TimerText.Visibility = Visibility.Collapsed;
                StatusDot.Fill = new SolidColorBrush(System.Windows.Media.Color.FromRgb(239, 68, 68));
                PillBorder.BorderBrush = new SolidColorBrush(System.Windows.Media.Color.FromArgb(180, 239, 68, 68));
                TitleText.Text = message;
                SubtitleText.Text = detail ?? string.Empty;
                ShowPositioned();
                _autoHideTimer.Interval = TimeSpan.FromMilliseconds(3200);
                _autoHideTimer.Start();
                break;

            case DictationState.Idle:
                _durationTimer.Stop();
                if (detail is "success" or "cancel" or "silence" or "ignored" or "empty")
                {
                    WaveformPanel.Visibility = Visibility.Collapsed;
                    TimerText.Visibility = Visibility.Collapsed;
                    var isSuccess = detail == "success";
                    StatusDot.Fill = isSuccess
                        ? new SolidColorBrush(System.Windows.Media.Color.FromRgb(34, 197, 94))
                        : new SolidColorBrush(System.Windows.Media.Color.FromRgb(148, 163, 184));
                    PillBorder.BorderBrush = isSuccess
                        ? new SolidColorBrush(System.Windows.Media.Color.FromArgb(140, 34, 197, 94))
                        : new SolidColorBrush(System.Windows.Media.Color.FromArgb(100, 148, 163, 184));
                    TitleText.Text = message;
                    SubtitleText.Text = isSuccess ? "Lokal offline transkribiert" : "Bereit";
                    ShowPositioned();
                    _autoHideTimer.Interval = TimeSpan.FromMilliseconds(isSuccess ? 1400 : 1200);
                    _autoHideTimer.Start();
                }
                else
                {
                    Hide();
                }

                break;
        }
    }

    public void UpdateAudioLevel(float rmsLevel)
    {
        if (!IsVisible)
        {
            return;
        }

        // Schiebendes Spektrum für flüssige visuelle Rückmeldung
        for (var i = 0; i < _barHistory.Length - 1; i++)
        {
            _barHistory[i] = _barHistory[i + 1];
        }

        var boosted = Math.Clamp(rmsLevel * 8.5f, 0.05f, 1.0f);
        _barHistory[^1] = boosted;

        for (var i = 0; i < _bars.Length; i++)
        {
            var weight = 1.0 - Math.Abs(i - 3.5) * 0.12;
            var height = Math.Clamp(4.0 + (_barHistory[i] * 20.0 * weight), 4.0, 24.0);
            _bars[i].Height = height;
        }
    }

    private void ShowPositioned()
    {
        if (!IsVisible)
        {
            Show();
        }

        UpdateLayout();

        var workArea = SystemParameters.WorkArea;
        Left = workArea.Left + (workArea.Width - ActualWidth) / 2.0;
        Top = _position.Equals("TopCenter", StringComparison.OrdinalIgnoreCase)
            ? workArea.Top + 18
            : workArea.Bottom - ActualHeight - 24;
    }

    [DllImport("user32.dll")]
    private static extern int GetWindowLong(IntPtr hwnd, int index);

    [DllImport("user32.dll")]
    private static extern int SetWindowLong(IntPtr hwnd, int index, int newStyle);
}
