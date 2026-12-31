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
    private string _what = "", _where = "";

    public MainWindow(Planner planner, Connection? connection = null, Updates? updates = null)
    {
        (_planner, _connection, _updates) = (planner, connection, updates);
        if (connection is not null)
            connection.Changed += Draw;
        Title = "Pensum";
        (Width, Height, MinWidth, MinHeight) = (1140, 780, 760, 520);
        Icon = new WindowIcon(Avalonia.Platform.AssetLoader.Open(new Uri("avares://Pensum/Assets/icon.png")));
        FrameWindow();
        FollowDrags();
        _planner.NewDay();
        _planner.Changed += Draw;
        KeyDown += (_, e) =>
        {
            if (e.Key != Key.Escape)
                return;
            // What is open closes first, and only then does focus mode end.
            if (_dialog != Dialog.None)
                _dialog = Dialog.None;
            else if (_open is not null || _cameUp || _help != Help.None)
                (_open, _cameUp, _help) = (null, false, Help.None);
            else if (_planner.Plan.Ask != Core.Ask.Nothing)
                _planner.Asked();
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

        _bar.Child = TopBar();
        _page = new Panel();
        var whole = new Panel { Children = { _page } };
        if (_updates is not null)
            whole.Children.Add(_whatsNew = new(_updates, NewVersions()));
        _whole.Content = whole;
        Draw();
    }

    internal void Go(Tab tab)
    {
        (_tab, _open, _cameUp, _help, _waitFor, _dialog, _showDone) = (tab, null, false, Help.None, null, Dialog.None, false);
        _planner.Forget();
        Draw();
    }

    private void Draw()
    {
        _tabs.Children.Clear();
        foreach (var (tab, name) in new[] { (Tab.Day, T("Day", "Tag")), (Tab.Week, T("Week", "Woche")), (Tab.Backlog, "Backlog") })
        {
            var count = tab switch
            {
                Tab.Day => _planner.Day.Count(i => !i.Done && i.Colleague is null),
                Tab.Week => _planner.Plan.Items.Count(i => i.Place != Place.Backlog && !i.Done),
                _ => _planner.Plan.Items.Count(i => i.Place == Place.Backlog && !i.Done),
            };
            var words = Row(6, new TextBlock { Text = name });
            if (count > 0)
                words.Children.Add(new TextBlock { Text = count.ToString() }.Paint(TextBlock.ForegroundProperty, "Dim"));
            var button = Button("Tab" + tab, words, () => Go(tab));
            (button.MinHeight, button.Padding) = (32, new(11, 3));
            if (tab == _tab)
            {
                button.FontWeight = FontWeight.SemiBold;
                button.Paint(Avalonia.Controls.Button.BackgroundProperty, "Bg");
            }
            else
                (button.Background, button.BorderBrush) = (Brushes.Transparent, Brushes.Transparent);
            // Dragged onto a tab, an item moves to that page.
            Zone(button, i => _planner.Move(i, tab switch { Tab.Day => Place.Today, Tab.Week => Place.Week, _ => Place.Backlog }));
            _tabs.Children.Add(button);
        }

        // Nothing to focus on ends focus mode.
        _focus &= _planner.Now is not null;
        // The bar steps back until you point at it.
        (_bar.Child as Control)?.Classes.Set("dim", Focused);
        if (_tab == Tab.Settings)
            _cog.Paint(Avalonia.Controls.Button.BackgroundProperty, "Bg");
        else
            _cog.Background = Brushes.Transparent;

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
        _deck?.Refresh();
        if (!_planner.Plan.Welcomed)
            _page.Children.Add(Welcome());
        else if (Asking() is { } ask)
            _page.Children.Add(ask);
        else if (!Focused && ApprovalPopup() is { } popup)
            _page.Children.Add(popup);
        if (_open is not null && _planner.Find(_open.Id) is not null)
            _page.Children.Add(Details(_open));
        if (_dialog != Dialog.None && _tab is Tab.Backlog or Tab.Settings)
            _page.Children.Add(ListDialog());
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
    /// <summary>You asked to see what is behind the finished day.</summary>
    private bool _showDone;

    private bool Focused => _focus && _tab == Tab.Day && _help == Help.None;

    private static IEnumerable<ScrollViewer> Scrolls(Control root) => root switch
    {
        ScrollViewer s => [s],
        Panel p => p.Children.SelectMany(Scrolls),
        Border { Child: { } c } => Scrolls(c),
        _ => [],
    };

    private static ScrollViewer Scroll(string name, Control content) => new() { Name = name, Content = content, HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled };
}
