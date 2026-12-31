using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.LogicalTree;
using Avalonia.Layout;
using Avalonia.Media;
using Pensum.Core;
using static Pensum.Core.Texts;
using static Pensum.Look;

namespace Pensum;

internal sealed partial class MainWindow
{
    /// <summary>The wide part of a page, which scrolls, and the side column for the hours.</summary>
    private static Control Split(Control main, Control? rail, bool scrolls = true)
    {
        if (scrolls)
            main.Margin = new(22, 18);
        var page = new DockPanel();
        if (rail is not null)
        {
            var side = new Border { Name = "Rail", Width = 320, BorderThickness = new(1, 0, 0, 0), Child = Scroll("Side", rail) }
                .Paint(Border.BackgroundProperty, "Bg").Paint(Border.BorderBrushProperty, "Line");
            rail.Margin = new(26, 28);
            DockPanel.SetDock(side, Dock.Right);
            page.Children.Add(side);
        }
        page.Children.Add(scrolls ? Scroll("Page", main) : main);
        return page;
    }

    private static TextBlock RailTitle(string text) => Label(text, 13, FontWeight.SemiBold, "Dim");

    /// <summary>How much room is left, in big, and what it is made of.</summary>
    private static StackPanel RailHours(string title, double planned, double capacity, Control hours, IEnumerable<Item> items)
    {
        var room = capacity - planned;
        var big = Heading(room >= 0 ? T($"{Hours(room)} free", $"{Hours(room)} frei") : T($"{Hours(-room)} too much", $"{Hours(-room)} zu viel"), 31);
        if (room < 0)
            big.Paint(TextBlock.ForegroundProperty, "Over");
        var of = new WrapPanel { ItemSpacing = 5, Children = { Label(T($"{Hours(planned)} planned of", $"{Hours(planned)} geplant von"), 14, color: "Dim"), hours } };
        var meter = new Meter([.. items.Select(i => (i.Kind.ToString(), i.Hours))], capacity) { Height = 12, Margin = new(0, 16, 0, 10) };
        return Column(6, RailTitle(title), big, of, meter);
    }

    private static Control Dot(Kind kind) => new Border { Width = 10, Height = 10, CornerRadius = new(3), Margin = new(0, 0, 9, 0), VerticalAlignment = VerticalAlignment.Center }
        .Paint(Border.BackgroundProperty, kind.ToString()).Say(Name(kind));

    /// <summary>An item in the side column: its name, its hours, and one or two things to do with it.</summary>
    private Control RailItem(Item item, (string Name, string Text, Action Click)[] actions)
    {
        var line = new DockPanel();
        var buttons = Row(4);
        foreach (var (name, text, click) in actions)
        {
            var button = Button(name + item.Id, text, click);
            (button.MinHeight, button.FontSize, button.Padding) = (28, 13, new(9, 2));
            buttons.Children.Add(button);
        }
        buttons.Margin = new(8, 0, 0, 0);
        DockPanel.SetDock(buttons, Dock.Right);
        var dot = Dot(item.Kind);
        DockPanel.SetDock(dot, Dock.Left);
        var title = Label(item.Title, 14);
        var below = item.Colleague is { } who ? T($"{who} has it", $"bei {who}") : item.Waiting is { Length: > 0 } waits ? T($"waiting for {waits}", $"wartet auf {waits}") : Below(item);
        var open = Plain("Open" + item.Id, Column(0, title, Label($"{below} · {(item.Guessed ? "~" : "")}{Hours(item.Hours)}", 12, color: "Dim")), () => Open(item)).Say(item.Title);
        (open.Padding, open.HorizontalAlignment) = (new(0, 3), HorizontalAlignment.Stretch);
        line.Children.AddRange([buttons, dot, open]);
        // Without a background only the words could be picked up.
        var whole = new Border { Child = line, Background = Brushes.Transparent };
        if (item.Colleague is null)
            Draggable(whole, item);
        return whole;
    }

    /// <summary>The day's or the week's name with its date, and Calmilla.</summary>
    private Control DayHeading(string pose, string line, Thickness around)
    {
        var date = Label($"{DayOfYear(_planner.Today)} · {WeekNumber(_planner.Today)}", 13, color: "Dim");
        date.Margin = new(0, 7, 0, 0);
        var name = Row(10, Heading(DayName(_planner.Today), 24), date);
        name.VerticalAlignment = VerticalAlignment.Center;
        name.VerticalAlignment = VerticalAlignment.Top;
        name.Margin = new(0, 14, 0, 0);
        var row = new DockPanel { Height = 132, Margin = around };
        var otter = new Image { Name = "Calmilla", Tag = pose, Source = Otters.Calmilla(pose), Width = 116, Height = 116, Margin = new(12, 0, 0, 0), VerticalAlignment = VerticalAlignment.Bottom }.Say(T("Calmilla the otter", "Calmilla, der Otter"));
        DockPanel.SetDock(otter, Dock.Right);
        row.Children.Add(otter);
        if (Focused && _deck?.Visiting == true)
        {
            var guest = new Image { Name = "Dockmar", Source = Otters.Dockmar, Width = 76, Height = 76, Margin = new(12, 8, -8, 0) }.Say(T("Dockmar, the otter from Dockhand", "Dockmar, der Otter von Dockhand"));
            DockPanel.SetDock(guest, Dock.Right);
            row.Children.Add(guest);
        }
        if (_planner.Plan.CalmillaTalks)
        {
            var bubble = Card(Label(line, 14), radius: 14);
            (bubble.Name, bubble.Padding, bubble.MaxWidth, bubble.VerticalAlignment, bubble.Margin) = ("Says", new(14, 9), 380, VerticalAlignment.Top, new(16, 12, 0, 0));
            DockPanel.SetDock(bubble, Dock.Right);
            row.Children.Add(bubble);
        }
        row.Children.Add(name);
        // The valley stays behind the date and her.
        var land = Valley.Band();
        (land.Height, land.VerticalAlignment) = (100, VerticalAlignment.Bottom);
        return new Panel { Name = "Header", Children = { Valley.Sky(fadesBelow: true), land, row } };
    }

    /// <summary>Focus mode: the item and Calmilla, over the whole window. No lists, no numbers, nothing that asks for you.</summary>
    private Control FocusPage(Item item)
    {
        var head = DayHeading("focus", Calmilla.Focus(), new(40, 0, 34, 0));
        // The window stays still: only what is inside the item's card scrolls.
        var card = (Border)FocusCard(item);
        var inside = card.Child!;
        card.Child = null;
        (inside.Margin, card.Padding) = (card.Padding, new(0));
        var scroll = Scroll("Page", inside);
        card.Child = scroll;
        card.Margin = new(40, 12, 40, 8);
        // Your notes take what height there is.
        if (inside.GetLogicalDescendants().OfType<TextBox>().FirstOrDefault(b => b.Name == "NowNotes") is { } notes)
        {
            notes.MaxHeight = double.PositiveInfinity;
            scroll.SizeChanged += (_, e) => notes.MinHeight = Math.Max(160, e.NewSize.Height - 240);
        }
        var actions = FocusActions(item);
        (actions.Name, actions.Margin) = ("Actions", new(40, 8, 40, 18));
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
        if (!_showDone && _help == Help.None && _planner.Day.Any() && _planner.Day.All(i => i.Done) && _connection is not { Needs.Count: > 0 })
            return Split(Finished(), DayRail(), scrolls: false);
        var head = DayHeading(pose, line, new(22, 0));
        // Out to the edges of the page, past its margin.
        head.Margin = new(-22, -18, -22, 0);
        var main = Column(14, head);

        if (_help == Help.None && NeedsCard() is { } needs)
            main.Children.Add(needs);

        var top = Column(8);
        // When she doesn't ask about the day, what is left from before is still said.
        if (_planner.LeftOver > 0 && !_planner.Plan.CalmillaTalks)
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
        Zone(top, i => _planner.Move(i, Place.Today));
        if (top.Children.Count > 0)
            main.Children.Add(top);

        var rest = Column(8);
        if (_help != Help.None)
            rest.Children.Add(HelpPanel());
        else
        {
            var after = _planner.Day.Where(i => !i.Done && i.Colleague is null).Skip(1).ToList();
            if (after.Count > 0)
            {
                rest.Children.Add(Sub(T("After that", "Danach")));
                rest.Children.AddRange(after.Select(i => ItemRow(i, [("Now", T("Do now", "Jetzt"), () => _planner.DoNow(i))])));
            }
            var done = _planner.Day.Where(i => i.Done).ToList();
            if (done.Count > 0)
            {
                rest.Children.Add(Sub(T("Done today", "Heute erledigt")));
                rest.Children.AddRange(done.Select(i => ItemRow(i, [])));
            }
            if (!_planner.Day.Any())
                rest.Children.Add(Label(T("Nothing in your day yet. Take something from your week or the backlog.", "Noch nichts in deinem Tag. Nimm etwas aus der Woche oder dem Backlog."), color: "Dim"));
        }
        Zone(rest, i => _planner.Move(i, Place.Today));
        main.Children.Add(rest);
        return Split(main, DayRail());
    }

    /// <summary>Everything in the day is done: nothing but that, and her in the valley.</summary>
    private Control Finished()
    {
        var count = _planner.Day.Count();
        var title = Heading(T("That's today.", "Das war heute."), 24);
        var about = Label(count == 1 ? T("One thing done, nothing left over. See you tomorrow.", "Eine Sache erledigt, nichts bleibt liegen. Bis morgen.")
            : T($"{count} things done, nothing left over. See you tomorrow.", $"{count} Dinge erledigt, nichts bleibt liegen. Bis morgen."), 14, color: "Dim");
        title.TextAlignment = about.TextAlignment = TextAlignment.Center;
        var mine = Plain("ShowDone", T("What I did", "Was ich geschafft habe"), () => { _showDone = true; Draw(); });
        mine.HorizontalAlignment = HorizontalAlignment.Center;
        var words = Column(6, title, about, mine);
        (words.VerticalAlignment, words.Margin) = (VerticalAlignment.Top, new(24, 90, 24, 0));
        var otter = new Image { Name = "Calmilla", Tag = "glad", Source = Otters.Calmilla("glad"), Width = 190, Height = 190, VerticalAlignment = VerticalAlignment.Bottom, Margin = new(0, 0, 0, 34) }
            .Say(T("Calmilla the otter", "Calmilla, der Otter"));
        var page = Valley.Behind(new Panel { Children = { words, otter } });
        Zone(page, i => _planner.Move(i, Place.Today));
        return page;
    }

    private Control DayRail()
    {
        var less = Button("Less", "−", () => _planner.MoreHoursToday(-.5)).Say(T("Fewer productive hours", "Weniger produktive Stunden"));
        var more = Button("More", "+", () => _planner.MoreHoursToday(.5)).Say(T("More productive hours", "Mehr produktive Stunden"));
        foreach (var step in new[] { less, more })
            (step.Width, step.Height, step.MinHeight, step.Padding, step.FontSize) = (20, 20, 20, new(0), 13);
        var hours = Row(5, less, Label(Hours(_planner.HoursOn(_planner.Today)), 14, FontWeight.SemiBold), more, Label(T("productive", "produktiv"), 14, color: "Dim"));
        var mine = _planner.Day.Where(i => i.Colleague is null).ToList();
        var rail = RailHours(T("Today", "Heute"), _planner.PlannedToday, _planner.HoursOn(_planner.Today), hours, mine);
        foreach (var item in mine)
        {
            var row = new DockPanel();
            var (dot, sum) = (Dot(item.Kind), Label(Hours(item.Hours), 13, color: "Dim"));
            DockPanel.SetDock(dot, Dock.Left);
            DockPanel.SetDock(sum, Dock.Right);
            var title = Label(item.Title, 13, color: item.Done ? "Dim" : "Ink");
            (title.TextWrapping, title.TextTrimming) = (TextWrapping.NoWrap, TextTrimming.CharacterEllipsis);
            row.Children.AddRange([dot, sum, title]);
            rail.Children.Add(row);
        }
        var guessed = mine.Where(i => i.Guessed && !i.Done).Sum(i => i.Hours);
        if (guessed > 0)
            rail.Children.Add(Label(T($"{Hours(guessed)} of this is a guess", $"{Hours(guessed)} davon sind geschätzt"), 12, color: "Dim"));
        var help = new WrapPanel { ItemSpacing = 8, LineSpacing = 8, Margin = new(0, 18, 0, 0), Children = { Button("PlanDay", T("Plan my day", "Meinen Tag planen"), () => Ask(Help.Plan)) } };
        if (_planner.Day.Count(i => !i.Done && i.Colleague is null) > 1)
            help.Children.Add(Button("Wait", T("What can wait?", "Was kann warten?"), () => Ask(Help.Wait)));
        rail.Children.Add(help);

        var next = Column(10, RailTitle(T("Next in your week", "Als Nächstes in der Woche")));
        next.Margin = new(0, 36, 0, 0);
        next.Children.AddRange(_planner.LaterThisWeek.Select(i => RailItem(i, [("Today", T("Today", "Heute"), () => _planner.Move(i, Place.Today))])));
        if (!_planner.LaterThisWeek.Any())
            next.Children.Add(Label(T("Nothing else this week.", "Sonst nichts diese Woche."), 13, color: "Dim"));
        Zone(next, i => _planner.Move(i, Place.Week));
        rail.Children.Add(next);
        return rail;
    }

    private Control WeekPage()
    {
        var days = _planner.Plan.WeekDays;
        Button View(string name, string text, bool on, bool set)
        {
            var button = Button(name, text, () =>
            {
                _planner.Plan.WeekDays = set;
                _planner.Save();
            });
            (button.MinHeight, button.FontSize, button.Padding, button.BorderThickness, button.CornerRadius) = (28, 13, new(11, 1), new(0), new(7));
            if (on)
                (button.FontWeight, _) = (FontWeight.SemiBold, button.Paint(Avalonia.Controls.Button.BackgroundProperty, "Mist"));
            else
                button.Background = Brushes.Transparent;
            return button;
        }
        var switches = Card(Row(2, View("AsList", T("List", "Liste"), !days, false), View("AsDays", T("Days", "Tage"), days, true)), radius: 9);
        (switches.Padding, switches.VerticalAlignment) = (new(2), VerticalAlignment.Center);
        var number = Label(WeekNumber(_planner.Today), 13, color: "Dim");
        number.Margin = new(0, 7, 0, 0);
        var heading = new DockPanel();
        DockPanel.SetDock(switches, Dock.Right);
        heading.Children.AddRange([switches, Row(10, Heading(T("This week", "Diese Woche"), 24), number)]);

        var today = Column(8, Sub(T("Today", "Heute")));
        today.Children.AddRange(_planner.Day.Where(i => !i.Done).Select(i => ItemRow(i, [("Later", T("Not today", "Nicht heute"), () => _planner.Move(i, Place.Week))])));
        Zone(today, i => _planner.Move(i, Place.Today));
        var later = Column(8);
        void Group(string title, IEnumerable<Item> items, DateOnly? day, string name)
        {
            var group = Column(8, Sub(title));
            group.Name = name;
            group.Children.AddRange(items.Select(i => ItemRow(i,
                [("Today", T("Today", "Heute"), () => _planner.Move(i, Place.Today)), ("Back", T("Back", "Zurück"), () => _planner.Move(i, Place.Backlog))])));
            Zone(group, day is { } date ? i => _planner.SetDay(i, date) : i => _planner.Move(i, Place.Week));
            later.Children.Add(group);
        }
        if (days)
        {
            foreach (var day in _planner.DaysLeft.Skip(1))
            {
                var items = _planner.LaterThisWeek.Where(i => i.On == day).ToList();
                Group(T($"{DayName(day)} · {Hours(items.Sum(i => i.Hours))} of {Hours(_planner.HoursOn(day))}", $"{DayName(day)} · {Hours(items.Sum(i => i.Hours))} von {Hours(_planner.HoursOn(day))}"), items, day, "Column" + (int)day.DayOfWeek);
            }
            Group(T("Any day", "Irgendwann"), _planner.LaterThisWeek.Where(i => i.On is null || i.On <= _planner.Today), null, "AnyDay");
        }
        else
            Group(T("Later this week", "Später in dieser Woche"), _planner.LaterThisWeek, null, "Later");

        var columns = new Grid { ColumnDefinitions = new("*,1.15*"), ColumnSpacing = 16, Children = { today, later } };
        Grid.SetColumn(later, 1);
        return Split(Column(14, heading, columns), WeekRail());
    }

    /// <summary>The week's hours, whether the releases fit, and what waits for others.</summary>
    private StackPanel WeekRail()
    {
        var items = _planner.WeekWork.ToList();
        var hours = Label(T($"{Hours(_planner.HoursThisWeek)} productive", $"{Hours(_planner.HoursThisWeek)} produktiv"), 14, color: "Dim");
        var rail = RailHours(T("Week", "Woche"), _planner.PlannedThisWeek, _planner.HoursThisWeek, hours, items);
        if (_planner.Plan.CalmillaTalks && _tab == Tab.Week)
        {
            var says = Label(Calmilla.Week(_planner), 13, color: "Dim");
            says.Name = "Says";
            rail.Children.Add(says);
        }
        foreach (var release in _planner.Plan.Releases.OrderBy(r => r.Due))
        {
            var look = Planning.Look(_planner, release);
            var fits = Label(look.Over <= 0 ? T("fits", "passt") : T($"{Hours(look.Over)} too much", $"{Hours(look.Over)} zu viel"), 13, color: look.Over <= 0 ? "Review" : "Over");
            var line = new DockPanel { Margin = new(0, 6, 0, 0) };
            DockPanel.SetDock(fits, Dock.Right);
            line.Children.AddRange([fits, Label(T($"{release.Name} is due {DayOfYear(release.Due)}", $"{release.Name} ist fällig am {DayOfYear(release.Due)}"), 13)]);
            rail.Children.Add(line);
        }
        if (_tab == Tab.Week)
        {
            var waiting = Column(10, RailTitle(T("Waiting for others", "Warten auf andere")));
            waiting.Margin = new(0, 36, 0, 0);
            waiting.Children.AddRange(_planner.WaitingForOthers.Select(i => RailItem(i, [("Ready", T("Resume", "Weiter"), () => _planner.Move(i, Place.Week))])));
            if (!_planner.WaitingForOthers.Any())
                waiting.Children.Add(Label(T("You are not waiting for anyone.", "Du wartest auf niemanden."), 13, color: "Dim"));
            rail.Children.Add(waiting);
        }
        return rail;
    }

    private static TextBlock Sub(string text)
    {
        var label = Label(text, 14, FontWeight.Medium, "Dim");
        label.Margin = new(4, 8, 0, 0);
        return label;
    }

    /// <summary>The item you are on: what to do in it on the left, your notes on the right.</summary>
    private Control FocusCard(Item item)
    {
        var focus = Focused;
        var facts = Row(5, Label(string.Join(" · ", new[] { Below(item), item.State, item.Priority is { } p ? T($"Priority {p}", $"Priorität {p}") : "" }.Where(t => t.Length > 0)), 13.5, color: "Dim"));
        if (!focus)
            facts.Children.AddRange([Label("·", 13.5, color: "Dim"), HoursChip(item)]);
        var title = Column(2, Label(item.Title, focus ? 28 : 20, FontWeight.SemiBold));
        var open = Plain("Open" + item.Id, title, () => Open(item)).Say(item.Title);
        open.Padding = new(0);
        var size = Button("FocusMode", focus ? T("Leave focus mode", "Fokusmodus verlassen") : T("Focus mode", "Fokusmodus"), () =>
        {
            _focus = !focus;
            Draw();
        });
        (size.MinHeight, size.FontSize, size.Padding, size.Margin, size.VerticalAlignment) = (30, 13, new(11, 2), new(12, 0, 0, 0), VerticalAlignment.Top);
        var head = new DockPanel();
        DockPanel.SetDock(size, Dock.Right);
        var dot = Dot(item.Kind);
        (dot.VerticalAlignment, dot.Margin) = (VerticalAlignment.Top, new(0, focus ? 15 : 10, 11, 0));
        DockPanel.SetDock(dot, Dock.Left);
        head.Children.AddRange([size, dot, Column(2, open, facts)]);

        var card = Column(12, head);
        if (item.StoppedAt is { } note)
            card.Children.Add(Card(Label(T($"You stopped here: {note}", $"Hier warst du: {note}")), "Stopped", "Stopped", 9));
        var (steps, notes) = YourOwn(item, "Now");
        var left = Column(12, steps);
        var right = Column(12, notes);
        if (item.Number is not null)
        {
            LoadComments(item);
            left.Children.AddRange(Description(item, focus ? 30 : 6));
            if (focus)
                right.Children.AddRange(Comments(item));
        }
        var both = new Grid { ColumnDefinitions = new("*,*"), ColumnSpacing = focus ? 34 : 24, Children = { left, right } };
        Grid.SetColumn(right, 1);
        card.Children.Add(both);
        // In focus mode they sit in their own bar under the card, out of the way of what you read.
        if (!focus && _cameUp)
            card.Children.Add(CameUpForm());
        else if (!focus)
        {
            var actions = new DockPanel();
            var done = DoneButton(item);
            (done.MinWidth, done.VerticalAlignment) = (110, VerticalAlignment.Bottom);
            DockPanel.SetDock(done, Dock.Right);
            var away = Column(8, Row(8, CameUpButton(), NotNowButton()));
            away.Children.AddRange(AzureActions(item));
            actions.Children.AddRange([done, away]);
            card.Children.Add(actions);
        }
        var border = Card(card, border: focus ? "Line" : "Edge", radius: 14);
        border.Name = "Focus";
        Draggable(border, item);
        (border.BorderThickness, border.Padding) = (new(focus ? 1 : 2), focus ? new(34, 26) : new(18, 16));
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

    private static string Below(Item item) => item.Signal is not null ? T("Needs you", "Braucht dich") : item.Number is { } n ? $"{item.Type ?? Name(item.Kind)} {n}" : Name(item.Kind);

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
        var dot = Dot(item.Kind);
        dot.Margin = new(2, 0, 6, 0);
        DockPanel.SetDock(dot, Dock.Left);
        row.Children.Add(dot);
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
        var open = Plain("Open" + item.Id, Column(1, title, Label(About(item), 13, color: "Dim")), () => Open(item)).Say(item.Title);
        open.Padding = new(6, 3);
        open.HorizontalAlignment = HorizontalAlignment.Stretch;
        row.Children.Add(open);
        var card = Card(row);
        card.Padding = new(8, 4);
        if (item.Colleague is null && !item.Done)
            Draggable(card, item);
        return card;
    }

    /// <summary>The line under an item's name: what it is, and what else is worth knowing.</summary>
    private string About(Item item)
    {
        var below = item.Colleague is { } who ? T($"{Below(item)} · {who} has it", $"{Below(item)} · bei {who}") : Below(item);
        if (item.Size is { } size)
        {
            below += size.Files == 1 ? T(" · 1 file", " · 1 Datei") : T($" · {size.Files} files in {size.Folders} {(size.Folders == 1 ? "folder" : "folders")}", $" · {size.Files} Dateien in {size.Folders} Ordnern");
            if (size.Comments > 0)
                below += size.Comments == 1 ? T(" · 1 open comment", " · 1 offener Kommentar") : T($" · {size.Comments} open comments", $" · {size.Comments} offene Kommentare");
        }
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
        return below;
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
