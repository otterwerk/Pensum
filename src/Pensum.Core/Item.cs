namespace Pensum.Core;

public enum Kind { Story, Bug, Task, TestCase, Review, Thought }

/// <summary>Where an item is in your plan.</summary>
public enum Place { Backlog, Week, Today }

/// <summary>The lists of the backlog. In a later version each one except your thoughts is an Azure query.</summary>
public enum Source { Next, Mine, Reviews, Thoughts }

/// <summary>One thing to do.</summary>
public sealed class Item
{
    public int Id { get; set; }
    public Kind Kind { get; set; }
    public string Title { get; set; } = "";
    public Source Source { get; set; }
    public Place Place { get; set; }
    /// <summary>1 to 4 as in Azure, or null.</summary>
    public int? Priority { get; set; }
    /// <summary>The number in Azure, or null for a thought.</summary>
    public int? Number { get; set; }
    public string Description { get; set; } = "";
    public string State { get; set; } = "";
    /// <summary>A colleague who has it, or null when it is yours or free.</summary>
    public string? Colleague { get; set; }
    /// <summary>The hours the board has for it.</summary>
    public double? BoardHours { get; set; }
    /// <summary>The hours you set yourself. They win.</summary>
    public double? MyHours { get; set; }
    public bool Done { get; set; }
    /// <summary>What you wrote down when something else came up.</summary>
    public string? StoppedAt { get; set; }
    /// <summary>Something that came up and is done before the rest.</summary>
    public bool CameUp { get; set; }

    public bool Guessed => MyHours is null && BoardHours is null;

    public double Hours => MyHours ?? BoardHours ?? Kind switch
    {
        Kind.Story => 3, Kind.Bug => 2, Kind.Task => 2, Kind.TestCase => 1, _ => 0.5,
    };
}
