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

        var one = new ToggleSwitch { Name = "Tabs", IsChecked = plan.Tabs, OnContent = "", OffContent = "" }.Say(T("Show lists as tabs", "Listen als Tabs zeigen"));
        one.IsCheckedChanged += (_, _) => { plan.Tabs = one.IsChecked == true; _planner.Save(); };

        var column = Column(0,
            SourcesSection(),
            Heading("Backlog", 20),
            Line(T("Show lists as tabs", "Listen als Tabs zeigen"), T("One list at a time, instead of all of them on one page", "Eine Liste nach der anderen, statt alle auf einer Seite"), one),
            Heading(T("Look and language", "Aussehen und Sprache"), 20),
            Line(T("Light or dark", "Hell oder dunkel"), T("Dark is a quiet evening purple, not black", "Dunkel ist ein ruhiges Abendlila, kein Schwarz"),
                Choose("LookChoice", T("Light or dark", "Hell oder dunkel"), plan.Look switch { "Light" => 1, "Dark" => 2, _ => 0 },
                    [T("Like my computer", "Wie mein Computer"), T("Light", "Hell"), T("Dark", "Dunkel")], i => plan.Look = i switch { 1 => "Light", 2 => "Dark", _ => null })),
            Line(T("Language", "Sprache"), T("Of everything in the app", "Von allem in der App"),
                Choose("LanguageChoice", T("Language", "Sprache"), (int)plan.Language, [T("Like my computer", "Wie mein Computer"), "English", "Deutsch"], i => plan.Language = (Language)i)),
            Line(T("Let Calmilla talk", "Calmilla darf reden"), T("One line at the top of Day and Week", "Ein Satz oben bei Tag und Woche"), talks));

        if (Startup is { } startup)
        {
            var start = new ToggleSwitch { Name = "Autostart", IsChecked = startup.On, OnContent = "", OffContent = "" }.Say(T("Start with the computer", "Mit dem Computer starten"));
            start.IsCheckedChanged += (_, _) => startup.On = start.IsChecked == true;
            column.Children.Add(Line(T("Start with the computer", "Mit dem Computer starten"), T("Pensum starts minimized when you sign in", "Pensum startet beim Anmelden minimiert"), start));
        }

        if (AtWork is not null)
            column.Children.Add(FeierabendSection());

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
