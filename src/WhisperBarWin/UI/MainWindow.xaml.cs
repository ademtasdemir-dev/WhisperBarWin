using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using WhisperBarWin.Models;
using WhisperBarWin.Services;

namespace WhisperBarWin.UI;

public sealed class ModelListItemViewModel
{
    public required WhisperModelInfo Info { get; init; }
    public required bool IsInstalled { get; init; }
    public required bool IsActive { get; init; }
    public required long InstalledBytes { get; init; }

    public string StatusText => IsActive
        ? "AKTIV"
        : IsInstalled
            ? "Installiert"
            : "Nicht geladen";

    public System.Windows.Media.Brush StatusBadgeBackground => IsActive
        ? new SolidColorBrush(System.Windows.Media.Color.FromRgb(14, 165, 233))
        : IsInstalled
            ? new SolidColorBrush(System.Windows.Media.Color.FromRgb(20, 184, 166))
            : new SolidColorBrush(System.Windows.Media.Color.FromRgb(71, 85, 105));

    public System.Windows.Media.Brush CardBorderBrush => IsActive
        ? new SolidColorBrush(System.Windows.Media.Color.FromRgb(14, 165, 233))
        : Info.IsRecommended
            ? new SolidColorBrush(System.Windows.Media.Color.FromRgb(45, 212, 191))
            : new SolidColorBrush(System.Windows.Media.Color.FromRgb(38, 53, 77));

    public string MetaLine
    {
        get
        {
            var sizeStr = InstalledBytes > 0
                ? $"{InstalledBytes / (1024.0 * 1024.0):F0} MB lokal"
                : $"~{Info.ExpectedSizeMb} MB Download";
            return $"{sizeStr}  ·  {Info.QualityBadge}";
        }
    }

    public Visibility ActivateVisibility => IsInstalled && !IsActive ? Visibility.Visible : Visibility.Collapsed;
    public Visibility DownloadVisibility => !IsInstalled ? Visibility.Visible : Visibility.Collapsed;
    public Visibility DeleteVisibility => IsInstalled ? Visibility.Visible : Visibility.Collapsed;
}

public partial class MainWindow : Window
{
    private readonly SettingsService _settingsService;
    private readonly ModelManagerService _modelManager;
    private readonly AudioRecorderService _audioRecorder;
    private readonly WhisperTranscriptionService _transcriptionService;
    private readonly GlobalHotkeyService _hotkeyService;
    private readonly DictationCoordinator _coordinator;

    private readonly ObservableCollection<TranscriptionRecord> _history = [];
    private HotkeyModifiers _pendingModifiers;
    private int _pendingVirtualKey;
    private CancellationTokenSource? _downloadCts;
    private bool _allowRealClose;

    public MainWindow(
        SettingsService settingsService,
        ModelManagerService modelManager,
        AudioRecorderService audioRecorder,
        WhisperTranscriptionService transcriptionService,
        GlobalHotkeyService hotkeyService,
        DictationCoordinator coordinator)
    {
        InitializeComponent();

        _settingsService = settingsService;
        _modelManager = modelManager;
        _audioRecorder = audioRecorder;
        _transcriptionService = transcriptionService;
        _hotkeyService = hotkeyService;
        _coordinator = coordinator;

        HistoryListBox.ItemsSource = _history;

        _hotkeyService.HotkeyCaptured += OnHotkeyCaptured;
        _audioRecorder.AudioLevelChanged += OnAudioLevelChanged;
        _transcriptionService.BackendStatusChanged += (_, backend) =>
            Dispatcher.BeginInvoke(() => HeaderBackendText.Text = $"Engine: {backend}");

        LoadSettingsIntoUi(_settingsService.Current);
        RefreshMicrophoneList();
        RefreshModelsList();
    }

    public void AllowCloseForExit() => _allowRealClose = true;

    public void ShowModelsTab()
    {
        MainTabs.SelectedIndex = 2;
        ShowAndActivate();
    }

    public void ShowAndActivate()
    {
        RefreshModelsList();
        Show();
        if (WindowState == WindowState.Minimized)
        {
            WindowState = WindowState.Normal;
        }

        Activate();
    }

    public void UpdateStatus(DictationState state, string message)
    {
        OverviewStatusText.Text = message;
        ManualRecordButton.Content = state == DictationState.Recording ? "Aufnahme beenden" : "Aufnahme starten";
        ManualRecordButton.IsEnabled = state != DictationState.Transcribing;
        HeaderBackendText.Text = $"Engine: {_transcriptionService.ActiveBackendDescription}";
    }

    public void AddHistoryRecord(TranscriptionRecord record)
    {
        _history.Insert(0, record);
        while (_history.Count > 30)
        {
            _history.RemoveAt(_history.Count - 1);
        }

        HeaderBackendText.Text = $"Engine: {record.BackendUsed}";
    }

    private void LoadSettingsIntoUi(AppSettings s)
    {
        _pendingModifiers = s.HotkeyModifiers;
        _pendingVirtualKey = s.HotkeyVirtualKey;
        UpdateHotkeyDisplay();

        PushToTalkRadio.IsChecked = s.RecordingMode == RecordingMode.PushToTalk;
        ToggleModeRadio.IsChecked = s.RecordingMode == RecordingMode.Toggle;

        MinDurationBox.Text = s.MinRecordingDurationMs.ToString();
        PlaySoundsCheckBox.IsChecked = s.PlayFeedbackSounds;
        ShowOverlayCheckBox.IsChecked = s.ShowRecordingOverlay;
        SelectComboByTag(OverlayPositionCombo, s.OverlayPosition);

        SelectComboByTag(LanguageComboBox, s.LanguageMode);
        InitialPromptBox.Text = s.InitialPrompt;
        UseGpuCheckBox.IsChecked = s.UseGpuAcceleration;
        KeepInMemoryCheckBox.IsChecked = s.KeepModelInMemory;
        SelectComboByTag(AutoUnloadComboBox, s.AutoUnloadMinutes.ToString());

        ClipboardPasteRadio.IsChecked = s.InjectionMethod == TextInjectionMethod.ClipboardPaste;
        DirectUnicodeRadio.IsChecked = s.InjectionMethod == TextInjectionMethod.DirectUnicodeTyping;
        RestoreClipboardCheckBox.IsChecked = s.RestoreClipboard;
        ClipboardDelayBox.Text = s.ClipboardRestoreDelayMs.ToString();
        PreviewBeforeInsertCheckBox.IsChecked = s.ShowPreviewBeforeInsert;
        AppendSpaceCheckBox.IsChecked = s.AppendTrailingSpace;

        StartWithWindowsCheckBox.IsChecked = s.StartWithWindows;
        StartMinimizedCheckBox.IsChecked = s.StartMinimizedToTray;

        UpdateOverviewSummary(s);
    }

    private void UpdateOverviewSummary(AppSettings s)
    {
        var modelInfo = WhisperModelInfo.FindById(s.SelectedModelId);
        OverviewModelText.Text = $"Modell: {modelInfo?.DisplayName ?? s.SelectedModelId}";
        OverviewLanguageText.Text = s.LanguageMode switch
        {
            "de" => "Sprache: Deutsch (fest)",
            "tr" => "Sprache: Türkisch (fest)",
            "en" => "Sprache: Englisch (fest)",
            _ => "Sprache: Automatisch (DE / TR / EN)"
        };
        OverviewModeText.Text = s.RecordingMode == RecordingMode.PushToTalk
            ? "Modus: Push-to-Talk"
            : "Modus: Start / Stopp";
    }

    private void UpdateHotkeyDisplay()
    {
        var formatted = HotkeyFormatter.Format(_pendingModifiers, _pendingVirtualKey);
        HotkeyDisplayText.Text = formatted;
        HeaderHotkeyText.Text = formatted;
    }

    private void RefreshMicrophoneList()
    {
        var devices = AudioRecorderService.GetInputDevices();
        MicrophoneComboBox.ItemsSource = devices;

        var current = _settingsService.Current;
        var match = devices.FirstOrDefault(d =>
            !string.IsNullOrWhiteSpace(current.SelectedMicrophoneName)
            && d.Name.Equals(current.SelectedMicrophoneName, StringComparison.OrdinalIgnoreCase))
            ?? devices.FirstOrDefault(d => d.DeviceNumber == current.SelectedMicrophoneIndex)
            ?? devices.FirstOrDefault();

        MicrophoneComboBox.SelectedItem = match;
    }

    private void RefreshModelsList()
    {
        var selectedId = _settingsService.Current.SelectedModelId;
        var hasAnyInstalled = false;

        var items = new List<ModelListItemViewModel>();
        foreach (var model in WhisperModelInfo.Catalog)
        {
            var installed = _modelManager.IsModelInstalled(model);
            if (installed)
            {
                hasAnyInstalled = true;
            }

            items.Add(new ModelListItemViewModel
            {
                Info = model,
                IsInstalled = installed,
                IsActive = installed && model.Id.Equals(selectedId, StringComparison.OrdinalIgnoreCase),
                InstalledBytes = _modelManager.GetInstalledSizeBytes(model)
            });
        }

        ModelsItemsControl.ItemsSource = items;
        MissingModelBanner.Visibility = hasAnyInstalled ? Visibility.Collapsed : Visibility.Visible;
        UpdateOverviewSummary(_settingsService.Current);
    }

    private AppSettings BuildSettingsFromUi()
    {
        var s = _settingsService.Current.Clone();

        s.HotkeyModifiers = _pendingModifiers;
        s.HotkeyVirtualKey = _pendingVirtualKey;
        s.RecordingMode = ToggleModeRadio.IsChecked == true ? RecordingMode.Toggle : RecordingMode.PushToTalk;

        if (MicrophoneComboBox.SelectedItem is MicrophoneDeviceInfo mic)
        {
            s.SelectedMicrophoneIndex = mic.DeviceNumber;
            s.SelectedMicrophoneName = mic.DeviceNumber < 0 ? string.Empty : mic.Name;
        }

        if (int.TryParse(MinDurationBox.Text, out var minDur))
        {
            s.MinRecordingDurationMs = minDur;
        }

        s.PlayFeedbackSounds = PlaySoundsCheckBox.IsChecked == true;
        s.ShowRecordingOverlay = ShowOverlayCheckBox.IsChecked == true;
        s.OverlayPosition = GetSelectedComboTag(OverlayPositionCombo) ?? "BottomCenter";

        s.LanguageMode = GetSelectedComboTag(LanguageComboBox) ?? "auto";
        s.InitialPrompt = InitialPromptBox.Text?.Trim() ?? string.Empty;
        s.UseGpuAcceleration = UseGpuCheckBox.IsChecked == true;
        s.KeepModelInMemory = KeepInMemoryCheckBox.IsChecked == true;
        if (int.TryParse(GetSelectedComboTag(AutoUnloadComboBox), out var unloadMins))
        {
            s.AutoUnloadMinutes = unloadMins;
        }

        s.InjectionMethod = DirectUnicodeRadio.IsChecked == true
            ? TextInjectionMethod.DirectUnicodeTyping
            : TextInjectionMethod.ClipboardPaste;
        s.RestoreClipboard = RestoreClipboardCheckBox.IsChecked == true;
        if (int.TryParse(ClipboardDelayBox.Text, out var delayMs))
        {
            s.ClipboardRestoreDelayMs = delayMs;
        }

        s.ShowPreviewBeforeInsert = PreviewBeforeInsertCheckBox.IsChecked == true;
        s.AppendTrailingSpace = AppendSpaceCheckBox.IsChecked == true;
        s.StartWithWindows = StartWithWindowsCheckBox.IsChecked == true;
        s.StartMinimizedToTray = StartMinimizedCheckBox.IsChecked == true;

        return s;
    }

    private void SaveSettingsButton_Click(object sender, RoutedEventArgs e)
    {
        var updated = BuildSettingsFromUi();
        _settingsService.Save(updated);
        UpdateOverviewSummary(updated);
        FooterHintText.Text = $"Einstellungen gespeichert ({DateTime.Now:HH:mm:ss}).";
    }

    private void MinimizeToTrayButton_Click(object sender, RoutedEventArgs e)
    {
        StopMicTestIfRunning();
        Hide();
    }

    private void Window_Closing(object? sender, CancelEventArgs e)
    {
        StopMicTestIfRunning();
        if (!_allowRealClose)
        {
            e.Cancel = true;
            Hide();
        }
    }

    private void ManualRecordButton_Click(object sender, RoutedEventArgs e)
    {
        QuickTestBox.Focus();
        _coordinator.TriggerManualToggle();
    }

    private void JumpToModelsButton_Click(object sender, RoutedEventArgs e)
    {
        MainTabs.SelectedIndex = 2;
    }

    private void ClearHistoryButton_Click(object sender, RoutedEventArgs e)
    {
        _history.Clear();
    }

    private void CopyHistoryItem_Click(object sender, RoutedEventArgs e)
    {
        if (sender is System.Windows.Controls.Button { Tag: string text } && !string.IsNullOrEmpty(text))
        {
            try
            {
                System.Windows.Clipboard.SetText(text);
                FooterHintText.Text = "Text in die Zwischenablage kopiert.";
            }
            catch
            {
                // Ignorieren
            }
        }
    }

    private void CaptureHotkeyButton_Click(object sender, RoutedEventArgs e)
    {
        CaptureHotkeyButton.Content = "Jetzt neue Taste drücken… (ESC = Abbruch)";
        CaptureHotkeyButton.IsEnabled = false;
        _hotkeyService.BeginHotkeyCapture();
    }

    private void OnHotkeyCaptured(object? sender, CapturedHotkeyEventArgs e)
    {
        Dispatcher.BeginInvoke(() =>
        {
            _pendingModifiers = e.Modifiers;
            _pendingVirtualKey = e.VirtualKey;
            UpdateHotkeyDisplay();
            CaptureHotkeyButton.Content = "Tastenkombination aufnehmen";
            CaptureHotkeyButton.IsEnabled = true;

            var updated = BuildSettingsFromUi();
            _settingsService.Save(updated);
            FooterHintText.Text = $"Neue Tastenkombination aktiv: {HotkeyFormatter.Format(e.Modifiers, e.VirtualKey)}";
        });
    }

    private void PresetHotkey_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not System.Windows.Controls.Button { Tag: string preset })
        {
            return;
        }

        (_pendingModifiers, _pendingVirtualKey) = preset switch
        {
            "AltSpace" => (HotkeyModifiers.Alt, 0x20),
            "F9" => (HotkeyModifiers.None, 0x78),
            _ => (HotkeyModifiers.Control | HotkeyModifiers.Shift, 0x20)
        };

        UpdateHotkeyDisplay();
        _settingsService.Save(BuildSettingsFromUi());
        FooterHintText.Text = $"Tastenkombination umgestellt auf {HotkeyFormatter.Format(_pendingModifiers, _pendingVirtualKey)}.";
    }

    private void RefreshMicsButton_Click(object sender, RoutedEventArgs e)
    {
        StopMicTestIfRunning();
        RefreshMicrophoneList();
    }

    private void MicTestButton_Click(object sender, RoutedEventArgs e)
    {
        if (_audioRecorder.IsMicTesting)
        {
            StopMicTestIfRunning();
            return;
        }

        try
        {
            var mic = MicrophoneComboBox.SelectedItem as MicrophoneDeviceInfo;
            _audioRecorder.StartMicTest(mic?.DeviceNumber ?? -1, mic?.Name);
            MicTestButton.Content = "Test beenden";
        }
        catch (Exception ex)
        {
            System.Windows.MessageBox.Show(this, ex.Message, "Mikrofonfehler", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private void StopMicTestIfRunning()
    {
        if (_audioRecorder.IsMicTesting)
        {
            _audioRecorder.StopMicTest();
            MicTestButton.Content = "Mikrofon testen";
            MicLevelBar.Value = 0;
        }
    }

    private void OnAudioLevelChanged(object? sender, float rms)
    {
        if (!IsVisible)
        {
            return;
        }

        Dispatcher.BeginInvoke(() =>
        {
            MicLevelBar.Value = Math.Clamp(rms * 420.0, 0, 100);
        });
    }

    private async void UnloadModelButton_Click(object sender, RoutedEventArgs e)
    {
        await _transcriptionService.UnloadModelAsync();
        FooterHintText.Text = "Modell aus VRAM/RAM entladen (Gaming-Modus).";
    }

    private void ActivateModelButton_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not System.Windows.Controls.Button { Tag: string modelId })
        {
            return;
        }

        var updated = BuildSettingsFromUi();
        updated.SelectedModelId = modelId;
        _settingsService.Save(updated);
        RefreshModelsList();
        FooterHintText.Text = $"Aktives Sprachmodell gewechselt zu: {modelId}";
    }

    private async void DownloadModelButton_Click(object sender, RoutedEventArgs e)
    {
        if (_downloadCts is not null)
        {
            System.Windows.MessageBox.Show(this, "Es läuft bereits ein Modell-Download.", "Hinweis", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        if (sender is not System.Windows.Controls.Button { Tag: string modelId })
        {
            return;
        }

        var model = WhisperModelInfo.FindById(modelId);
        if (model is null)
        {
            return;
        }

        _downloadCts = new CancellationTokenSource();
        DownloadProgressCard.Visibility = Visibility.Visible;
        DownloadProgressBar.Value = 0;
        DownloadStatusText.Text = $"Verbinde für {model.DisplayName}…";

        var progress = new Progress<ModelDownloadProgress>(p =>
        {
            DownloadProgressBar.Value = p.ProgressPercent;
            var mbDone = p.BytesDownloaded / (1024.0 * 1024.0);
            var mbTotal = p.TotalBytes.HasValue ? $"{p.TotalBytes.Value / (1024.0 * 1024.0):F0} MB" : $"~{model.ExpectedSizeMb} MB";
            DownloadStatusText.Text = $"Lade {model.DisplayName}: {mbDone:F1} / {mbTotal} ({p.ProgressPercent:F0} %) · {p.SpeedMbps:F1} MB/s";
        });

        try
        {
            await _modelManager.DownloadModelAsync(model, progress, _downloadCts.Token);

            var updated = BuildSettingsFromUi();
            updated.SelectedModelId = model.Id;
            _settingsService.Save(updated);
            RefreshModelsList();
            FooterHintText.Text = $"Modell {model.DisplayName} vollständig lokal gespeichert und aktiviert (100 % offline bereit).";
        }
        catch (OperationCanceledException)
        {
            FooterHintText.Text = "Modell-Download abgebrochen.";
        }
        catch (Exception ex)
        {
            System.Windows.MessageBox.Show(
                this,
                $"Download fehlgeschlagen:\n{ex.Message}\n\nTipp: Falls du offline bist, kannst du eine bereits vorhandene .bin-Datei über „.bin importieren (Offline)“ einbinden.",
                "Download-Fehler",
                MessageBoxButton.OK,
                MessageBoxImage.Warning);
        }
        finally
        {
            _downloadCts.Dispose();
            _downloadCts = null;
            DownloadProgressCard.Visibility = Visibility.Collapsed;
        }
    }

    private void CancelDownloadButton_Click(object sender, RoutedEventArgs e)
    {
        _downloadCts?.Cancel();
    }

    private async void DeleteModelButton_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not System.Windows.Controls.Button { Tag: string modelId })
        {
            return;
        }

        var model = WhisperModelInfo.FindById(modelId);
        if (model is null)
        {
            return;
        }

        var confirm = System.Windows.MessageBox.Show(
            this,
            $"Soll das lokale Modell „{model.DisplayName}“ gelöscht werden?",
            "Modell löschen",
            MessageBoxButton.YesNo,
            MessageBoxImage.Question);

        if (confirm != MessageBoxResult.Yes)
        {
            return;
        }

        await _transcriptionService.UnloadModelAsync();
        _modelManager.DeleteModel(model);

        if (_settingsService.Current.SelectedModelId.Equals(model.Id, StringComparison.OrdinalIgnoreCase))
        {
            var nextInstalled = _modelManager.GetAnyInstalledModelId();
            if (nextInstalled is not null)
            {
                var updated = _settingsService.Current.Clone();
                updated.SelectedModelId = nextInstalled;
                _settingsService.Save(updated);
            }
        }

        RefreshModelsList();
        FooterHintText.Text = $"Modell {model.DisplayName} gelöscht.";
    }

    private void ImportModelButton_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new Microsoft.Win32.OpenFileDialog
        {
            Title = "Lokales Whisper GGML-Modell auswählen",
            Filter = "Whisper GGML Modell (*.bin)|*.bin|Alle Dateien (*.*)|*.*"
        };

        if (dialog.ShowDialog(this) != true)
        {
            return;
        }

        try
        {
            var fileName = System.IO.Path.GetFileName(dialog.FileName);
            var catalogMatch = WhisperModelInfo.Catalog.FirstOrDefault(
                m => m.FileName.Equals(fileName, StringComparison.OrdinalIgnoreCase));

            _modelManager.ImportLocalModelFile(dialog.FileName, catalogMatch);

            var updated = BuildSettingsFromUi();
            updated.SelectedModelId = catalogMatch?.Id ?? fileName;
            _settingsService.Save(updated);
            RefreshModelsList();
            FooterHintText.Text = $"Lokales Modell importiert und aktiviert: {fileName}";
        }
        catch (Exception ex)
        {
            System.Windows.MessageBox.Show(this, ex.Message, "Import-Fehler", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void OpenModelsFolderButton_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = _modelManager.ModelsDirectory,
                UseShellExecute = true
            });
        }
        catch
        {
            // Ignorieren
        }
    }

    private static void SelectComboByTag(System.Windows.Controls.ComboBox combo, string tag)
    {
        foreach (var item in combo.Items)
        {
            if (item is ComboBoxItem cbi && string.Equals(cbi.Tag?.ToString(), tag, StringComparison.OrdinalIgnoreCase))
            {
                combo.SelectedItem = cbi;
                return;
            }
        }

        if (combo.Items.Count > 0)
        {
            combo.SelectedIndex = 0;
        }
    }

    private static string? GetSelectedComboTag(System.Windows.Controls.ComboBox combo) =>
        (combo.SelectedItem as ComboBoxItem)?.Tag?.ToString();
}
