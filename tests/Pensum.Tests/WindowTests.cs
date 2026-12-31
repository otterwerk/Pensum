using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Input.Raw;
using Avalonia.Interactivity;
using Avalonia.Media.Imaging;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using OtterKit.App;
using Pensum.Core;
using Pensum.Core.Dockhand;

namespace Pensum.Tests;

public static class HeadlessApp
{
    public static AppBuilder BuildAvaloniaApp() => AppBuilder.Configure<App>().UseSkia().UseHeadless(new() { UseHeadlessDrawing = false });
}

/// <summary>Clicks through the real windows. With PENSUM_SHOTS set to a folder, it also saves pictures there.</summary>
public sealed class WindowTests
{
    private static readonly HeadlessUnitTestSession Session = HeadlessUnitTestSession.StartNew(typeof(HeadlessApp));

    private static Task On(Action<MainWindow, Planner> test, Language language = Language.English) => Session.Dispatch(() =>
    {
        var at = new DateTime(2026, 12, 30, 9, 0, 0);
        var planner = new Planner(Samples.Plan(DateOnly.FromDateTime(at), language), new FixedClock(at));
        var window = new MainWindow(planner);
        window.Show();
        Dispatcher.UIThread.RunJobs();
        try
        {
            test(window, planner);
        }
        finally
        {
            window.Close();
            Texts.Use(Language.English);
        }
        return true;
    }, CancellationToken.None);

    private static T Find<T>(Window w, string name) where T : Control
    {
        Dispatcher.UIThread.RunJobs();
        return w.GetVisualDescendants().OfType<T>().First(c => c.Name == name);
    }

    private static void Click(Window w, string name)
    {
        Find<Button>(w, name).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Dispatcher.UIThread.RunJobs();
    }

    private static IEnumerable<string> Words(Window w)
    {
        Dispatcher.UIThread.RunJobs();
        return Visible(w);
    }

    private static IEnumerable<string> Visible(Window w) => w.GetVisualDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible).Select(t => t.Text ?? "").Where(t => t.Any(char.IsLetter));

    private static void Shot(Window w, string name)
    {
        if (Environment.GetEnvironmentVariable("PENSUM_SHOTS") is not { Length: > 0 } folder)
            return;
        Directory.CreateDirectory(folder);
        foreach (var (theme, suffix) in new[] { (ThemeVariant.Light, "light"), (ThemeVariant.Dark, "dark") })
        {
            Application.Current!.RequestedThemeVariant = theme;
            Dispatcher.UIThread.RunJobs();
            AvaloniaHeadlessPlatform.ForceRenderTimerTick();
            w.CaptureRenderedFrame()!.Save(Path.Combine(folder, $"{name}-{suffix}.png"), new PngBitmapEncoderOptions());
        }
        Application.Current!.RequestedThemeVariant = ThemeVariant.Default;
    }

    [Fact]
    public Task Waiting_days_search_and_undo_work_from_the_window() => On((w, p) =>
    {
        var item = p.LaterThisWeek.First();
        Click(w, "TabWeek");
        Click(w, "Open" + item.Id);
        Click(w, "WaitStart");
        Find<TextBox>(w, "ForWhat").Text = "Sam";
        Click(w, "WaitOk");
        Assert.Equal("Sam", item.Waiting);
        Assert.Contains("Waiting for others", Words(w));
        Shot(w, "week-waiting");
        Click(w, "Undo");
        Assert.Null(item.Waiting);

        Click(w, "AsDays");
        var tomorrow = p.Today.AddDays(1);
        Click(w, "Open" + item.Id);
        Click(w, "Day" + (int)tomorrow.DayOfWeek + "x");
        Assert.Equal(tomorrow, item.On);
        Click(w, "Close");
        Shot(w, "week-days");

        Click(w, "TabBacklog");
        var hidden = p.Plan.Items.First(i => i.Place == Place.Backlog && !i.Done && !p.Backlog(p.ShownLists.First()).Contains(i));
        Find<TextBox>(w, "Find").Text = hidden.Title;
        Assert.Contains("Found in all lists", Words(w));
        Assert.Contains(hidden.Title, Words(w));
        Find<TextBox>(w, "Find").Text = "e";
        Words(w);
        Shot(w, "search");
        Find<TextBox>(w, "Find").Text = "nothing has this name";
        Assert.Contains("Nothing found.", Words(w));
    });

    [Fact]
    public Task Steps_and_notes_are_written_in_focus_mode() => On((w, p) =>
    {
        Click(w, "FocusMode");
        var now = p.Now!;
        var before = now.Steps.Count;
        Find<TextBox>(w, "NowNewStep").Focus();
        Find<TextBox>(w, "NowNewStep").Text = "Try a network drive";
        Click(w, "NowAddStep");
        Assert.Equal("Try a network drive", now.Steps[before].Text);
        Find<TextBox>(w, "NowNewStep").Text = "Read the story";
        Click(w, "NowAddDone");
        Assert.True(now.Steps[before + 1].Done);
        Find<CheckBox>(w, $"NowStep{before}").IsChecked = true;
        Assert.True(now.Steps[before].Done);
        Click(w, $"NowRemoveStep{before}");
        Assert.Equal(before + 1, now.Steps.Count);


        // Something changes while you type: the words, the field and the cursor stay.
        var notes = Find<TextBox>(w, "NowNotes");
        notes.Focus();
        notes.Text = "Works on drive D";
        notes.CaretIndex = 5;
        Dispatcher.UIThread.RunJobs();
        p.Save();
        var again = Find<TextBox>(w, "NowNotes");
        Assert.NotSame(notes, again);
        Assert.Equal(("Works on drive D", true, 5), (again.Text, again.IsFocused, again.CaretIndex));
        Assert.Equal("Works on drive D", now.Notes);
        var written = 0;
        p.Written += () => written++;
        w.Close();
        Assert.Equal(1, written);
    });

    [Fact]
    public Task Focus_mode_dims_everything_but_the_item_and_Calmilla_works_along() => On((w, p) =>
    {
        // Outside focus mode the card has your notes too.
        Assert.Contains("Your notes", Words(w));
        Assert.Empty(Faint(w));
        double CardWidth() => Find<Border>(w, "Focus").Bounds.Width;
        Dispatcher.UIThread.RunJobs();
        var before = CardWidth();
        Click(w, "FocusMode");
        Dispatcher.UIThread.RunJobs();
        // The side column goes, so the item has the whole window.
        Assert.True(CardWidth() > before + 250, $"{before} -> {CardWidth()}");
        Assert.Contains("Your notes", Words(w));
        Assert.Contains(Calmilla.Focus(), Words(w));
        var otter = Find<Image>(w, "Calmilla");
        Assert.Equal("focus", otter.Tag);
        Assert.NotEmpty(Faint(w));
        // No lists and no numbers: only the item and Calmilla.
        var shown = Words(w);
        foreach (var gone in new[] { "After that", "Next in your week", "planned of", "Plan my day" })
            Assert.False(shown.Any(t => t.Contains(gone)), gone + ": " + string.Join(" | ", shown));
        Assert.All(Faint(w), c => Assert.Equal(.2, c.Opacity, 3));
        Assert.DoesNotContain(Faint(w), c => c == Find<Border>(w, "Focus") || c.IsVisualAncestorOf(Find<Border>(w, "Focus")) || c.IsVisualAncestorOf(Find<Image>(w, "Calmilla")));
        Shot(w, "focus");
        Application.Current!.RequestedThemeVariant = ThemeVariant.Dark;
        Shot(w, "focus-dark");
        Application.Current.RequestedThemeVariant = ThemeVariant.Default;

        // Typing in something faint brings it back.
        var thought = Find<TextBox>(w, "Thought");
        thought.Focus();
        Dispatcher.UIThread.RunJobs();
        Assert.Contains(Faint(w, all: true), c => c.IsVisualAncestorOf(thought) && c.Opacity == 1);

        // Other pages are not dimmed, and the day is still in focus mode on the way back.
        Click(w, "TabWeek");
        Assert.Empty(Faint(w));
        Click(w, "TabDay");
        Assert.NotEmpty(Faint(w, all: true));

        // The buttons sit under the item: Done on the right, stepping away on the left.
        Dispatcher.UIThread.RunJobs();
        Point At(string name) => Find<Button>(w, name).TranslatePoint(default, w)!.Value;
        Assert.True(At("Done").Y > Find<TextBox>(w, "NowNotes").TranslatePoint(default, w)!.Value.Y);
        Assert.True(At("Done").X > At("NotNow").X + 300);
        // Only the item scrolls, so the card and the buttons stay where they are.
        var scroll = Find<ScrollViewer>(w, "Page");
        Assert.True(Find<Border>(w, "Focus").IsVisualAncestorOf(scroll));
        Find<TextBox>(w, "NowNotes").Text = string.Join('\n', Enumerable.Repeat("A long note", 40));
        Dispatcher.UIThread.RunJobs();
        Assert.True(scroll.Extent.Height > scroll.Viewport.Height);
        Assert.True(At("Done").Y < w.ClientSize.Height);
        Find<TextBox>(w, "NowNotes").Text = "";

        Click(w, "CameUp");
        Assert.NotNull(Find<TextBox>(w, "What"));
        Click(w, "CameUpCancel");

        w.KeyPressQwerty(PhysicalKey.Escape, RawInputModifiers.None);
        Dispatcher.UIThread.RunJobs();
        Assert.Empty(Faint(w));
        Assert.Contains("Next in your week", Words(w));
    });

    private static List<Control> Faint(Window w, bool all = false) =>
        w.GetVisualDescendants().OfType<Control>().Where(c => c.Classes.Contains("dim") && (all || c.Opacity < 1)).ToList();

    [Fact]
    public Task Deck_keys_work_the_window_and_have_a_switch_in_the_settings() => On((w, p) =>
    {
        var keys = (IDeckHost)w;
        keys.ToggleFocus();
        Dispatcher.UIThread.RunJobs();
        Assert.True(keys.InFocus);
        Assert.Contains(Calmilla.Focus(), Words(w));
        keys.ToggleFocus();
        Assert.False(keys.InFocus);

        Click(w, "TabWeek");
        keys.CameUp();
        Dispatcher.UIThread.RunJobs();
        Assert.NotNull(Find<TextBox>(w, "What"));
        keys.Thought();
        Dispatcher.UIThread.RunJobs();
        Assert.True(Find<TextBox>(w, "Thought").IsFocused);

        using var link = new DeckLink(p, w, work => Dispatcher.UIThread.Post(work), port: 1);
        w.Deck = link;
        Click(w, "TabSettings");
        Assert.Contains("Control Pensum from my deck", Words(w));
        Assert.DoesNotContain("The otters visit each other in focus mode", Words(w));
        p.Plan.Deck = true;
        w.Go(Tab.Settings);
        Dispatcher.UIThread.RunJobs();
        Find<CheckBox>(w, "Quiet").IsChecked = false;
        Assert.False(p.Plan.DeckQuiet);
        Assert.True(p.Plan.DeckVisits);
        Shot(w, "settings-deck");
    });

    [Fact]
    public Task Dockmar_visits_in_focus_mode() => On((w, p) =>
    {
        using var dockhand = new DeckTests.FakeDockhand();
        using var link = new DeckLink(p, w, work => Dispatcher.UIThread.Post(work), port: dockhand.Port);
        w.Deck = link;
        link.SetEnabled(true);
        for (var i = 0; i < 500 && dockhand.Bodies("/focus").Count == 0; i++)
        {
            Dispatcher.UIThread.RunJobs();
            Thread.Sleep(10);
        }
        Click(w, "FocusMode");
        for (var i = 0; i < 500 && !(link.Visiting && dockhand.Bodies("/focus").Count == 2); i++)
        {
            Dispatcher.UIThread.RunJobs();
            Thread.Sleep(10);
        }
        Dispatcher.UIThread.RunJobs();
        Assert.NotNull(Find<Image>(w, "Dockmar"));
        Shot(w, "focus-visit");
        link.SetEnabled(false);
    });

    [Fact]
    public Task A_copy_follows_what_is_dragged() => On((w, p) =>
    {
        var item = p.LaterThisWeek.First();
        var row = Find<Button>(w, "TabWeek");
        w.Lift(row, item);
        var data = new DataTransfer();
        data.Add(DataTransferItem.Create(DataFormat.CreateStringApplicationFormat("pensum-item"), item.Id.ToString()));
        var at = new Point(500, 420);
        w.DragDrop(at, RawDragEventType.DragEnter, data, DragDropEffects.Move);
        w.DragDrop(at, RawDragEventType.DragOver, data, DragDropEffects.Move);
        Dispatcher.UIThread.RunJobs();
        var copy = w.GetVisualDescendants().OfType<Border>().Single(b => b.Name == "Dragging");
        Assert.True(copy.IsVisible);
        Assert.Equal(514, Canvas.GetLeft(copy), 1.0);
        Assert.Contains(item.Title, Words(w));
        Shot(w, "dragging");
        w.SetDown(row);
        Assert.DoesNotContain(w.GetVisualDescendants().OfType<Border>(), b => b.Name == "Dragging");
        Assert.Equal(1, row.Opacity);
    });

    [Fact]
    public Task An_item_can_be_dragged_onto_a_tab() => On((w, p) =>
    {
        var item = p.LaterThisWeek.First();
        var tab = Find<Button>(w, "TabDay");
        var at = tab.TranslatePoint(new(tab.Bounds.Width / 2, tab.Bounds.Height / 2), w)!.Value;
        var data = new DataTransfer();
        data.Add(DataTransferItem.Create(DataFormat.CreateStringApplicationFormat("pensum-item"), item.Id.ToString()));
        foreach (var step in new[] { RawDragEventType.DragEnter, RawDragEventType.DragOver, RawDragEventType.Drop })
            w.DragDrop(at, step, data, DragDropEffects.Move);
        Assert.Equal(Place.Today, item.Place);
    });

    [Fact]
    public Task The_day_shows_the_current_item_and_done_moves_on() => On((w, p) =>
    {
        Shot(w, "day");
        var first = p.Now!;
        Click(w, "Done");
        Assert.True(first.Done);
        Assert.NotSame(first, p.Now);
        Assert.Contains("Done today", Words(w));
    });

    [Fact]
    public Task Something_that_came_up_is_noted_and_put_first() => On((w, p) =>
    {
        Click(w, "CameUp");
        Find<TextBox>(w, "What").Text = "Help Jonas";
        Find<TextBox>(w, "Where").Text = "At the export";
        Click(w, "CameUpOk");
        Assert.Equal("Help Jonas", p.Now!.Title);
        Assert.Contains(p.Plan.Items, i => i.StoppedAt == "At the export");
    });

    [Fact]
    public Task A_thought_lands_in_your_thoughts() => On((w, p) =>
    {
        Find<TextBox>(w, "Thought").Text = "Water the plant";
        Click(w, "Keep");
        Assert.Contains(p.Backlog(Lists.Thoughts), i => i.Title == "Water the plant");
        Assert.Equal("", Find<TextBox>(w, "Thought").Text);
    });

    [Fact]
    public Task The_week_and_the_backlog_move_items_into_your_plan() => On((w, p) =>
    {
        w.Go(Tab.Week);
        Shot(w, "week");
        var later = p.LaterThisWeek.First();
        Click(w, "Today" + later.Id);
        Assert.Equal(Place.Today, later.Place);
        w.Go(Tab.Backlog);
        Shot(w, "backlog");
        var bug = p.Backlog(Lists.Next).First();
        Click(w, "Week" + bug.Id);
        Assert.Equal(Place.Week, bug.Place);
        Click(w, "Listmine");
        var mine = p.Backlog(Lists.Mine).First();
        Click(w, "Open" + mine.Id);
        Shot(w, "details");
        Click(w, "DetailsToday");
        Assert.Equal(Place.Today, mine.Place);
    });

    [Fact]
    public Task Calmilla_can_be_sent_quiet() => On((w, p) =>
    {
        w.Go(Tab.Settings);
        Shot(w, "settings");
        Find<ToggleSwitch>(w, "Talks").IsChecked = false;
        w.Go(Tab.Day);
        Dispatcher.UIThread.RunJobs();
        Assert.DoesNotContain(w.GetVisualDescendants().OfType<Control>(), c => c.Name == "Says");
    });

    [Fact]
    public Task A_finished_day_shows_the_valley_and_what_you_did_on_request() => On((w, p) =>
    {
        foreach (var item in p.Day.ToList())
            p.Move(item, Place.Week);
        var one = p.Plan.Items.First(i => i.Place == Place.Week && !i.Done);
        p.Move(one, Place.Today);
        p.SetDone(one, true);
        Dispatcher.UIThread.RunJobs();
        Assert.Contains("That's today.", Words(w));
        Shot(w, "day-done");
        Click(w, "ShowDone");
        Assert.Contains("Done today", Words(w));
    });

    [Fact]
    public Task Lists_fold_and_get_a_colour_a_sign_a_name_and_a_place() => On((w, p) =>
    {
        w.Go(Tab.Backlog);
        Assert.False(p.IsOpen(Lists.Mine));
        Assert.True(p.IsOpen(Lists.Reviews));
        Click(w, "Listmine");
        Assert.True(p.IsOpen(Lists.Mine));

        Click(w, "EditLists");
        Click(w, "Changenext");
        Find<TextBox>(w, "Rename").Text = "Up next";
        Find<TextBox>(w, "Renote").Text = "From the board";
        Click(w, "ColorPink");
        Click(w, "IconFlag");
        Assert.Equal(("Pink", "Flag"), (p.ColorOf(Lists.Next), p.IconOf(Lists.Next)));
        Shot(w, "lists-edit");
        var at = p.ShownLists.ToList().IndexOf(Lists.Next);
        Click(w, "Upnext");
        Assert.Equal(at - 1, p.ShownLists.ToList().IndexOf(Lists.Next));
        Click(w, "Changereviews");
        Click(w, "Hidereviews");
        Assert.DoesNotContain(Lists.Reviews, p.ShownLists);
        Click(w, "DialogDone");
        Assert.Contains("Up next", Words(w));
        Assert.Contains("From the board", Words(w));
        Assert.DoesNotContain("Reviews for me", Words(w));
        Shot(w, "lists-changed");

        p.Plan.Tabs = true;
        p.Save();
        Click(w, "Listmine");
        Assert.Contains(p.Backlog(Lists.Mine).First().Title, Words(w));
        Shot(w, "tabs");

        // Without a connection there are no queries to pick from.
        Click(w, "AddList");
        Assert.NotNull(Find<Button>(w, "DialogConnect"));
        w.KeyPressQwerty(PhysicalKey.Escape, RawInputModifiers.None);
        Dispatcher.UIThread.RunJobs();
        Assert.DoesNotContain(w.GetVisualDescendants().OfType<Control>(), c => c.Name == "Dialog");
    });

    [Fact]
    public Task A_query_picked_from_the_tree_becomes_a_list() => Session.Dispatch(async () =>
    {
        var at = new DateTime(2026, 12, 30, 9, 0, 0);
        var clock = new FixedClock(at);
        var planner = new Planner(Samples.Plan(DateOnly.FromDateTime(at), Language.English), clock);
        var connection = new Connection(planner, new MemoryTokens(), new(new FakeAzure()), clock);
        var window = new MainWindow(planner, connection);
        window.Show();
        Assert.Null(await connection.Connect("contoso", "good", null));
        window.Go(Tab.Backlog);
        Click(window, "AddList");
        await Until(() => window.GetVisualDescendants().OfType<Button>().Any(b => b.Name == "Foldermine"));
        Assert.False(Find<Button>(window, "DialogAdd").IsEnabled);
        // The folder two levels down was asked for on its own.
        Click(window, "Folderdeep");
        var release = "33333333-3333-3333-3333-333333333333";
        Click(window, "Query" + release);
        Find<TextBox>(window, "ListName").Text = "Release 4.3";
        Click(window, "ColorBlue");
        Find<CheckBox>(window, "IsRelease").IsChecked = true;
        Shot(window, "add-list");
        Find<TextBox>(window, "QueryFilter").Text = "ready";
        Assert.Contains("Ready for test", Words(window));
        Assert.DoesNotContain("Bugs I reported", Words(window));
        Find<TextBox>(window, "QueryFilter").Text = "";
        Find<ComboBox>(window, "QuerySort").SelectedIndex = 2;
        Assert.Contains("29 December", Words(window));
        Shot(window, "add-list-changed");
        Click(window, "DialogAdd");
        await Until(() => planner.Plan.Releases.Any(r => r.Id == release) && !window.GetVisualDescendants().OfType<Control>().Any(c => c.Name == "Dialog"));
        Assert.Equal(("Release 4.3", at.Date.AddDays(14)), (planner.Plan.Releases.Single().Name, planner.Plan.Releases.Single().Due.ToDateTime(default)));
        Assert.Equal("Blue", planner.ColorOf(release));
        Assert.Equal(release, planner.ShownLists.First());

        // A pasted link works too.
        Click(window, "AddList");
        await Until(() => window.GetVisualDescendants().OfType<Button>().Any(b => b.Name == "Foldermine"));
        Find<TextBox>(window, "QueryFilter").Text = FakeAzure.Address;
        Click(window, "DialogAdd");
        await Until(() => planner.Plan.Azure!.Queries.Any(q => q.Id == FakeAzure.Query));
        window.Close();
        return true;
    }, CancellationToken.None);

    [Fact]
    public Task Calmilla_asks_to_plan_a_new_day_and_a_new_week() => On((w, p) =>
    {
        // Samples are made for today, so nothing is asked.
        Assert.DoesNotContain(w.GetVisualDescendants().OfType<Control>(), c => c.Name == "Ask");
        p.Plan.Day = p.Today.AddDays(-1);
        p.NewDay();
        Assert.Equal(Core.Ask.Day, p.Plan.Ask);
        Assert.NotNull(Find<Border>(w, "Ask"));
        Shot(w, "ask-day");
        var first = p.Now!;
        Click(w, "LeaveOut" + first.Id);
        Assert.Equal(Place.Week, first.Place);
        Click(w, "AskGo");
        Assert.Equal(Core.Ask.Nothing, p.Plan.Ask);
        Assert.DoesNotContain(w.GetVisualDescendants().OfType<Control>(), c => c.Name == "Ask");

        p.Plan.Day = p.Today.AddDays(-7);
        p.NewDay();
        Assert.Equal(Core.Ask.Week, p.Plan.Ask);
        Shot(w, "ask-week");
        var proposed = Planning.ForWeek(p);
        Assert.NotEmpty(proposed);
        Click(w, "AskGo");
        Assert.All(proposed, x => Assert.True(x.Item.On == x.Day || x.Item.Place == Place.Today));
        Assert.Contains("This week", Words(w));
    });

    [Fact]
    public Task Escape_or_not_now_sends_her_away_until_tomorrow() => On((w, p) =>
    {
        p.Plan.Day = p.Today.AddDays(-1);
        p.NewDay();
        Click(w, "AskLater");
        Assert.Equal(Core.Ask.Nothing, p.Plan.Ask);
        Assert.False(p.NewDay());
    });

    [Fact]
    public Task The_first_start_says_hello_and_lets_you_look_around() => On((w, p) =>
    {
        p.Plan.Welcomed = false;
        w.Go(Tab.Day);
        Shot(w, "welcome");
        Click(w, "WelcomeLook");
        Assert.True(p.Plan.Welcomed);
        p.Plan.Welcomed = false;
        w.Go(Tab.Day);
        Click(w, "WelcomeConnect");
        Assert.Contains("Azure DevOps", Words(w));
    });

    [Fact]
    public Task Pensum_plans_your_day_and_says_what_can_wait() => On((w, p) =>
    {
        var before = p.Day.Count();
        Click(w, "PlanDay");
        Shot(w, "plan");
        Click(w, "Take");
        Assert.True(p.Day.Count() > before);
        p.Plan.Special[p.Today] = 2;
        p.Save();
        Click(w, "Wait");
        Shot(w, "wait");
        Click(w, "Take");
        Assert.True(p.Day.Count() < before + 6);
        Click(w, "PlanDay");
        Click(w, "Why");
        Shot(w, "rules");
        Click(w, "UpWeek");
        Assert.Equal(Pick.Week, p.Plan.Rules[3].Pick);
        w.Go(Tab.Backlog);
        Shot(w, "release");
        Assert.Contains(Words(w), t => t.StartsWith("Release 4.2 is due"));
    });

    [Fact]
    public Task An_approval_pops_up_and_you_decide_after_a_second_look() => Session.Dispatch(async () =>
    {
        var at = new DateTime(2026, 12, 30, 9, 0, 0);
        var clock = new FixedClock(at);
        var planner = new Planner(Samples.Plan(DateOnly.FromDateTime(at), Language.English), clock) { Plan = { Welcomed = true } };
        var azure = new FakeAzure();
        azure.Builds.Add(FakeAzure.Build(1, "failed", clock.GetUtcNow().AddHours(-1)));
        azure.Approvals.Add(FakeAzure.Approval("a1", FakeAzure.Me, "Robin"));
        azure.Requests.Add(FakeAzure.Request(50, "Faster search", FakeAzure.Me, ("sam", -5, false)));
        var connection = new Connection(planner, new MemoryTokens(), new(azure), clock);
        Assert.Null(await connection.Connect("contoso", "good", null));
        var window = new MainWindow(planner, connection);
        window.Show();
        Assert.Contains("Needs you", Words(window));
        Assert.Contains("Waiting for approval", Words(window));
        Shot(window, "approval");
        Click(window, "Later");
        Assert.DoesNotContain("Waiting for approval", Words(window));
        Shot(window, "needs");
        Click(window, "Reviewapproval/a1");
        Click(window, "Approve");
        Assert.Empty(azure.Decided);
        Shot(window, "approval-sure");
        Click(window, "Decide");
        await Until(() => azure.Decided.Count == 1);
        await Until(() => connection.Needs.All(n => n.Kind != SignalKind.Approval));
        Click(window, "Takebuild/1");
        Assert.Contains("In your day", Words(window));
        azure.Lacks.Add("_apis/build/");
        window.Go(Tab.Settings);
        Click(window, "CheckRights");
        await Until(() => Words(window).Contains("✕ Missing"));
        Shot(window, "token");
        window.Go(Tab.Backlog);
        Shot(window, "needs-missing");
        var review = planner.Plan.Items.First(i => i.Kind == Kind.Review);
        Click(window, "Open" + review.Id);
        Assert.Contains("To review", Words(window));
        Shot(window, "review-size");
        window.Close();
    }, CancellationToken.None);

    [Fact]
    public Task Clocking_in_with_Feierabend_makes_Calmilla_ask_once() => Session.Dispatch(() =>
    {
        var at = new DateTime(2026, 12, 30, 8, 0, 0);
        var clock = new FixedClock(at);
        var plan = Samples.Plan(DateOnly.FromDateTime(at), Language.English);
        var planner = new Planner(plan, clock);
        plan.Day = planner.Today;
        Clock? told = null;
        var startup = new FakeStartup();
        var window = new MainWindow(planner) { AtWork = () => told, Startup = startup };
        window.Show();
        window.Go(Tab.Settings);
        Assert.False(window.LookAtClock());
        Assert.Contains("Needs Feierabend running on this computer.", Words(window));

        told = new Clock(DateTimeOffset.Now, planner.Today, In: false);
        Assert.False(window.LookAtClock());
        Assert.DoesNotContain("Needs Feierabend running on this computer.", Words(window));
        Find<ToggleSwitch>(window, "Autostart").IsChecked = true;
        Assert.True(startup.On);
        Find<CheckBox>(window, "ClockIn").BringIntoView();
        Shot(window, "feierabend");

        plan.Ask = Ask.Day;
        told = told with { In = true };
        Assert.True(window.LookAtClock());
        Assert.Contains("Good morning. Shall we plan today?", Words(window));
        // Back from a break, she doesn't ask again.
        Assert.False(window.LookAtClock());
    }, default);

    private sealed class FakeStartup : IStartup
    {
        public bool On { get; set; }
    }

    [Fact]
    public Task The_token_of_another_app_connects_you_too() => Session.Dispatch(async () =>
    {
        var at = new DateTime(2026, 12, 30, 9, 0, 0);
        var clock = new FixedClock(at);
        var planner = new Planner(Samples.Plan(DateOnly.FromDateTime(at), Language.English), clock);
        var tokens = new MemoryTokens();
        // An app that doesn't exist yet.
        tokens.Elsewhere[new("Other", "contoso")] = "good";
        var window = new MainWindow(planner, new Connection(planner, tokens, new(new FakeAzure()), clock));
        window.Show();
        window.Go(Tab.Settings);
        Click(window, "ManageAzure");
        Assert.Contains("Use the token of Other (contoso)", Words(window));
        Shot(window, "connect-other");
        Click(window, "UseOthercontoso");
        await Until(() => planner.Plan.Azure is not null);
        Assert.Equal("good", tokens.Kept["contoso"]);
    }, default);

    [Fact]
    public Task You_connect_and_add_a_query_in_the_settings() => Session.Dispatch(async () =>
    {
        var at = new DateTime(2026, 12, 30, 9, 0, 0);
        var clock = new FixedClock(at);
        var planner = new Planner(Samples.Plan(DateOnly.FromDateTime(at), Language.English), clock);
        var window = new MainWindow(planner, new Connection(planner, new MemoryTokens(), new(new FakeAzure()), clock));
        window.Show();
        window.Go(Tab.Settings);
        Assert.Contains("Later", Words(window));
        Shot(window, "sources");
        Click(window, "ManageAzure");
        Shot(window, "connect");
        Find<TextBox>(window, "Organization").Text = "contoso";
        Find<TextBox>(window, "Token").Text = "good";
        Click(window, "Connect");
        await Until(() => planner.Plan.Azure is not null && planner.Plan.Items.Any(i => i.Number == 3));
        await Until(() => window.GetVisualDescendants().OfType<Button>().Any(b => b.Name == "SettingsAddList"));
        Click(window, "SettingsAddList");
        await Until(() => window.GetVisualDescendants().OfType<Button>().Any(b => b.Name == "Foldermine"));
        Find<TextBox>(window, "QueryFilter").Text = FakeAzure.Address;
        Click(window, "DialogAdd");
        await Until(() => planner.Plan.Items.Any(i => i.Number == 1));
        Shot(window, "connected");
        window.Go(Tab.Backlog);
        Shot(window, "azure-backlog");
        var bug = planner.Plan.Items.First(i => i.Number == 1);
        Click(window, "Open" + bug.Id);
        await Until(() => Words(window).Contains("Seen it too"));
        Shot(window, "azure-details");
        window.Go(Tab.Settings);
        Find<ToggleSwitch>(window, "Writes").IsChecked = true;
        Click(window, "ForTesting");
        Find<ToggleSwitch>(window, "Writes").BringIntoView();
        Dispatcher.UIThread.RunJobs();
        Shot(window, "buttons");
        window.Go(Tab.Backlog);
        Click(window, "Open" + bug.Id);
        var back = planner.Plan.Azure!.Buttons[1];
        Click(window, "Action" + back.Id);
        Find<TextBox>(window, "Words").Text = "Still broken";
        Shot(window, "comment");
        Click(window, "Send");
        await Until(() => bug.Done);
        window.Close();
        return true;
    }, CancellationToken.None);

    private static async Task Until(Func<bool> done)
    {
        for (var i = 0; i < 200 && !done(); i++)
        {
            await Task.Delay(20);
            Dispatcher.UIThread.RunJobs();
        }
        Assert.True(done());
    }

    [Fact]
    public Task German_leaves_nothing_in_English() => On((w, p) =>
    {
        // The same in both languages
        string[] same = ["Pensum", "Backlog", "Name", "Optional", "Bug", "Review", "Reviews", "OK", "Pull Requests", "English", "Deutsch", "Azure DevOps", "https://dev.azure.com/…", "GitHub", "Az", "Gh", "✎"];
        List<string> english = [], german = [];
        foreach (var (language, words) in new[] { (Language.English, english), (Language.German, german) })
        {
            p.Plan.Language = language;
            var fresh = new MainWindow(p);
            fresh.Show();
            using var link = new DeckLink(p, fresh, work => work(), port: 1);
            fresh.Deck = link;
            foreach (var tab in Enum.GetValues<Tab>())
            {
                fresh.Go(tab);
                Dispatcher.UIThread.RunJobs();
                if (language == Language.German)
                    Shot(fresh, "de-" + tab.ToString().ToLowerInvariant());
                words.AddRange(Words(fresh));
            }
            fresh.Go(Tab.Day);
            Click(fresh, "FocusMode");
            if (language == Language.German)
                Shot(fresh, "de-focus");
            words.AddRange(Words(fresh));
            Click(fresh, "FocusMode");
            foreach (var button in new[] { "PlanDay", "Why" })
            {
                Click(fresh, button);
                words.AddRange(Words(fresh));
            }
            fresh.Go(Tab.Backlog);
            Click(fresh, "Listmine");
            words.AddRange(Words(fresh));
            Click(fresh, "EditLists");
            Click(fresh, "Changenext");
            words.AddRange(Words(fresh));
            Click(fresh, "DialogDone");
            Click(fresh, "AddList");
            words.AddRange(Words(fresh));
            Click(fresh, "CloseDialog");
            p.Unfold(Lists.Mine, false);
            fresh.Close();
        }
        // Titles of the samples were made once, in the language of the first start.
        var titles = p.Plan.Items.SelectMany(i => new[] { i.Title, i.StoppedAt ?? "", i.Description, i.State }.Concat(i.Steps.Select(s => s.Text))).Concat(p.Plan.Releases.Select(r => r.Name)).ToHashSet();
        var left = german.Intersect(english).Where(t => !titles.Contains(t) && !same.Contains(t.Split("  ")[0]) && !System.Text.RegularExpressions.Regex.IsMatch(t, @"^(Bug|Review) \d+|^~?[\d.,]+ (h|min)")).ToList();
        Assert.True(left.Count == 0, "Still in English: " + string.Join(" | ", left));
    });
}
