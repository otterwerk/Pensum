using static Pensum.Core.Texts;

namespace Pensum.Core;

public sealed class Release
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public string Project { get; set; } = "";
    public DateOnly Due { get; set; }
    public bool Sample { get; set; }
}

public enum Pick { Waiting, Release, Priority, Parent, Week, Old }

public sealed class Rule
{
    public Pick Pick { get; set; }
    public bool On { get; set; } = true;
}

/// <summary>Something Pensum suggests, with why. <see cref="Chosen"/> is whether it is ticked to begin with.</summary>
public sealed record Suggestion(Item Item, bool Chosen, string Why);

/// <summary>Whether the work of a release fits before its date.</summary>
public sealed record Outlook(Release Release, double Work, double Room, double Earlier, int WithColleagues, int Days)
{
    public double Over => Work - Room;
}

/// <summary>Help with planning. Fixed rules, the same answer every time.</summary>
public static class Planning
{
    /// <summary>Every rule once, yours first in your order.</summary>
    public static List<Rule> Rules(Plan plan)
    {
        foreach (var pick in Enum.GetValues<Pick>())
            if (plan.Rules.All(r => r.Pick != pick))
                plan.Rules.Add(new() { Pick = pick });
        return plan.Rules;
    }

    private static IEnumerable<Release> Of(Planner p, Item item) => p.Plan.Releases.Where(r => item.InLists.Contains(r.Id)).OrderBy(r => r.Due);

    /// <summary>The first release an item belongs to, or null.</summary>
    public static Release? ReleaseOf(Planner p, Item item) => Of(p, item).FirstOrDefault();

    private static bool Soon(Planner p, Item item) => ReleaseOf(p, item) is { } r && r.Due.DayNumber - p.Today.DayNumber <= 7;

    private static string When(Planner p, DateOnly date) => (date.DayNumber - p.Today.DayNumber) switch
    {
        < 0 => T("is overdue", "ist überfällig"),
        0 => T("is today", "ist heute"),
        1 => T("is tomorrow", "ist morgen"),
        var n => T($"is in {n} days", $"ist in {n} Tagen"),
    };

    /// <summary>What would be good to add to today, until the day is full. Up to six, two of them may be too much.</summary>
    public static List<Suggestion> ForToday(Planner p)
    {
        var free = p.Plan.Items.Where(i => !i.Done && !i.Gone && i.Colleague is null && i.Waiting is null && i.Place != Place.Today).ToList();
        List<Suggestion> picked = [];
        var used = p.PlannedToday;
        foreach (var rule in Rules(p.Plan).Where(r => r.On))
        {
            var parents = p.Day.Where(i => !i.Done).Concat(picked.Where(s => s.Chosen).Select(s => s.Item)).Where(i => i.Parent is not null).Select(i => i.Parent).ToHashSet();
            var (most, found) = rule.Pick switch
            {
                Pick.Waiting => (2, free.Where(i => i.Kind == Kind.Review).Select(i => (i, T("Someone is waiting for your review", "Jemand wartet auf dein Review")))),
                Pick.Release => (3, free.Where(i => Soon(p, i)).OrderBy(i => ReleaseOf(p, i)!.Due).ThenByDescending(i => i.Place).ThenBy(i => i.Priority ?? 9)
                    .Select(i => (i, $"{ReleaseOf(p, i)!.Name} {When(p, ReleaseOf(p, i)!.Due)}"))),
                Pick.Priority => (2, free.Where(i => i.Priority == 1).OrderByDescending(i => i.Place).Select(i => (i, T("Priority 1", "Priorität 1")))),
                Pick.Parent => (2, free.Where(i => i.Parent is not null && parents.Contains(i.Parent)).OrderBy(i => i.Priority ?? 9)
                    .Select(i => (i, T("Belongs to the same work as something today, so you do it in one go", "Gehört zum selben Thema wie etwas von heute, also in einem Zug")))),
                Pick.Week => (3, free.Where(i => i.Place == Place.Week).Select(i => (i, T("Already in your week", "Schon in deiner Woche")))),
                _ => (1, free.Where(i => i.Kind == Kind.Thought && i.Added is { } a && p.Today.DayNumber - a.DayNumber >= 14).OrderBy(i => i.Added)
                    .Select(i => (i, T($"Here for {(p.Today.DayNumber - i.Added!.Value.DayNumber) / 7} weeks", $"Liegt seit {(p.Today.DayNumber - i.Added!.Value.DayNumber) / 7} Wochen hier")))),
            };
            var count = 0;
            foreach (var (item, why) in found.ToList())
            {
                if (picked.Count >= 6 || count >= most)
                    break;
                if (picked.Any(s => s.Item == item))
                    continue;
                var fits = used + item.Hours <= p.HoursOn(p.Today);
                if (!fits && picked.Count(s => !s.Chosen) >= 2)
                    continue;
                if (fits)
                    used += item.Hours;
                picked.Add(new(item, fits, why));
                count++;
            }
        }
        return picked;
    }

    /// <summary>A day for everything in your week that has none: the most pressing first, each on the first day with room.
    /// What fits nowhere keeps no day.</summary>
    public static List<(Item Item, DateOnly Day)> ForWeek(Planner p)
    {
        var days = p.DaysLeft.ToList();
        var used = days.ToDictionary(d => d, d => d == p.Today ? p.PlannedToday : p.LaterThisWeek.Where(i => i.On == d && i.Colleague is null).Sum(i => i.Hours));
        List<(Item, DateOnly)> plan = [];
        foreach (var item in p.LaterThisWeek.Where(i => i.On is null && i.Colleague is null)
            .OrderBy(i => ReleaseOf(p, i)?.Due ?? DateOnly.MaxValue).ThenBy(i => i.Priority ?? 9).ToList())
        {
            var day = days.FirstOrDefault(d => used[d] + item.Hours <= p.HoursOn(d));
            if (day == default)
                continue;
            used[day] += item.Hours;
            plan.Add((item, day));
        }
        return plan;
    }

    /// <summary>What could move to later, the least pressing first, ticked until the day fits.</summary>
    public static List<Suggestion> CanWait(Planner p)
    {
        var over = -p.RoomToday;
        int Ease(Item i) => i.Kind == Kind.Review || i.Priority == 1 || Soon(p, i) ? 0 : i.Kind == Kind.Thought ? 5 : i.Priority ?? 4;
        var now = p.Now;
        return [.. p.Day.Where(i => !i.Done && i != now && i.Colleague is null).OrderByDescending(Ease).Select(item =>
        {
            var pick = Ease(item) > 0 && over > 0;
            if (pick)
                over -= item.Hours;
            var why = item.Kind == Kind.Review ? T("Better keep it: someone is waiting", "Besser behalten: Jemand wartet")
                : Soon(p, item) ? T($"Better keep it: {ReleaseOf(p, item)!.Name} {When(p, ReleaseOf(p, item)!.Due)}", $"Besser behalten: {ReleaseOf(p, item)!.Name} {When(p, ReleaseOf(p, item)!.Due)}")
                : item.Priority == 1 ? T("Better keep it: priority 1", "Besser behalten: Priorität 1")
                : item.Kind == Kind.Thought ? T("Your own thought, nobody is waiting for it", "Dein eigener Gedanke, niemand wartet darauf")
                : item.Priority is { } priority ? T($"Priority {priority}", $"Priorität {priority}") : T("No priority", "Ohne Priorität");
            return new Suggestion(item, pick, why);
        })];
    }

    /// <summary>The open work of a release for you or still free, against your productive hours before its date.
    /// What earlier releases need comes off first.</summary>
    public static Outlook Look(Planner p, Release release)
    {
        List<Item> Open(Release r) => [.. p.Plan.Items.Where(i => !i.Done && !i.Gone && i.InLists.Contains(r.Id) && i.Colleague is null)];
        var mine = Open(release);
        var earlier = p.Plan.Releases.Where(r => r.Due < release.Due).SelectMany(Open).Distinct().Except(mine).Sum(i => i.Hours);
        var days = release.Due.DayNumber - p.Today.DayNumber;
        var room = Enumerable.Range(0, Math.Clamp(days, 0, 366)).Sum(d => p.HoursOn(p.Today.AddDays(d)));
        var colleagues = p.Plan.Items.Count(i => !i.Done && i.InLists.Contains(release.Id) && i.Colleague is not null);
        return new(release, mine.Sum(i => i.Hours), Math.Max(0, room - earlier), earlier, colleagues, days);
    }
}
