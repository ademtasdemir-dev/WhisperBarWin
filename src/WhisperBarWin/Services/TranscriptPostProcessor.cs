using System.Text.RegularExpressions;

namespace WhisperBarWin.Services;

public static partial class TranscriptPostProcessor
{
    private static readonly string[] IgnoredExactArtifacts =
    [
        "[BLANK_AUDIO]",
        "(BLANK_AUDIO)",
        "[Silence]",
        "(Silence)",
        "[Stille]",
        "(Stille)",
        "[Music]",
        "(Music)",
        "[Musik]",
        "(Musik)",
        "[Müzik]",
        "(Müzik)",
        "[Applause]",
        "(Applause)",
        "Thank you.",
        "Vielen Dank.",
        "Untertitel der Amara.org-Community",
        "Untertitel von"
    ];

    public static string Clean(string? rawText, bool appendTrailingSpace = false)
    {
        if (string.IsNullOrWhiteSpace(rawText))
        {
            return string.Empty;
        }

        // Entferne bekannte Whisper-Stille-Tags in eckigen/runden Klammern
        var cleaned = BracketArtifactRegex().Replace(rawText, " ");
        cleaned = MultiWhitespaceRegex().Replace(cleaned, " ").Trim();

        if (string.IsNullOrWhiteSpace(cleaned))
        {
            return string.Empty;
        }

        foreach (var artifact in IgnoredExactArtifacts)
        {
            if (cleaned.Equals(artifact, StringComparison.OrdinalIgnoreCase))
            {
                return string.Empty;
            }
        }

        return appendTrailingSpace ? cleaned + " " : cleaned;
    }

    [GeneratedRegex(@"\[(BLANK_AUDIO|SILENCE|STILLE|MUSIC|MUSIK|MÜZİK|NOISE|INAUDIBLE|APPLAUSE|LAUGHTER)\]", RegexOptions.IgnoreCase)]
    private static partial Regex BracketArtifactRegex();

    [GeneratedRegex(@"\s+")]
    private static partial Regex MultiWhitespaceRegex();
}
