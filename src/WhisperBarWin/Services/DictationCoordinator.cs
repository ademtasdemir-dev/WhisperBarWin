using WhisperBarWin.Models;

namespace WhisperBarWin.Services;

public enum DictationState
{
    Idle,
    Recording,
    Transcribing,
    Previewing,
    Error
}

public sealed record DictationStatusEventArgs(
    DictationState State,
    string Message,
    string? Detail = null);

public sealed class DictationCoordinator : IDisposable
{
    private readonly SettingsService _settingsService;
    private readonly ModelManagerService _modelManager;
    private readonly AudioRecorderService _audioRecorder;
    private readonly WhisperTranscriptionService _transcriptionService;
    private readonly GlobalHotkeyService _hotkeyService;
    private readonly TextInjectorService _textInjector;
    private readonly SoundFeedbackService _soundFeedback;

    private readonly object _stateLock = new();
    private DictationState _state = DictationState.Idle;
    private CancellationTokenSource? _activeTranscriptionCts;
    private IntPtr _capturedTargetWindow;
    private DateTime _recordingStartedUtc;

    public DictationState State
    {
        get { lock (_stateLock) return _state; }
    }

    public string ActiveBackend => _transcriptionService.ActiveBackendDescription;

    public Func<string, string, Task<string?>>? PreviewConfirmationHandler { get; set; }

    public event EventHandler<DictationStatusEventArgs>? StatusChanged;
    public event EventHandler<float>? AudioLevelChanged;
    public event EventHandler<TranscriptionRecord>? TranscriptionCompleted;
    public event EventHandler<string>? MissingModelRequested;

    public DictationCoordinator(
        SettingsService settingsService,
        ModelManagerService modelManager,
        AudioRecorderService audioRecorder,
        WhisperTranscriptionService transcriptionService,
        GlobalHotkeyService hotkeyService,
        TextInjectorService textInjector,
        SoundFeedbackService soundFeedback)
    {
        _settingsService = settingsService;
        _modelManager = modelManager;
        _audioRecorder = audioRecorder;
        _transcriptionService = transcriptionService;
        _hotkeyService = hotkeyService;
        _textInjector = textInjector;
        _soundFeedback = soundFeedback;

        _hotkeyService.HotkeyPressed += OnHotkeyPressed;
        _hotkeyService.HotkeyReleased += OnHotkeyReleased;
        _hotkeyService.CancelRequested += OnCancelRequested;
        _audioRecorder.AudioLevelChanged += (_, lvl) => AudioLevelChanged?.Invoke(this, lvl);
        _settingsService.SettingsChanged += (_, s) => ApplySettings(s);
    }

    public void Initialize()
    {
        ApplySettings(_settingsService.Current);
        _hotkeyService.Start();
        SetState(DictationState.Idle, "Bereit für Diktat");
    }

    public void ApplySettings(AppSettings settings)
    {
        _hotkeyService.UpdateConfiguration(
            settings.HotkeyModifiers,
            settings.HotkeyVirtualKey,
            settings.RecordingMode);
        _transcriptionService.ConfigureIdleUnload(settings.AutoUnloadMinutes);
    }

    public void TriggerManualToggle()
    {
        if (State == DictationState.Recording)
        {
            StopAndTranscribe();
        }
        else if (State == DictationState.Idle || State == DictationState.Error)
        {
            StartRecording();
        }
    }

    public void CancelActiveOperation()
    {
        CancellationTokenSource? ctsToCancel = null;
        var wasActive = false;

        lock (_stateLock)
        {
            if (_state == DictationState.Recording)
            {
                wasActive = true;
                _state = DictationState.Idle;
            }
            else if (_state == DictationState.Transcribing)
            {
                wasActive = true;
                ctsToCancel = _activeTranscriptionCts;
                _activeTranscriptionCts = null;
                _state = DictationState.Idle;
            }
        }

        if (!wasActive)
        {
            return;
        }

        _hotkeyService.SetRecordingActive(false);
        _audioRecorder.CancelRecording();
        ctsToCancel?.Cancel();
        ctsToCancel?.Dispose();

        if (_settingsService.Current.PlayFeedbackSounds)
        {
            _soundFeedback.PlayCancelCue();
        }

        StatusChanged?.Invoke(this, new DictationStatusEventArgs(DictationState.Idle, "Aufnahme abgebrochen", "cancel"));
    }

    private void OnHotkeyPressed(object? sender, EventArgs e)
    {
        var mode = _settingsService.Current.RecordingMode;
        if (mode == RecordingMode.Toggle)
        {
            if (State == DictationState.Recording)
            {
                StopAndTranscribe();
            }
            else if (State == DictationState.Idle || State == DictationState.Error)
            {
                StartRecording();
            }
        }
        else
        {
            if (State == DictationState.Idle || State == DictationState.Error)
            {
                StartRecording();
            }
        }
    }

    private void OnHotkeyReleased(object? sender, EventArgs e)
    {
        if (_settingsService.Current.RecordingMode == RecordingMode.PushToTalk && State == DictationState.Recording)
        {
            StopAndTranscribe();
        }
    }

    private void OnCancelRequested(object? sender, EventArgs e)
    {
        CancelActiveOperation();
    }

    private void StartRecording()
    {
        var settings = _settingsService.Current;
        var modelPath = ResolveSelectedOrFallbackModelPath(settings);
        if (modelPath is null)
        {
            SetState(DictationState.Error, "Kein lokales Sprachmodell installiert", "Bitte zuerst ein Modell in den Einstellungen laden.");
            MissingModelRequested?.Invoke(this, settings.SelectedModelId);
            return;
        }

        lock (_stateLock)
        {
            if (_state != DictationState.Idle && _state != DictationState.Error)
            {
                return;
            }

            _state = DictationState.Recording;
            _recordingStartedUtc = DateTime.UtcNow;
            _capturedTargetWindow = _textInjector.CaptureForegroundWindow();
        }

        try
        {
            _audioRecorder.StartRecording(settings.SelectedMicrophoneIndex, settings.SelectedMicrophoneName);
            _hotkeyService.SetRecordingActive(true);

            if (settings.PlayFeedbackSounds)
            {
                _soundFeedback.PlayStartCue();
            }

            var modeHint = settings.RecordingMode == RecordingMode.PushToTalk
                ? "Taste loslassen zum Einfügen · ESC = Abbruch"
                : "Hotkey erneut drücken zum Beenden · ESC = Abbruch";
            StatusChanged?.Invoke(this, new DictationStatusEventArgs(DictationState.Recording, "Aufnahme läuft…", modeHint));
        }
        catch (Exception ex)
        {
            lock (_stateLock) _state = DictationState.Error;
            _hotkeyService.SetRecordingActive(false);
            StatusChanged?.Invoke(this, new DictationStatusEventArgs(DictationState.Error, "Mikrofonfehler", ex.Message));
        }
    }

    private void StopAndTranscribe()
    {
        var settings = _settingsService.Current.Clone();
        CancellationTokenSource cts;

        lock (_stateLock)
        {
            if (_state != DictationState.Recording)
            {
                return;
            }

            _state = DictationState.Transcribing;
            _activeTranscriptionCts?.Cancel();
            _activeTranscriptionCts?.Dispose();
            _activeTranscriptionCts = new CancellationTokenSource();
            cts = _activeTranscriptionCts;
        }

        var capture = _audioRecorder.StopRecording();
        if (settings.PlayFeedbackSounds)
        {
            _soundFeedback.PlayStopCue();
        }

        var minDurationSec = settings.MinRecordingDurationMs / 1000.0;
        if (capture.DurationSeconds < minDurationSec || capture.Samples.Length == 0)
        {
            FinishToIdle("Aufnahme zu kurz", "ignored");
            return;
        }

        if (capture.PeakRms < settings.SilenceRmsThreshold)
        {
            FinishToIdle("Keine Sprache erkannt (zu leise)", "silence");
            return;
        }

        var modelPath = ResolveSelectedOrFallbackModelPath(settings);
        if (modelPath is null)
        {
            FinishToIdle("Kein Sprachmodell gefunden", "error");
            return;
        }

        var modelInfo = WhisperModelInfo.FindById(settings.SelectedModelId);
        var modelLabel = modelInfo?.DisplayName ?? settings.SelectedModelId;
        StatusChanged?.Invoke(this, new DictationStatusEventArgs(
            DictationState.Transcribing,
            "Transkribiere lokal…",
            modelLabel));

        _ = Task.Run(async () =>
        {
            try
            {
                var result = await _transcriptionService.TranscribeAsync(
                    capture.Samples,
                    modelPath,
                    settings,
                    cts.Token);

                if (cts.IsCancellationRequested)
                {
                    return;
                }

                if (string.IsNullOrWhiteSpace(result.Text))
                {
                    FinishToIdle("Kein Text erkannt", "empty");
                    return;
                }

                var finalText = result.Text;
                var restoredFromPreview = false;

                if (settings.ShowPreviewBeforeInsert && PreviewConfirmationHandler is not null)
                {
                    lock (_stateLock) _state = DictationState.Previewing;
                    _hotkeyService.SetRecordingActive(false);
                    StatusChanged?.Invoke(this, new DictationStatusEventArgs(
                        DictationState.Previewing,
                        "Vorschau bestätigen…",
                        result.DetectedLanguage));

                    var edited = await PreviewConfirmationHandler(finalText, result.DetectedLanguage);
                    if (string.IsNullOrEmpty(edited))
                    {
                        FinishToIdle("Einfügen verworfen", "cancel");
                        return;
                    }

                    finalText = edited;
                    restoredFromPreview = true;
                }

                await _textInjector.InjectTextAsync(
                    finalText,
                    settings,
                    restoreTargetWindow: restoredFromPreview ? _capturedTargetWindow : null);

                var record = new TranscriptionRecord(
                    DateTime.Now,
                    finalText.Trim(),
                    result.DetectedLanguage,
                    capture.DurationSeconds,
                    result.ElapsedMs,
                    settings.SelectedModelId,
                    result.BackendUsed);

                TranscriptionCompleted?.Invoke(this, record);

                var langTag = string.IsNullOrWhiteSpace(result.DetectedLanguage)
                    ? string.Empty
                    : $" [{result.DetectedLanguage.ToUpperInvariant()}]";
                FinishToIdle($"Eingefügt{langTag} ({result.ElapsedMs} ms)", "success");
            }
            catch (OperationCanceledException)
            {
                FinishToIdle("Transkription abgebrochen", "cancel");
            }
            catch (Exception ex)
            {
                lock (_stateLock) _state = DictationState.Error;
                _hotkeyService.SetRecordingActive(false);
                StatusChanged?.Invoke(this, new DictationStatusEventArgs(
                    DictationState.Error,
                    "Fehler bei lokaler Transkription",
                    ex.Message));
            }
            finally
            {
                lock (_stateLock)
                {
                    if (_activeTranscriptionCts == cts)
                    {
                        _activeTranscriptionCts = null;
                    }
                }

                cts.Dispose();
            }
        });
    }

    private void SetState(DictationState state, string message, string? detail = null)
    {
        lock (_stateLock)
        {
            _state = state;
        }

        StatusChanged?.Invoke(this, new DictationStatusEventArgs(state, message, detail));
    }

    private void FinishToIdle(string message, string? detail = null)
    {
        lock (_stateLock)
        {
            _state = DictationState.Idle;
        }

        _hotkeyService.SetRecordingActive(false);
        StatusChanged?.Invoke(this, new DictationStatusEventArgs(DictationState.Idle, message, detail));
    }

    private string? ResolveSelectedOrFallbackModelPath(AppSettings settings)
    {
        var path = _modelManager.GetInstalledModelPath(settings.SelectedModelId);
        if (path is not null)
        {
            return path;
        }

        var fallbackId = _modelManager.GetAnyInstalledModelId();
        return fallbackId is not null ? _modelManager.GetInstalledModelPath(fallbackId) : null;
    }

    public void Dispose()
    {
        CancelActiveOperation();
        _hotkeyService.HotkeyPressed -= OnHotkeyPressed;
        _hotkeyService.HotkeyReleased -= OnHotkeyReleased;
        _hotkeyService.CancelRequested -= OnCancelRequested;
    }
}
