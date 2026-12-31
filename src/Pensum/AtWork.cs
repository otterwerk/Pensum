using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using OtterKit.App;
using static Pensum.Core.Texts;
using static Pensum.Look;

namespace Pensum;

/// <summary>What Feierabend tells Pensum: when you clock in, Calmilla asks about the day.</summary>
internal sealed partial class MainWindow
{
    /// <summary>Reads what Feierabend says, or null while it isn't running.</summary>
    internal Func<Clock?>? AtWork { get; set; }
    internal IStartup? Startup { get; set; }
    private bool _feierabend;

    /// <summary>Looks whether you clocked in. True when Calmilla has something to ask because of it.</summary>
    internal bool LookAtClock()
    {
        var clock = AtWork?.Invoke();
        var there = clock is not null;
        var changed = there != _feierabend;
        _feierabend = there;
        if (clock is { In: true } && clock.Day == _planner.Today && _planner.ClockedIn())
        {
            Go(Tab.Day);
            return true;
        }
        if (changed && _tab == Tab.Settings)
            Draw();
        return false;
    }

    private Control FeierabendSection()
    {
        var heading = Heading(T("With Feierabend", "Mit Feierabend"), 20);
        heading.Margin = new(0, 26, 0, 4);
        var otters = Row(4,
            new Image { Source = Otters.Calmilla("hello"), Width = 64, Height = 64, VerticalAlignment = VerticalAlignment.Bottom }.Say(T("Calmilla the otter", "Calmilla, der Otter")),
            new Image { Source = Otters.Helpmut, Width = 56, Height = 56, VerticalAlignment = VerticalAlignment.Bottom }.Say(T("Helpmut, the otter from Feierabend", "Helpmut, der Otter von Feierabend")));
        var on = new CheckBox { Name = "ClockIn", Content = T("Calmilla asks about your day when you clock in", "Calmilla fragt nach deinem Tag, wenn du einstempelst"), IsChecked = _planner.Plan.AskAtClockIn, IsEnabled = _feierabend };
        on.IsCheckedChanged += (_, _) => { _planner.Plan.AskAtClockIn = on.IsChecked == true; _planner.Save(); };
        var state = Label(!_feierabend ? T("Needs Feierabend running on this computer.", "Braucht Feierabend, das auf diesem Computer läuft.")
            : !_planner.Plan.CalmillaTalks ? T("Calmilla is not allowed to talk, so she won't ask.", "Calmilla darf nicht reden, also fragt sie nicht.")
            : T("Pensum has to be running too. Start it with the computer, above.", "Pensum muss dafür auch laufen. Lass es oben mit dem Computer starten."), 13, color: "Dim");
        state.Name = "FeierabendState";
        return Column(8, heading, otters, on, state);
    }
}
