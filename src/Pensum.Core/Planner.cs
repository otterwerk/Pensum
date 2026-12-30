namespace Pensum.Core;

/// <summary>Everything that is saved.</summary>
public sealed class Plan
{
    public List<Item> Items { get; set; } = [];
    /// <summary>The last day the app was used. What is done leaves the plan on the next one.</summary>
    public DateOnly Day { get; set; }
    /// <summary>Productive hours for each day of the week, from Monday on. Not the hours you clock in.</summary>
    public double[] Productive { get; set; } = [6, 6, 6, 6, 5, 0, 0];
    /// <summary>Days that have other hours than usual.</summary>
    public Dictionary<DateOnly, double> Special { get; set; } = [];
    public Language Language { get; set; }
    /// <summary>"Light", "Dark" or null to follow the computer.</summary>
    public string? Look { get; set; }
    public bool CalmillaTalks { get; set; } = true;
    /// <summary>Whether you have seen the first start.</summary>
    public bool Welcomed { get; set; } = true;
    /// <summary>Queries with a date only you see. Their work comes first.</summary>
    public List<Release> Releases { get; set; } = [];
    /// <summary>How "Plan my day" picks, in your order.</summary>
    public List<Rule> Rules { get; set; } = [];
    /// <summary>The connection to Azure DevOps, or null while you try the app with samples.</summary>
    public AzureSettings? Azure { get; set; }
}

/// <summary>What you can do with your plan.</summary>
public sealed class Planner(Plan plan, TimeProvider clock)
{
    public Plan Plan { get; } = plan;
    public DateOnly Today => DateOnly.FromDateTime(clock.GetLocalNow().DateTime);

    /// <summary>After anything changed, so it can be saved and shown.</summary>
    public event Action? Changed;

    private void Change() => Changed?.Invoke();

    /// <summary>On a new day, done items leave the plan. Everything else stays where it was.</summary>
    public bool NewDay()
    {
        if (Plan.Day == Today)
            return false;
        Plan.Day = Today;
        Plan.Items.RemoveAll(i => i.Done);
        foreach (var old in Plan.Special.Keys.Where(d => d < Today).ToList())
            Plan.Special.Remove(old);
        Change();
        return true;
    }

    public Item? Find(int id) => Plan.Items.Find(i => i.Id == id);

    /// <summary>Today's items in their order, done ones included.</summary>
    public IEnumerable<Item> Day => Plan.Items.Where(i => i.Place == Place.Today);
    /// <summary>The one to work on now.</summary>
    public Item? Now => Day.FirstOrDefault(i => !i.Done);
    public IEnumerable<Item> LaterThisWeek => Plan.Items.Where(i => i.Place == Place.Week && !i.Done);

    /// <summary>One list of the backlog: what is free or yours first, by priority, then what colleagues have.</summary>
    public IEnumerable<Item> Backlog(string list) => Plan.Items.Where(i => i.InLists.Contains(list) && i.Place == Place.Backlog && !i.Done)
        .OrderBy(i => i.Colleague is not null).ThenBy(i => i.Priority ?? 9);

    public double HoursOn(DateOnly date) => Plan.Special.TryGetValue(date, out var h) ? h : Plan.Productive[((int)date.DayOfWeek + 6) % 7];

    /// <summary>Planned for today. What is done still took its time.</summary>
    public double PlannedToday => Day.Sum(i => i.Hours);
    public double RoomToday => HoursOn(Today) - PlannedToday;

    /// <summary>The productive hours from today to Friday.</summary>
    public double HoursThisWeek => Enumerable.Range(0, Math.Max(1, 5 - ((int)Today.DayOfWeek + 6) % 7)).Sum(d => HoursOn(Today.AddDays(d)));
    public double PlannedThisWeek => Plan.Items.Where(i => i.Place != Place.Backlog && !i.Done).Sum(i => i.Hours);

    public void MoreHoursToday(double by)
    {
        Plan.Special[Today] = Math.Clamp(HoursOn(Today) + by, 0, 16);
        Change();
    }

    /// <summary>Puts an item at the end of that place.</summary>
    public void Move(Item item, Place place)
    {
        Plan.Items.Remove(item);
        Plan.Items.Add(item);
        item.Place = place;
        item.CameUp = false;
        if (place == Place.Backlog)
            item.StoppedAt = null;
        Change();
    }

    /// <summary>Works on this one now.</summary>
    public void DoNow(Item item)
    {
        Plan.Items.Remove(item);
        Plan.Items.Insert(0, item);
        (item.Place, item.Done) = (Place.Today, false);
        Change();
    }

    public void SetDone(Item item, bool done)
    {
        item.Done = done;
        if (done)
            item.StoppedAt = null;
        Change();
    }

    public void SetHours(Item item, double? hours)
    {
        item.MyHours = hours;
        Change();
    }

    /// <summary>A note to yourself, kept on this computer.</summary>
    public Item? Think(string text, Place place = Place.Backlog)
    {
        if (string.IsNullOrWhiteSpace(text))
            return null;
        var item = new Item { Id = NextId(), Kind = Kind.Thought, InLists = [Lists.Thoughts], Added = Today, Title = text.Trim(), Place = place };
        Plan.Items.Add(item);
        Change();
        return item;
    }

    /// <summary>Remembers where you stopped, and puts what came up in front.</summary>
    public void SomethingCameUp(string what, string stoppedAt)
    {
        if (Now is { } now && !string.IsNullOrWhiteSpace(stoppedAt))
            now.StoppedAt = stoppedAt.Trim();
        if (Think(what, Place.Today) is { } item)
        {
            item.CameUp = true;
            DoNow(item);
        }
        else
            Change();
    }

    /// <summary>Puts the current item behind the others of today.</summary>
    public void NotNow()
    {
        if (Now is { } now)
            Move(now, Place.Today);
    }

    public void Save() => Change();

    /// <summary>The backlog lists in the order they are shown.</summary>
    public IEnumerable<string> ShownLists => [.. Plan.Releases.OrderBy(r => r.Due).Select(r => r.Id),
        .. Plan.Azure is { } azure ? azure.Queries.Select(q => q.Id) : [Lists.Next],
        Lists.Mine, Lists.Reviews, Lists.Thoughts];

    private int NextId() => Plan.Items.Count == 0 ? 1 : Plan.Items.Max(i => i.Id) + 1;
}
