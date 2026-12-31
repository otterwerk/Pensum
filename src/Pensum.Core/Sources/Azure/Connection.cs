using OtterKit.App;

namespace Pensum.Core;

/// <summary>Where the token is kept: the password store of the computer.</summary>
public interface ITokenStore
{
    /// <summary>False when there is none, so the token is only remembered until Pensum closes.</summary>
    bool Keeps { get; }
    string? Read(string organization);
    void Write(string organization, string token);
    void Delete(string organization);
    /// <summary>Tokens other Otterwerk apps on this computer keep, which you can use here too.</summary>
    IReadOnlyList<SavedToken> Others() => [];
    string? Borrow(SavedToken other) => null;
}

/// <summary>Connects the plan with Azure DevOps and reads from it. Call it from one thread only.</summary>
public sealed partial class Connection : ISource
{
    public SourceKind Source => SourceKind.AzureDevOps;
    public bool Connected => Settings is not null;

    private readonly Planner planner;
    private readonly ITokenStore tokens;
    private readonly HttpClient http;
    private readonly TimeProvider clock;
    /// <summary>Reading and writing take turns.</summary>
    private readonly SemaphoreSlim _turn = new(1);

    public Connection(Planner planner, ITokenStore tokens, HttpClient http, TimeProvider clock)
    {
        (this.planner, this.tokens, this.http, this.clock) = (planner, tokens, http, clock);
        planner.Changed += () => Settled = Reconcile();
    }

    private bool _busy;

    /// <summary>Why the last look didn't work, or null.</summary>
    public AzureProblem? Problem { get; private set; }
    public DateTimeOffset? ReadAt { get; private set; }
    /// <summary>Lists the last look could not read.</summary>
    public IReadOnlyDictionary<string, AzureProblem> Failed { get; private set; } = new Dictionary<string, AzureProblem>();
    public bool Busy => _busy;
    public bool KeepsToken => tokens.Keeps;

    /// <summary>After reading started or ended.</summary>
    public event Action? Changed;

    private AzureSettings? Settings => planner.Plan.Azure;

    /// <summary>Days until the token stops working, as far as you said when that is.</summary>
    public int? DaysLeft => Settings?.Expires is { } on ? on.DayNumber - planner.Today.DayNumber : null;

    private AzureClient? Client() => Settings is { } s && tokens.Read(s.Organization) is { } token ? new(http, s.Organization, token) : null;

    /// <summary>What other Otterwerk apps are connected to.</summary>
    public IReadOnlyList<SavedToken> OtherTokens() => tokens.Others();

    /// <summary>Connects with the token of another app. Pensum keeps a copy, so disconnecting one app leaves the other alone.</summary>
    public Task<AzureProblem?> Connect(SavedToken other, DateOnly? expires) => Connect(other.Organization, tokens.Borrow(other) ?? "", expires);

    /// <summary>Tries the token first, so a wrong one changes nothing.</summary>
    public async Task<AzureProblem?> Connect(string organization, string token, DateOnly? expires)
    {
        if (_busy)
            return null;
        var name = AzureLinks.Organization(organization);
        if (name is null)
            return AzureProblem.NotFound;
        if (string.IsNullOrWhiteSpace(token))
            return AzureProblem.Token;
        (string Id, string Name, string Account) me;
        try
        {
            me = await new AzureClient(http, name, token).Me();
        }
        catch (AzureException e)
        {
            return e.Problem;
        }
        tokens.Write(name, token.Trim());
        // Queries and fields belong to an organization and stay only with the same one.
        var before = Settings is { } old && string.Equals(old.Organization, name, StringComparison.OrdinalIgnoreCase) ? old : null;
        if (Settings is { } other && before is null)
        {
            tokens.Delete(other.Organization);
            RemoveAzureItems();
        }
        ForgetNeeds();
        planner.Plan.Releases.RemoveAll(r => r.Sample);
        planner.Plan.Azure = new()
        {
            Organization = name, Me = me.Id, MyName = me.Name, MyAccount = me.Account, Expires = expires,
            Writes = before?.Writes ?? false, Builds = before?.Builds ?? true, Approvals = before?.Approvals ?? true, Feedback = before?.Feedback ?? true, Buttons = before?.Buttons ?? [],
            NewProject = before?.NewProject ?? "", NewType = before?.NewType ?? "Task",
            Queries = before?.Queries ?? [], HoursFields = before?.HoursFields ?? [],
        };
        Problem = null;
        planner.Save();
        await Refresh();
        return Problem;
    }

    public void Disconnect()
    {
        if (Settings is not { } s || _busy)
            return;
        tokens.Delete(s.Organization);
        RemoveAzureItems();
        ForgetNeeds();
        (planner.Plan.Azure, Problem, ReadAt, Failed) = (null, null, null, new Dictionary<string, AzureProblem>());
        planner.Save();
    }

    private void RemoveAzureItems()
    {
        planner.Plan.Drop(i => i.Kind != Kind.Thought);
        planner.Plan.Releases.Clear();
    }

    /// <summary>Reads everything again. What fails leaves the plan as it was.</summary>
    public async Task Refresh()
    {
        if (_busy || Settings is not { } settings)
            return;
        if (Client() is not { } client)
        {
            Problem = AzureProblem.Token;
            Changed?.Invoke();
            return;
        }
        _busy = true;
        Changed?.Invoke();
        await _turn.WaitAsync();
        try
        {
            var planned = planner.Plan.Items.Where(i => !i.Sample && i.Kind is not (Kind.Thought or Kind.Review) && i.Number is not null && i.Place != Place.Backlog)
                .Select(i => i.Number!.Value).ToList();
            var groups = await MyGroups(client, settings.Me);
            var found = await Sync.Read(client, settings, planner.Plan.Releases, planned, groups);
            if (settings != Settings)
                return;
            (Problem, ReadAt, Failed) = (null, clock.GetLocalNow(), found.Failed);
            Sync.Apply(planner, found);
            await ReadNeeds(client, settings, found.Projects, groups, found.Requests);
        }
        catch (AzureException e)
        {
            Problem = e.Problem;
            // With a token that works, a refused read means a right is missing.
            if (e.Problem == AzureProblem.Token)
                try
                {
                    await client.Me();
                    Problem = AzureProblem.NotAllowed;
                }
                catch (AzureException)
                {
                }
        }
        finally
        {
            _turn.Release();
            _busy = false;
            _refused.Clear();
            Changed?.Invoke();
        }
        // Once, and again when something was refused, so the settings can name what is missing.
        if (CheckedAt is null || Problem == AzureProblem.NotAllowed || Failed.Values.Contains(AzureProblem.NotAllowed) || Rights.Values.Contains(false))
            await CheckRights();
        await Reconcile();
    }

    /// <summary>Adds the query behind an address as a list. Returns why not.</summary>
    public Task<AzureProblem?> AddQuery(string address) => Add(address, (id, project, name) => Settings!.Queries.Add(new() { Id = id, Project = project, Name = name }));

    /// <summary>Adds the query behind an address as a release that is due on a day.</summary>
    public Task<AzureProblem?> AddRelease(string address, DateOnly due) => Add(address, (id, project, name) => planner.Plan.Releases.Add(new() { Id = id, Project = project, Name = name, Due = due }));

    /// <summary>Your queries and the shared ones, by project. Or why they can't be read.</summary>
    public async Task<(List<(string Project, List<QueryNode> Queries)> Projects, AzureProblem? Problem)> QueryTree()
    {
        if (Client() is not { } client)
            return ([], AzureProblem.Token);
        try
        {
            List<(string, List<QueryNode>)> all = [];
            foreach (var project in (await client.Projects()).Order(StringComparer.CurrentCultureIgnoreCase))
                all.Add((project, await client.Queries(project)));
            return (all, null);
        }
        catch (AzureException e)
        {
            return ([], e.Problem);
        }
    }

    /// <summary>Adds a query you picked as a list, or with a date as a release.</summary>
    public async Task<AzureProblem?> AddList(string project, string id, string name, DateOnly? due)
    {
        if (Settings is not { } settings)
            return AzureProblem.Token;
        if (settings.Queries.Any(q => q.Id == id) || planner.Plan.Releases.Any(r => r.Id == id))
            return null;
        if (due is { } date)
            planner.Plan.Releases.Add(new() { Id = id, Project = project, Name = name, Due = date });
        else
            settings.Queries.Add(new() { Id = id, Project = project, Name = name });
        planner.Save();
        await Refresh();
        return null;
    }

    private async Task<AzureProblem?> Add(string address, Action<string, string, string> add)
    {
        if (Settings is not { } settings || Client() is not { } client)
            return AzureProblem.Token;
        if (AzureLinks.Query(address, settings.Organization) is not var (project, id))
            return AzureProblem.NotFound;
        if (settings.Queries.Any(q => q.Id == id) || planner.Plan.Releases.Any(r => r.Id == id))
            return null;
        try
        {
            add(id, project, await client.QueryName(project, id));
        }
        catch (AzureException e)
        {
            return e.Problem;
        }
        planner.Save();
        await Refresh();
        return null;
    }

    /// <summary>Takes away a list or a release, and what was only in it.</summary>
    public void RemoveQuery(string id)
    {
        Settings?.Queries.RemoveAll(q => q.Id == id);
        planner.Plan.Releases.RemoveAll(r => r.Id == id);
        foreach (var item in planner.Plan.Items)
            item.InLists.Remove(id);
        planner.Plan.Items.RemoveAll(i => i.Kind != Kind.Thought && i.InLists.Count == 0 && i.Place == Place.Backlog);
        planner.Save();
    }

    /// <summary>The field a project keeps its hours in, or null for the usual ones.</summary>
    public void ChooseHoursField(string project, string? field)
    {
        if (Settings is not { } settings)
            return;
        if (field is null)
            settings.HoursFields.Remove(project);
        else
            settings.HoursFields[project] = field;
        foreach (var item in planner.Plan.Items.Where(i => i.Project == project))
            item.BoardHours = Sync.Hours(item, settings);
        planner.Save();
    }

    public async Task<List<(string Author, DateTimeOffset At, string Text)>?> Comments(Item item)
    {
        if (item.Number is not { } number || item.Kind == Kind.Review || item.Sample || Client() is not { } client)
            return null;
        try
        {
            return [.. (await client.Comments(item.Project, number)).Select(c => (c.Author, c.At, Sync.Plain(c.Html)))];
        }
        catch (AzureException)
        {
            return null;
        }
    }
}
