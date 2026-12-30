using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Pensum.Core;
using OtterKit;
using OtterKit.Ui;
using static Pensum.Core.Texts;
using static Pensum.Look;

namespace Pensum;

internal enum Tab { Day, Week, Backlog, Settings }

/// <summary>One window with four pages. What changes in the plan is drawn anew.</summary>
internal sealed partial class MainWindow : Window
{
    private readonly Planner _planner;
    private readonly ContentControl _whole = new();
    private Panel _page = new();
    private StackPanel _tabs = new();
    private Tab _tab = Tab.Day;
    private string _list = Lists.Next;
    private readonly Connection? _connection;
    private readonly Updates? _updates;
    private UpdateLine? _updateLine;
    private WhatsNewView? _whatsNew;
    private Item? _open;
    private bool _cameUp;
    private bool _focus;
    private Border _nav = new();
    private LayoutTransformControl _navSize = new();
    private string _what = "", _where = "";

    public MainWindow(Planner planner, Connection? connection = null, Updates? updates = null)
    {
        (_planner, _connection, _updates) = (planner, connection, updates);
        if (connection is not null)
            connection.Changed += Draw;
        Title = "Pensum";
        (Width, Height, MinWidth, MinHeight) = (1140, 780, 760, 520);
        Icon = new WindowIcon(Avalonia.Platform.AssetLoader.Open(new Uri("avares://Pensum/Assets/icon.png")));
        var (bar, inside) = TitleBar.Add(this, _whole, new Panel());
        bar.Paint(Border.BackgroundProperty, "Mist");
        inside.Paint(Panel.BackgroundProperty, "Bg");
        _planner.NewDay();
        _planner.Changed += Draw;
        KeyDown += (_, e) =>
        {
            if (e.Key != Key.Escape)
                return;
            // What is open closes first, and only then does focus mode end.
            if (_open is not null || _cameUp || _help != Help.None)
                (_open, _cameUp, _help) = (null, false, Help.None);
            else if (_focus && _tab == Tab.Day)
                _focus = false;
            else
                return;
            Draw();
        };
        Closing += (_, _) => WriteNotes();
        Build();
    }

    /// <summary>Everything, after the language or the look changed.</summary>
    private void Build()
    {
        Texts.Use(_planner.Plan.Language);
        if (Application.Current is { } app)
            app.RequestedThemeVariant = _planner.Plan.Look switch { "Light" => ThemeVariant.Light, "Dark" => ThemeVariant.Dark, _ => ThemeVariant.Default };

        _tabs = Row(4);
        var thought = new TextBox { Name = "Thought", PlaceholderText = T("What's on your mind?", "Was geht dir durch den Kopf?"), MaxWidth = 420, HorizontalAlignment = HorizontalAlignment.Right, Width = 340 }
            .Say(T("New thought", "Neuer Gedanke"));
        void Keep()
        {
            if (_planner.Think(thought.Text ?? "") is not null)
                thought.Text = "";
        }
        thought.KeyDown += (_, e) => { if (e.Key == Key.Enter) Keep(); };
        var save = Button("Keep", T("Save", "Merken"), Keep, main: true);

        var brand = Row(9, new Mark(32), Heading("Pensum", 22));
        brand.Margin = new(0, 0, 14, 0);
        brand.VerticalAlignment = VerticalAlignment.Center;
        var nav = new DockPanel { Margin = new(18, 9) };
        DockPanel.SetDock(brand, Dock.Left);
        DockPanel.SetDock(_tabs, Dock.Left);
        DockPanel.SetDock(save, Dock.Right);
        save.Margin = new(8, 0, 0, 0);
        thought.Margin = new(16, 0, 0, 0);
        nav.Children.AddRange([brand, _tabs, save]);
        _updateLine = null;
        _whatsNew = null;
        if (_updates is not null)
        {
            _updateLine = new(_updates, NewVersions(), PlacementMode.BottomEdgeAlignedRight) { Margin = new(8, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
            DockPanel.SetDock(_updateLine, Dock.Right);
            nav.Children.Add(_updateLine);
        }
        nav.Children.Add(thought);
        _navSize = new() { Child = nav };
        _nav = new Border { Child = _navSize }.Paint(Border.BackgroundProperty, "Mist");
        DockPanel.SetDock(_nav, Dock.Top);
        _page = new Panel();
        var whole = new Panel { Children = { new DockPanel { Children = { _nav, _page } } } };
        if (_updates is not null)
            whole.Children.Add(_whatsNew = new(_updates, NewVersions()));
        _whole.Content = whole;
        Draw();
    }

    internal void Go(Tab tab)
    {
        (_tab, _open, _cameUp, _help, _waitFor) = (tab, null, false, Help.None, null);
        _planner.Forget();
        Draw();
    }

    private void Draw()
    {
        _tabs.Children.Clear();
        foreach (var (tab, name) in new[] { (Tab.Day, T("Day", "Tag")), (Tab.Week, T("Week", "Woche")), (Tab.Backlog, "Backlog"), (Tab.Settings, T("Settings", "Einstellungen")) })
        {
            var count = tab switch
            {
                Tab.Day => _planner.Day.Count(i => !i.Done && i.Colleague is null),
                Tab.Week => _planner.Plan.Items.Count(i => i.Place != Place.Backlog && !i.Done),
                Tab.Backlog => _planner.Plan.Items.Count(i => i.Place == Place.Backlog && !i.Done),
                _ => 0,
            };
            var button = Button("Tab" + tab, count > 0 ? $"{name}  {count}" : name, () => Go(tab));
            button.BorderThickness = new(0);
            if (tab == _tab)
            {
                button.FontWeight = FontWeight.Medium;
                button.Paint(Avalonia.Controls.Button.BackgroundProperty, "Bg");
            }
            else
                button.Background = Brushes.Transparent;
            // Dragged onto a tab, an item moves to that page.
            if (tab is not Tab.Settings)
                Zone(button, i => _planner.Move(i, tab switch { Tab.Day => Place.Today, Tab.Week => Place.Week, _ => Place.Backlog }));
            _tabs.Children.Add(button);
        }

        // Nothing to focus on ends focus mode.
        _focus &= _planner.Now is not null;
        _nav.Classes.Set("dim", Focused);
        // And smaller, which leaves the item more room.
        if (Focused != _navSize.LayoutTransform is ScaleTransform)
            _navSize.LayoutTransform = Focused ? new ScaleTransform(.75, .75) : null;

        // Where you are typing stays where you are typing.
        var typing = FocusManager?.GetFocusedElement() as TextBox;
        var (field, caret) = typing is not null && _page.IsVisualAncestorOf(typing) ? (typing.Name, typing.CaretIndex) : (null, 0);
        // Keeps the place in a long list
        var offsets = Scrolls(_page).Select(s => (s.Name, s.Offset)).ToList();
        var view = _tab switch { Tab.Day => DayPage(), Tab.Week => WeekPage(), Tab.Backlog => BacklogPage(), _ => SettingsPage() };
        if (Notice() is { } notice)
        {
            DockPanel.SetDock(notice, Dock.Top);
            view = new DockPanel { Children = { notice, view } };
        }
        if (UndoLine() is { } undo)
        {
            DockPanel.SetDock(undo, Dock.Bottom);
            view = new DockPanel { Children = { undo, view } };
        }
        _page.Children.Clear();
        _page.Children.Add(view);
        if (!_planner.Plan.Welcomed)
            _page.Children.Add(Welcome());
        if (_open is not null && _planner.Find(_open.Id) is not null)
            _page.Children.Add(Details(_open));
        foreach (var scroll in Scrolls(_page))
            if (offsets.FirstOrDefault(o => o.Name == scroll.Name) is { Name: not null } old)
                scroll.Offset = old.Offset;
        if (field is not null)
            Dispatcher.UIThread.Post(() =>
            {
                if (_page.GetVisualDescendants().OfType<TextBox>().FirstOrDefault(b => b.Name == field) is not { } again)
                    return;
                again.Focus();
                again.CaretIndex = Math.Min(caret, again.Text?.Length ?? 0);
            }, DispatcherPriority.Input);
    }

    /// <summary>Focus mode as you see it: help with the day is shown in full.</summary>
    private bool Focused => _focus && _tab == Tab.Day && _help == Help.None;

    /// <summary>Faint in focus mode, and back in full while you point at it or type in it.</summary>
    private Control Dimmed(Control control)
    {
        if (!Focused)
            return control;
        control.Classes.Add("dim");
        // Without a background the gaps between its parts would not count as pointing at it.
        if (control is Panel { Background: null } panel)
            panel.Background = Brushes.Transparent;
        return control;
    }

    private static IEnumerable<ScrollViewer> Scrolls(Control root) => root switch
    {
        ScrollViewer s => [s],
        Panel p => p.Children.SelectMany(Scrolls),
        Border { Child: { } c } => Scrolls(c),
        _ => [],
    };

    private static ScrollViewer Scroll(string name, Control content) => new() { Name = name, Content = content, HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled };
}
