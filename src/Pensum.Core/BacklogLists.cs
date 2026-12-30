namespace Pensum.Core;

/// <summary>How you made one list of the backlog yours. What is empty is as the list comes.</summary>
public sealed class ListLook
{
    /// <summary>Your own name for a list that has none to change, like "What's next".</summary>
    public string? Name { get; set; }
    /// <summary>The line under the name. Empty unless you write one.</summary>
    public string? Note { get; set; }
    public string? Color { get; set; }
    public string? Icon { get; set; }
    /// <summary>Whether it is unfolded, once you folded or unfolded it.</summary>
    public bool? Open { get; set; }
    public bool Hidden { get; set; }

    public static readonly string[] Colors = ["Red", "Amber", "Green", "Teal", "Blue", "Lavender", "Pink", "Grey"];
    public static readonly string[] Icons = ["Rocket", "Arrow", "Person", "Eye", "Bulb", "Bug", "Star", "Flag", "Flask"];
}

public sealed partial class Planner
{
    /// <summary>Every list of the backlog, also the hidden ones, in your order. New releases go on top, other new lists at the end.</summary>
    public IReadOnlyList<string> AllLists
    {
        get
        {
            var releases = Plan.Releases.OrderBy(r => r.Due).Select(r => r.Id).ToList();
            List<string> all = [.. releases, .. Plan.Azure is { } azure ? azure.Queries.Select(q => q.Id) : [Lists.Next], Lists.Mine, Lists.Reviews, Lists.Thoughts];
            var yours = Plan.ListOrder.Where(all.Contains).ToList();
            return [.. releases.Except(yours), .. yours, .. all.Except(yours).Except(releases)];
        }
    }

    /// <summary>The backlog lists in the order they are shown.</summary>
    public IEnumerable<string> ShownLists => AllLists.Where(l => Plan.Looks.GetValueOrDefault(l)?.Hidden != true);

    public ListLook LookOf(string list)
    {
        if (!Plan.Looks.TryGetValue(list, out var look))
            Plan.Looks[list] = look = new();
        return look;
    }

    public string ColorOf(string list) => Plan.Looks.GetValueOrDefault(list)?.Color ?? list switch
    {
        Lists.Next => "Teal", Lists.Mine => "Blue", Lists.Reviews => "Green", Lists.Thoughts => "Amber",
        _ => Plan.Releases.Any(r => r.Id == list) ? "Red" : "Lavender",
    };

    public string IconOf(string list) => Plan.Looks.GetValueOrDefault(list)?.Icon ?? list switch
    {
        Lists.Next => "Arrow", Lists.Mine => "Person", Lists.Reviews => "Eye", Lists.Thoughts => "Bulb",
        _ => Plan.Releases.Any(r => r.Id == list) ? "Rocket" : "Star",
    };

    /// <summary>Unfolded as you left it. Until then the two on top and every short list are.</summary>
    public bool IsOpen(string list) => Plan.Looks.GetValueOrDefault(list)?.Open ?? (ShownLists.Take(2).Contains(list) || Backlog(list).Count() <= 2);

    public void Unfold(string list, bool open)
    {
        LookOf(list).Open = open;
        Change();
    }

    public void MoveListUp(string list)
    {
        var all = AllLists.ToList();
        var at = all.IndexOf(list);
        if (at <= 0)
            return;
        (all[at - 1], all[at]) = (all[at], all[at - 1]);
        Plan.ListOrder = all;
        Change();
    }
}
