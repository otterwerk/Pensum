using System.Net;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace Pensum.Core;

/// <summary>What one look into Azure DevOps found.</summary>
public sealed class Found
{
    public Dictionary<(bool Review, int Number), Item> Items { get; } = [];
    public Dictionary<string, string> NumberFields { get; set; } = [];
    /// <summary>The lists that were asked for.</summary>
    public List<string> Lists { get; } = [];
    /// <summary>Lists that could not be read, with why. Their items stay as they were.</summary>
    public Dictionary<string, AzureProblem> Failed { get; } = [];
    public List<string> Projects { get; set; } = [];
    /// <summary>All open pull requests.</summary>
    public List<JsonNode> Requests { get; } = [];
}

public static partial class Sync
{
    public static readonly string[] Finished = ["Closed", "Done", "Removed"];

    /// <summary>Asks for everything. <paramref name="planned"/> are items of your plan that are asked for even when no list has them.</summary>
    public static async Task<Found> Read(AzureClient azure, AzureSettings settings, IReadOnlyCollection<Release> releases, IReadOnlyCollection<int> planned, IReadOnlySet<string> groups)
    {
        var found = new Found { NumberFields = await azure.NumberFields() };
        Dictionary<int, List<string>> lists = [];
        void In(IEnumerable<int> numbers, string list)
        {
            foreach (var number in numbers)
                (lists.TryGetValue(number, out var l) ? l : lists[number] = []).Add(list);
        }
        // One query that fails, because it was deleted or changed, must not take the others with it.
        async Task Try(string list, Func<Task> read)
        {
            found.Lists.Add(list);
            try { await read(); }
            catch (AzureException e) when (e.Problem is AzureProblem.NotFound or AzureProblem.NotAllowed or AzureProblem.Other)
            {
                found.Failed[list] = e.Problem;
            }
            // A missing right can look like a token that doesn't work. It works, if Azure still says who you are.
            catch (AzureException e) when (e.Problem == AzureProblem.Token)
            {
                await azure.Me();
                found.Failed[list] = AzureProblem.NotAllowed;
            }
        }
        foreach (var query in settings.Queries.Concat(releases.Select(r => new QueryList { Id = r.Id, Project = r.Project, Name = r.Name })))
            await Try(query.Id, async () => In(await azure.Run(query), query.Id));
        await Try(Lists.Mine, async () => In(await azure.AssignedToMe(), Lists.Mine));

        foreach (var node in await azure.Items([.. lists.Keys.Union(planned)]))
        {
            var item = Read(node, settings);
            item.InLists = lists.GetValueOrDefault(item.Number!.Value) ?? [];
            found.Items[(false, item.Number!.Value)] = item;
        }

        await Try(Lists.Reviews, async () =>
        {
            found.Projects = await azure.Projects();
            foreach (var project in found.Projects)
                foreach (var request in await azure.PullRequests(project))
                {
                    found.Requests.Add(request);
                    if (!WaitsForYou(request, settings.Me, groups))
                        continue;
                    var number = (int)request["pullRequestId"]!;
                    var repository = request["repository"]?["name"]?.ToString() ?? "";
                    found.Items[(true, number)] = new()
                    {
                        Kind = Kind.Review, Number = number, Title = request["title"]?.ToString() ?? "", Project = project, InLists = [Lists.Reviews], State = "Active",
                        Size = await Size(azure, project, request),
                        Description = request["description"]?.ToString() ?? "", Fields = new() { ["Repository"] = repository },
                        Link = $"https://dev.azure.com/{settings.Organization}/{Uri.EscapeDataString(project)}/_git/{Uri.EscapeDataString(repository)}/pullrequest/{number}",
                    };
                }
        });
        return found;
    }

    private static async Task<ReviewSize?> Size(AzureClient azure, string project, JsonNode request)
    {
        var repository = request["repository"]?["id"]?.ToString() ?? request["repository"]?["name"]?.ToString() ?? "";
        var number = (int)request["pullRequestId"]!;
        try
        {
            var size = Measure(await azure.Changes(project, repository, number));
            size.Comments = OpenComments(await azure.Threads(project, repository, number));
            var linked = await azure.Linked(project, repository, number);
            if (linked.Count > 0)
                size.Linked = [.. (await azure.Items(linked)).Select(n => $"{n["id"]} {n["fields"]?["System.Title"]}")];
            return size;
        }
        // The review is yours also when its size can't be read.
        catch (AzureException e) when (e.Problem is not AzureProblem.Offline)
        {
            return null;
        }
    }

    /// <summary>Counts the files somebody has to read.</summary>
    public static ReviewSize Measure(IEnumerable<JsonNode> changes)
    {
        var files = changes.Where(c => c["item"]?["isFolder"]?.ToString() != "true")
            .Select(c => (Path: c["item"]?["path"]?.ToString() ?? c["originalPath"]?.ToString() ?? "", How: c["changeType"]?.ToString() ?? ""))
            .Where(f => f.Path.Length > 0).ToList();
        var read = files.Where(f => !string.Equals(f.How, "rename", StringComparison.OrdinalIgnoreCase) && !Generated().IsMatch(f.Path)).ToList();
        return new() { Files = read.Count, Skipped = files.Count - read.Count, Folders = read.Select(f => f.Path[..(f.Path.LastIndexOf('/') + 1)]).Distinct().Count() };
    }

    public static int OpenComments(IEnumerable<JsonNode> threads) =>
        threads.Count(t => t["status"]?.ToString() == "active" && t["isDeleted"]?.ToString() != "true" && t["comments"]?[0]?["commentType"]?.ToString() != "system");

    [GeneratedRegex(@"(\.g\.cs|\.designer\.cs|\.min\.(js|css)|\.snap|\.lock|package-lock\.json|pnpm-lock\.yaml|packages\.lock\.json)$", RegexOptions.IgnoreCase)] private static partial Regex Generated();

    /// <summary>Whether a pull request waits for your vote, or for one of your groups that nobody has voted for.</summary>
    private static bool WaitsForYou(JsonNode request, string me, IReadOnlySet<string> groups)
    {
        if (request["isDraft"]?.ToString() == "true")
            return false;
        var reviewers = (request["reviewers"] as JsonArray)?.OfType<JsonNode>().ToList() ?? [];
        if (reviewers.FirstOrDefault(r => r["id"]?.ToString() == me) is { } own)
            return own["vote"]?.ToString() == "0";
        return request["createdBy"]?["id"]?.ToString() != me
            && reviewers.Any(r => groups.Contains(r["id"]?.ToString() ?? "") && r["vote"]?.ToString() == "0");
    }

    public static Item Read(JsonNode node, AzureSettings settings)
    {
        var fields = node["fields"]!.AsObject();
        string Text(string name) => fields[name]?.ToString() ?? "";
        var type = Text("System.WorkItemType");
        var number = (int)node["id"]!;
        var project = Text("System.TeamProject");
        var who = fields["System.AssignedTo"] as JsonObject;
        var mine = who?["id"]?.ToString() == settings.Me;
        var item = new Item
        {
            Number = number,
            Type = type,
            Project = project,
            Parent = int.TryParse(Text("System.Parent"), out var parent) ? parent : null,
            Title = Text("System.Title"),
            State = Text("System.State"),
            Kind = type switch
            {
                "User Story" or "Product Backlog Item" or "Requirement" => Kind.Story,
                "Bug" or "Issue" => Kind.Bug,
                "Task" => Kind.Task,
                "Test Case" => Kind.TestCase,
                _ => Kind.Other,
            },
            Priority = double.TryParse(Text("Microsoft.VSTS.Common.Priority"), System.Globalization.CultureInfo.InvariantCulture, out var p) ? (int)p : null,
            Mine = mine,
            Creator = Account(fields["System.CreatedBy"]),
            Resolver = Account(fields["Microsoft.VSTS.Common.ResolvedBy"]),
            Colleague = who is null || mine ? null : who["displayName"]?.ToString(),
            Description = Plain(Text("System.Description") is { Length: > 0 } d ? d : Text("Microsoft.VSTS.TCM.ReproSteps")),
            Link = $"https://dev.azure.com/{settings.Organization}/{Uri.EscapeDataString(project)}/_workitems/edit/{number}",
        };
        foreach (var (name, label) in new[] { ("System.AreaPath", "Area"), ("System.IterationPath", "Iteration"), ("System.Tags", "Tags"), ("System.Reason", "Reason") })
            if (Text(name).Length > 0)
                item.Fields[label] = Text(name);
        foreach (var (name, value) in fields)
        {
            if (name != "System.Parent" && value is JsonValue v && v.GetValueKind() == System.Text.Json.JsonValueKind.Number)
                item.Numbers[name] = v.GetValue<double>();
            // Fields a company added itself
            else if (name.StartsWith("Custom.", StringComparison.Ordinal) && value is not null)
                item.Fields[name[7..]] = Plain(value is JsonObject o ? o["displayName"]?.ToString() ?? "" : value.ToString());
        }
        item.BoardHours = Hours(item, settings);
        return item;
    }

    private static string? Account(JsonNode? person) => (person as JsonObject)?["uniqueName"]?.ToString();

    /// <summary>The hours from the field chosen for the project, or from the usual ones.</summary>
    public static double? Hours(Item item, AzureSettings settings)
    {
        string[] names = settings.HoursFields.TryGetValue(item.Project, out var chosen) ? [chosen] : AzureSettings.UsualHoursFields;
        foreach (var name in names)
            if (item.Numbers.TryGetValue(name, out var hours) && hours > 0)
                return hours;
        return null;
    }

    /// <summary>Puts what was found into the plan. Where an item is, your hours and your notes stay.</summary>
    public static void Apply(Planner planner, Found found)
    {
        var plan = planner.Plan;
        plan.Azure!.NumberFields = found.NumberFields;
        // Samples go with the first real items. Your own thoughts stay.
        plan.Items.RemoveAll(i => i.Sample);
        var known = plan.Items.Where(i => i.Kind != Kind.Thought && i.Number is not null).ToDictionary(i => (i.Kind == Kind.Review, i.Number!.Value));
        var next = plan.Items.Count == 0 ? 1 : plan.Items.Max(i => i.Id) + 1;
        foreach (var (key, fresh) in found.Items)
        {
            if (!known.Remove(key, out var item))
            {
                if (Finished.Contains(fresh.State) || fresh.InLists.Count == 0)
                    continue;
                fresh.Id = next++;
                // New is what turns up in a list that was read before. A list you just added would mark everything.
                fresh.New = fresh.InLists.Any(plan.Azure.ReadLists.Contains);
                plan.Restore(fresh);
                plan.Items.Add(fresh);
                continue;
            }
            fresh.InLists.AddRange(item.InLists.Where(found.Failed.ContainsKey).Except(fresh.InLists));
            (item.InLists, item.Title, item.State, item.Type, item.Kind, item.Project, item.Link) = (fresh.InLists, fresh.Title, fresh.State, fresh.Type, fresh.Kind, fresh.Project, fresh.Link);
            (item.Priority, item.Mine, item.Colleague, item.Description, item.Fields, item.Numbers, item.BoardHours) = (fresh.Priority, fresh.Mine, fresh.Colleague, fresh.Description, fresh.Fields, fresh.Numbers, fresh.BoardHours);
            item.Size = fresh.Size ?? item.Size;
            item.Gone = fresh.InLists.Count == 0;
            if (Finished.Contains(item.State) && item.Place != Place.Backlog)
                item.Done = true;
            (item.Parent, item.Creator, item.Resolver) = (fresh.Parent, fresh.Creator, fresh.Resolver);
            // Somebody else has it now, or nobody: it is no longer Pensum's to give up.
            item.Claimed &= fresh.Mine;
        }
        // Not found any more
        foreach (var (key, item) in known)
        {
            if (item.InLists.Any(found.Failed.ContainsKey) || (key.Item1 && found.Failed.ContainsKey(Lists.Reviews)))
                continue;
            item.InLists = [];
            item.Gone = true;
        }
        plan.Azure.ReadLists.UnionWith(found.Lists.Where(l => !found.Failed.ContainsKey(l)));
        plan.Drop(i => i.Kind != Kind.Thought && i.InLists.Count == 0 && i.Place == Place.Backlog);
        planner.Save();
    }

    [GeneratedRegex(@"<(br|/p|/div|/li|/h\d|/tr)\b[^>]*>", RegexOptions.IgnoreCase)] private static partial Regex Break();
    [GeneratedRegex(@"<[^>]*>")] private static partial Regex Tag();
    [GeneratedRegex(@"\n\s*\n\s*")] private static partial Regex Gaps();

    /// <summary>The words of a description or comment, without its HTML.</summary>
    public static string Plain(string html) => Gaps().Replace(WebUtility.HtmlDecode(Tag().Replace(Break().Replace(html, "\n"), "")).Replace('\u00a0', ' '), "\n\n").Trim();
}
