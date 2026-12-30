using System.Diagnostics;
using System.IO.Pipes;
using Avalonia;
using Avalonia.Controls;

namespace Pensum;

internal static class Program
{
    /// <summary>PENSUM_DATA points the app at another folder, for trying things out.</summary>
    public static string DataFolder { get; } = Environment.GetEnvironmentVariable("PENSUM_DATA") is { Length: > 0 } folder
        ? folder : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Pensum");

    private const string PipeName = "Pensum.Show";
    /// <summary>What autostart passes.</summary>
    public const string Background = "--background";

    /// <summary>The version typed into the Release workflow, which hands it to the build.</summary>
    public static Version Version { get; } = typeof(Program).Assembly.GetName().Version ?? new();

    [STAThread]
    public static int Main(string[] args)
    {
        // Started by the installer: on its own, because the installer waits for this process to end.
        if (args.Contains("--installed"))
        {
            Process.Start(new ProcessStartInfo(Environment.ProcessPath!) { UseShellExecute = true });
            return 0;
        }
        if (args.Contains("--uninstall"))
        {
            new Autostart().On = false;
            return 0;
        }
        // A second start would write over what the first one saves.
        Directory.CreateDirectory(DataFolder);
        FileStream only;
        try
        {
            only = new(Path.Combine(DataFolder, "running.lock"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
        }
        catch (IOException)
        {
            // It runs already: show that window instead.
            ShowTheOther();
            return 0;
        }
        using (only)
#pragma warning disable AVALONIA_X11_CSD // The title bar needs it on Linux. Without it the window has the normal one of the desktop.
            return AppBuilder.Configure<App>().UsePlatformDetect().With(new X11PlatformOptions { EnableDrawnDecorations = true }).StartWithClassicDesktopLifetime(args);
#pragma warning restore AVALONIA_X11_CSD
    }

    private static void ShowTheOther()
    {
        try
        {
            using var pipe = new NamedPipeClientStream(".", PipeName, PipeDirection.Out, PipeOptions.CurrentUserOnly);
            pipe.Connect(2000);
        }
        catch (Exception e) when (e is TimeoutException or IOException or UnauthorizedAccessException)
        {
            // Then there is nothing to show.
        }
    }

    /// <summary>Calls <paramref name="show"/> whenever the app is started a second time.</summary>
    public static async Task ListenForSecondStart(Action show)
    {
        while (true)
        {
            try
            {
                using var pipe = new NamedPipeServerStream(PipeName, PipeDirection.In, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
                await pipe.WaitForConnectionAsync();
                show();
            }
            catch (IOException)
            {
                await Task.Delay(5000);
            }
        }
    }
}
