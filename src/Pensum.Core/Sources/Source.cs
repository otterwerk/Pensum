namespace Pensum.Core;

/// <summary>
/// A place your work comes from. Azure DevOps is the first one Pensum reads. A new one gets a kind here, a folder next to
/// Azure's with a class that is an <see cref="ISource"/>, and a card in the settings.
/// </summary>
public sealed record SourceKind(string Id, string Name, string Mark, bool Ready)
{
    public static readonly SourceKind AzureDevOps = new("azure", "Azure DevOps", "Az", true);
    public static readonly SourceKind GitHub = new("github", "GitHub", "Gh", false);

    /// <summary>Those you can use come first, then those that are planned.</summary>
    public static readonly IReadOnlyList<SourceKind> All = [AzureDevOps, GitHub];
}

/// <summary>What every source can do, however it signs in and whatever it reads.</summary>
public interface ISource
{
    SourceKind Source { get; }
    bool Connected { get; }
    bool Busy { get; }
    /// <summary>When it was last read, or null.</summary>
    DateTimeOffset? ReadAt { get; }
    Task Refresh();
    /// <summary>Forgets the sign-in and takes its items out of the plan.</summary>
    void Disconnect();
}
