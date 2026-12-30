namespace Pensum.Core;

/// <summary>What you wrote about an item that has left your plan, in case it comes back.</summary>
public sealed record Kept(string Notes, List<Step> Steps);

/// <summary>Which planning Calmilla offers on the first look of a day.</summary>
public enum Ask { Nothing, Day, Week }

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
    /// <summary>Whether Pensum offers keys to Dockhand, and what Dockhand gave it to prove that you allowed it.</summary>
    public bool Deck { get; set; }
    public string? DeckToken { get; set; }
    /// <summary>In focus mode Calmilla visits Dockmar on the deck, and he visits her in the window.</summary>
    public bool DeckVisits { get; set; } = true;
    /// <summary>In focus mode the keys of other apps fade.</summary>
    public bool DeckQuiet { get; set; } = true;
    /// <summary>Whether you have seen the first start.</summary>
    public bool Welcomed { get; set; } = true;
    /// <summary>Queries with a date only you see. Their work comes first.</summary>
    public List<Release> Releases { get; set; } = [];
    /// <summary>How "Plan my day" picks, in your order.</summary>
    public List<Rule> Rules { get; set; } = [];
    /// <summary>Your notes on items that left, by organization and number.</summary>
    public Dictionary<string, Kept> Kept { get; set; } = [];

    // With the organization, because each one counts from 1.
    private string Key(Item item) => $"{Azure?.Organization}/{(item.Kind == Kind.Review ? "review" : "item")}/{item.Number}";

    /// <summary>Takes items out of the plan, but keeps what you wrote about the ones Azure may show again.</summary>
    public void Drop(Predicate<Item> which)
    {
        foreach (var item in Items.Where(i => which(i) && !i.Sample && i.Number is not null && (i.Notes.Trim().Length > 0 || i.Steps.Count > 0)))
            Kept[Key(item)] = new(item.Notes, item.Steps);
        Items.RemoveAll(which);
    }

    /// <summary>Gives an item that is back its notes.</summary>
    public void Restore(Item item)
    {
        if (Kept.Remove(Key(item), out var kept))
            (item.Notes, item.Steps) = (kept.Notes, kept.Steps);
    }

    /// <summary>Whether the week shows its days.</summary>
    public bool WeekDays { get; set; }
    /// <summary>How you made the backlog lists yours, by list.</summary>
    public Dictionary<string, ListLook> Looks { get; set; } = [];
    /// <summary>The order of the backlog lists, once you changed it.</summary>
    public List<string> ListOrder { get; set; } = [];
    /// <summary>Whether the backlog shows one list at a time, behind tabs.</summary>
    public bool Tabs { get; set; }
    /// <summary>What Calmilla still wants to ask: to plan the day or the week.</summary>
    public Ask Ask { get; set; }
    /// <summary>Whether Calmilla asks when you clock in with Feierabend.</summary>
    public bool AskAtClockIn { get; set; } = true;
    /// <summary>The last day a clock-in was heard of. Clocking in again after a break asks nothing.</summary>
    public DateOnly ClockedInOn { get; set; }
    /// <summary>The connection to Azure DevOps, or null while you try the app with samples.</summary>
    public AzureSettings? Azure { get; set; }
}

/// <summary>What you can do with your plan.</summary>
public sealed partial class Planner(Plan plan, TimeProvider clock)
{
    public Plan Plan { get; } = plan;
    public DateOnly Today => DateOnly.FromDateTime(clock.GetLocalNow().DateTime);

    /// <summary>After anything changed, so it can be saved and shown.</summary>
    public event Action? Changed;

    private void Change() => Changed?.Invoke();

    /// <summary>After you wrote something that has to be saved but changes nothing else on the page.</summary>
    public event Action? Written;

    public void Write() => Written?.Invoke();

    /// <summary>Adds a line to the checklist of an item, also one that is done already.</summary>
    public void AddStep(Item item, string text, bool done = false)
    {
        if (string.IsNullOrWhiteSpace(text))
            return;
        item.Steps.Add(new() { Text = text.Trim(), Done = done });
        Change();
    }

    public void TickStep(Step step, bool done)
    {
        step.Done = done;
        Change();
    }

    public void RemoveStep(Item item, Step step)
    {
        item.Steps.Remove(step);
        Change();
    }

    /// <summary>On a new day, done items leave the plan. Everything else stays where it was.</summary>
    public bool NewDay()
    {
        if (Plan.Day == Today)
            return false;
        // Not on the very first day of a plan, which has no yesterday.
        var before = Plan.Day != default;
        // A new week is asked about once, on its first look. Any other new day, the day.
        if (before)
            Plan.Ask = Monday(Plan.Day) == Monday(Today) && Plan.Ask != Ask.Week ? Ask.Day : Ask.Week;
        Plan.Day = Today;
        Plan.Drop(i => i.Done);
        LeftOver = before ? Day.Count(i => i.Colleague is null) : 0;
        // What you gave a day is in your day when it comes.
        foreach (var due in Plan.Items.Where(i => i.Place == Place.Week && i.Waiting is null && i.On <= Today).ToList())
            Put(due, Place.Today);
        _last = null;
        Moved = null;
        foreach (var old in Plan.Special.Keys.Where(d => d < Today).ToList())
            Plan.Special.Remove(old);
        Change();
        return true;
    }

    private static DateOnly Monday(DateOnly date) => date.AddDays(-(((int)date.DayOfWeek + 6) % 7));

    /// <summary>You are at work. True the first time of a day when there is still something to ask.</summary>
    public bool ClockedIn()
    {
        NewDay();
        if (Plan.ClockedInOn == Today)
            return false;
        Plan.ClockedInOn = Today;
        Save();
        return Plan.AskAtClockIn && Plan.CalmillaTalks && Plan.Welcomed && Plan.Ask != Ask.Nothing;
    }

    public void Asked()
    {
        Plan.Ask = Ask.Nothing;
        Change();
    }

    /// <summary>The days from today to Friday, or today alone at the weekend.</summary>
    public IEnumerable<DateOnly> DaysLeft => Enumerable.Range(0, Math.Max(1, 5 - ((int)Today.DayOfWeek + 6) % 7)).Select(d => Today.AddDays(d));

    public Item? Find(int id) => Plan.Items.Find(i => i.Id == id);

    /// <summary>Today's items in their order, done ones included.</summary>
    public IEnumerable<Item> Day => Plan.Items.Where(i => i.Place == Place.Today);
    /// <summary>The one to work on now.</summary>
    public Item? Now => Day.FirstOrDefault(i => !i.Done && i.Colleague is null);
    public IEnumerable<Item> LaterThisWeek => Plan.Items.Where(i => i.Place == Place.Week && !i.Done && i.Waiting is null);
    public IEnumerable<Item> WaitingForOthers => Plan.Items.Where(i => i.Place == Place.Week && !i.Done && i.Waiting is not null);
    /// <summary>What counts against your week: yours or free, and not waiting.</summary>
    public IEnumerable<Item> WeekWork => Plan.Items.Where(i => i.Place != Place.Backlog && !i.Done && i.Waiting is null && i.Colleague is null);

    /// <summary>How many items were still in your day when this one began.</summary>
    public int LeftOver { get; private set; }

    public void SeenLeftOver()
    {
        LeftOver = 0;
        Change();
    }

    /// <summary>One list of the backlog: what is free or yours first, by priority, then what colleagues have.</summary>
    public IEnumerable<Item> Backlog(string list) => Plan.Items.Where(i => i.InLists.Contains(list) && i.Place == Place.Backlog && !i.Done)
        .OrderBy(i => i.Colleague is not null).ThenBy(i => i.Priority ?? 9);

    public double HoursOn(DateOnly date) => Plan.Special.TryGetValue(date, out var h) ? h : Plan.Productive[((int)date.DayOfWeek + 6) % 7];

    /// <summary>Planned for today. What is done still took its time.</summary>
    public double PlannedToday => Day.Where(i => i.Colleague is null).Sum(i => i.Hours);
    public double RoomToday => HoursOn(Today) - PlannedToday;

    /// <summary>The productive hours from today to Friday.</summary>
    public double HoursThisWeek => DaysLeft.Sum(HoursOn);
    public double PlannedThisWeek => WeekWork.Sum(i => i.Hours);

    public void MoreHoursToday(double by)
    {
        Plan.Special[Today] = Math.Clamp(HoursOn(Today) + by, 0, 16);
        Change();
    }

    private sealed record Was(Item Item, int Index, Place Place, bool Done, string? Waiting, DateOnly? On, bool CameUp, string? StoppedAt);
    private List<Was>? _last;
    private bool _together;

    /// <summary>The last thing that was moved or ticked off, for the line with "Undo". Null when there is nothing to undo.</summary>
    public (Item Item, int Count)? Moved { get; private set; }

    private void Remember(Item item)
    {
        if (!_together || _last is null)
            _last = [];
        _last.Add(new(item, Plan.Items.IndexOf(item), item.Place, item.Done, item.Waiting, item.On, item.CameUp, item.StoppedAt));
        Moved = (item, _last.Count);
    }

    /// <summary>Several moves that are undone in one go.</summary>
    public void Together(Action moves)
    {
        (_last, _together) = ([], true);
        moves();
        _together = false;
    }

    public void Undo()
    {
        if (_last is null)
            return;
        foreach (var was in Enumerable.Reverse(_last))
        {
            if (!Plan.Items.Remove(was.Item))
                continue;
            Plan.Items.Insert(Math.Clamp(was.Index, 0, Plan.Items.Count), was.Item);
            (was.Item.Place, was.Item.Done, was.Item.Waiting, was.Item.On, was.Item.CameUp, was.Item.StoppedAt) = (was.Place, was.Done, was.Waiting, was.On, was.CameUp, was.StoppedAt);
        }
        Forget();
    }

    public void Forget()
    {
        if (_last is null)
            return;
        (_last, Moved) = (null, null);
        Change();
    }

    private void Put(Item item, Place place)
    {
        Plan.Items.Remove(item);
        Plan.Items.Add(item);
        item.Place = place;
        (item.CameUp, item.Waiting, item.On) = (false, null, null);
        if (place == Place.Backlog)
            item.StoppedAt = null;
    }

    /// <summary>The item made of something that needed you, if it is in your plan.</summary>
    public Item? Taken(string signal) => Plan.Items.FirstOrDefault(i => i.Signal == signal);

    /// <summary>Puts something that needs you into your day.</summary>
    public void Take(Signal signal)
    {
        if (Taken(signal.Key) is not null)
            return;
        Forget();
        Plan.Items.Add(new()
        {
            Id = Plan.Items.Count == 0 ? 1 : Plan.Items.Max(i => i.Id) + 1, Kind = Kind.Other, Signal = signal.Key, Title = signal.Title,
            Description = signal.About, Project = signal.Project, Link = signal.Link, Place = Place.Today,
        });
        Change();
    }

    public void PutBack(string signal)
    {
        Forget();
        if (Plan.Items.RemoveAll(i => i.Signal == signal) > 0)
            Change();
    }

    /// <summary>Puts an item at the end of that place.</summary>
    public void Move(Item item, Place place)
    {
        Remember(item);
        Put(item, place);
        Change();
    }

    /// <summary>Gives an item a day of this week. Today's date puts it in your day.</summary>
    public void SetDay(Item item, DateOnly? day)
    {
        Remember(item);
        Put(item, day == Today ? Place.Today : Place.Week);
        if (day > Today)
            item.On = day;
        Change();
    }

    /// <summary>Sets an item aside until somebody or something else is ready.</summary>
    public void Wait(Item item, string forWhat)
    {
        Remember(item);
        Put(item, Place.Week);
        item.Waiting = forWhat.Trim();
        Change();
    }

    /// <summary>Works on this one now.</summary>
    public void DoNow(Item item)
    {
        Plan.Items.Remove(item);
        Plan.Items.Insert(0, item);
        (item.Place, item.Done, item.Waiting, item.On) = (Place.Today, false, null, null);
        Change();
    }

    public void SetDone(Item item, bool done)
    {
        Remember(item);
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
        if (Now is not { } now)
            return;
        Put(now, Place.Today);
        Change();
    }

    public void Save() => Change();

    private int NextId() => Plan.Items.Count == 0 ? 1 : Plan.Items.Max(i => i.Id) + 1;
}
