using Pensum.Core;

namespace Pensum.Tests;

internal sealed class FixedClock(DateTime at) : TimeProvider
{
    public DateTime At { get; set; } = at;
    public override DateTimeOffset GetUtcNow() => new(At, TimeSpan.Zero);
    public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.Utc;
}

public sealed class PlannerTests
{
    // A Wednesday
    private static readonly DateTime Start = new(2026, 12, 30, 9, 0, 0);

    private static (Planner Planner, FixedClock Clock) Sample()
    {
        var clock = new FixedClock(Start);
        return (new(Samples.Plan(DateOnly.FromDateTime(Start), Language.English), clock), clock);
    }

    [Fact]
    public void A_day_knows_what_is_planned_and_how_much_room_is_left()
    {
        var p = Sample().Planner;
        Assert.Equal(3.5, p.PlannedToday);
        Assert.Equal(2.5, p.RoomToday);
        p.SetDone(p.Now!, true);
        Assert.Equal(3.5, p.PlannedToday); // done work still took its time
    }

    [Fact]
    public void Hours_you_set_win_over_the_board_and_the_guess()
    {
        var p = Sample().Planner;
        var story = p.Now!;
        Assert.False(story.Guessed);
        p.SetHours(story, 4);
        Assert.Equal(4, story.Hours);
        p.SetHours(story, null);
        Assert.Equal(2.5, story.Hours);
        var review = p.Day.Skip(1).First();
        Assert.True(review.Guessed);
        Assert.Equal(.5, review.Hours);
    }

    [Fact]
    public void Something_that_came_up_goes_first_and_keeps_your_place()
    {
        var p = Sample().Planner;
        var before = p.Now!;
        p.SomethingCameUp("Help Jonas", "Half way through");
        Assert.Equal("Help Jonas", p.Now!.Title);
        Assert.Equal("Half way through", before.StoppedAt);
        Assert.Equal("keeps", Calmilla.Today(p).Pose);
        p.SetDone(p.Now!, true);
        Assert.Same(before, p.Now);
    }

    [Fact]
    public void Not_now_puts_it_behind_the_rest_of_the_day()
    {
        var p = Sample().Planner;
        var first = p.Now!;
        p.NotNow();
        Assert.NotSame(first, p.Now);
        Assert.Same(first, p.Day.Last());
    }

    [Fact]
    public void A_new_day_takes_out_what_is_done_and_keeps_the_rest()
    {
        var (p, clock) = Sample();
        var done = p.Now!;
        p.SetDone(done, true);
        var open = p.Day.Count(i => !i.Done);
        Assert.False(p.NewDay());
        clock.At = clock.At.AddDays(1);
        Assert.True(p.NewDay());
        Assert.Null(p.Find(done.Id));
        Assert.Equal(open, p.Day.Count());
    }

    [Fact]
    public void Too_much_is_allowed_and_said()
    {
        var p = Sample().Planner;
        foreach (var item in p.LaterThisWeek.ToList())
            p.Move(item, Place.Today);
        p.MoreHoursToday(-2);
        Assert.True(p.RoomToday < 0);
        Assert.Equal("breathe", Calmilla.Today(p).Pose);
    }

    [Fact]
    public void The_week_ends_on_Friday()
    {
        var p = Sample().Planner;
        Assert.Equal(17, p.HoursThisWeek); // Wednesday 6, Thursday 6, Friday 5
    }

    [Fact]
    public void A_backlog_list_has_colleagues_last_and_priority_first()
    {
        var next = Sample().Planner.Backlog(Source.Next).ToList();
        Assert.Equal(1, next[0].Priority);
        Assert.NotNull(next[^1].Colleague);
    }

    [Fact]
    public void The_plan_survives_a_restart_and_a_broken_file_is_kept()
    {
        var folder = Directory.CreateTempSubdirectory("pensum").FullName;
        var store = new Store(folder);
        Assert.Null(store.Load());
        var p = Sample().Planner;
        p.Think("Water the plant");
        store.Save(p.Plan);
        Assert.Equal(p.Plan.Items.Select(i => i.Title), store.Load()!.Items.Select(i => i.Title));
        File.WriteAllText(Path.Combine(folder, "plan.json"), "{ half");
        Assert.Null(store.Load());
        Assert.Single(Directory.GetFiles(folder, "plan-unreadable-*"));
        Directory.Delete(folder, true);
    }
}
