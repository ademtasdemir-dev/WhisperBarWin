using System.Diagnostics;
using System.IO;
using System.Text;
using Whisper.net;
using Whisper.net.LibraryLoader;
using WhisperBarWin.Models;

namespace WhisperBarWin.Services;

public sealed record TranscriptionOutput(
    string Text,
    string DetectedLanguage,
    long ElapsedMs,
    string BackendUsed);

public sealed class WhisperTranscriptionService : IDisposable
{
    private readonly SemaphoreSlim _engineLock = new(1, 1);
    private readonly System.Threading.Timer _idleUnloadTimer;

    private WhisperFactory? _loadedFactory;
    private string? _loadedModelPath;
    private bool _loadedWithGpu;
    private DateTime _lastUsedUtc = DateTime.UtcNow;
    private int _autoUnloadMinutes = 5;
    private bool _disposed;

    public string ActiveBackendDescription { get; private set; } = "Noch nicht geladen";
    public bool IsModelLoaded => _loadedFactory is not null;

    public event EventHandler<string>? BackendStatusChanged;

    public WhisperTranscriptionService()
    {
        _idleUnloadTimer = new System.Threading.Timer(OnIdleTimerTick, null, TimeSpan.FromSeconds(30), TimeSpan.FromSeconds(30));
    }

    public void ConfigureIdleUnload(int autoUnloadMinutes)
    {
        _autoUnloadMinutes = Math.Clamp(autoUnloadMinutes, 0, 120);
    }

    public async Task<TranscriptionOutput> TranscribeAsync(
        float[] audioSamples,
        string modelPath,
        AppSettings settings,
        CancellationToken cancellationToken = default)
    {
        if (audioSamples.Length == 0)
        {
            return new TranscriptionOutput(string.Empty, string.Empty, 0, ActiveBackendDescription);
        }

        if (!File.Exists(modelPath))
        {
            throw new FileNotFoundException("Ausgewähltes Whisper-Modell wurde nicht gefunden.", modelPath);
        }

        _autoUnloadMinutes = settings.AutoUnloadMinutes;

        await _engineLock.WaitAsync(cancellationToken);
        try
        {
            var sw = Stopwatch.StartNew();

            EnsureFactoryLoaded(modelPath, settings.UseGpuAcceleration);
            _lastUsedUtc = DateTime.UtcNow;

            var builder = _loadedFactory!.CreateBuilder();

            // WICHTIG: Niemals .WithTranslate() aufrufen!
            // Gesprochene Sprache bleibt immer in der Originalsprache (DE -> DE, TR -> TR, EN -> EN).
            var lang = string.IsNullOrWhiteSpace(settings.LanguageMode)
                ? "auto"
                : settings.LanguageMode.Trim().ToLowerInvariant();

            if (lang == "auto")
            {
                builder = builder.WithLanguageDetection();
            }
            else
            {
                builder = builder.WithLanguage(lang);
            }

            var threads = settings.CpuThreads > 0
                ? settings.CpuThreads
                : Math.Clamp(Environment.ProcessorCount / 2, 2, 12);
            builder = builder.WithThreads(threads);

            if (!string.IsNullOrWhiteSpace(settings.InitialPrompt))
            {
                builder = builder.WithPrompt(settings.InitialPrompt.Trim());
            }

            using var processor = builder.Build();

            var textBuilder = new StringBuilder();
            var detectedLanguage = lang == "auto" ? string.Empty : lang;

            await foreach (var segment in processor.ProcessAsync(audioSamples, cancellationToken))
            {
                if (!string.IsNullOrWhiteSpace(segment.Text))
                {
                    textBuilder.Append(segment.Text);
                }

                if (string.IsNullOrWhiteSpace(detectedLanguage) && !string.IsNullOrWhiteSpace(segment.Language))
                {
                    detectedLanguage = segment.Language;
                }
            }

            sw.Stop();
            _lastUsedUtc = DateTime.UtcNow;

            var cleanedText = TranscriptPostProcessor.Clean(
                textBuilder.ToString(),
                settings.AppendTrailingSpace);

            var backendUsed = ActiveBackendDescription;
            if (!settings.KeepModelInMemory)
            {
                UnloadInternal();
            }

            return new TranscriptionOutput(
                cleanedText,
                detectedLanguage,
                sw.ElapsedMilliseconds,
                backendUsed);
        }
        finally
        {
            _engineLock.Release();
        }
    }

    public async Task UnloadModelAsync()
    {
        await _engineLock.WaitAsync();
        try
        {
            UnloadInternal();
        }
        finally
        {
            _engineLock.Release();
        }
    }

    private void EnsureFactoryLoaded(string modelPath, bool useGpu)
    {
        if (_loadedFactory is not null
            && string.Equals(_loadedModelPath, modelPath, StringComparison.OrdinalIgnoreCase)
            && _loadedWithGpu == useGpu)
        {
            return;
        }

        UnloadInternal();

        // Runtime-Reihenfolge vor dem Laden setzen:
        // Mit GPU: Vulkan zuerst (RTX 4080 nativ ohne CUDA-Toolkit!), dann CPU-Fallback.
        // Ohne GPU: Direkt CPU.
        RuntimeOptions.RuntimeLibraryOrder = useGpu
            ? [RuntimeLibrary.Vulkan, RuntimeLibrary.Cpu, RuntimeLibrary.CpuNoAvx]
            : [RuntimeLibrary.Cpu, RuntimeLibrary.CpuNoAvx];

        var factoryOptions = new WhisperFactoryOptions
        {
            UseGpu = useGpu,
            UseFlashAttention = useGpu
        };

        try
        {
            _loadedFactory = WhisperFactory.FromPath(modelPath, factoryOptions);
            _loadedWithGpu = useGpu;
        }
        catch when (useGpu)
        {
            // Zuverlässiger automatischer Fallback auf CPU, falls GPU-Initialisierung fehlschlägt
            RuntimeOptions.RuntimeLibraryOrder = [RuntimeLibrary.Cpu, RuntimeLibrary.CpuNoAvx];
            _loadedFactory = WhisperFactory.FromPath(modelPath, new WhisperFactoryOptions
            {
                UseGpu = false,
                UseFlashAttention = false
            });
            _loadedWithGpu = false;
        }

        _loadedModelPath = modelPath;
        ActiveBackendDescription = FormatLoadedBackend(RuntimeOptions.LoadedLibrary, _loadedWithGpu);
        BackendStatusChanged?.Invoke(this, ActiveBackendDescription);
    }

    private static string FormatLoadedBackend(RuntimeLibrary? loadedLibrary, bool gpuRequested)
    {
        return loadedLibrary switch
        {
            RuntimeLibrary.Vulkan when gpuRequested => "Vulkan GPU",
            RuntimeLibrary.Cuda when gpuRequested => "CUDA GPU",
            RuntimeLibrary.Cpu => "CPU (AVX)",
            RuntimeLibrary.CpuNoAvx => "CPU",
            _ => gpuRequested ? "GPU / Auto" : "CPU"
        };
    }

    private void UnloadInternal()
    {
        if (_loadedFactory is not null)
        {
            _loadedFactory.Dispose();
            _loadedFactory = null;
            _loadedModelPath = null;
            ActiveBackendDescription = "Entladen (0 MB VRAM)";
            BackendStatusChanged?.Invoke(this, ActiveBackendDescription);
        }
    }

    private void OnIdleTimerTick(object? state)
    {
        if (_disposed || _autoUnloadMinutes <= 0 || _loadedFactory is null)
        {
            return;
        }

        if (DateTime.UtcNow - _lastUsedUtc < TimeSpan.FromMinutes(_autoUnloadMinutes))
        {
            return;
        }

        if (_engineLock.Wait(0))
        {
            try
            {
                if (_loadedFactory is not null && DateTime.UtcNow - _lastUsedUtc >= TimeSpan.FromMinutes(_autoUnloadMinutes))
                {
                    UnloadInternal();
                }
            }
            finally
            {
                _engineLock.Release();
            }
        }
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _idleUnloadTimer.Dispose();
        _engineLock.Wait();
        try
        {
            UnloadInternal();
        }
        finally
        {
            _engineLock.Release();
            _engineLock.Dispose();
        }
    }
}
