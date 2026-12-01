using System.Diagnostics;
using System.IO;
using System.Net.Http;
using WhisperBarWin.Models;

namespace WhisperBarWin.Services;

public sealed class ModelManagerService
{
    private readonly string _modelsDirectory;
    private static readonly HttpClient SharedHttpClient = new()
    {
        Timeout = TimeSpan.FromMinutes(30)
    };

    static ModelManagerService()
    {
        SharedHttpClient.DefaultRequestHeaders.UserAgent.ParseAdd("WhisperBarWin/1.0");
    }

    public ModelManagerService(string modelsDirectory)
    {
        _modelsDirectory = modelsDirectory;
        Directory.CreateDirectory(_modelsDirectory);
    }

    public string ModelsDirectory => _modelsDirectory;

    public string GetModelPath(WhisperModelInfo model) =>
        Path.Combine(_modelsDirectory, model.FileName);

    public string? GetInstalledModelPath(string modelId)
    {
        var info = WhisperModelInfo.FindById(modelId);
        if (info is not null)
        {
            var path = GetModelPath(info);
            return File.Exists(path) && new FileInfo(path).Length > 1024 * 1024 ? path : null;
        }

        // Unterstützt auch benutzerdefinierte lokale .bin-Dateien
        var customPath = Path.Combine(_modelsDirectory, modelId);
        if (File.Exists(customPath))
        {
            return customPath;
        }

        return null;
    }

    public bool IsModelInstalled(WhisperModelInfo model) =>
        GetInstalledModelPath(model.Id) is not null;

    public long GetInstalledSizeBytes(WhisperModelInfo model)
    {
        var path = GetModelPath(model);
        return File.Exists(path) ? new FileInfo(path).Length : 0;
    }

    public string? GetAnyInstalledModelId()
    {
        foreach (var model in WhisperModelInfo.Catalog)
        {
            if (IsModelInstalled(model))
            {
                return model.Id;
            }
        }

        return null;
    }

    public async Task<string> DownloadModelAsync(
        WhisperModelInfo model,
        IProgress<ModelDownloadProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        Directory.CreateDirectory(_modelsDirectory);

        var targetPath = GetModelPath(model);
        var partPath = targetPath + ".part";

        try
        {
            using var response = await SharedHttpClient.GetAsync(
                model.DownloadUrl,
                HttpCompletionOption.ResponseHeadersRead,
                cancellationToken);

            response.EnsureSuccessStatusCode();

            var totalBytes = response.Content.Headers.ContentLength;
            await using var sourceStream = await response.Content.ReadAsStreamAsync(cancellationToken);
            await using (var destinationStream = new FileStream(
                partPath,
                FileMode.Create,
                FileAccess.Write,
                FileShare.None,
                bufferSize: 131072,
                useAsync: true))
            {
                var buffer = new byte[131072];
                long downloaded = 0;
                var sw = Stopwatch.StartNew();
                var lastReportMs = 0L;

                int bytesRead;
                while ((bytesRead = await sourceStream.ReadAsync(buffer, cancellationToken)) > 0)
                {
                    await destinationStream.WriteAsync(buffer.AsMemory(0, bytesRead), cancellationToken);
                    downloaded += bytesRead;

                    if (sw.ElapsedMilliseconds - lastReportMs >= 120 || (totalBytes.HasValue && downloaded >= totalBytes.Value))
                    {
                        lastReportMs = sw.ElapsedMilliseconds;
                        var elapsedSec = Math.Max(0.05, sw.Elapsed.TotalSeconds);
                        var speedMbps = (downloaded / (1024.0 * 1024.0)) / elapsedSec;
                        var pct = totalBytes is > 0
                            ? Math.Clamp((downloaded * 100.0) / totalBytes.Value, 0.0, 100.0)
                            : 0.0;

                        progress?.Report(new ModelDownloadProgress(
                            model.Id,
                            downloaded,
                            totalBytes,
                            pct,
                            speedMbps));
                    }
                }
            }

            // Mindestens 10 MB Plausibilitätsprüfung (verhindert HTML-Fehlerseiten als Modell)
            var fileLen = new FileInfo(partPath).Length;
            if (fileLen < 10 * 1024 * 1024)
            {
                throw new InvalidOperationException("Heruntergeladene Modelldatei ist unerwartet klein oder unvollständig.");
            }

            File.Move(partPath, targetPath, overwrite: true);
            return targetPath;
        }
        catch
        {
            try
            {
                if (File.Exists(partPath))
                {
                    File.Delete(partPath);
                }
            }
            catch
            {
                // Ignorieren
            }

            throw;
        }
    }

    public string ImportLocalModelFile(string sourceFilePath, WhisperModelInfo? targetCatalogModel = null)
    {
        if (!File.Exists(sourceFilePath))
        {
            throw new FileNotFoundException("Modelldatei nicht gefunden.", sourceFilePath);
        }

        Directory.CreateDirectory(_modelsDirectory);
        var fileName = targetCatalogModel?.FileName ?? Path.GetFileName(sourceFilePath);
        var destination = Path.Combine(_modelsDirectory, fileName);

        if (!string.Equals(Path.GetFullPath(sourceFilePath), Path.GetFullPath(destination), StringComparison.OrdinalIgnoreCase))
        {
            File.Copy(sourceFilePath, destination, overwrite: true);
        }

        return destination;
    }

    public void DeleteModel(WhisperModelInfo model)
    {
        var path = GetModelPath(model);
        if (File.Exists(path))
        {
            File.Delete(path);
        }
    }
}
