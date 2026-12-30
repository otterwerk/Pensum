using System.Text.Json.Nodes;
using static Pensum.Core.Texts;

namespace Pensum.Core;

public enum SignalKind { Build, Approval, Refused, Changes, Comments, Approved }

/// <summary>Something in Azure DevOps that waits for you. It comes and goes by itself and is not saved.</summary>
public sealed record Signal(string Key, SignalKind Kind, string Title, string About, string Project, string Link)
{
    /// <summary>For an approval: what it is approved by.</summary>
    public string? Approval { get; init; }
    public string Instructions { get; init; } = "";
}

/// <summary>A right of the token that Pensum uses.</summary>
public enum Right { WorkItems, Code, Teams, Build, Identity }

/// <summary>Failed builds, approvals and what was said about your pull requests.</summary>
public sealed partial class Connection
{
    private List<Signal> _builds = [], _approvals = [], _feedback = [];
    private HashSet<string>? _groups;

    /// <summary>What waits for you, as of the last look.</summary>
    public IReadOnlyList<Signal> Needs => Settings is not { } s ? [] :
        [.. s.Builds ? _builds : [], .. s.Approvals ? _approvals : [], .. s.Feedback ? _feedback : []];

    /// <summary>The rights of the token as far as they were tried: true when it has one.</summary>
    public IReadOnlyDictionary<Right, bool> Rights { get; private set; } = new Dictionary<Right, bool>();
    public DateTimeOffset? CheckedAt { get; private set; }

    /// <summary>What a right is called where you make the token.</summary>
    public static string Name(Right right) => right switch
    {
        Right.WorkItems => "Work Items: Read",
        Right.Code => "Code: Read",
        Right.Teams => "Project and Team: Read",
        Right.Build => "Build: Read",
        _ => "Identity: Read",
    };

    private void ForgetNeeds()
    {
        (_builds, _approvals, _feedback, _groups, CheckedAt) = ([], [], [], null, null);
        Rights = new Dictionary<Right, bool>();
    }

    /// <summary>Tries one small read for each right.</summary>
    public async Task CheckRights()
    {
        if (Settings is not { } settings || Client() is not { } client)
            return;
        Dictionary<Right, bool> found = [];
        string? project = null;
        async Task Try(Right right, Func<Task> read)
        {
            try
            {
                await read();
                found[right] = true;
            }
            catch (AzureException e) when (e.Problem is AzureProblem.NotAllowed or AzureProblem.Token)
            {
                found[right] = false;
            }
        }
        try
        {
            // A token that doesn't work at all has no rights to speak of.
            await client.Me();
            await Try(Right.Teams, async () => project = (await client.Projects()).FirstOrDefault());
            await Try(Right.WorkItems, async () => await client.NumberFields());
            if (project is not null)
            {
                await Try(Right.Code, async () => await client.PullRequests(project, 1));
                await Try(Right.Build, async () => await client.Builds(project, settings.Me, 1));
            }
            await Try(Right.Identity, async () => await client.Groups(settings.Me));
        }
        catch (AzureException e)
        {
            Problem = e.Problem;
            found.Clear();
        }
        // A right that was added should count at once.
        _groups = null;
        (Rights, CheckedAt) = (found, clock.GetLocalNow());
        Changed?.Invoke();
    }

    /// <summary>Your teams and the groups you are in, as far as the token may tell.</summary>
    private async Task<HashSet<string>> MyGroups(AzureClient client, string me)
    {
        if (_groups is not null)
            return _groups;
        var groups = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var read in new Func<Task<List<string>>>[] { client.MyTeams, () => client.Groups(me) })
            try
            {
                groups.UnionWith(await read());
            }
            catch (AzureException e) when (e.Problem is AzureProblem.NotAllowed or AzureProblem.Token or AzureProblem.NotFound)
            {
            }
        return _groups = groups;
    }

    /// <summary>Reads what waits for you. A part the token may not read is left empty.</summary>
    private async Task ReadNeeds(AzureClient client, AzureSettings settings, List<string> projects, HashSet<string> groups, List<JsonNode> requests)
    {
        List<Signal> builds = [], approvals = [], feedback = [];
        async Task Try(Right right, Func<Task> read)
        {
            try
            {
                await read();
            }
            catch (AzureException e) when (e.Problem is AzureProblem.NotAllowed or AzureProblem.Token)
            {
                Rights = new Dictionary<Right, bool>(Rights) { [right] = false };
            }
            catch (AzureException e) when (e.Problem is AzureProblem.NotFound or AzureProblem.Other)
            {
            }
        }
        foreach (var project in projects)
        {
            if (settings.Builds)
                await Try(Right.Build, async () => builds.AddRange(FailedBuilds(settings, project, await client.Builds(project, settings.Me, 100), clock.GetUtcNow())));
            if (settings.Approvals)
                await Try(Right.Build, async () => approvals.AddRange(Waiting(settings, project, await client.Approvals(project), groups)));
        }
        if (settings.Feedback)
            foreach (var request in requests.Where(r => r["createdBy"]?["id"]?.ToString() == settings.Me))
                await Try(Right.Code, async () => feedback.AddRange(await Said(client, settings, request)));
        (_builds, _approvals, _feedback) = (builds, approvals, feedback);
    }

    private static string Url(AzureSettings settings, string project) => $"https://dev.azure.com/{settings.Organization}/{Uri.EscapeDataString(project)}";

    /// <summary>The pipelines and branches whose latest finished run of yours failed.</summary>
    public static IEnumerable<Signal> FailedBuilds(AzureSettings settings, string project, IEnumerable<JsonNode> builds, DateTimeOffset now) => builds
        .Where(b => b["status"]?.ToString() == "completed" && b["result"]?.ToString() != "canceled")
        .Select(b => (Build: b, At: DateTimeOffset.TryParse(b["finishTime"]?.ToString(), out var at) ? at : now))
        .GroupBy(b => (Definition: b.Build["definition"]?["id"]?.ToString(), Branch: b.Build["sourceBranch"]?.ToString() ?? ""))
        .Select(g => g.OrderByDescending(b => b.At).First())
        // Older than two weeks, it is no news any more.
        .Where(b => b.Build["result"]?.ToString() == "failed" && now - b.At < TimeSpan.FromDays(14))
        .Select(b =>
        {
            var pipeline = b.Build["definition"]?["name"]?.ToString() ?? "";
            var branch = (b.Build["sourceBranch"]?.ToString() ?? "").Replace("refs/heads/", "");
            var id = b.Build["id"]?.ToString();
            return new Signal($"build/{id}", SignalKind.Build, T($"Your build of {pipeline} failed", $"Dein Build von {pipeline} ist fehlgeschlagen"),
                $"{project} · {branch} · {b.At.LocalDateTime:g}", project,
                b.Build["_links"]?["web"]?["href"]?.ToString() ?? $"{Url(settings, project)}/_build/results?buildId={id}");
        });

    /// <summary>Pending approvals that are yours or one of your groups'.</summary>
    public static IEnumerable<Signal> Waiting(AzureSettings settings, string project, IEnumerable<JsonNode> approvals, IReadOnlySet<string> groups)
    {
        bool Mine(JsonNode? who) => who?["id"]?.ToString() is { } id && (id == settings.Me || groups.Contains(id));
        foreach (var approval in approvals)
        {
            var steps = (approval["steps"] as JsonArray)?.OfType<JsonNode>().ToList() ?? [];
            var step = steps.FirstOrDefault(s => Mine(s["assignedApprover"]) && s["status"]?.ToString() is not ("approved" or "rejected" or "skipped"));
            var blocked = (approval["blockedApprovers"] as JsonArray)?.Any(b => b?["id"]?.ToString() == settings.Me) == true;
            // Who approved already is not asked again.
            var done = steps.Any(s => s["actualApprover"]?["id"]?.ToString() == settings.Me && s["status"]?.ToString() == "approved");
            if (step is null || blocked || done || approval["status"]?.ToString() != "pending")
                continue;
            var pipeline = approval["pipeline"]?["name"]?.ToString() ?? T("A pipeline", "Eine Pipeline");
            var run = approval["pipeline"]?["owner"]?["name"]?.ToString();
            var who = step["assignedApprover"]?["displayName"]?.ToString();
            var id = approval["id"]!.ToString();
            var since = DateTimeOffset.TryParse(approval["createdOn"]?.ToString(), out var at) ? at.LocalDateTime.ToString("g") : null;
            yield return new($"approval/{id}", SignalKind.Approval, T($"{pipeline} {run} waits for approval".Replace("  ", " "), $"{pipeline} {run} wartet auf Freigabe".Replace("  ", " ")),
                string.Join(" · ", new[] { project, step["assignedApprover"]?["id"]?.ToString() == settings.Me ? null : T($"for {who}", $"für {who}"), since }.Where(p => p is not null)), project,
                approval["pipeline"]?["owner"]?["_links"]?["web"]?["href"]?.ToString() ?? $"{Url(settings, project)}/_build")
            { Approval = id, Instructions = approval["instructions"]?.ToString() ?? "" };
        }
    }

    /// <summary>What reviewers say about a pull request of yours.</summary>
    private static async Task<List<Signal>> Said(AzureClient client, AzureSettings settings, JsonNode request)
    {
        List<Signal> said = [];
        if (request["isDraft"]?.ToString() == "true")
            return said;
        var number = (int)request["pullRequestId"]!;
        var project = request["repository"]?["project"]?["name"]?.ToString() ?? "";
        var repository = request["repository"]?["name"]?.ToString() ?? "";
        var title = request["title"]?.ToString() ?? "";
        var link = $"{Url(settings, project)}/_git/{Uri.EscapeDataString(repository)}/pullrequest/{number}";
        Signal Say(SignalKind kind, string what) => new($"pr/{number}/{kind}", kind, what, $"{title} · !{number}", project, link);

        var reviewers = (request["reviewers"] as JsonArray)?.OfType<JsonNode>().ToList() ?? [];
        int Vote(JsonNode r) => (int?)r["vote"] ?? 0;
        if (reviewers.Where(r => Vote(r) < 0).OrderBy(Vote).ThenBy(r => r["isContainer"]?.ToString() == "true").FirstOrDefault() is { } no)
        {
            var who = no["displayName"]?.ToString();
            said.Add(Say(SignalKind.Refused, Vote(no) <= -10 ? T($"{who} rejects your pull request", $"{who} lehnt deinen Pull Request ab")
                : T($"{who} asks for changes", $"{who} möchte Änderungen")));
        }
        else if (reviewers.Any(r => Vote(r) > 0) && !reviewers.Any(r => r["isRequired"]?.ToString() == "true" && Vote(r) == 0))
            said.Add(Say(SignalKind.Approved, T("Your pull request is approved", "Dein Pull Request ist genehmigt")));

        try
        {
            var open = (await client.Threads(project, request["repository"]?["id"]?.ToString() ?? repository, number))
                .Count(t => t["status"]?.ToString() == "active" && t["isDeleted"]?.ToString() != "true" && t["comments"]?[0]?["commentType"]?.ToString() != "system");
            if (open > 0)
                said.Add(Say(SignalKind.Comments, open == 1 ? T("An open comment on your pull request", "Ein offener Kommentar an deinem Pull Request")
                    : T($"{open} open comments on your pull request", $"{open} offene Kommentare an deinem Pull Request")));
        }
        catch (AzureException e) when (e.Problem is AzureProblem.NotAllowed or AzureProblem.Token or AzureProblem.NotFound)
        {
            // The votes are still worth showing.
        }
        return said;
    }

    /// <summary>Approves or rejects. Returns why it didn't work, or null.</summary>
    public async Task<string?> Decide(Signal signal, bool approve, string comment)
    {
        if (signal.Approval is not { } id || Client() is not { } client)
            return T("This can't be approved from here.", "Das kann von hier nicht freigegeben werden.");
        try
        {
            await client.Decide(signal.Project, id, approve, comment.Trim());
        }
        catch (AzureException e) when (e.Problem is AzureProblem.NotAllowed or AzureProblem.Token)
        {
            return T("Azure DevOps didn't allow it. The token needs Build: Read & execute, and you have to be an approver.",
                "Azure DevOps hat es nicht erlaubt. Das Token braucht Build: Read & execute, und du musst freigeben dürfen.");
        }
        catch (AzureException e)
        {
            return e.Problem == AzureProblem.Offline ? T("Azure DevOps can't be reached right now.", "Azure DevOps ist gerade nicht erreichbar.") : e.Message;
        }
        _approvals.RemoveAll(a => a.Approval == id);
        Changed?.Invoke();
        return null;
    }
}
