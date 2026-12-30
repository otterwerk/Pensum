using Pensum.Core;

namespace Pensum.Tests;

public sealed class RestTests
{
    // A Monday
    private static readonly DateTime Monday = new(2026, 12, 28, 9, 0, 0);

    private sealed class Clock : TimeProvider
    {
        public DateTime Now { get; set; } = Monday;
        public override DateTimeOffset GetUtcNow() => new(DateTime.SpecifyKind(Now, DateTimeKind.Utc));
        public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.Utc;
    }

    private static (Planner, Clock) New()
    {
        var clock = new Clock();
        var planner = new Planner(new() { Day = DateOnly.FromDateTime(Monday) }, clock);
        return (planner, clock);
    }

    [Fact]
    public void What_waits_does_not_count_against_the_week()
    {
        var (p, _) = New();
        var item = p.Think("Ask about the export", Place.Week)!;
        var before = p.PlannedThisWeek;
        p.Wait(item, " Sam ");
        Assert.Equal("Sam", Assert.Single(p.WaitingForOthers).Waiting);
        Assert.Empty(p.LaterThisWeek);
        Assert.True(p.PlannedThisWeek < before);
        p.Move(item, Place.Week);
        Assert.Null(item.Waiting);
    }

    [Fact]
    public void An_item_with_a_day_is_in_your_day_when_it_comes()
    {
        var (p, clock) = New();
        var item = p.Think("Prepare the test PC", Place.Week)!;
        var left = p.Think("Still open", Place.Today)!;
        p.SetDay(item, p.Today.AddDays(2));
        clock.Now = Monday.AddDays(1);
        p.NewDay();
        Assert.Equal(Place.Week, item.Place);
        Assert.Equal(1, p.LeftOver);
        // Two days later, when the app wasn't open on the day itself
        clock.Now = Monday.AddDays(3);
        p.NewDay();
        Assert.Equal(Place.Today, item.Place);
        Assert.Equal(Place.Today, left.Place);
        Assert.Null(item.On);
    }

    [Fact]
    public void Undo_puts_things_back_where_they_were()
    {
        var (p, _) = New();
        var first = p.Think("First")!;
        var second = p.Think("Second")!;
        p.Together(() =>
        {
            p.Move(first, Place.Today);
            p.Move(second, Place.Today);
        });
        Assert.Equal(2, p.Moved!.Value.Count);
        p.Undo();
        Assert.Equal([first, second], p.Plan.Items);
        Assert.All(p.Plan.Items, i => Assert.Equal(Place.Backlog, i.Place));
        Assert.Null(p.Moved);

        p.SetDone(first, true);
        p.Undo();
        Assert.False(first.Done);
    }

    [Fact]
    public void Notes_and_steps_come_back_with_the_item()
    {
        var (p, clock) = New();
        var item = p.Think("Bug", Place.Today)!;
        (item.Kind, item.Number, item.Notes) = (Kind.Bug, 7, "Only on Windows");
        p.AddStep(item, " Reproduce it ", done: true);
        p.AddStep(item, "  ");
        p.SetDone(item, true);
        clock.Now = Monday.AddDays(1);
        p.NewDay();
        Assert.Empty(p.Plan.Items);
        // Reopened later
        var again = new Item { Kind = Kind.Bug, Number = 7 };
        p.Plan.Restore(again);
        Assert.Equal("Only on Windows", again.Notes);
        Assert.Equal(("Reproduce it", true), (Assert.Single(again.Steps).Text, again.Steps[0].Done));
        Assert.Empty(p.Plan.Kept);
    }

    [Fact]
    public void What_a_colleague_took_does_not_fill_your_day()
    {
        var (p, _) = New();
        var taken = p.Think("Taken", Place.Today)!;
        var mine = p.Think("Mine", Place.Today)!;
        taken.Colleague = "Sam";
        Assert.Same(mine, p.Now);
        Assert.Equal(mine.Hours, p.PlannedToday);
    }
}
