using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Pensum.Core;

public enum AzureProblem { Token, NotAllowed, NotFound, Offline, Other }

public sealed class AzureException(AzureProblem problem, string detail) : Exception(detail)
{
    public AzureProblem Problem { get; } = problem;
}

/// <summary>A saved query or a folder of them.</summary>
public sealed record QueryNode(string Id, string Name, bool Folder, bool Public, DateTimeOffset Changed, List<QueryNode> Inside);

/// <summary>What Pensum asks Azure DevOps. Only <see cref="Change"/>, <see cref="Create"/> and <see cref="Decide"/> change something there.</summary>
public sealed class AzureClient
{
    private readonly HttpClient _http;
    private readonly string _root, _identities;
    private readonly AuthenticationHeaderValue _key;

    /// <summary>The token is only ever sent to dev.azure.com, and to vssps.dev.azure.com to ask for your groups.</summary>
    public AzureClient(HttpClient http, string organization, string token)
    {
        if (AzureLinks.Organization(organization) != organization)
            throw new ArgumentException("Not the name of an organization", nameof(organization));
        (_http, _root) = (http, $"https://dev.azure.com/{organization}/");
        _identities = $"https://vssps.dev.azure.com/{organization}/_apis/identities?api-version=7.1";
        _key = new("Basic", Convert.ToBase64String(Encoding.ASCII.GetBytes(":" + token.Trim())));
    }

    /// <summary>A client that does not follow redirects, so the token goes nowhere else.</summary>
    public static HttpClient Web() => new(new HttpClientHandler { AllowAutoRedirect = false }) { Timeout = TimeSpan.FromSeconds(30) };

    private async Task<JsonNode> Ask(string path, JsonNode? body = null, HttpMethod? method = null)
    {
        using var request = new HttpRequestMessage(method ?? (body is null ? HttpMethod.Get : HttpMethod.Post), path.StartsWith("https://", StringComparison.Ordinal) ? path : _root + path);
        request.Headers.Authorization = _key;
        request.Headers.Accept.Add(new("application/json"));
        if (body is not null)
            request.Content = new StringContent(body.ToJsonString(), Encoding.UTF8, body is JsonArray && !path.Contains("/approvals") ? "application/json-patch+json" : "application/json");
        try
        {
            using var response = await _http.SendAsync(request).ConfigureAwait(false);
            // A token that doesn't work gets a sign-in page or a redirect to it, not an error.
            if (response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.NonAuthoritativeInformation or HttpStatusCode.Redirect)
                throw new AzureException(AzureProblem.Token, path);
            if (response.StatusCode == HttpStatusCode.Forbidden)
                throw new AzureException(AzureProblem.NotAllowed, path);
            if (response.StatusCode == HttpStatusCode.NotFound)
                throw new AzureException(AzureProblem.NotFound, path);
            if (!response.IsSuccessStatusCode)
                throw new AzureException(AzureProblem.Other, Why(await response.Content.ReadAsStringAsync().ConfigureAwait(false)) ?? $"{(int)response.StatusCode} {response.ReasonPhrase}");
            return JsonNode.Parse(await response.Content.ReadAsStringAsync().ConfigureAwait(false)) ?? throw new AzureException(AzureProblem.Other, "Empty answer");
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException)
        {
            throw new AzureException(AzureProblem.Offline, e.Message);
        }
        catch (JsonException)
        {
            throw new AzureException(AzureProblem.Other, "Unreadable answer");
        }
    }

    private static IEnumerable<JsonNode> Many(JsonNode? list) => (list as JsonArray)?.OfType<JsonNode>() ?? [];
    private static string Text(JsonNode? value) => value?.ToString() ?? "";
    private static string Part(string name) => Uri.EscapeDataString(name);

    // Azure says in its own words why it refused, like which state a type doesn't have.
    private static string? Why(string body)
    {
        try { return JsonNode.Parse(body)?["message"]?.ToString(); }
        catch (JsonException) { return null; }
    }

    public async Task<(string Id, string Name, string Account)> Me()
    {
        var user = (await Ask("_apis/connectionData?api-version=7.1-preview"))["authenticatedUser"];
        return (Text(user?["id"]), Text(user?["providerDisplayName"]), Text(user?["properties"]?["Account"]?["$value"]));
    }

    public Task<JsonNode> Item(int number) => Ask($"_apis/wit/workitems/{number}?api-version=7.1");

    /// <summary>Sets fields of an item, but only if nobody changed it since revision <paramref name="revision"/>. Returns the item as it is then.</summary>
    public Task<JsonNode> Change(int number, int revision, IReadOnlyDictionary<string, string> fields)
    {
        var patch = new JsonArray(new JsonObject { ["op"] = "test", ["path"] = "/rev", ["value"] = revision });
        foreach (var (name, value) in fields)
            patch.Add((JsonNode)new JsonObject { ["op"] = "add", ["path"] = "/fields/" + name, ["value"] = value });
        return Ask($"_apis/wit/workitems/{number}?api-version=7.1", patch, HttpMethod.Patch);
    }

    /// <summary>A new work item of that type, like "Task", with these fields. Returns it.</summary>
    public Task<JsonNode> Create(string project, string type, IReadOnlyDictionary<string, string> fields)
    {
        var patch = new JsonArray();
        foreach (var (name, value) in fields)
            patch.Add((JsonNode)new JsonObject { ["op"] = "add", ["path"] = "/fields/" + name, ["value"] = value });
        return Ask($"{Part(project)}/_apis/wit/workitems/${Part(type)}?api-version=7.1", patch, HttpMethod.Post);
    }

    /// <summary>Reference name and name of every field that holds a number.</summary>
    public async Task<Dictionary<string, string>> NumberFields() => Many((await Ask("_apis/wit/fields?api-version=7.1"))["value"])
        .Where(f => Text(f["type"]) is "double" or "integer")
        .ToDictionary(f => Text(f["referenceName"]), f => Text(f["name"]));

    /// <summary>All saved queries of a project that you can see, folders inside folders.</summary>
    public async Task<List<QueryNode>> Queries(string project)
    {
        var asked = 0;
        async Task<List<QueryNode>> Read(IEnumerable<JsonNode> list)
        {
            List<QueryNode> nodes = [];
            foreach (var q in list)
            {
                var folder = q["isFolder"]?.ToString() == "true";
                var children = q["children"] as JsonArray;
                // Azure answers two levels at a time. Deeper folders are asked for, as long as it stays reasonable.
                if (folder && children is null && q["hasChildren"]?.ToString() == "true" && asked++ < 200)
                    children = (await Ask($"{Part(project)}/_apis/wit/queries/{Text(q["id"])}?$depth=2&api-version=7.1"))["children"] as JsonArray;
                nodes.Add(new(Text(q["id"]), Text(q["name"]), folder, q["isPublic"]?.ToString() == "true",
                    DateTimeOffset.TryParse(Text(q["lastModifiedDate"]), System.Globalization.CultureInfo.InvariantCulture, out var at) ? at : default,
                    folder ? await Read(Many(children)) : []));
            }
            return nodes;
        }
        return await Read(Many((await Ask($"{Part(project)}/_apis/wit/queries?$depth=2&api-version=7.1"))["value"]));
    }

    public async Task<string> QueryName(string project, string id) => Text((await Ask($"{Part(project)}/_apis/wit/queries/{id}?api-version=7.1"))["name"]);

    /// <summary>The numbers of the items a saved query finds.</summary>
    public async Task<List<int>> Run(QueryList query)
    {
        var team = string.IsNullOrEmpty(query.Team) ? "" : Part(query.Team) + "/";
        return Numbers(await Ask($"{Part(query.Project)}/{team}_apis/wit/wiql/{query.Id}?api-version=7.1"));
    }

    /// <summary>Everything open that is assigned to you, in all projects.</summary>
    public async Task<List<int>> AssignedToMe() => Numbers(await Ask("_apis/wit/wiql?api-version=7.1", new JsonObject
    {
        ["query"] = "SELECT [System.Id] FROM WorkItems WHERE [System.AssignedTo] = @Me AND [System.State] NOT IN ('Closed', 'Done', 'Removed') ORDER BY [System.ChangedDate] DESC",
    }));

    // A flat query names items, one that shows links names pairs.
    private static List<int> Numbers(JsonNode answer) => [.. Many(answer["workItems"]).Select(w => w["id"])
        .Concat(Many(answer["workItemRelations"]).Select(r => r["target"]?["id"]))
        .Where(id => id is not null).Select(id => (int)id!).Distinct()];

    /// <summary>All fields of these items. The ones that are gone or hidden from you are left out.</summary>
    public async Task<List<JsonNode>> Items(IReadOnlyCollection<int> numbers)
    {
        List<JsonNode> items = [];
        foreach (var some in numbers.Chunk(200))
        {
            var answer = await Ask("_apis/wit/workitemsbatch?api-version=7.1", new JsonObject
            {
                ["ids"] = new JsonArray([.. some.Select(n => (JsonNode)n)]),
                ["errorPolicy"] = "omit",
            });
            items.AddRange(Many(answer["value"]));
        }
        return items;
    }

    public async Task<List<(string Author, DateTimeOffset At, string Html)>> Comments(string project, int number) =>
        [.. Many((await Ask($"{Part(project)}/_apis/wit/workItems/{number}/comments?api-version=7.1-preview.4"))["comments"])
            .Select(c => (Text(c["createdBy"]?["displayName"]), DateTimeOffset.TryParse(Text(c["createdDate"]), out var at) ? at : default, Text(c["text"])))];

    public async Task<List<string>> Projects() => [.. Many((await Ask("_apis/projects?$top=200&api-version=7.1"))["value"]).Select(p => Text(p["name"]))];

    /// <summary>All open pull requests of a project.</summary>
    public async Task<List<JsonNode>> PullRequests(string project, int top = 1000) =>
        [.. Many((await Ask($"{Part(project)}/_apis/git/pullrequests?searchCriteria.status=active&$top={top}&api-version=7.1"))["value"])];

    /// <summary>The runs that were started for you, the latest first.</summary>
    public async Task<List<JsonNode>> Builds(string project, string me, int top) =>
        [.. Many((await Ask($"{Part(project)}/_apis/build/builds?requestedFor={me}&queryOrder=queueTimeDescending&$top={top}&api-version=7.1"))["value"])];

    public async Task<List<JsonNode>> Approvals(string project) =>
        [.. Many((await Ask($"{Part(project)}/_apis/pipelines/approvals?state=pending&$expand=steps&api-version=7.1"))["value"])];

    public Task Decide(string project, string approval, bool approve, string comment) =>
        Ask($"{Part(project)}/_apis/pipelines/approvals?api-version=7.1",
            new JsonArray(new JsonObject { ["approvalId"] = approval, ["status"] = approve ? "approved" : "rejected", ["comment"] = comment }), HttpMethod.Patch);

    public async Task<List<JsonNode>> Threads(string project, string repository, int request) =>
        [.. Many((await Ask($"{Part(project)}/_apis/git/repositories/{Part(repository)}/pullRequests/{request}/threads?api-version=7.1"))["value"])];

    /// <summary>The files a pull request changes, against where it branched off.</summary>
    public async Task<List<JsonNode>> Changes(string project, string repository, int request)
    {
        var pr = $"{Part(project)}/_apis/git/repositories/{Part(repository)}/pullRequests/{request}";
        var last = Many((await Ask($"{pr}/iterations?api-version=7.1"))["value"]).Select(i => (int?)i["id"] ?? 0).DefaultIfEmpty().Max();
        List<JsonNode> all = [];
        for (var skip = 0; last > 0;)
        {
            var page = await Ask($"{pr}/iterations/{last}/changes?$compareTo=0&$top=2000&$skip={skip}&api-version=7.1");
            all.AddRange(Many(page["changeEntries"]));
            var next = (int?)page["nextSkip"] ?? 0;
            if (next <= skip)
                break;
            skip = next;
        }
        return all;
    }

    /// <summary>The numbers of the work items a pull request belongs to.</summary>
    public async Task<List<int>> Linked(string project, string repository, int request) =>
        [.. Many((await Ask($"{Part(project)}/_apis/git/repositories/{Part(repository)}/pullRequests/{request}/workitems?api-version=7.1"))["value"])
            .Select(w => int.TryParse(Text(w["id"]), out var id) ? id : 0).Where(id => id > 0)];

    public async Task<List<string>> MyTeams() => [.. Many((await Ask("_apis/teams?$mine=true&$top=200&api-version=7.1-preview.3"))["value"]).Select(t => Text(t["id"]))];

    /// <summary>The ids of the groups you are in, also through other groups.</summary>
    public async Task<List<string>> Groups(string me)
    {
        var mine = await Ask($"{_identities}&identityIds={me}&queryMembership=expandedUp");
        var groups = Many(mine["value"]).SelectMany(i => Many(i["memberOf"]))
            .Select(d => d is JsonObject o ? $"{Text(o["identityType"])};{Text(o["identifier"])}" : Text(d)).ToList();
        List<string> ids = [];
        foreach (var some in groups.Chunk(20))
            ids.AddRange(Many((await Ask($"{_identities}&descriptors={string.Join(",", some.Select(Part))}"))["value"]).Select(i => Text(i["id"])));
        return ids;
    }
}
