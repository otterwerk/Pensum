using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Pensum.Core;
using static Pensum.Core.Texts;
using static Pensum.Look;
using Release = Pensum.Core.Release;

namespace Pensum;

internal sealed partial class MainWindow
{
    private enum Help { None, Plan, Wait, Rules }

    private Help _help;
    private List<Suggestion> _suggested = [];
    private readonly HashSet<int> _ticked = [];

    private void Ask(Help help)
    {
        (_help, _cameUp) = (help, false);
        _suggested = help switch { Help.Plan => Planning.ForToday(_planner), Help.Wait => Planning.CanWait(_planner), _ => [] };
        _ticked.Clear();
        _ticked.UnionWith(_suggested.Where(s => s.Chosen).Select(s => s.Item.Id));
        Draw();
    }

    private Control HelpPanel() => _help == Help.Rules ? RulesPanel() : SuggestionPanel();

    private Control SuggestionPanel()
    {
        var wait = _help == Help.Wait;
        // Items may have moved or gone since the suggestions were made.
        var items = _suggested.Where(s => _planner.Find(s.Item.Id) == s.Item && (s.Item.Place == Place.Today) == wait).ToList();
        var ticked = items.Where(s => _ticked.Contains(s.Item.Id)).ToList();
        var then = _planner.PlannedToday + (wait ? -1 : 1) * ticked.Sum(s => s.Item.Hours);
        var capacity = _planner.HoursOn(_planner.Today);

        var panel = Column(10,
            Heading(wait ? T("This can wait", "Das kann warten") : T("A plan for today", "Ein Plan für heute"), 20),
            Label(wait
                ? _planner.RoomToday < 0 ? T($"Your day has {Hours(-_planner.RoomToday)} too much.", $"Dein Tag hat {Hours(-_planner.RoomToday)} zu viel.") : T("Your day fits. You can still move something to later.", "Dein Tag passt. Du kannst trotzdem etwas auf später schieben.")
                : _planner.RoomToday <= 0 ? T("Your day is already full. These would come next.", "Dein Tag ist schon voll. Das käme als Nächstes.") : T("These would fit your day.", "Das würde in deinen Tag passen."), color: "Dim"));
        foreach (var (item, _, why) in items)
        {
            var box = new CheckBox { Name = "Pick" + item.Id, IsChecked = _ticked.Contains(item.Id), MinWidth = 28 }.Say(item.Title);
            box.IsCheckedChanged += (_, _) =>
            {
                if (box.IsChecked == true)
                    _ticked.Add(item.Id);
                else
                    _ticked.Remove(item.Id);
                Draw();
            };
            var line = new DockPanel();
            DockPanel.SetDock(box, Dock.Left);
            var hours = HoursChip(item);
            DockPanel.SetDock(hours, Dock.Right);
            var sign = Sign(item.Kind);
            sign.Margin = new(0, 0, 8, 0);
            DockPanel.SetDock(sign, Dock.Left);
            line.Children.AddRange([box, sign, hours, Column(1, Label(item.Title, 15.5, FontWeight.Medium), Label(why, 13, color: "Dim"))]);
            panel.Children.Add(Card(line));
        }
        if (items.Count == 0)
            panel.Children.Add(Label(wait ? T("There is only the one thing you are on.", "Es gibt nur das eine, an dem du bist.") : T("Nothing to suggest.", "Nichts vorzuschlagen."), color: "Dim"));
        panel.Children.Add(Label(then <= capacity ? T($"That makes {Hours(then)} of {Hours(capacity)}.", $"Das sind {Hours(then)} von {Hours(capacity)}.")
            : T($"That makes {Hours(then)} of {Hours(capacity)}, {Hours(then - capacity)} too much.", $"Das sind {Hours(then)} von {Hours(capacity)}, {Hours(then - capacity)} zu viel."), 15, FontWeight.Medium, then <= capacity ? "Ink" : "Over"));

        var take = Button("Take", wait ? T($"Move {ticked.Count} to later", $"{ticked.Count} auf später") : T($"Add {ticked.Count} to today", $"{ticked.Count} für heute übernehmen"), () =>
        {
            _help = Help.None;
            _planner.Together(() =>
            {
                foreach (var s in ticked)
                    _planner.Move(s.Item, wait ? Place.Week : Place.Today);
            });
            Draw();
        }, main: true);
        take.IsEnabled = ticked.Count > 0;
        var actions = new WrapPanel { ItemSpacing = 8, LineSpacing = 8, Children = { take, Button("CancelHelp", T("Cancel", "Abbrechen"), () => Ask(Help.None)) } };
        if (!wait)
            actions.Children.Add(Button("Why", T("Why these?", "Warum diese?"), () => Ask(Help.Rules)));
        panel.Children.Add(actions);
        return panel;
    }

    private static (string Name, string From) Named(Pick pick) => pick switch
    {
        Pick.Waiting => (T("Someone is waiting for you", "Jemand wartet auf dich"), T("Pull requests where you are the reviewer", "Pull Requests, bei denen du Reviewer bist")),
        Pick.Release => (T("Release within a week", "Release innerhalb einer Woche"), T("Your releases and their dates", "Deine Releases und ihre Daten")),
        Pick.Priority => (T("Priority 1", "Priorität 1"), T("The priority of the item", "Die Priorität des Eintrags")),
        Pick.Parent => (T("Belongs to something you do today", "Gehört zu etwas von heute"), T("The item above it, like the feature", "Der Eintrag darüber, etwa das Feature")),
        Pick.Week => (T("Already in your week", "Schon in deiner Woche"), T("Your own week", "Deine eigene Woche")),
        _ => (T("Has been lying around for long", "Liegt schon lange"), T("Your thoughts, older than two weeks", "Deine Gedanken, älter als zwei Wochen")),
    };

    private Control RulesPanel()
    {
        var rules = Planning.Rules(_planner.Plan);
        var panel = Column(8, Heading(T("How Calmilla picks", "Wie Calmilla auswählt"), 20),
            Label(T("From top to bottom, until your day is full. Switch off what you don't want.", "Von oben nach unten, bis dein Tag voll ist. Schalte ab, was du nicht willst."), color: "Dim"));
        for (var i = 0; i < rules.Count; i++)
        {
            var (rule, at) = (rules[i], i);
            var (name, from) = Named(rule.Pick);
            var box = new CheckBox { Name = "Rule" + rule.Pick, IsChecked = rule.On, Content = Column(1, Label(name, 15, FontWeight.Medium), Label(from, 13, color: "Dim")) }.Say(name);
            box.IsCheckedChanged += (_, _) => { rule.On = box.IsChecked == true; _planner.Save(); };
            var line = new DockPanel();
            if (at > 0)
            {
                var up = Button("Up" + rule.Pick, "↑", () => { rules.RemoveAt(at); rules.Insert(at - 1, rule); _planner.Save(); }).Say(T($"Move up: {name}", $"Nach oben: {name}"));
                DockPanel.SetDock(up, Dock.Right);
                line.Children.Add(up);
            }
            line.Children.Add(box);
            panel.Children.Add(Card(line));
        }
        panel.Children.Add(Row(8, Button("PlanWith", T("Plan with these rules", "Mit diesen Regeln planen"), () => Ask(Help.Plan), main: true), Button("CloseRules", T("Close", "Schließen"), () => Ask(Help.None))));
        return panel;
    }

    /// <summary>Whether the work of a release still fits.</summary>
    private Control ReleaseCard(Release release)
    {
        var look = Planning.Look(_planner, release);
        var when = look.Days < 0 ? T("Overdue", "Überfällig") : look.Days == 0 ? T("Due today", "Heute fällig")
            : T($"Due in {(look.Days == 1 ? "one day" : $"{look.Days} days")}", $"Fällig in {(look.Days == 1 ? "einem Tag" : $"{look.Days} Tagen")}");
        var text = T($"{when}. {Hours(look.Work)} of work for you or still free, {Hours(look.Room)} productive before then",
            $"{when}. {Hours(look.Work)} Arbeit für dich oder noch frei, {Hours(look.Room)} produktiv bis dahin");
        if (look.Earlier > 0)
            text += T($", after {Hours(look.Earlier)} for earlier releases", $", nach {Hours(look.Earlier)} für frühere Releases");
        var verdict = look.Over <= 0 ? T($"It fits, with {Hours(-look.Over)} to spare.", $"Es passt, mit {Hours(-look.Over)} Luft.")
            : T($"That is {Hours(look.Over)} more than fits.", $"Das sind {Hours(look.Over)} mehr, als reinpasst.");
        var card = Column(6, Label(text + "."), Label(verdict, 15, FontWeight.Medium, look.Over <= 0 ? "Ink" : "Over"));
        if (look.WithColleagues > 0)
            card.Children.Add(Label(T($"Colleagues have {look.WithColleagues} more, not counted here.", $"Kollegen haben {look.WithColleagues} weitere, hier nicht mitgezählt."), 13, color: "Dim"));
        return Card(card, "Soft");
    }

    /// <summary>The releases in the settings, each with its date.</summary>
    private Control Releases()
    {
        var column = Column(8);
        foreach (var release in _planner.Plan.Releases.OrderBy(r => r.Due))
        {
            var date = new CalendarDatePicker { Name = "Date" + release.Id, SelectedDate = release.Due.ToDateTime(default), Width = 160 }.Say(T($"Due date of {release.Name}", $"Fälligkeit von {release.Name}"));
            date.SelectedDateChanged += (_, _) =>
            {
                if (date.SelectedDate is { } d && DateOnly.FromDateTime(d) != release.Due)
                {
                    release.Due = DateOnly.FromDateTime(d);
                    _planner.Save();
                }
            };
            var remove = Button("Remove" + release.Id, T("Remove", "Entfernen"), () => { _connection?.RemoveQuery(release.Id); Draw(); });
            var line = new DockPanel();
            DockPanel.SetDock(remove, Dock.Right);
            DockPanel.SetDock(date, Dock.Right);
            date.Margin = new(0, 0, 8, 0);
            line.Children.AddRange([remove, date, Label(release.Project.Length > 0 ? $"{release.Name}  ·  {release.Project}" : release.Name)]);
            column.Children.Add(line);
            if (_connection?.Failed.ContainsKey(release.Id) == true)
                column.Children.Add(Label(T("This query could not be read.", "Diese Abfrage konnte nicht gelesen werden."), 13, color: "Over"));
        }
        return column;
    }
}
