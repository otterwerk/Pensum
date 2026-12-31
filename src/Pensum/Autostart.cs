using Microsoft.Win32;
using OtterKit;

namespace Pensum;

/// <summary>Whether Pensum starts when you sign in.</summary>
internal interface IStartup
{
    bool On { get; set; }
}

/// <summary>For the current user only: the Run key on Windows, an autostart entry on Linux. Pensum starts minimized.</summary>
internal sealed class Autostart : IStartup
{
    private const string Key = @"Software\Microsoft\Windows\CurrentVersion\Run";

    private static string Command() => AppStart.Command(Program.Background, otherwise: "pensum", alwaysQuoted: true);

    private static LinuxAutostart Linux { get; } = new("pensum", "Pensum", "io.github.otterwerk.Pensum", Command);

    public static bool Available => OperatingSystem.IsWindows() || OperatingSystem.IsLinux();

    public bool On
    {
        get
        {
            if (OperatingSystem.IsWindows())
            {
                using var key = Registry.CurrentUser.OpenSubKey(Key);
                return key?.GetValue("Pensum") is not null;
            }
            return OperatingSystem.IsLinux() && Linux.IsOn;
        }
        set
        {
            if (OperatingSystem.IsWindows())
            {
                using var key = Registry.CurrentUser.CreateSubKey(Key);
                if (value)
                    key.SetValue("Pensum", Command());
                else
                    key.DeleteValue("Pensum", false);
            }
            else if (OperatingSystem.IsLinux())
            {
                if (value)
                    Linux.Enable();
                else
                    Linux.Disable();
            }
        }
    }
}
