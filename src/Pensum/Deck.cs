using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Pensum.Core;
using Pensum.Core.Dockhand;
using static Pensum.Core.Texts;
using static Pensum.Look;

namespace Pensum;

/// <summary>What keys on a deck can do in the window, and the switch for them.</summary>
internal sealed partial class MainWindow : IDeckHost
{
    private DeckLink? _deck;

    public DeckLink? Deck
    {
        get => _deck;
        set
        {
            _deck = value;
            if (value is not null)
                value.StateChanged += () =>
                {
                    if (_tab == Tab.Settings || Focused)
                        Draw();
                };
            Draw();
        }
    }

    bool IDeckHost.InFocus => _focus;

    void IDeckHost.ToggleFocus()
    {
        if (!_focus && _planner.Now is null)
            return;
        var on = !_focus;
        _dialog = Dialog.None;
        (_tab, _open, _cameUp, _help, _focus) = (Tab.Day, null, false, Help.None, on);
        Draw();
        if (on)
            Front();
    }

    void IDeckHost.Open()
    {
        (_tab, _open, _help) = (Tab.Day, null, Help.None);
        Draw();
        Front();
    }

    void IDeckHost.CameUp()
    {
        (_tab, _open, _help, _cameUp) = (Tab.Day, null, Help.None, true);
        Draw();
        Front();
    }

    void IDeckHost.Thought()
    {
        Front();
        Dispatcher.UIThread.Post(() => this.GetVisualDescendants().OfType<TextBox>().FirstOrDefault(b => b.Name == "Thought")?.Focus(), DispatcherPriority.Input);
    }

    private void Front()
    {
        if (WindowState == WindowState.Minimized)
            WindowState = WindowState.Normal;
        Show();
        Activate();
    }

    private CheckBox DeckSwitch(string name, string text, bool on, Action<bool> set)
    {
        var box = new CheckBox { Name = name, Content = text, IsChecked = on };
        box.IsCheckedChanged += (_, _) =>
        {
            if (box.IsChecked is not { } wanted || wanted == on)
                return;
            on = wanted;
            set(wanted);
            _planner.Save();
            _deck?.Refresh();
        };
        return box;
    }

    private Control DeckSection(DeckLink deck)
    {
        var heading = Heading(T("Keys on your deck", "Tasten auf deinem Deck"), 20);
        heading.Margin = new(0, 26, 0, 4);
        var on = new CheckBox { Name = "Dockhand", Content = T("Control Pensum from my deck", "Pensum von meinem Deck aus steuern"), IsChecked = deck.Enabled };
        on.IsCheckedChanged += (_, _) =>
        {
            if (on.IsChecked is { } wanted && wanted != deck.Enabled)
                deck.SetEnabled(wanted);
        };
        var column = Column(8, heading, Label(T("Keys for the current item, focus mode and the rest of your day, through Dockhand on this computer.",
            "Tasten für den aktuellen Eintrag, den Fokusmodus und den Rest deines Tages, über Dockhand auf diesem Computer."), color: "Dim"), on);
        if (deck.Enabled)
        {
            column.Children.Add(DeckSwitch("Visits", T("The otters visit each other in focus mode", "Im Fokusmodus besuchen sich die Otter"), _planner.Plan.DeckVisits, v => _planner.Plan.DeckVisits = v));
            column.Children.Add(DeckSwitch("Quiet", T("Fade the keys of other apps in focus mode", "Im Fokusmodus die Tasten anderer Apps abdunkeln"), _planner.Plan.DeckQuiet, v => _planner.Plan.DeckQuiet = v));
        }
        var (text, color) = deck.State switch
        {
            DeckState.Searching => (T("Dockhand isn't running. The keys work as soon as it is.", "Dockhand läuft nicht. Sobald es läuft, funktionieren die Tasten."), "Dim"),
            DeckState.Asking => (T("Dockhand asks if Pensum may connect. Choose Yes there.", "Dockhand fragt, ob sich Pensum verbinden darf. Wähl dort Ja."), "Accent"),
            DeckState.Connected => (T("Connected. The keys are in Dockhand's editor under Pensum.", "Verbunden. Die Tasten findest du im Editor von Dockhand unter Pensum."), "Accent"),
            DeckState.Refused => (T("Dockhand didn't allow it. Wait a minute, then switch it on to ask again.", "Dockhand hat es nicht erlaubt. Warte eine Minute und schalte es ein, um noch einmal zu fragen."), "Over"),
            _ => ("", "Dim"),
        };
        if (text.Length > 0)
        {
            var state = Label(text, 14, FontWeight.Medium, color);
            state.Name = "DockhandState";
            column.Children.Add(state);
        }
        return column;
    }
}
