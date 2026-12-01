using System.Windows;
using WhisperBarWin.Models;
using WhisperBarWin.Services;
using WhisperBarWin.UI;

namespace WhisperBarWin;

public partial class App : System.Windows.Application
{
    private const string SingleInstanceMutexName = "Local\\WhisperBarWin_SingleInstance_Mutex_v1";

    private Mutex? _singleInstanceMutex;
    private SettingsService? _settingsService;
    private ModelManagerService? _modelManager;
    private AudioRecorderService? _audioRecorder;
    private WhisperTranscriptionService? _transcriptionService;
    private GlobalHotkeyService? _hotkeyService;
    private TextInjectorService? _textInjector;
    private SoundFeedbackService? _soundFeedback;
    private DictationCoordinator? _coordinator;
    private TrayIconManager? _trayIcon;
    private RecordingOverlayWindow? _overlayWindow;
    private MainWindow? _mainWindow;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        _singleInstanceMutex = new Mutex(initiallyOwned: true, SingleInstanceMutexName, out var createdNew);
        if (!createdNew)
        {
            System.Windows.MessageBox.Show(
                "WhisperBarWin läuft bereits im Infobereich (System-Tray) rechts unten in der Taskleiste.",
                "WhisperBarWin",
                MessageBoxButton.OK,
                MessageBoxImage.Information);
            Shutdown();
            return;
        }

        _settingsService = new SettingsService();
        _modelManager = new ModelManagerService(_settingsService.ModelsDirectory);
        _audioRecorder = new AudioRecorderService();
        _transcriptionService = new WhisperTranscriptionService();
        _hotkeyService = new GlobalHotkeyService();
        _textInjector = new TextInjectorService();
        _soundFeedback = new SoundFeedbackService();

        _coordinator = new DictationCoordinator(
            _settingsService,
            _modelManager,
            _audioRecorder,
            _transcriptionService,
            _hotkeyService,
            _textInjector,
            _soundFeedback);

        _overlayWindow = new RecordingOverlayWindow();
        _overlayWindow.SetPositionMode(_settingsService.Current.OverlayPosition);

        _mainWindow = new MainWindow(
            _settingsService,
            _modelManager,
            _audioRecorder,
            _transcriptionService,
            _hotkeyService,
            _coordinator);

        _trayIcon = new TrayIconManager();
        _trayIcon.UpdateSettings(_settingsService.Current);

        WireEvents();

        try
        {
            _coordinator.Initialize();
        }
        catch (Exception ex)
        {
            System.Windows.MessageBox.Show(
                $"WhisperBarWin konnte den globalen Tastatur-Hook nicht starten:\n{ex.Message}",
                "Startfehler",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
        }

        var startedMinimizedArg = e.Args.Any(a => a.Equals("--minimized", StringComparison.OrdinalIgnoreCase));
        var hasInstalledModel = _modelManager.GetAnyInstalledModelId() is not null;

        if (!hasInstalledModel)
        {
            // Erster Start ohne Modell: Nutzer direkt freundlich zur einmaligen Modell-Einrichtung führen
            _mainWindow.ShowModelsTab();
        }
        else if (!startedMinimizedArg && !_settingsService.Current.StartMinimizedToTray)
        {
            _mainWindow.ShowAndActivate();
        }
        else
        {
            var hk = HotkeyFormatter.Format(
                _settingsService.Current.HotkeyModifiers,
                _settingsService.Current.HotkeyVirtualKey);
            _trayIcon.ShowBalloon("WhisperBarWin bereit (Offline)", $"Drücke {hk} zum Diktieren.");
        }
    }

    private void WireEvents()
    {
        _coordinator!.PreviewConfirmationHandler = (text, detectedLang) =>
        {
            var tcs = new TaskCompletionSource<string?>();
            Dispatcher.BeginInvoke(() =>
            {
                var dlg = new PreviewConfirmWindow(text, detectedLang);
                var accepted = dlg.ShowDialog() == true;
                tcs.SetResult(accepted ? dlg.ConfirmedText : null);
            });
            return tcs.Task;
        };

        _coordinator.StatusChanged += (_, args) =>
        {
            Dispatcher.BeginInvoke(() =>
            {
                _trayIcon?.UpdateState(args.State, args.Message);
                _overlayWindow?.UpdateStatus(
                    args.State,
                    args.Message,
                    args.Detail,
                    _settingsService?.Current.ShowRecordingOverlay ?? true);
                _mainWindow?.UpdateStatus(args.State, args.Message);
            });
        };

        _coordinator.AudioLevelChanged += (_, rms) =>
        {
            Dispatcher.BeginInvoke(() => _overlayWindow?.UpdateAudioLevel(rms));
        };

        _coordinator.TranscriptionCompleted += (_, record) =>
        {
            Dispatcher.BeginInvoke(() =>
            {
                _trayIcon?.SetLastTranscript(record.Text);
                _mainWindow?.AddHistoryRecord(record);
            });
        };

        _coordinator.MissingModelRequested += (_, _) =>
        {
            Dispatcher.BeginInvoke(() => _mainWindow?.ShowModelsTab());
        };

        _settingsService!.SettingsChanged += (_, settings) =>
        {
            Dispatcher.BeginInvoke(() =>
            {
                _trayIcon?.UpdateSettings(settings);
                _overlayWindow?.SetPositionMode(settings.OverlayPosition);
            });
        };

        _trayIcon!.OpenSettingsRequested += (_, _) => Dispatcher.BeginInvoke(() => _mainWindow?.ShowAndActivate());
        _trayIcon.ToggleRecordingRequested += (_, _) => _coordinator.TriggerManualToggle();
        _trayIcon.RecordingModeChangeRequested += (_, mode) =>
        {
            var updated = _settingsService.Current.Clone();
            updated.RecordingMode = mode;
            _settingsService.Save(updated);
        };
        _trayIcon.ExitRequested += (_, _) => Dispatcher.BeginInvoke(ShutdownApplication);
    }

    private void ShutdownApplication()
    {
        _mainWindow?.AllowCloseForExit();
        _mainWindow?.Close();
        _overlayWindow?.Close();
        _trayIcon?.Dispose();
        _coordinator?.Dispose();
        _hotkeyService?.Dispose();
        _audioRecorder?.Dispose();
        _transcriptionService?.Dispose();
        _singleInstanceMutex?.ReleaseMutex();
        _singleInstanceMutex?.Dispose();
        Shutdown();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _trayIcon?.Dispose();
        _coordinator?.Dispose();
        _hotkeyService?.Dispose();
        _audioRecorder?.Dispose();
        _transcriptionService?.Dispose();
        base.OnExit(e);
    }
}
