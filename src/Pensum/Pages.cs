using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Pensum.Core;
using static Pensum.Core.Texts;
using static Pensum.Look;

namespace Pensum;

internal sealed partial class MainWindow
{
    /// <summary>The top of Day and Week: how full it is, and Calmilla.</summary>
    private Control Hero(string title, string pose, string line, double planned, double capacity, IEnumerable<Item> items, Control hours, double guessed, Control? buttons = null)
    {
        var room = capacity - planned;
        var left = Label(room >= 0 ? T($"Room for {Hours(room)}", $"{Hours(room)} frei") : T($"{Hours(-room)} too much", $"{Hours(-room)} zu viel"), 16, FontWeight.Medium, room >= 0 ? "Ink" : "Over");
        var numbers = new WrapPanel { ItemSpacing = 12, Children = { Label(T($"{Hours(planned)} planned of", $"{Hours(planned)} geplant von"), 16), hours, left } };
        if (guessed > 0)
            numbers.Children.Add(Label(T($"{Hours(guessed)} guessed", $"{Hours(guessed)} geschätzt"), 14, color: "Dim"));
        var text = Column(9, Heading(title, 27), numbers, new Meter([.. items.Select(i => (i.Kind.ToString(), i.Hours))], capacity));
        if (buttons is not null)
            text.Children.Add(buttons);
        text.Margin = new(28, 16, 0, 34);
        text.VerticalAlignment = VerticalAlignment.Center;

        var otter = new Panel { Width = 132, Height = 140, VerticalAlignment = VerticalAlignment.Bottom, Margin = new(14, 4, 22, 2) };
        var glow = new Border { CornerRadius = new(90), Margin = new(-34, -20, -34, -26) }.Paint(Border.BackgroundProperty, "Glow");
        glow.OpacityMask = new RadialGradientBrush { GradientStops = { new(Colors.Black, .25), new(Colors.Transparent, 1) } };
        otter.Children.Add(glow);
        otter.Children.Add(new Image { Name = "Calmilla", Tag = pose, Source = Otters.Calmilla(pose) }.Say(T("Calmilla the otter", "Calmilla, der Otter")));

        var row = new DockPanel();
        DockPanel.SetDock(otter, Dock.Right);
        row.Children.Add(otter);
        if (_planner.Plan.CalmillaTalks)
        {
            var bubble = Card(Label(line, 16), radius: 14);
            (bubble.MaxWidth, bubble.VerticalAlignment, bubble.Margin) = (300, VerticalAlignment.Center, new(16, 0, 0, 14));
            bubble.Name = "Says";
            DockPanel.SetDock(bubble, Dock.Right);
            row.Children.Add(bubble);
        }
        row.Children.Add(text);

        var wave = new Wave { Height = 30, VerticalAlignment = VerticalAlignment.Bottom, IsHitTestVisible = false }.Paint(Wave.BackProperty, "Wave").Paint(Wave.FrontProperty, "Bg");
        return new Border { Child = new Panel { Children = { wave, row } } }.Paint(Border.BackgroundProperty, "Soft");
    }

    /// <summary>Focus mode: the item and Calmilla. No lists, no numbers, nothing that asks for you.</summary>
    private Control FocusPage(Item item)
    {
        var day = Label(DayName(_planner.Today), 14, color: "Dim");
        day.Margin = new(28, 0, 0, 0);
        day.VerticalAlignment = VerticalAlignment.Center;
        var otter = new Image { Name = "Calmilla", Tag = "focus", Source = Otters.Calmilla("focus"), Width = 76, Height = 76, Margin = new(12, 8, 22, 0) }.Say(T("Calmilla the otter", "Calmilla, der Otter"));
        var head = new DockPanel();
        DockPanel.SetDock(otter, Dock.Right);
        head.Children.Add(otter);
        if (_deck?.Visiting == true)
        {
            var guest = new Image { Name = "Dockmar", Source = Otters.Dockmar, Width = 76, Height = 76, Margin = new(12, 8, -8, 0) }.Say(T("Dockmar, the otter from Dockhand", "Dockmar, der Otter von Dockhand"));
            DockPanel.SetDock(guest, Dock.Right);
            head.Children.Add(guest);
        }
        if (_planner.Plan.CalmillaTalks)
        {
            var bubble = Card(Label(Calmilla.Focus(), 14), radius: 12);
            (bubble.Name, bubble.Padding, bubble.MaxWidth, bubble.VerticalAlignment) = ("Says", new(10, 6), 420, VerticalAlignment.Center);
            DockPanel.SetDock(bubble, Dock.Right);
            head.Children.Add(bubble);
        }
        head.Children.Add(day);
        // The window stays still: only what is inside the item's card scrolls.
        var card = (Border)FocusCard(item);
        var inside = card.Child!;
        card.Child = null;
        (inside.Margin, card.Padding) = (card.Padding, new(0));
        card.Child = Scroll("Page", inside);
        (card.MaxWidth, card.Margin, card.VerticalAlignment) = (940, new(24, 16, 24, 8), VerticalAlignment.Top);
        var actions = FocusActions(item);
        (actions.Name, actions.MaxWidth, actions.Margin) = ("Actions", 940, new(24, 8, 24, 16));
        DockPanel.SetDock(head, Dock.Top);
        DockPanel.SetDock(actions, Dock.Bottom);
        return new DockPanel { Children = { head, actions, card } };
    }

    private Control DayPage()
    {
        if (Focused && _planner.Now is { } only)
            return FocusPage(only);
        var today = _planner.Today;
        var (pose, line) = Calmilla.Today(_planner);
        var less = Button("Less", "−", () => _planner.MoreHoursToday(-.5)).Say(T("Fewer productive hours", "Weniger produktive Stunden"));
        var more = Button("More", "+", () => _planner.MoreHoursToday(.5)).Say(T("More productive hours", "Mehr produktive Stunden"));
        (less.MinHeight, less.Padding, more.MinHeight, more.Padding) = (28, new(9, 0), 28, new(9, 0));
        var hours = Row(6, less, Label(Hours(_planner.HoursOn(today)), 16, FontWeight.Medium), more, Label(T("productive hours", "produktiven Stunden"), 16));
        var help = Row(8, Button("PlanDay", T("Plan my day", "Meinen Tag planen"), () => Ask(Help.Plan)));
        if (_planner.Day.Count(i => !i.Done && i.Colleague is null) > 1)
            help.Children.Add(Button("Wait", T("What can wait?", "Was kann warten?"), () => Ask(Help.Wait)));
        var hero = Hero(DayName(today), pose, line, _planner.PlannedToday, _planner.HoursOn(today), _planner.Day.Where(i => i.Colleague is null), hours, _planner.Day.Where(i => i.Guessed && !i.Done && i.Colleague is null).Sum(i => i.Hours), help);

        var top = Column(8);
        var main = Column(8);
        if (_planner.LeftOver > 0)
        {
            var left = _planner.LeftOver;
            top.Children.Add(Card(Row(10, Label(left == 1 ? T("Good morning. One thing is still here from yesterday.", "Guten Morgen. Eine Sache ist von gestern noch da.")
                : T($"Good morning. {left} things are still here from yesterday.", $"Guten Morgen. {left} Dinge sind von gestern noch da."), 14),
                Button("SeenLeftOver", "OK", _planner.SeenLeftOver)), "Soft", "Line", 9));
        }
        foreach (var taken in _planner.Day.Where(i => !i.Done && i.Colleague is not null).ToList())
            top.Children.Add(ItemRow(taken, [("LetGo", "OK", () => _planner.Move(taken, Place.Backlog))], check: false));
        if (_help == Help.None && _planner.Now is { } now)
            top.Children.Add(FocusCard(now));
        var rest = _planner.Day.Where(i => !i.Done && i.Colleague is null).Skip(1).ToList();
        if (_help != Help.None)
            main.Children.Add(HelpPanel());
        else if (rest.Count > 0)
        {
            main.Children.Add(Sub(T("After that", "Danach")));
            main.Children.AddRange(rest.Select(i => ItemRow(i, [("Now", T("Do now", "Jetzt"), () => _planner.DoNow(i))])));
        }
        var done = _planner.Day.Where(i => i.Done).ToList();
        if (_help == Help.None && done.Count > 0)
        {
            main.Children.Add(Sub(T("Done today", "Heute erledigt")));
            main.Children.AddRange(done.Select(i => ItemRow(i, [])));
        }
        if (_help == Help.None && !_planner.Day.Any())
            main.Children.Add(Label(T("Nothing in your day yet. Take something from your week or the backlog.", "Noch nichts in deinem Tag. Nimm etwas aus der Woche oder dem Backlog."), color: "Dim"));

        Zone(main, i => _planner.Move(i, Place.Today));
        Zone(top, i => _planner.Move(i, Place.Today));
        var side = Column(8, Heading(T("Next in your week", "Als Nächstes in der Woche"), 18));
        side.Children.AddRange(_planner.LaterThisWeek.Select(i => ItemRow(i, [("Today", T("Today", "Heute"), () => _planner.Move(i, Place.Today))])));
        if (!_planner.LaterThisWeek.Any())
            side.Children.Add(Label(T("Nothing else this week.", "Sonst nichts diese Woche."), color: "Dim"));
        Zone(side, i => _planner.Move(i, Place.Week));
        return Page(hero, main, side, top);
    }

    private Control WeekPage()
    {
        var items = _planner.WeekWork.OrderBy(i => i.Place == Place.Week).ToList();
        var days = _planner.Plan.WeekDays;
        var hours = Label(T($"{Hours(_planner.HoursThisWeek)} until Friday", $"{Hours(_planner.HoursThisWeek)} bis Freitag"), 16, FontWeight.Medium);
        var room = _planner.HoursThisWeek - _planner.PlannedThisWeek;
        var show = Button("WeekDays", days ? T("Without days", "Ohne Tage") : T("With days", "Mit Tagen"), () =>
        {
            _planner.Plan.WeekDays = !days;
            _planner.Save();
        });
        var hero = Hero(T("This week", "Diese Woche"), room < 0 ? "breathe" : "tea", Calmilla.Week(_planner), _planner.PlannedThisWeek, _planner.HoursThisWeek, items, hours, items.Where(i => i.Guessed).Sum(i => i.Hours), Row(8, show));

        var waiting = Column(8, Sub(T("Waiting for others", "Warten auf andere")));
        waiting.Children.AddRange(_planner.WaitingForOthers.Select(i => ItemRow(i,
            [("Ready", T("Resume", "Weiter"), () => _planner.Move(i, Place.Week))])));
        if (!_planner.WaitingForOthers.Any())
            waiting.Children.Add(Label(T("You are not waiting for anyone.", "Du wartest auf niemanden."), color: "Dim"));

        if (days)
            return WeekByDays(hero, waiting);

        var today = Column(8, Sub(T("Today", "Heute")));
        today.Children.AddRange(_planner.Day.Where(i => !i.Done).Select(i => ItemRow(i, [("Later", T("Not today", "Nicht heute"), () => _planner.Move(i, Place.Week))])));
        var later = Column(8, Sub(T("Later this week", "Später in dieser Woche")));
        later.Children.AddRange(_planner.LaterThisWeek.Select(i => ItemRow(i,
            [("Today", T("Today", "Heute"), () => _planner.Move(i, Place.Today)), ("Back", T("Back", "Zurück"), () => _planner.Move(i, Place.Backlog))])));
        Zone(today, i => _planner.Move(i, Place.Today));
        Zone(later, i => _planner.Move(i, Place.Week));
        var left = Column(8, today, later);
        return Page(hero, left, waiting);
    }

    /// <summary>The days of the week that are left, today first.</summary>
    private IEnumerable<DateOnly> DaysLeftThisWeek() => Enumerable.Range(0, Math.Max(1, 5 - ((int)_planner.Today.DayOfWeek + 6) % 7)).Select(d => _planner.Today.AddDays(d));

    private Control WeekByDays(Control hero, Control waiting)
    {
        var days = DaysLeftThisWeek().ToList();
        var columns = new Grid { ColumnSpacing = 10 };
        foreach (var day in days)
        {
            var today = day == _planner.Today;
            var items = (today ? _planner.Day.Where(i => !i.Done && i.Colleague is null) : _planner.LaterThisWeek.Where(i => i.On == day)).ToList();
            var sum = items.Sum(i => i.Hours);
            var column = Column(7, Label(today ? T("Today", "Heute") : DayName(day), 16, FontWeight.Medium),
                Label(T($"{Hours(sum)} of {Hours(_planner.HoursOn(day))}", $"{Hours(sum)} von {Hours(_planner.HoursOn(day))}"), 13, color: sum > _planner.HoursOn(day) ? "Over" : "Dim"),
                new Meter([.. items.Select(i => (i.Kind.ToString(), i.Hours))], _planner.HoursOn(day)));
            column.Children.AddRange(items.Select(SmallCard));
            var box = Card(column, today ? "Soft" : "Card", today ? "Edge" : "Line", 9);
            (box.Name, box.MinHeight, box.VerticalAlignment) = ("Column" + (int)day.DayOfWeek, 180, VerticalAlignment.Stretch);
            var date = day;
            Zone(box, i => _planner.SetDay(i, date));
            columns.ColumnDefinitions.Add(new(GridLength.Star));
            Grid.SetColumn(box, columns.ColumnDefinitions.Count - 1);
            columns.Children.Add(box);
        }
        var any = Column(8, Sub(T("Any day", "Irgendwann")));
        any.Children.AddRange(_planner.LaterThisWeek.Where(i => i.On is null).Select(i => ItemRow(i,
            [("Today", T("Today", "Heute"), () => _planner.Move(i, Place.Today)), ("Back", T("Back", "Zurück"), () => _planner.Move(i, Place.Backlog))])));
        if (!_planner.LaterThisWeek.Any(i => i.On is null))
            any.Children.Add(Label(T("Everything has a day.", "Alles hat einen Tag."), color: "Dim"));
        Zone(any, i => _planner.Move(i, Place.Week));
        var under = new Grid { ColumnDefinitions = new("3*,2*"), ColumnSpacing = 24, Children = { any, waiting } };
        Grid.SetColumn(waiting, 1);
        var all = Column(16, columns, under);
        all.Margin = new(24, 16, 24, 24);
        DockPanel.SetDock(hero, Dock.Top);
        return new DockPanel { Children = { hero, Scroll("Page", all) } };
    }

    /// <summary>An item in the column of a day: its name and hours. A click opens it, where the day can be changed.</summary>
    private Control SmallCard(Item item)
    {
        var inside = Column(3, Label(item.Title, 13.5, FontWeight.Medium), Label($"{Below(item)} · {Hours(item.Hours)}", 12, color: "Dim"));
        var open = Plain("Open" + item.Id, inside, () => Open(item)).Say(item.Title);
        (open.HorizontalAlignment, open.Padding) = (HorizontalAlignment.Stretch, new(7, 5));
        var card = Card(open);
        card.Padding = new(0);
        Draggable(card, item);
        return card;
    }

    /// <summary>A header over two columns, and what goes over both of them.</summary>
    private static Control Page(Control hero, Control left, Control right, Control? over = null)
    {
        var columns = new Grid { ColumnDefinitions = new("3*,2*"), ColumnSpacing = 24, Children = { left, right } };
        Grid.SetColumn(right, 1);
        var all = Column(16);
        if (over is Panel { Children.Count: > 0 })
            all.Children.Add(over);
        all.Children.Add(columns);
        all.Margin = new(24, 16, 24, 24);
        DockPanel.SetDock(hero, Dock.Top);
        return new DockPanel { Children = { hero, Scroll("Page", all) } };
    }

    private static TextBlock Sub(string text)
    {
        var label = Label(text, 14, FontWeight.Medium, "Dim");
        label.Margin = new(4, 8, 0, 0);
        return label;
    }

    private Control FocusCard(Item item)
    {
        var title = Column(2, Label(item.Title, 24, FontWeight.Medium), Label(Below(item), 14, color: "Dim"));
        var head = new DockPanel();
        var hours = HoursChip(item);
        DockPanel.SetDock(hours, Dock.Right);
        hours.IsVisible = !Focused;
        var sign = Sign(item.Kind);
        sign.Margin = new(0, 0, 12, 0);
        DockPanel.SetDock(sign, Dock.Left);
        var open = Plain("Open" + item.Id, title, () => Open(item)).Say(item.Title);
        open.Padding = new(0);
        head.Children.AddRange([hours, sign, open]);

        var left = Column(12);
        var bar = new DockPanel();
        var focus = Focused;
        var size = Button("FocusMode", focus ? T("Leave focus mode", "Fokusmodus verlassen") : T("Focus mode", "Fokusmodus"), () =>
        {
            _focus = !focus;
            Draw();
        });
        (size.MinHeight, size.FontSize, size.Padding, size.Margin) = (28, 13, new(10, 2), new(12, 0, 0, 0));
        DockPanel.SetDock(size, Dock.Right);
        bar.Children.Add(size);
        bar.Children.Add(Label(T("Now", "Jetzt"), 13, FontWeight.Medium, "Accent"));
        var card = Column(12, bar, head);
        if (item.StoppedAt is { } note)
            card.Children.Add(Card(Label(T($"You stopped here: {note}", $"Hier warst du: {note}")), "Stopped", "Stopped", 9));
        // In focus mode they sit in their own bar under the card, out of the way of what you read.
        if (!focus && _cameUp)
            card.Children.Add(CameUpForm());
        else if (!focus)
        {
            card.Children.Add(new WrapPanel { ItemSpacing = 8, LineSpacing = 8, Children = { DoneButton(item), CameUpButton(), NotNowButton() } });
            card.Children.AddRange(AzureActions(item));
        }
        if (focus)
            left.Children.AddRange(YourOwn(item, "Now"));
        var about = focus ? About(item) : null;
        if (focus && about is null)
            card.Children.Add(left);
        else if (about is not null)
        {
            var both = new Grid { ColumnDefinitions = new("*,*"), ColumnSpacing = 28, Margin = new(0, 4, 0, 0), Children = { left, about } };
            Grid.SetColumn(about, 1);
            card.Children.Add(both);
        }
        var border = Card(card, border: focus ? "Line" : "Edge", radius: 13);
        border.Name = "Focus";
        Draggable(border, item);
        (border.BorderThickness, border.Padding) = (new(focus ? 1 : 2), focus ? new(26, 20) : new(18, 14));
        return border;
    }

    private Button DoneButton(Item item) => Button("Done", T("Done", "Erledigt"), () => _planner.SetDone(item, true), main: true);
    private Button CameUpButton() => Button("CameUp", T("Something came up", "Da kam was dazwischen"), () => { _cameUp = true; Draw(); });
    private Button NotNowButton() => Button("NotNow", T("Not now", "Jetzt nicht"), _planner.NotNow);

    /// <summary>The bar under the item in focus mode: finishing it on the right, stepping away quietly on the left.</summary>
    private Control FocusActions(Item item)
    {
        if (_cameUp)
            return CameUpForm();
        var away = Row(4, CameUpButton(), NotNowButton());
        foreach (var button in away.Children.Cast<Button>())
        {
            (button.Background, button.BorderThickness) = (Brushes.Transparent, new(0));
            button.Paint(Avalonia.Controls.Button.ForegroundProperty, "Dim");
        }
        var left = Column(8, away);
        left.Children.AddRange(AzureActions(item));
        var done = DoneButton(item);
        (done.MinWidth, done.HorizontalContentAlignment, done.VerticalAlignment) = (140, HorizontalAlignment.Center, VerticalAlignment.Bottom);
        var bar = new DockPanel();
        DockPanel.SetDock(done, Dock.Right);
        bar.Children.AddRange([done, left]);
        return bar;
    }

    private Control CameUpForm()
    {
        var what = new TextBox { Name = "What", Text = _what, PlaceholderText = T("What came up?", "Was kam dazwischen?") }.Say(T("What came up", "Was dazwischen kam"));
        var where = new TextBox { Name = "Where", Text = _where, PlaceholderText = T("Where did you stop? So you find your way back", "Wo warst du gerade? Damit du zurückfindest") }.Say(T("Where you stopped", "Wo du warst"));
        // Kept, because what Azure reads in between draws the page anew.
        what.TextChanged += (_, _) => _what = what.Text ?? "";
        where.TextChanged += (_, _) => _where = where.Text ?? "";
        void Ok()
        {
            var (said, at) = (_what, _where);
            (_cameUp, _what, _where) = (false, "", "");
            _planner.SomethingCameUp(said, at);
        }
        foreach (var box in new[] { what, where })
            box.KeyDown += (_, e) => { if (e.Key == Key.Enter) Ok(); };
        what.AttachedToVisualTree += (_, _) => what.Focus();
        return Column(8, what, where, Row(8, Button("CameUpOk", "OK", Ok, main: true), Button("CameUpCancel", T("Cancel", "Abbrechen"), () => { (_cameUp, _what, _where) = (false, "", ""); Draw(); })));
    }

    private static string Below(Item item) => item.Number is { } n ? $"{item.Type ?? Name(item.Kind)} {n}" : Name(item.Kind);

    /// <summary>One item in a list, with what you can do with it.</summary>
    private Control ItemRow(Item item, (string Name, string Text, Action Click)[] actions, bool check = true)
    {
        var row = new DockPanel();
        if (check)
        {
            var done = new CheckBox { Name = "Check" + item.Id, IsChecked = item.Done, MinWidth = 28, VerticalAlignment = VerticalAlignment.Center }.Say(T($"Done: {item.Title}", $"Erledigt: {item.Title}"));
            done.IsCheckedChanged += (_, _) => _planner.SetDone(item, done.IsChecked == true);
            DockPanel.SetDock(done, Dock.Left);
            row.Children.Add(done);
        }
        var sign = Sign(item.Kind);
        sign.Margin = new(0, 0, 6, 0);
        DockPanel.SetDock(sign, Dock.Left);
        row.Children.Add(sign);
        var buttons = Row(6);
        foreach (var (name, text, click) in actions)
        {
            var button = Button(name + item.Id, text, click);
            (button.MinHeight, button.FontSize, button.Padding) = (32, 14, new(10, 3));
            buttons.Children.Add(button);
        }
        buttons.Margin = new(6, 0, 0, 0);
        DockPanel.SetDock(buttons, Dock.Right);
        row.Children.Add(buttons);
        var hours = HoursChip(item);
        hours.Margin = new(8, 0, 0, 0);
        DockPanel.SetDock(hours, Dock.Right);
        row.Children.Add(hours);

        var title = Label(item.Title, 15.5, FontWeight.Medium, item.Done || item.Colleague is not null ? "Dim" : "Ink");
        if (item.Done)
            title.TextDecorations = TextDecorations.Strikethrough;
        var below = item.Colleague is { } who ? T($"{Below(item)} · {who} has it", $"{Below(item)} · bei {who}") : Below(item);
        if (item.Waiting is { Length: > 0 } waits)
            below += T($" · waiting for {waits}", $" · wartet auf {waits}");
        if (item.Steps.Count > 0)
            below += T($" · {item.Steps.Count(s => s.Done)} of {item.Steps.Count} steps", $" · {item.Steps.Count(s => s.Done)} von {item.Steps.Count} Schritten");
        if (item.New)
            below = T("New · ", "Neu · ") + below;
        if (item.Gone && !item.Done)
            below += T(" · in none of your lists any more", " · in keiner deiner Listen mehr");
        if (Planning.ReleaseOf(_planner, item) is { } release)
            below += $" · {release.Name}";
        var open = Plain("Open" + item.Id, Column(1, title, Label(below, 13, color: "Dim")), () => Open(item)).Say(item.Title);
        open.Padding = new(6, 3);
        open.HorizontalAlignment = HorizontalAlignment.Stretch;
        row.Children.Add(open);
        var card = Card(row);
        card.Padding = new(8, 4);
        if (item.Colleague is null && !item.Done)
            Draggable(card, item);
        return card;
    }

    // Says "there is more here" without a box around the number.
    private static readonly TextDecorationCollection Dotted =
    [
        new TextDecoration
        {
            Location = TextDecorationLocation.Underline, StrokeDashArray = [1, 2.5], StrokeThickness = 1.5, StrokeThicknessUnit = TextDecorationUnit.Pixel,
            StrokeOffset = 3, StrokeOffsetUnit = TextDecorationUnit.Pixel,
        },
    ];

    /// <summary>The hours of an item. A guess is marked and slanted, a tip says so, and a click changes them.</summary>
    private Button HoursChip(Item item)
    {
        var text = item.Guessed ? "~" + Hours(item.Hours) : Hours(item.Hours);
        var chip = new Button
        {
            Name = "Hours" + item.Id, Content = new TextBlock { Text = text, TextDecorations = Dotted }, FontSize = 14, MinHeight = 30, Padding = new(8, 2), Background = Brushes.Transparent, BorderThickness = new(0), VerticalAlignment = VerticalAlignment.Center,
        }.Say(T($"Hours of {item.Title}: {text}", $"Stunden für {item.Title}: {text}"));
        if (item.Guessed)
        {
            chip.FontStyle = FontStyle.Italic;
            chip.Paint(Avalonia.Controls.Button.ForegroundProperty, "Dim");
        }
        ToolTip.SetTip(chip, item.Guessed
            ? T($"A guess from the type. Click to set the hours.", $"Geschätzt nach dem Typ. Klick, um die Stunden festzulegen.")
            : T("Click to change the hours.", "Klick, um die Stunden zu ändern."));
        var flyout = new Flyout();
        var choices = new WrapPanel { ItemSpacing = 6, LineSpacing = 6, MaxWidth = 250 };
        foreach (var h in new[] { .5, 1, 1.5, 2, 3, 4, 6, 8 })
            choices.Children.Add(Button($"Set{item.Id}-{h * 10:0}", Hours(h), () => { flyout.Hide(); _planner.SetHours(item, h); }));
        if (item.MyHours is not null)
            choices.Children.Add(Button("Unset" + item.Id, item.BoardHours is null ? T("Back to the guess", "Zurück zur Schätzung") : T("Back to the board's hours", "Zurück zu den Stunden vom Board"), () => { flyout.Hide(); _planner.SetHours(item, null); }));
        flyout.Content = choices;
        chip.Flyout = flyout;
        return chip;
    }
}
