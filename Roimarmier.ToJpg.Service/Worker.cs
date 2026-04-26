using System.Collections.Concurrent;
using System.Threading.Channels;
using ImageMagick;
using Microsoft.Extensions.Options;

namespace Roimarmier.ToJpg.Service;

public sealed class Worker(ILogger<Worker> logger, IOptions<ToJpgSettings> options) : BackgroundService
{
    private readonly ToJpgSettings _cfg = options.Value;
    private readonly Channel<string> _queue = Channel.CreateUnbounded<string>(
        new UnboundedChannelOptions { SingleWriter = false, SingleReader = false, AllowSynchronousContinuations = false });
    private readonly ConcurrentDictionary<string, byte> _pending = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<FileSystemWatcher> _watchers = [];

    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        var paths = _cfg.WatchPaths
            .Select(p => Environment.ExpandEnvironmentVariables(p))
            .Select(Path.GetFullPath)
            .Where(Directory.Exists)
            .Distinct()
            .ToList();

        if (paths.Count == 0)
        {
            logger.LogWarning("No valid WatchPaths configured — service is idle");
            await Task.Delay(Timeout.Infinite, ct).ConfigureAwait(false);
            return;
        }

        foreach (var path in paths)
            SetupWatcher(path);

        var consumers = Enumerable
            .Range(0, _cfg.MaxConcurrentConversions)
            .Select(_ => Task.Run(() => ConsumeAsync(ct), ct))
            .ToArray();

        logger.LogInformation("Starting initial scan of {Count} path(s)", paths.Count);
        await ScanAsync(paths, ct).ConfigureAwait(false);
        logger.LogInformation("Initial scan complete");

        await Task.WhenAll(consumers).ConfigureAwait(false);
    }

    private void SetupWatcher(string path)
    {
        var watcher = new FileSystemWatcher(path)
        {
            // Watch all files — filter by extension in handler (FileSystemWatcher is case-sensitive on Linux)
            Filter = "*",
            IncludeSubdirectories = true,
            NotifyFilter = NotifyFilters.FileName | NotifyFilters.LastWrite,
            EnableRaisingEvents = true,
        };

        watcher.Created += OnFileEvent;
        watcher.Changed += OnFileEvent;
        watcher.Renamed += OnRenamed;
        watcher.Error += OnWatcherError;

        _watchers.Add(watcher);
        logger.LogInformation("Watching: {Path}", path);
    }

    private void OnFileEvent(object _, FileSystemEventArgs e)
    {
        if (IsHeic(e.FullPath))
            Enqueue(e.FullPath);
    }

    private void OnRenamed(object _, RenamedEventArgs e)
    {
        if (IsHeic(e.FullPath))
            Enqueue(e.FullPath);
    }

    private void OnWatcherError(object _, ErrorEventArgs e) =>
        logger.LogWarning(e.GetException(), "FileSystemWatcher error");

    private void Enqueue(string path)
    {
        // ConcurrentDictionary prevents queueing the same file multiple times
        if (_pending.TryAdd(path, 0))
            _queue.Writer.TryWrite(path);
    }

    private async Task ScanAsync(IEnumerable<string> paths, CancellationToken ct)
    {
        await Task.Run(() =>
        {
            foreach (var root in paths)
                ScanDirectory(root);
        }, ct).ConfigureAwait(false);
    }

    private void ScanDirectory(string root)
    {
        try
        {
            foreach (var entry in Directory.EnumerateFileSystemEntries(root))
            {
                if (Directory.Exists(entry))
                    ScanDirectory(entry);
                else if (IsHeic(entry))
                    Enqueue(entry);
            }
        }
        catch (UnauthorizedAccessException)
        {
            logger.LogDebug("Access denied: {Path}", root);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Error scanning {Path}", root);
        }
    }

    private async Task ConsumeAsync(CancellationToken ct)
    {
        await foreach (var filePath in _queue.Reader.ReadAllAsync(ct).ConfigureAwait(false))
        {
            try
            {
                // Settle delay: let the file writer finish before reading
                await Task.Delay(_cfg.SettleDelayMs, ct).ConfigureAwait(false);
                await ConvertAsync(filePath, ct).ConfigureAwait(false);
            }
            finally
            {
                _pending.TryRemove(filePath, out _);
            }
        }
    }

    private async Task ConvertAsync(string heicPath, CancellationToken ct)
    {
        var jpgPath = Path.ChangeExtension(heicPath, ".jpg");

        if (!File.Exists(heicPath))
            return;

        if (File.Exists(jpgPath))
        {
            logger.LogDebug("Skipping {File} — JPG already exists", Path.GetFileName(heicPath));
            return;
        }

        logger.LogInformation("Converting: {File}", heicPath);

        try
        {
            await Task.Run(() =>
            {
                using var image = new MagickImage(heicPath);

                // Resize to fit within MaxWidth×MaxHeight, preserve ratio, never upscale
                image.Resize(new MagickGeometry((uint)_cfg.MaxWidth, (uint)_cfg.MaxHeight)
                {
                    IgnoreAspectRatio = false,
                    Greater = true,
                });

                image.Quality = (uint)_cfg.JpgQuality;
                image.Format = MagickFormat.Jpg;
                image.Write(jpgPath);
            }, ct).ConfigureAwait(false);

            logger.LogInformation("Done: {File}", Path.GetFileName(jpgPath));

            if (_cfg.DeleteOriginal)
            {
                if (IsJpgReadable(jpgPath))
                {
                    File.Delete(heicPath);
                    logger.LogInformation("Deleted original: {File}", Path.GetFileName(heicPath));
                }
                else
                {
                    logger.LogError(
                        "JPG is unreadable after conversion — original kept: {File}",
                        Path.GetFileName(heicPath));
                    TryDelete(jpgPath);
                }
            }
        }
        catch (OperationCanceledException)
        {
            TryDelete(jpgPath);
            throw;
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Failed to convert: {File}", heicPath);
            TryDelete(jpgPath);
        }
    }

    private static bool IsJpgReadable(string path)
    {
        try
        {
            if (!File.Exists(path) || new FileInfo(path).Length == 0)
                return false;

            using var check = new MagickImage(path);
            return check.Width > 0 && check.Height > 0;
        }
        catch
        {
            return false;
        }
    }

    private static bool IsHeic(string path) =>
        path.EndsWith(".heic", StringComparison.OrdinalIgnoreCase) ||
        path.EndsWith(".heif", StringComparison.OrdinalIgnoreCase);

    private static void TryDelete(string path)
    {
        try { File.Delete(path); } catch { /* best effort */ }
    }

    public override void Dispose()
    {
        _queue.Writer.TryComplete();
        foreach (var w in _watchers)
            w.Dispose();
        base.Dispose();
    }
}
