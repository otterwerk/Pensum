using Pensum.Core;

namespace Pensum.Tests;

public sealed class PlanningTests
{
    private static readonly DateTime At = new(2026, 12, 30, 9, 0, 0);
    private readonly Planner _p = new(Samples.Plan(DateOnly.FromDateTime(At), Language.English), new FixedClock(At));

    private Item Number(int n) => _p.Plan.Items.Single(i => i.Number == n);

    [Fact]
    public void A_plan_follows_the_rules_in_their_order_until_the_day_is_full()
    {
        var picked = Planning.ForToday(_p);
        Assert.Equal(Kind.Review, picked[0].Item.Kind);
        Assert.StartsWith("Release 4.2 is in 5 days", picked[1].Why);
        Assert.True(picked.Where(s => s.Chosen).Sum(s => s.Item.Hours) <= _p.RoomToday);
        Assert.True(picked.Count(s => !s.Chosen) <= 2);
        Assert.True(picked.Count <= 6);
        Assert.DoesNotContain(picked, s => s.Item.Colleague is not null || s.Item.Place == Place.Today);
    }

    [Fact]
    public void A_rule_you_switch_off_picks_nothing_and_your_order_counts()
    {
        var rules = Planning.Rules(_p.Plan);
        rules.Single(r => r.Pick == Pick.Waiting).On = false;
        var week = rules.Single(r => r.Pick == Pick.Week);
        rules.Remove(week);
        rules.Insert(0, week);
        var picked = Planning.ForToday(_p);
        Assert.Equal(Place.Week, picked[0].Item.Place);
        Assert.DoesNotContain(picked, s => s.Item.Kind == Kind.Review);
    }

    [Fact]
    public void Old_thoughts_and_work_of_the_same_parent_are_suggested()
    {
        foreach (var rule in Planning.Rules(_p.Plan))
            rule.On = rule.Pick is Pick.Parent or Pick.Old;
        Number(1842).Parent = Number(1871).Parent = 7;
        var picked = Planning.ForToday(_p);
        Assert.Contains(picked, s => s.Item == Number(1871));
        Assert.Contains(picked, s => s.Why == "Here for 2 weeks");
    }

    [Fact]
    public void What_can_wait_is_ticked_until_the_day_fits_and_keeps_what_is_pressing()
    {
        _p.Move(Number(1871), Place.Today);
        _p.Move(Number(1863), Place.Today);
        var picked = Planning.CanWait(_p);
        Assert.DoesNotContain(picked, s => s.Item == _p.Now);
        Assert.False(picked.Single(s => s.Item == Number(1863)).Chosen);
        Assert.True(_p.PlannedToday - picked.Where(s => s.Chosen).Sum(s => s.Item.Hours) <= _p.HoursOn(_p.Today));
    }

    [Fact]
    public void A_release_counts_your_and_free_work_against_the_hours_before_its_date()
    {
        var release = _p.Plan.Releases.Single();
        var look = Planning.Look(_p, release);
        // Wednesday to Sunday: Wednesday and Thursday 6 h, Friday 5 h, the weekend nothing
        Assert.Equal(17, look.Room);
        Assert.Equal(8, look.Work);
        Assert.Equal(1, look.WithColleagues);
        _p.Plan.Releases.Add(new() { Id = "earlier", Name = "Hotfix", Due = release.Due.AddDays(-3) });
        Number(1871).InLists.Add("earlier");
        Assert.Equal((5, 12), (Planning.Look(_p, release).Earlier, Planning.Look(_p, release).Room));
        Assert.Equal("earlier", _p.ShownLists.First());
    }
}
