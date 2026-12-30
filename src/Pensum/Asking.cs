using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Pensum.Core;
using static Pensum.Core.Texts;
using static Pensum.Look;

namespace Pensum;

/// <summary>Calmilla asks on the first look of a day whether you want to plan it, and on the first of a week, the week.</summary>
internal sealed partial class MainWindow
{
    private Control? Asking()
    {
        if (_planner.Plan.Ask == Core.Ask.Nothing || !_planner.Plan.CalmillaTalks)
            return null;
        var week = _planner.Plan.Ask == Core.Ask.Week;
        var proposed = week ? Planning.ForWeek(_planner) : [];

        var otter = new Image { Source = Otters.Calmilla("hello"), Width = 112, Height = 112 }.Say(T("Calmilla the otter", "Calmilla, der Otter"));
        var left = _planner.LeftOver;
        var title = Heading(week ? T("A new week. Shall we plan it?", "Eine neue Woche. Wollen wir sie planen?") : T("Good morning. Shall we plan today?", "Guten Morgen. Wollen wir heute planen?"), 20);
        var about = Label(week ? Calmilla.Week(_planner)
            : left == 0 ? T("Here is what is in your day so far.", "Das steht bisher in deinem Tag.")
            : left == 1 ? T("One thing is still here from yesterday. I'd start with it.", "Eine Sache ist von gestern noch da. Ich würde damit anfangen.")
            : T($"{left} things are still here from yesterday.", $"{left} Dinge sind von gestern noch da."), color: "Dim");
        var head = new DockPanel();
        DockPanel.SetDock(otter, Dock.Left);
        var words = Column(4, title, about);
        (words.VerticalAlignment, words.Margin) = (VerticalAlignment.Center, new(12, 0, 0, 0));
        head.Children.AddRange([otter, words]);

        var column = Column(14, head, week ? WeekProposal(proposed) : DayProposal());
        var go = Button("AskGo", week ? T("Keep this week", "Woche übernehmen") : T("Start my day", "Tag beginnen"), () =>
        {
            _planner.Together(() =>
            {
                foreach (var (item, day) in proposed)
                    _planner.SetDay(item, day);
            });
            _planner.Forget();
            _planner.SeenLeftOver();
            _planner.Asked();
            Go(week ? Tab.Week : Tab.Day);
        }, main: true);
        var more = Button("AskMore", week ? T("I'll change it myself", "Ich ändere es selbst") : T("Add something", "Etwas hinzufügen"), () =>
        {
            _planner.Asked();
            if (week)
                Go(Tab.Week);
            else
            {
                Go(Tab.Day);
                Ask(Help.Plan);
            }
        });
        var later = Plain("AskLater", T("Not now", "Jetzt nicht"), _planner.Asked);
        var buttons = new DockPanel();
        DockPanel.SetDock(later, Dock.Right);
        buttons.Children.AddRange([later, Row(8, go, more)]);
        column.Children.Add(buttons);

        var card = Card(Scroll("Asked", column), radius: 18);
        (card.Name, card.MaxWidth, card.Padding, card.Margin, card.VerticalAlignment) = ("Ask", 680, new(26, 22), new(24), VerticalAlignment.Center);
        return new Border { Background = Paint("#8814111F"), Child = card };
    }

    private Control DayProposal()
    {
        var column = Column(8);
        foreach (var item in _planner.Day.Where(i => !i.Done && i.Colleague is null).ToList())
            column.Children.Add(RailItem(item, [("LeaveOut", T("Leave out", "Weglassen"), () => _planner.Move(item, Place.Week))]));
        var room = _planner.RoomToday;
        column.Children.Add(Label(T($"{Hours(_planner.PlannedToday)} of {Hours(_planner.HoursOn(_planner.Today))}. ", $"{Hours(_planner.PlannedToday)} von {Hours(_planner.HoursOn(_planner.Today))}. ")
            + (room >= 0 ? T($"Room for {Hours(room)}.", $"Noch {Hours(room)} Luft.") : T($"{Hours(-room)} too much.", $"{Hours(-room)} zu viel.")), 13, color: room >= 0 ? "Dim" : "Over"));
        return column;
    }

    private Control WeekProposal(List<(Item Item, DateOnly Day)> proposed)
    {
        var columns = new Grid { ColumnSpacing = 8 };
        foreach (var day in _planner.DaysLeft)
        {
            var items = (day == _planner.Today ? _planner.Day.Where(i => !i.Done && i.Colleague is null) : _planner.LaterThisWeek.Where(i => i.On == day))
                .Concat(proposed.Where(p => p.Day == day).Select(p => p.Item)).ToList();
            var column = Column(5, Label(DayName(day), 13, FontWeight.SemiBold), Label(Hours(_planner.HoursOn(day)), 12, color: "Dim"));
            foreach (var item in items)
            {
                var card = Card(Label(item.Title, 12), radius: 6);
                card.Padding = new(6, 4);
                column.Children.Add(card);
            }
            var box = new Border { Child = column, CornerRadius = new(10), Padding = new(8), MinHeight = 130 }.Paint(Border.BackgroundProperty, "Soft");
            columns.ColumnDefinitions.Add(new(GridLength.Star));
            Grid.SetColumn(box, columns.ColumnDefinitions.Count - 1);
            columns.Children.Add(box);
        }
        return columns;
    }
}
