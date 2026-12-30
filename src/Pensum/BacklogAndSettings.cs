using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Pensum.Core;
using static Pensum.Core.Texts;
using static Pensum.Look;

namespace Pensum;

internal sealed partial class MainWindow
{
    private (string Name, string About) ListName(string list) => list switch
    {
        Lists.Next => (T("What's next", "Was ansteht"), T("Ready to be picked up", "Bereit zum Angehen")),
        Lists.Mine => (T("My assigned items", "Mir zugewiesen"), T("Assigned to you", "Dir zugewiesen")),
        Lists.Reviews => (T("Reviews for me", "Reviews für mich"), T("Pull requests", "Pull Requests")),
        Lists.Thoughts => (T("My thoughts", "Meine Gedanken"), T("Only you see these", "Siehst nur du")),
        _ when _planner.Plan.Releases.Find(r => r.Id == list) is { } release => (release.Name, T($"Release, due {release.Due:d}", $"Release, fällig am {release.Due:d}")),
        _ => _planner.Plan.Azure?.Queries.Find(q => q.Id == list) is { } query ? (query.Name, query.Project) : (list, ""),
    };

    private Control BacklogPage()
    {
        var lists = Column(4);
        if (!_planner.ShownLists.Contains(_list))
            _list = _planner.ShownLists.First();
        foreach (var source in _planner.ShownLists)
        {
            var (name, about) = ListName(source);
            var line = new DockPanel();
            var count = Label(_planner.Backlog(source).Count().ToString(), color: "Dim");
            DockPanel.SetDock(count, Dock.Right);
            line.Children.AddRange([count, Column(1, Label(name, 15, FontWeight.Medium), Label(about, 13, color: "Dim"))]);
            var button = Plain("List" + source, line, () => { _list = source; _open = null; Draw(); }).Say(name);
            (button.HorizontalAlignment, button.HorizontalContentAlignment, button.Padding) = (HorizontalAlignment.Stretch, HorizontalAlignment.Stretch, new(12, 8));
            if (source == _list)
                button.Paint(Avalonia.Controls.Button.BackgroundProperty, "Bg");
            lists.Children.Add(button);
        }
        var week = _planner.HoursThisWeek - _planner.PlannedThisWeek;
        foreach (var button in lists.Children.OfType<Button>())
            Zone(button, i => _planner.Move(i, Place.Backlog));
        var summary = Column(6, Label(T("This week", "Diese Woche"), 14, color: "Dim"),
            Label(week >= 0 ? T($"Room for {Hours(week)}", $"{Hours(week)} frei") : T($"{Hours(-week)} too much", $"{Hours(-week)} zu viel"), 18, FontWeight.Medium, week >= 0 ? "Ink" : "Over"),
            new Meter([.. _planner.WeekWork.Select(i => (i.Kind.ToString(), i.Hours))], _planner.HoursThisWeek));
        summary.Margin = new(12, 18, 12, 0);
        lists.Children.Add(summary);
        var side = new Border { Width = 250, Padding = new(12, 14), Child = Scroll("Lists", lists) }.Paint(Border.BackgroundProperty, "Soft");

        var rows = Column(7);
        var find = new TextBox { Name = "Find", Text = _find, PlaceholderText = T("Find", "Suchen"), Width = 220 }.Say(T("Find in all lists", "In allen Listen suchen"));
        var kinds = _planner.Plan.Items.Where(i => i.Place == Place.Backlog && !i.Done).Select(i => i.Kind).Distinct().Order().ToList();
        if (_only is { } gone && !kinds.Contains(gone))
            _only = null;
        var type = new ComboBox
        {
            Name = "Type", ItemsSource = kinds.Select(k => Name(k)).Prepend(T("All types", "Alle Typen")).ToList(),
            SelectedIndex = _only is { } only ? kinds.IndexOf(only) + 1 : 0, MinWidth = 160,
        }.Say(T("Type", "Typ"));
        // Only the rows are drawn anew, so the search field keeps the cursor.
        find.TextChanged += (_, _) => { _find = find.Text ?? ""; Rows(rows); };
        type.SelectionChanged += (_, _) => { _only = type.SelectedIndex > 0 ? kinds[type.SelectedIndex - 1] : null; Rows(rows); };
        Rows(rows);
        rows.Margin = new(24, 0, 24, 24);
        var tools = Row(8, type, find);
        tools.Margin = new(24, 14, 24, 8);
        tools.HorizontalAlignment = HorizontalAlignment.Right;
        var scroll = Scroll("Rows" + _list, rows);
        DockPanel.SetDock(tools, Dock.Top);
        var main = new DockPanel { Children = { tools, scroll } };
        Zone(main, i => _planner.Move(i, Place.Backlog));

        DockPanel.SetDock(side, Dock.Left);
        return new DockPanel { Children = { side, main } };
    }

    private string _find = "";
    private Kind? _only;

    private bool Hit(Item item) => (_only is null || item.Kind == _only)
        && (_find.Trim().Length == 0 || $"{item.Title} {item.Number} {item.Type} {item.Colleague}".Contains(_find.Trim(), StringComparison.CurrentCultureIgnoreCase));

    /// <summary>The chosen list, or what was found in all of them.</summary>
    private void Rows(StackPanel rows)
    {
        rows.Children.Clear();
        var searching = _find.Trim().Length > 0;
        var items = (searching ? _planner.ShownLists.SelectMany(_planner.Backlog).Distinct().OrderBy(i => i.Colleague is not null).ThenBy(i => i.Priority ?? 9) : _planner.Backlog(_list)).Where(Hit).ToList();
        rows.Children.Add(Heading(searching ? T("Found in all lists", "In allen Listen gefunden") : ListName(_list).Name, 22));
        if (!searching && _planner.Plan.Releases.Find(r => r.Id == _list) is { } due)
            rows.Children.Add(ReleaseCard(due));
        string? group = null;
        foreach (var item in items)
        {
            var name = item.Colleague is not null ? T("With colleagues", "Bei Kollegen")
                : item.Priority is { } p ? T($"Priority {p}", $"Priorität {p}")
                : searching || _list is not (Lists.Reviews or Lists.Thoughts) ? T("No priority", "Ohne Priorität") : null;
            if (name != group && name is not null)
                rows.Children.Add(Sub(group = name));
            rows.Children.Add(ItemRow(item, item.Colleague is not null ? [] :
                [("Today", T("Today", "Heute"), () => _planner.Move(item, Place.Today)), ("Week", T("This week", "Diese Woche"), () => _planner.Move(item, Place.Week))], check: false));
        }
        if (items.Count == 0)
            rows.Children.Add(Label(searching || _only is not null ? T("Nothing found.", "Nichts gefunden.") : T("This list is empty.", "Diese Liste ist leer."), color: "Dim"));
    }

    /// <summary>Everything about one item, over the right side of the page.</summary>
    private Control Details(Item item)
    {
        var close = Button("Close", "✕", () => { _open = null; Draw(); }).Say(T("Close", "Schließen"));
        var head = new DockPanel();
        DockPanel.SetDock(close, Dock.Right);
        head.Children.AddRange([close, Row(10, Sign(item.Kind), Label(Below(item), 15, FontWeight.Medium))]);
        var facts = new Grid { ColumnDefinitions = new("130,*"), RowSpacing = 9 };
        void Fact(string name, string value)
        {
            facts.RowDefinitions.Add(new(GridLength.Auto));
            var (left, right) = (Label(name, color: "Dim"), Label(value));
            Grid.SetRow(left, facts.RowDefinitions.Count - 1);
            Grid.SetRow(right, facts.RowDefinitions.Count - 1);
            Grid.SetColumn(right, 1);
            facts.Children.AddRange([left, right]);
        }
        if (item.Number is not null)
        {
            Fact(T("State", "Status"), item.State);
            Fact(T("Priority", "Priorität"), item.Priority?.ToString() ?? T("Not set", "Nicht gesetzt"));
            Fact(T("Assigned to", "Zugewiesen an"), item.Colleague ?? (item.Mine ? T("You", "Dir") : T("Nobody yet", "Noch niemandem")));
        }
        var content = Column(16, head, Heading(item.Title, 21), facts, Row(10, Label(T("Hours", "Stunden"), color: "Dim"), HoursChip(item)));
        var actions = new WrapPanel { ItemSpacing = 8, LineSpacing = 8 };
        if (item.Colleague is null)
        {
            if (item.Place != Place.Today)
                actions.Children.Add(Button("DetailsToday", T("Today", "Heute"), () => { _open = null; _planner.Move(item, Place.Today); }, main: true));
            if (item.Place != Place.Week)
                actions.Children.Add(Button("DetailsWeek", T("This week", "Diese Woche"), () => { _open = null; _planner.Move(item, Place.Week); }));
            if (item.Place != Place.Backlog)
                actions.Children.Add(Button("DetailsBack", T("Back to the backlog", "Zurück ins Backlog"), () => { _open = null; _planner.Move(item, Place.Backlog); }));
        }
        content.Children.Add(actions);
        content.Children.AddRange(MoreActions(item));
        content.Children.AddRange(AzureActions(item));
        var (steps, notes) = YourOwn(item, "Details");
        content.Children.AddRange([steps, notes]);
        foreach (var (name, value) in item.Fields)
            Fact(name, value);
        content.Children.AddRange(FromAzure(item));
        content.Margin = new(0, 0, 12, 0);
        var panel = new Border { Width = 440, HorizontalAlignment = HorizontalAlignment.Right, Padding = new(22, 14), BorderThickness = new(1, 0, 0, 0), BoxShadow = BoxShadows.Parse("-8 0 24 0 #30000000"), Child = Scroll("Details", content) };
        return panel.Paint(Border.BackgroundProperty, "Bg").Paint(Border.BorderBrushProperty, "Line");
    }

    private Control SettingsPage()
    {
        var plan = _planner.Plan;
        ComboBox Choose(string name, string label, int chosen, string[] choices, Action<int> set)
        {
            var box = new ComboBox { Name = name, ItemsSource = choices, SelectedIndex = chosen, MinWidth = 220 }.Say(label);
            box.SelectionChanged += (_, _) => { set(box.SelectedIndex); _planner.Save(); Build(); };
            return box;
        }
        Control Line(string title, string about, Control control)
        {
            var line = new DockPanel();
            DockPanel.SetDock(control, Dock.Right);
            line.Children.AddRange([control, Column(1, Label(title, 15, FontWeight.Medium), Label(about, 13, color: "Dim"))]);
            return new Border { BorderThickness = new(0, 1, 0, 0), Padding = new(0, 11), Child = line }.Paint(Border.BorderBrushProperty, "Line");
        }

        var talks = new ToggleSwitch { Name = "Talks", IsChecked = plan.CalmillaTalks, OnContent = "", OffContent = "" }.Say(T("Let her talk", "Sie darf reden"));
        talks.IsCheckedChanged += (_, _) => { plan.CalmillaTalks = talks.IsChecked == true; _planner.Save(); };

        var column = Column(0,
            AzureSection(),
            Heading(T("Look and language", "Aussehen und Sprache"), 20),
            Line(T("Light or dark", "Hell oder dunkel"), T("Dark is a quiet evening purple, not black", "Dunkel ist ein ruhiges Abendlila, kein Schwarz"),
                Choose("LookChoice", T("Light or dark", "Hell oder dunkel"), plan.Look switch { "Light" => 1, "Dark" => 2, _ => 0 },
                    [T("Like my computer", "Wie mein Computer"), T("Light", "Hell"), T("Dark", "Dunkel")], i => plan.Look = i switch { 1 => "Light", 2 => "Dark", _ => null })),
            Line(T("Language", "Sprache"), T("Of everything in the app", "Von allem in der App"),
                Choose("LanguageChoice", T("Language", "Sprache"), (int)plan.Language, [T("Like my computer", "Wie mein Computer"), "English", "Deutsch"], i => plan.Language = (Language)i)),
            Line(T("Let Calmilla talk", "Calmilla darf reden"), T("One line at the top of Day and Week", "Ein Satz oben bei Tag und Woche"), talks));

        if (_deck is not null)
            column.Children.Add(DeckSection(_deck));

        var hours = Heading(T("Productive hours", "Produktive Stunden"), 20);
        hours.Margin = new(0, 26, 0, 4);
        column.Children.Add(hours);
        column.Children.Add(Label(T("What is left for your own work, without meetings. Not the hours you clock in.", "Was neben Meetings für deine eigene Arbeit bleibt. Nicht die Stunden, die du stempelst."), color: "Dim"));
        var week = new WrapPanel { ItemSpacing = 10, LineSpacing = 10, Margin = new(0, 12) };
        for (var d = 0; d < 7; d++)
        {
            var day = d;
            var name = DayName(new DateOnly(2024, 1, 1).AddDays(day));
            var box = new NumericUpDown { Name = "Day" + day, Value = (decimal)plan.Productive[day], Minimum = 0, Maximum = 16, Increment = .5m, FormatString = "0.#", Width = 130 }.Say(name);
            box.ValueChanged += (_, _) => { plan.Productive[day] = (double)(box.Value ?? 0); plan.Special.Remove(_planner.Today); _planner.Save(); };
            week.Children.Add(Column(3, Label(name, 13, color: "Dim"), box));
        }
        column.Children.Add(week);
        if (_updates is not null)
        {
            var version = Heading(T("Updates", "Updates"), 20);
            version.Margin = new(0, 26, 0, 8);
            column.Children.Add(version);
            column.Children.Add(new UpdateSetting(_updates, NewVersions(),
                (text, on, set) =>
                {
                    var box = new CheckBox { Name = "LookForVersions", Content = text, IsChecked = on };
                    box.IsCheckedChanged += (_, _) => set(box.IsChecked == true);
                    return box;
                },
                (name, text, click) => Button(name, text, click)));
        }
        var made = new MadeByOtters(NewVersions()) { Margin = new(0, 30, 0, 0) };
        column.Children.Add(made);
        column.Margin = new(28, 22, 28, 30);
        column.MaxWidth = 760;
        column.HorizontalAlignment = HorizontalAlignment.Left;
        column.Width = 700;
        return Scroll("Settings", column);
    }

    /// <summary>How new versions look here. Everything else about them comes from otter-kit.</summary>
    private UpdateLook NewVersions() => new("Pensum", T, () => UpdatePaint(), () => T("Your plan stays where it is.", "Dein Plan bleibt, wo er ist."), () => null);

    private UpdateColors UpdatePaint()
    {
        IBrush B(string name) => this.TryFindResource(name, ActualThemeVariant, out var b) && b is IBrush brush ? brush : Brushes.Gray;
        return new(B("Bg"), B("Ink"), B("Dim"), B("Line"), B("Soft"), B("Go"), B("GoOver"), Brushes.White, B("Accent"), B("Mist"), B("Line"), B("Ink"));
    }
}
