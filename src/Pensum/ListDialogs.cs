using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Pensum.Core;
using static Pensum.Core.Texts;
using static Pensum.Look;

namespace Pensum;

/// <summary>Adding a list from your queries in Azure DevOps, and changing the lists you have.</summary>
internal sealed partial class MainWindow
{
    private enum Dialog { None, Add, Edit }
    private enum QuerySort { Folder, Name, Changed }

    private Dialog _dialog;
    private string? _editing;

    // What the add dialog holds while it is open.
    private string _newName = "", _newNote = "", _newColor = "Lavender", _newIcon = "Star", _filter = "";
    private bool _newRelease;
    private DateTime? _newDue;
    private QuerySort _sort;
    private (string Project, string Id, string Name, string Path)? _picked;
    private List<(string Project, List<QueryNode> Queries)>? _queries;
    private AzureProblem? _queriesProblem;
    private readonly HashSet<string> _unfolded = [];

    private void OpenDialog(Dialog dialog)
    {
        (_dialog, _editing, _open, _formProblem) = (dialog, null, null, null);
        (_newName, _newNote, _newColor, _newIcon, _filter, _newRelease, _newDue, _sort, _picked) = ("", "", "Lavender", "Star", "", false, _planner.Today.AddDays(14).ToDateTime(default), QuerySort.Folder, null);
        if (dialog == Dialog.Add)
            ReadQueries();
        Draw();
    }

    // Read anew each time the dialog opens, so a query made a minute ago is there.
    private async void ReadQueries()
    {
        if (_connection is null || _planner.Plan.Azure is null)
            return;
        (_queries, _queriesProblem) = (null, null);
        var (projects, problem) = await _connection.QueryTree();
        (_queries, _queriesProblem) = (projects, problem);
        // My queries and the shared ones start unfolded.
        _unfolded.UnionWith(projects.SelectMany(p => p.Queries.Select(q => q.Id).Prepend(p.Project)));
        if (_dialog == Dialog.Add)
            Draw();
    }

    private Control ListDialog()
    {
        var close = Plain("CloseDialog", "✕", () => { _dialog = Dialog.None; Draw(); }).Say(T("Close", "Schließen"));
        var head = new DockPanel { Margin = new(0, 0, 0, 14) };
        DockPanel.SetDock(close, Dock.Right);
        head.Children.AddRange([close, Heading(_dialog == Dialog.Add ? T("Add a list", "Liste hinzufügen") : T("Your lists", "Deine Listen"), 20)]);

        var content = new DockPanel();
        DockPanel.SetDock(head, Dock.Top);
        content.Children.Add(head);
        var card = Card(content, radius: 18);
        (card.Name, card.Padding, card.Margin, card.VerticalAlignment) = ("Dialog", new(24, 20), new(24), VerticalAlignment.Center);
        card.MaxWidth = _dialog == Dialog.Add ? 900 : 600;
        if (_dialog == Dialog.Add)
            AddList(content, card);
        else
            EditLists(content);
        return new Border { Background = Paint("#8814111F"), Child = card };
    }

    /// <summary>Colour and sign, for a new list or one you have.</summary>
    private static Control Picker(string color, string icon, Action<string> pickColor, Action<string> pickIcon)
    {
        var colors = new WrapPanel { ItemSpacing = 6, LineSpacing = 6 };
        foreach (var c in ListLook.Colors)
        {
            var dot = new Border { Width = 22, Height = 22, CornerRadius = new(11) }.Paint(Border.BackgroundProperty, "List" + c);
            var button = Plain("Color" + c, dot, () => pickColor(c)).Say(ListIcons.ColorName(c));
            (button.MinHeight, button.Padding, button.BorderThickness, button.CornerRadius) = (28, new(2), new(2), new(15));
            if (c == color)
                button.Paint(Avalonia.Controls.Button.BorderBrushProperty, "Ink");
            ToolTip.SetTip(button, ListIcons.ColorName(c));
            colors.Children.Add(button);
        }
        var icons = new WrapPanel { ItemSpacing = 1, LineSpacing = 2 };
        foreach (var i in ListLook.Icons)
        {
            var button = Plain("Icon" + i, ListIcons.Draw(i, color), () => pickIcon(i)).Say(ListIcons.Name(i));
            (button.MinHeight, button.Padding, button.BorderThickness, button.CornerRadius) = (30, new(5, 4), new(1), new(9));
            button.BorderBrush = Brushes.Transparent;
            if (i == icon)
                button.Paint(Avalonia.Controls.Button.BorderBrushProperty, "Ink");
            ToolTip.SetTip(button, ListIcons.Name(i));
            icons.Children.Add(button);
        }
        return Column(6, Sub(T("Colour", "Farbe")), colors, Sub(T("Sign", "Zeichen")), icons);
    }

    private void AddList(DockPanel content, Border card)
    {
        if (_connection is null || _planner.Plan.Azure is null)
        {
            card.MaxWidth = 520;
            var go = Button("DialogConnect", T("Open the settings", "Zu den Einstellungen"), () => { _dialog = Dialog.None; _azureOpen = true; Go(Tab.Settings); }, main: true);
            go.HorizontalAlignment = HorizontalAlignment.Left;
            content.Children.Add(Column(12, Label(T("Lists come from your queries in Azure DevOps. Connect it first.", "Listen kommen aus deinen Abfragen in Azure DevOps. Verbinde es zuerst.")), go));
            return;
        }
        card.VerticalAlignment = VerticalAlignment.Stretch;
        var name = new TextBox { Name = "ListName", Text = _newName, PlaceholderText = _picked?.Name is { Length: > 0 } n ? n : T("Taken from the query", "Wie die Abfrage") }.Say(T("Name", "Name"));
        name.TextChanged += (_, _) => _newName = name.Text ?? "";
        var note = new TextBox { Name = "ListNote", Text = _newNote, PlaceholderText = T("Optional", "Optional") }.Say(T("Subtitle", "Untertitel"));
        note.TextChanged += (_, _) => _newNote = note.Text ?? "";
        var release = new CheckBox { Name = "IsRelease", IsChecked = _newRelease, Content = Column(1, Label(T("This is a release", "Das ist ein Release"), 15, FontWeight.SemiBold), Label(T("Goes to the top and shows if it still fits.", "Steht oben und zeigt, ob es noch passt."), 13, color: "Dim")) };
        release.IsCheckedChanged += (_, _) => { _newRelease = release.IsChecked == true; Draw(); };
        var left = Column(4, Sub(T("Name", "Name")), name, Sub(T("Subtitle", "Untertitel")), note,
            Picker(_newColor, _newIcon, c => { _newColor = c; Draw(); }, i => { _newIcon = i; Draw(); }), release);
        release.Margin = new(0, 14, 0, 0);
        if (_newRelease)
        {
            var due = new CalendarDatePicker { Name = "NewDue", SelectedDate = _newDue, Width = 170 }.Say(T("Due date", "Fällig am"));
            due.SelectedDateChanged += (_, _) => _newDue = due.SelectedDate;
            left.Children.Add(Row(8, Label(T("Due on", "Fällig am"), 14, color: "Dim"), due));
        }
        var side = Scroll("Chosen", left);
        side.Width = 320;

        var tree = Column(1);
        var filter = new TextBox { Name = "QueryFilter", Text = _filter, PlaceholderText = T("Filter, or paste a link", "Filtern oder Link einfügen") }.Say(T("Filter queries", "Abfragen filtern"));
        var sort = new ComboBox { Name = "QuerySort", SelectedIndex = (int)_sort, MinWidth = 150, ItemsSource = new[] { T("By folder", "Nach Ordner"), T("Name A to Z", "Name A bis Z"), T("Last changed", "Zuletzt geändert") } }.Say(T("Sort", "Sortieren"));
        var picked = Label("", 13, color: "Dim");
        var add = Button("DialogAdd", _working ? T("Adding…", "Füge hinzu…") : T("Add list", "Liste hinzufügen"), AddPicked, main: true);
        void Said()
        {
            picked.Text = _picked?.Path ?? T("Pick a query on the right.", "Wähl rechts eine Abfrage.");
            add.IsEnabled = _picked is not null && !_working;
        }
        filter.TextChanged += (_, _) =>
        {
            _filter = filter.Text ?? "";
            if (AzureLinks.Query(_filter, _planner.Plan.Azure!.Organization) is var (project, id))
            {
                _picked = (project, id, "", _filter.Trim());
                Said();
            }
            Tree(tree);
        };
        sort.SelectionChanged += (_, _) => { _sort = (QuerySort)sort.SelectedIndex; Tree(tree); };
        Tree(tree);
        Said();
        var tools = new DockPanel();
        DockPanel.SetDock(sort, Dock.Right);
        sort.Margin = new(8, 0, 0, 0);
        tools.Children.AddRange([sort, filter]);
        var box = Card(Scroll("Queries", tree), radius: 12);
        box.Padding = new(6);
        var right = new DockPanel { Margin = new(24, 0, 0, 0) };
        var title = Sub(T("Query", "Abfrage"));
        title.Margin = new(4, 8, 0, 6);
        DockPanel.SetDock(title, Dock.Top);
        DockPanel.SetDock(tools, Dock.Top);
        tools.Margin = new(0, 0, 0, 10);
        right.Children.AddRange([title, tools, box]);

        var buttons = new DockPanel { Margin = new(0, 14, 0, 0) };
        var actions = Row(8, Button("DialogCancel", T("Cancel", "Abbrechen"), () => { _dialog = Dialog.None; Draw(); }), add);
        DockPanel.SetDock(actions, Dock.Right);
        buttons.Children.AddRange([actions, _formProblem is { } wrong ? Label(Say(wrong), 13, color: "Over") : picked]);
        DockPanel.SetDock(buttons, Dock.Bottom);
        DockPanel.SetDock(side, Dock.Left);
        content.Children.AddRange([buttons, side, right]);
    }

    /// <summary>Your queries and the shared ones, as folders or as one sorted list, narrowed by what you type.</summary>
    private void Tree(StackPanel tree)
    {
        tree.Children.Clear();
        void Say(string text)
        {
            var label = Label(text, 14, color: "Dim");
            label.Margin = new(12, 10);
            tree.Children.Add(label);
        }
        if (_queries is null)
        {
            Say(T("Reading your queries…", "Lese deine Abfragen…"));
            return;
        }
        if (_queriesProblem is { } problem)
        {
            Say(MainWindow.Say(problem));
            return;
        }
        var text = _filter.Contains("://") ? "" : _filter.Trim();
        // One project needs no folder of its own.
        var roots = _queries.Count == 1
            ? _queries[0].Queries.Select(q => (Project: _queries[0].Project, Node: q)).ToList()
            : [.. _queries.Select(p => (p.Project, Node: new QueryNode(p.Project, p.Project, true, false, default, p.Queries)))];
        IEnumerable<(string Project, QueryNode Node, string Path)> Leaves(string project, QueryNode node, string path)
        {
            var full = path.Length == 0 ? node.Name : $"{path} › {node.Name}";
            return node.Folder ? node.Inside.SelectMany(n => Leaves(project, n, full)) : [(project, node, full)];
        }
        var all = roots.SelectMany(r => Leaves(r.Project, r.Node, "")).Where(q => q.Path.Contains(text, StringComparison.CurrentCultureIgnoreCase)).ToList();
        if (all.Count == 0)
        {
            Say(T("No query matches.", "Keine Abfrage passt."));
            return;
        }
        if (_sort != QuerySort.Folder)
        {
            foreach (var (project, node, path) in _sort == QuerySort.Name ? all.OrderBy(q => q.Node.Name, StringComparer.CurrentCultureIgnoreCase) : all.OrderByDescending(q => q.Node.Changed))
            {
                var words = Column(0, Label(node.Name, 14.5), Label(path[..Math.Max(0, path.Length - node.Name.Length - 3)], 12, color: "Dim"));
                var line = new DockPanel();
                if (_sort == QuerySort.Changed && node.Changed != default)
                {
                    var at = Label(DayOfYear(DateOnly.FromDateTime(node.Changed.LocalDateTime)), 12, color: "Dim");
                    DockPanel.SetDock(at, Dock.Right);
                    line.Children.Add(at);
                }
                line.Children.Add(words);
                tree.Children.Add(Leaf(tree, project, node, path, line, 10));
            }
            return;
        }
        void Walk(string project, QueryNode node, string path, int depth)
        {
            var full = path.Length == 0 ? node.Name : $"{path} › {node.Name}";
            if (!node.Folder)
            {
                if (full.Contains(text, StringComparison.CurrentCultureIgnoreCase))
                    tree.Children.Add(Leaf(tree, project, node, full, Label(node.Name, 14.5), 28 + depth * 18));
                return;
            }
            if (text.Length > 0 && !Leaves(project, node, path).Any(q => q.Path.Contains(text, StringComparison.CurrentCultureIgnoreCase)))
                return;
            var open = text.Length > 0 || _unfolded.Contains(node.Id);
            var row = Plain("Folder" + node.Id, Row(8, Label(open ? "▾" : "▸", 13, color: "Dim"), Label(node.Name, 14.5, FontWeight.SemiBold)), () =>
            {
                if (!_unfolded.Remove(node.Id))
                    _unfolded.Add(node.Id);
                Tree(tree);
            }).Say(node.Name);
            (row.MinHeight, row.Padding, row.HorizontalAlignment) = (30, new(8 + depth * 18, 3, 8, 3), HorizontalAlignment.Stretch);
            tree.Children.Add(row);
            if (open)
                foreach (var inside in node.Inside.OrderByDescending(n => n.Folder).ThenBy(n => n.Name, StringComparer.CurrentCultureIgnoreCase))
                    Walk(project, inside, full, depth + 1);
        }
        foreach (var (project, node) in roots)
            Walk(project, node, "", 0);
    }

    private Button Leaf(StackPanel tree, string project, QueryNode node, string path, Control words, double indent)
    {
        var button = Plain("Query" + node.Id, words, () =>
        {
            _picked = (project, node.Id, node.Name, path);
            Draw();
        }).Say(node.Name);
        (button.MinHeight, button.Padding, button.HorizontalAlignment, button.HorizontalContentAlignment) = (30, new(indent, 3, 10, 3), HorizontalAlignment.Stretch, HorizontalAlignment.Stretch);
        if (_picked?.Id == node.Id)
            button.Paint(Avalonia.Controls.Button.BackgroundProperty, "Mist");
        return button;
    }

    private void AddPicked()
    {
        if (_picked is not { } pick || _connection is null)
            return;
        DateOnly? due = _newRelease && _newDue is { } d ? DateOnly.FromDateTime(d) : null;
        var (name, note, color, icon) = (_newName.Trim(), _newNote.Trim(), _newColor, _newIcon);
        Run(async () =>
        {
            // A pasted link has no name yet, so Azure is asked for it.
            _formProblem = pick.Name.Length > 0 ? await _connection.AddList(pick.Project, pick.Id, pick.Name, due)
                : due is { } on ? await _connection.AddRelease(pick.Path, on) : await _connection.AddQuery(pick.Path);
            if (_formProblem is not null)
                return;
            var look = _planner.LookOf(pick.Id);
            (look.Color, look.Icon, look.Note, look.Hidden, look.Open) = (color, icon, note.Length > 0 ? note : null, false, true);
            if (name.Length > 0)
                Rename(pick.Id, name);
            _planner.Save();
            _dialog = Dialog.None;
        });
    }

    private void Rename(string list, string name)
    {
        if (_planner.Plan.Releases.Find(r => r.Id == list) is { } release)
            release.Name = name.Trim().Length > 0 ? name.Trim() : release.Name;
        else if (_planner.Plan.Azure?.Queries.Find(q => q.Id == list) is { } query)
            query.Name = name.Trim().Length > 0 ? name.Trim() : query.Name;
        else
            _planner.LookOf(list).Name = name.Trim().Length > 0 ? name.Trim() : null;
    }

    private StackPanel YourLists()
    {
        var column = Column(8, Label(T("The order here is the order in the backlog.", "Die Reihenfolge hier ist die im Backlog."), 14, color: "Dim"));
        var all = _planner.AllLists;
        for (var i = 0; i < all.Count; i++)
        {
            var list = all[i];
            var (name, about) = ListName(list);
            var look = _planner.LookOf(list);
            var release = _planner.Plan.Releases.Find(r => r.Id == list);
            var query = _planner.Plan.Azure?.Queries.Any(q => q.Id == list) == true;
            var up = Plain("Up" + list, "↑", () => _planner.MoveListUp(list)).Say(T($"Move up: {name}", $"Nach oben: {name}"));
            up.Opacity = i == 0 ? 0 : 1;
            up.IsEnabled = i > 0;
            var words = Column(0, Label(name, 15, FontWeight.SemiBold, look.Hidden ? "Dim" : "Ink"));
            var below = look.Hidden ? T("Hidden", "Ausgeblendet") : about;
            if (below.Length > 0)
                words.Children.Add(Label(below, 12, color: "Dim"));
            var change = Plain("Change" + list, _editing == list ? T("Done", "Fertig") : T("Edit", "Bearbeiten"), () => { _editing = _editing == list ? null : list; Draw(); })
                .Say(T($"Edit {name}", $"{name} bearbeiten"));
            var line = new DockPanel();
            DockPanel.SetDock(up, Dock.Left);
            DockPanel.SetDock(change, Dock.Right);
            var sign = ListIcons.Draw(_planner.IconOf(list), _planner.ColorOf(list), 20);
            sign.Margin = new(6, 0, 12, 0);
            DockPanel.SetDock(sign, Dock.Left);
            line.Children.AddRange([up, sign, change, words]);
            var inside = Column(4, line);
            if (_editing == list)
            {
                var box = new TextBox { Name = "Rename", Text = release?.Name ?? name }.Say(T("Name", "Name"));
                // Saved as you type, without drawing anew, so the cursor stays.
                box.TextChanged += (_, _) =>
                {
                    if ((box.Text ?? "") == ListName(list).Name)
                        return;
                    Rename(list, box.Text ?? "");
                    _planner.Write();
                };
                var note = new TextBox { Name = "Renote", Text = look.Note ?? "", PlaceholderText = T("Optional", "Optional") }.Say(T("Subtitle", "Untertitel"));
                note.TextChanged += (_, _) =>
                {
                    var written = string.IsNullOrWhiteSpace(note.Text) ? null : note.Text;
                    if (written == look.Note)
                        return;
                    look.Note = written;
                    _planner.Write();
                };
                inside.Children.AddRange([Sub(T("Name", "Name")), box, Sub(T("Subtitle", "Untertitel")), note,
                    Picker(_planner.ColorOf(list), _planner.IconOf(list), c => { look.Color = c; _planner.Save(); }, i => { look.Icon = i; _planner.Save(); })]);
                if (release is not null)
                {
                    var due = new CalendarDatePicker { Name = "Redue", SelectedDate = release.Due.ToDateTime(default), Width = 170 }.Say(T("Due date", "Fällig am"));
                    due.SelectedDateChanged += (_, _) =>
                    {
                        if (due.SelectedDate is { } d && DateOnly.FromDateTime(d) != release.Due)
                        {
                            release.Due = DateOnly.FromDateTime(d);
                            _planner.Save();
                        }
                    };
                    inside.Children.AddRange([Sub(T("Due on", "Fällig am")), due]);
                }
                // A list from a query can go. The others are always there and can only be out of sight.
                var away = release is not null || query
                    ? Plain("Drop" + list, T("Remove this list", "Diese Liste entfernen"), () => Drop(list))
                    : Plain("Hide" + list, look.Hidden ? T("Show this list", "Diese Liste zeigen") : T("Hide this list", "Diese Liste ausblenden"), () => { look.Hidden = !look.Hidden; _planner.Save(); });
                away.Paint(Avalonia.Controls.Button.ForegroundProperty, "Over");
                away.Margin = new(0, 10, 0, 0);
                inside.Children.Add(away);
            }
            var card = Card(inside, border: _editing == list ? "Edge" : "Line", radius: 12);
            card.Padding = new(10, 8);
            column.Children.Add(card);
        }
        // Room for the scroll bar beside the rows.
        column.Margin = new(0, 0, 14, 0);
        return column;
    }

    private void EditLists(DockPanel content)
    {
        var add = Button("DialogMore", T("+ Add a list", "+ Liste hinzufügen"), () => OpenDialog(Dialog.Add));
        var done = Button("DialogDone", T("Done", "Fertig"), () => { _dialog = Dialog.None; Draw(); }, main: true);
        var buttons = new DockPanel { Margin = new(0, 14, 0, 0) };
        DockPanel.SetDock(done, Dock.Right);
        add.HorizontalAlignment = HorizontalAlignment.Left;
        buttons.Children.AddRange([done, add]);
        DockPanel.SetDock(buttons, Dock.Bottom);
        content.Children.AddRange([buttons, Scroll("Edited", YourLists())]);
    }

    private void Drop(string list)
    {
        _editing = null;
        _planner.Plan.Looks.Remove(list);
        _planner.Plan.ListOrder.Remove(list);
        if (_connection is not null && _planner.Plan.Azure is not null)
            _connection.RemoveQuery(list);
        else
        {
            // The sample release, before anything is connected.
            _planner.Plan.Releases.RemoveAll(r => r.Id == list);
            _planner.Save();
        }
        Draw();
    }
}
