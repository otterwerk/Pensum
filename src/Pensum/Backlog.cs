using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Styling;
using Pensum.Core;
using static Pensum.Core.Texts;
using static Pensum.Look;
using Release = Pensum.Core.Release;

namespace Pensum;

/// <summary>The backlog: every list on one page, or one at a time behind tabs.</summary>
internal sealed partial class MainWindow
{
    private string _find = "";
    private Kind? _only;

    private (string Name, string About) ListName(string list)
    {
        var look = _planner.Plan.Looks.GetValueOrDefault(list);
        var release = _planner.Plan.Releases.Find(r => r.Id == list);
        var name = release?.Name ?? _planner.Plan.Azure?.Queries.Find(q => q.Id == list)?.Name ?? (look?.Name is { Length: > 0 } own ? own : list switch
        {
            Lists.Next => T("What's next", "Was ansteht"),
            Lists.Mine => T("My assigned items", "Mir zugewiesen"),
            Lists.Reviews => T("Reviews for me", "Reviews für mich"),
            Lists.Thoughts => T("My thoughts", "Meine Gedanken"),
            _ => list,
        });
        // Only a release says something by itself: its date.
        string?[] about = [release is null ? null : T($"due {DayOfYear(release.Due)}", $"fällig am {DayOfYear(release.Due)}"), look?.Note];
        return (name, string.Join(" · ", about.Where(a => !string.IsNullOrWhiteSpace(a))));
    }

    private bool Hit(Item item) => (_only is null || item.Kind == _only)
        && (_find.Trim().Length == 0 || $"{item.Title} {item.Number} {item.Type} {item.Colleague}".Contains(_find.Trim(), StringComparison.CurrentCultureIgnoreCase));

    private Control BacklogPage()
    {
        var shown = _planner.ShownLists.ToList();
        if (!shown.Contains(_list))
            _list = shown.FirstOrDefault() ?? Lists.Thoughts;
        var tabs = _planner.Plan.Tabs;

        var rows = Column(14);
        var find = new TextBox { Name = "Find", Text = _find, PlaceholderText = T("Find", "Suchen"), Width = 170 }.Say(T("Find in all lists", "In allen Listen suchen"));
        var kinds = _planner.Plan.Items.Where(i => i.Place == Place.Backlog && !i.Done).Select(i => i.Kind).Distinct().Order().ToList();
        if (_only is { } gone && !kinds.Contains(gone))
            _only = null;
        var type = new ComboBox
        {
            Name = "Type", ItemsSource = kinds.Select(k => Name(k)).Prepend(T("All types", "Alle Typen")).ToList(),
            SelectedIndex = _only is { } only ? kinds.IndexOf(only) + 1 : 0, MinWidth = 130,
        }.Say(T("Type", "Typ"));
        // Only the rows are drawn anew, so the search field keeps the cursor.
        find.TextChanged += (_, _) => { _find = find.Text ?? ""; Rows(rows); };
        type.SelectionChanged += (_, _) => { _only = type.SelectedIndex > 0 ? kinds[type.SelectedIndex - 1] : null; Rows(rows); };

        var add = Plain("AddList", T("+ Add a list", "+ Liste hinzufügen"), () => OpenDialog(Dialog.Add));
        var edit = Plain("EditLists", T("Edit lists", "Listen bearbeiten"), () => OpenDialog(Dialog.Edit));
        foreach (var button in new[] { add, edit })
            button.Paint(Avalonia.Controls.Button.ForegroundProperty, "Accent");

        var count = _planner.Plan.Items.Count(i => i.Place == Place.Backlog && !i.Done);
        var number = Label(T($"{count} items", $"{count} Einträge"), 13, color: "Dim");
        number.Margin = new(0, 7, 0, 0);
        var title = Row(10, Heading("Backlog", 24), number);
        title.Margin = new(0, 0, 16, 0);
        var tools = new WrapPanel { ItemSpacing = 8, LineSpacing = 8, HorizontalAlignment = HorizontalAlignment.Right, Children = { type, find, add, edit } };
        var heading = new DockPanel();
        DockPanel.SetDock(title, Dock.Left);
        heading.Children.AddRange([title, tools]);

        Rows(rows);
        var main = Column(14, heading);
        if (NeedsCard() is { } needs)
            main.Children.Add(needs);
        if (tabs)
            main.Children.Add(TabRow(shown));
        main.Children.Add(rows);
        Zone(main, i => _planner.Move(i, Place.Backlog));

        var rail = WeekRail();
        var today = Column(6, RailTitle(T("Today", "Heute")),
            Label(_planner.RoomToday >= 0 ? T($"{Hours(_planner.RoomToday)} free", $"{Hours(_planner.RoomToday)} frei") : T($"{Hours(-_planner.RoomToday)} too much", $"{Hours(-_planner.RoomToday)} zu viel"), 14, color: _planner.RoomToday >= 0 ? "Ink" : "Over"),
            Label(T("Drag an item onto Day or Week to plan it.", "Zieh einen Eintrag auf Tag oder Woche, um ihn einzuplanen."), 12, color: "Dim"));
        today.Margin = new(0, 28, 0, 0);
        rail.Children.Add(today);
        return Split(main, rail);
    }

    private Control TabRow(List<string> shown)
    {
        var tabs = new WrapPanel { ItemSpacing = 2 };
        foreach (var list in shown)
        {
            var (name, _) = ListName(list);
            var words = Row(7, ListIcons.Draw(_planner.IconOf(list), _planner.ColorOf(list), 16), new TextBlock { Text = name },
                new TextBlock { Text = _planner.Backlog(list).Count().ToString(), FontSize = 12, VerticalAlignment = VerticalAlignment.Center }.Paint(TextBlock.ForegroundProperty, "Dim"));
            var button = Plain("List" + list, words, () => { _list = list; _open = null; Draw(); }).Say(name);
            button.CornerRadius = new(0);
            button.BorderThickness = new(0, 0, 0, 3);
            button.BorderBrush = Brushes.Transparent;
            if (list == _list)
                (button.FontWeight, _) = (FontWeight.SemiBold, button.Paint(Avalonia.Controls.Button.BorderBrushProperty, "List" + _planner.ColorOf(list)));
            Zone(button, i => _planner.Move(i, Place.Backlog));
            tabs.Children.Add(button);
        }
        return new Border { Child = tabs, BorderThickness = new(0, 0, 0, 1) }.Paint(Border.BorderBrushProperty, "Line");
    }

    /// <summary>The lists, or what was found in all of them.</summary>
    private void Rows(StackPanel rows)
    {
        rows.Children.Clear();
        var searching = _find.Trim().Length > 0;
        if (searching)
        {
            var found = _planner.ShownLists.SelectMany(_planner.Backlog).Distinct().OrderBy(i => i.Colleague is not null).ThenBy(i => i.Priority ?? 9).Where(Hit).ToList();
            rows.Children.Add(Sub(T("Found in all lists", "In allen Listen gefunden")));
            rows.Children.Add(Items(found, T("Nothing found.", "Nichts gefunden.")));
        }
        else if (_planner.Plan.Tabs)
        {
            if (_planner.Plan.Releases.Find(r => r.Id == _list) is { } due)
                rows.Children.Add(ReleaseCard(due));
            rows.Children.Add(Items([.. _planner.Backlog(_list).Where(Hit)], _only is not null ? T("Nothing found.", "Nichts gefunden.") : T("This list is empty.", "Diese Liste ist leer.")));
        }
        else
            foreach (var list in _planner.ShownLists)
                rows.Children.Add(ListCard(list));
    }

    private Control Items(List<Item> items, string none)
    {
        var column = Column(2);
        column.Children.AddRange(items.Select(BacklogRow));
        if (items.Count == 0)
        {
            var label = Label(none, 14, color: "Dim");
            label.Margin = new(16, 6);
            column.Children.Add(label);
        }
        return column;
    }

    /// <summary>One list: its sign, name and count, and its items when unfolded.</summary>
    private Control ListCard(string list)
    {
        var (name, about) = ListName(list);
        var items = _planner.Backlog(list).Where(Hit).ToList();
        var open = _planner.IsOpen(list);
        var left = Row(10, ListIcons.Draw(_planner.IconOf(list), _planner.ColorOf(list)), Label(name, 16, FontWeight.SemiBold), Label(items.Count.ToString(), 14, color: "Dim"));
        if (about.Length > 0)
            left.Children.Add(Label(about, 12.5, color: "Dim"));
        if (_planner.Plan.Releases.Find(r => r.Id == list) is { } release)
        {
            var look = Planning.Look(_planner, release);
            var fits = Label(look.Over <= 0 ? T("fits", "passt") : T($"{Hours(look.Over)} too much", $"{Hours(look.Over)} zu viel"), 12.5, color: look.Over <= 0 ? "Review" : "Over");
            left.Children.Add(fits);
        }
        var chevron = Label(open ? "▾" : "▸", 14, color: "Dim");
        var line = new DockPanel();
        DockPanel.SetDock(chevron, Dock.Right);
        line.Children.AddRange([chevron, left]);
        var head = Plain("List" + list, line, () => _planner.Unfold(list, !open)).Say(name);
        (head.HorizontalAlignment, head.HorizontalContentAlignment, head.Padding) = (HorizontalAlignment.Stretch, HorizontalAlignment.Stretch, new(18, 13));
        var card = Column(0, head);
        if (open)
        {
            var inside = Column(6);
            inside.Margin = new(8, 0, 8, 8);
            if (_planner.Plan.Releases.Find(r => r.Id == list) is { } due)
            {
                if (Planning.Look(_planner, due).Over > 0)
                    inside.Children.Add(ReleaseCard(due));
                else
                    ToolTip.SetTip(head, Outlook(due));
            }
            inside.Children.Add(Items(items, _only is not null ? T("Nothing found.", "Nichts gefunden.") : T("Nothing here yet.", "Noch nichts da.")));
            card.Children.Add(inside);
        }
        var border = Card(card, radius: 15);
        border.Padding = new(0);
        Zone(border, i => _planner.Move(i, Place.Backlog));
        return border;
    }

    /// <summary>One item on one line. What you can do with it shows when you point at it.</summary>
    private Control BacklogRow(Item item)
    {
        var row = new DockPanel();
        var dot = Dot(item.Kind);
        DockPanel.SetDock(dot, Dock.Left);
        row.Children.Add(dot);
        var hours = HoursChip(item);
        hours.MinWidth = 68;
        DockPanel.SetDock(hours, Dock.Right);
        row.Children.Add(hours);
        if (item.Colleague is null)
        {
            var actions = Row(6);
            foreach (var (action, text, place) in new[] { ("Today", T("Today", "Heute"), Place.Today), ("Week", T("This week", "Diese Woche"), Place.Week) })
            {
                var button = Button(action + item.Id, text, () => _planner.Move(item, place));
                (button.MinHeight, button.FontSize, button.Padding) = (28, 13, new(10, 2));
                actions.Children.Add(button);
            }
            actions.Classes.Add("act");
            actions.Margin = new(8, 0, 8, 0);
            DockPanel.SetDock(actions, Dock.Right);
            row.Children.Add(actions);
        }
        if (item.Priority == 1)
        {
            var mark = Label("!", 15, FontWeight.Bold, "Bug").Say(T("Priority 1", "Priorität 1"));
            ToolTip.SetTip(mark, T("Priority 1", "Priorität 1"));
            mark.Margin = new(6, 0);
            DockPanel.SetDock(mark, Dock.Right);
            row.Children.Add(mark);
        }
        var title = Label(item.Title, 15);
        (title.TextWrapping, title.TextTrimming, title.MaxWidth) = (TextWrapping.NoWrap, TextTrimming.CharacterEllipsis, 430);
        var about = Label(About(item), 12, color: "Dim");
        (about.TextWrapping, about.TextTrimming) = (TextWrapping.NoWrap, TextTrimming.CharacterEllipsis);
        var words = new DockPanel();
        DockPanel.SetDock(title, Dock.Left);
        about.Margin = new(12, 1, 0, 0);
        words.Children.AddRange([title, about]);
        var open = Plain("Open" + item.Id, words, () => Open(item)).Say(item.Title);
        (open.Padding, open.HorizontalAlignment, open.HorizontalContentAlignment) = (new(0, 3), HorizontalAlignment.Stretch, HorizontalAlignment.Stretch);
        row.Children.Add(open);
        var whole = new Border { Child = row, Padding = new(12, 2), CornerRadius = new(9) };
        whole.Classes.Add("line");
        if (item.Colleague is null)
            Draggable(whole, item);
        else
            whole.Opacity = .55;
        return whole;
    }

    private string Outlook(Release release)
    {
        var look = Planning.Look(_planner, release);
        return T($"{Hours(look.Work)} of work for you or still free, {Hours(look.Room)} productive before then", $"{Hours(look.Work)} Arbeit für dich oder noch frei, {Hours(look.Room)} produktiv bis dahin");
    }
}
