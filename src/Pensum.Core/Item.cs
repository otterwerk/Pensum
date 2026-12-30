namespace Pensum.Core;

public enum Kind { Story, Bug, Task, TestCase, Review, Thought, Other }

/// <summary>Where an item is in your plan.</summary>
public enum Place { Backlog, Week, Today }

/// <summary>The lists every backlog has. Each list you add from Azure is named by the id of its query.</summary>
public static class Lists
{
    public const string Next = "next", Mine = "mine", Reviews = "reviews", Thoughts = "thoughts";
}

/// <summary>One line of an item's checklist.</summary>
public sealed class Step
{
    public string Text { get; set; } = "";
    public bool Done { get; set; }
}

/// <summary>How much there is to look at in a pull request.</summary>
public sealed class ReviewSize
{
    /// <summary>Files you have to read. Renamed only and generated ones are not counted.</summary>
    public int Files { get; set; }
    public int Folders { get; set; }
    /// <summary>Files that are only renamed or made by a tool.</summary>
    public int Skipped { get; set; }
    public int Comments { get; set; }
    /// <summary>The work items it belongs to, as number and title.</summary>
    public List<string> Linked { get; set; } = [];

    public double Hours => Files switch { <= 3 => .25, <= 10 => .5, <= 25 => 1, <= 50 => 2, _ => 3 };
}

/// <summary>One thing to do.</summary>
public sealed class Item
{
    public int Id { get; set; }
    public Kind Kind { get; set; }
    public string Title { get; set; } = "";
    /// <summary>The backlog lists it is in.</summary>
    public List<string> InLists { get; set; } = [];
    public Place Place { get; set; }
    /// <summary>1 to 4 as in Azure, or null.</summary>
    public int? Priority { get; set; }
    /// <summary>The number in Azure, or null for a thought.</summary>
    public int? Number { get; set; }
    public string Description { get; set; } = "";
    public string State { get; set; } = "";
    /// <summary>The type as Azure calls it, or null for a sample or a thought.</summary>
    public string? Type { get; set; }
    public string Project { get; set; } = "";
    /// <summary>The number of the item above it, like its feature.</summary>
    public int? Parent { get; set; }
    /// <summary>When you wrote a thought down.</summary>
    public DateOnly? Added { get; set; }
    /// <summary>The accounts of who created it and who resolved it.</summary>
    public string? Creator { get; set; }
    public string? Resolver { get; set; }
    /// <summary>Pensum assigned it to you, so it gives it up again when it leaves your day.</summary>
    public bool Claimed { get; set; }
    /// <summary>For something that needed you and that you put into your day.</summary>
    public string? Signal { get; set; }
    /// <summary>The page of the item in Azure DevOps.</summary>
    public string? Link { get; set; }
    /// <summary>Whether it is assigned to you.</summary>
    public bool Mine { get; set; }
    /// <summary>What else Azure knows about it, as name and value.</summary>
    public Dictionary<string, string> Fields { get; set; } = [];
    /// <summary>The numbers its fields have, so another field can be chosen for the hours.</summary>
    public Dictionary<string, double> Numbers { get; set; } = [];
    /// <summary>No list in Azure has it any more, but it is still in your plan.</summary>
    public bool Gone { get; set; }
    /// <summary>Invented, to try the app with. Goes when you connect.</summary>
    public bool Sample { get; set; }
    /// <summary>A colleague who has it, or null when it is yours or free.</summary>
    public string? Colleague { get; set; }
    /// <summary>The hours the board has for it.</summary>
    public double? BoardHours { get; set; }
    /// <summary>The hours you set yourself. They win.</summary>
    public double? MyHours { get; set; }
    /// <summary>For a review from Azure: how big it is.</summary>
    public ReviewSize? Size { get; set; }
    public bool Done { get; set; }
    /// <summary>Your own words about it. Only on this computer.</summary>
    public string Notes { get; set; } = "";
    /// <summary>Your own checklist for it. Only on this computer.</summary>
    public List<Step> Steps { get; set; } = [];
    /// <summary>For whom or what it waits, empty when you didn't say, or null when it doesn't wait.</summary>
    public string? Waiting { get; set; }
    /// <summary>The day of this week you gave it, or null for any day.</summary>
    public DateOnly? On { get; set; }
    /// <summary>It arrived with a later look into Azure and you haven't opened it.</summary>
    public bool New { get; set; }
    /// <summary>What you wrote down when something else came up.</summary>
    public string? StoppedAt { get; set; }
    /// <summary>Something that came up and is done before the rest.</summary>
    public bool CameUp { get; set; }

    public bool Guessed => MyHours is null && BoardHours is null;

    public double Hours => MyHours ?? BoardHours ?? Kind switch
    {
        Kind.Story => 3, Kind.Bug => 2, Kind.Task or Kind.Other => 2, Kind.TestCase => 1, Kind.Review => Size?.Hours ?? 0.5, _ => 0.5,
    };
}
