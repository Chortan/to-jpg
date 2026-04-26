namespace Roimarmier.ToJpg.Service;

public sealed class ToJpgSettings
{
    public const string Section = "ToJpg";

    public List<string> WatchPaths { get; set; } = [];
    public int JpgQuality { get; set; } = 90;
    public bool DeleteOriginal { get; set; } = false;
    public int MaxConcurrentConversions { get; set; } = 2;

    // Bounding box for resize — image is shrunk to fit, aspect ratio preserved, never upscaled
    public int MaxWidth { get; set; } = 1920;
    public int MaxHeight { get; set; } = 1080;

    // Delay (ms) before processing a file after detection, to let writers finish
    public int SettleDelayMs { get; set; } = 1500;
}
