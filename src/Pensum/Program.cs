using Avalonia;
using Avalonia.Controls;

namespace Pensum;

internal static class Program
{
    /// <summary>PENSUM_DATA points the app at another folder, for trying things out.</summary>
    public static string DataFolder { get; } = Environment.GetEnvironmentVariable("PENSUM_DATA") is { Length: > 0 } folder
        ? folder : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Pensum");

    [STAThread]
    public static int Main(string[] args)
    {
        // A second start would write over what the first one saves.
        Directory.CreateDirectory(DataFolder);
        FileStream only;
        try
        {
            only = new(Path.Combine(DataFolder, "running.lock"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
        }
        catch (IOException)
        {
            return 0;
        }
        using (only)
#pragma warning disable AVALONIA_X11_CSD // The title bar needs it on Linux. Without it the window has the normal one of the desktop.
            return AppBuilder.Configure<App>().UsePlatformDetect().With(new X11PlatformOptions { EnableDrawnDecorations = true }).StartWithClassicDesktopLifetime(args);
#pragma warning restore AVALONIA_X11_CSD
    }
}
