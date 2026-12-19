namespace Sohbet.Models;

public sealed class WhisperModelInfo
{
    public required string Id { get; init; }
    public required string DisplayName { get; init; }
    public required string FileName { get; init; }
    public required string DownloadUrl { get; init; }
    public required long ExpectedSizeMb { get; init; }
    public required string QualityBadge { get; init; }
    public required string Recommendation { get; init; }
    public bool IsRecommended { get; init; }

    public static IReadOnlyList<WhisperModelInfo> Catalog { get; } =
    [
        new WhisperModelInfo
        {
            Id = "large-v3-turbo-q5_0",
            DisplayName = "Large v3 Turbo (Q5 – Empfohlen)",
            FileName = "ggml-large-v3-turbo-q5_0.bin",
            DownloadUrl = "https://huggingface.co/ggerganov/whisper.cpp/resolve/main/ggml-large-v3-turbo-q5_0.bin",
            ExpectedSizeMb = 574,
            QualityBadge = "Sehr hoch (DE / TR / EN)",
            Recommendation = "Bestes Verhältnis aus Tempo (< 0,5 s auf RTX 4080), Genauigkeit und Speicherbedarf.",
            IsRecommended = true
        },
        new WhisperModelInfo
        {
            Id = "large-v3-turbo",
            DisplayName = "Large v3 Turbo (FP16 – Maximales Tempo auf GPU)",
            FileName = "ggml-large-v3-turbo.bin",
            DownloadUrl = "https://huggingface.co/ggerganov/whisper.cpp/resolve/main/ggml-large-v3-turbo.bin",
            ExpectedSizeMb = 1620,
            QualityBadge = "Hervorragend (DE / TR / EN)",
            Recommendation = "Volle Genauigkeit bei extrem schneller GPU-Transkription (ideal für RTX 4080 16 GB)."
        },
        new WhisperModelInfo
        {
            Id = "small",
            DisplayName = "Small (Kompakt & CPU-freundlich)",
            FileName = "ggml-small.bin",
            DownloadUrl = "https://huggingface.co/ggerganov/whisper.cpp/resolve/main/ggml-small.bin",
            ExpectedSizeMb = 466,
            QualityBadge = "Gut (DE / TR / EN)",
            Recommendation = "Sehr gute Balance auf PCs ohne GPU-Beschleunigung."
        },
        new WhisperModelInfo
        {
            Id = "base",
            DisplayName = "Base (Sehr schnell / CPU)",
            FileName = "ggml-base.bin",
            DownloadUrl = "https://huggingface.co/ggerganov/whisper.cpp/resolve/main/ggml-base.bin",
            ExpectedSizeMb = 142,
            QualityBadge = "Mittel (DE / EN gut, TR einfach)",
            Recommendation = "Leichtgewichtig für schnelles Ausprobieren oder schwache Hardware."
        },
        new WhisperModelInfo
        {
            Id = "tiny",
            DisplayName = "Tiny (Ultrakompakt)",
            FileName = "ggml-tiny.bin",
            DownloadUrl = "https://huggingface.co/ggerganov/whisper.cpp/resolve/main/ggml-tiny.bin",
            ExpectedSizeMb = 75,
            QualityBadge = "Basis",
            Recommendation = "Minimaler Speicherbedarf für Schnelltests."
        },
        new WhisperModelInfo
        {
            Id = "medium",
            DisplayName = "Medium",
            FileName = "ggml-medium.bin",
            DownloadUrl = "https://huggingface.co/ggerganov/whisper.cpp/resolve/main/ggml-medium.bin",
            ExpectedSizeMb = 1530,
            QualityBadge = "Sehr gut (DE / TR / EN)",
            Recommendation = "Bewährtes mehrsprachiges Modell, etwas langsamer als Large v3 Turbo."
        },
        new WhisperModelInfo
        {
            Id = "large-v3",
            DisplayName = "Large v3 (Maximale Präzision)",
            FileName = "ggml-large-v3.bin",
            DownloadUrl = "https://huggingface.co/ggerganov/whisper.cpp/resolve/main/ggml-large-v3.bin",
            ExpectedSizeMb = 3095,
            QualityBadge = "Maximal (DE / TR / EN + Akzente)",
            Recommendation = "Höchste Erkennungsqualität auch bei schwierigen Akzenten oder Fachsprache."
        }
    ];

    public static WhisperModelInfo? FindById(string? id)
    {
        if (string.IsNullOrWhiteSpace(id))
        {
            return null;
        }

        return Catalog.FirstOrDefault(m => m.Id.Equals(id, StringComparison.OrdinalIgnoreCase));
    }
}

public sealed record TranscriptionRecord(
    DateTime Timestamp,
    string Text,
    string DetectedLanguage,
    double AudioDurationSeconds,
    long TranscriptionMs,
    string ModelId,
    string BackendUsed)
{
    public string TimeFormatted => Timestamp.ToString("HH:mm:ss");
    public string LanguageDisplay => string.IsNullOrWhiteSpace(DetectedLanguage)
        ? "—"
        : DetectedLanguage.ToUpperInvariant();
    public string MetaSummary => $"{TimeFormatted} · {LanguageDisplay} · {TranscriptionMs} ms ({BackendUsed})";
}

public sealed record ModelDownloadProgress(
    string ModelId,
    long BytesDownloaded,
    long? TotalBytes,
    double ProgressPercent,
    double SpeedMbps);
