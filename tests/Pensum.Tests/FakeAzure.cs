using OtterKit.App;
using System.Net;
using System.Text;
using System.Text.Json.Nodes;
using Pensum.Core;

namespace Pensum.Tests;

/// <summary>Stands in for Azure DevOps, with one query and a few items.</summary>
internal sealed class FakeAzure : HttpMessageHandler
{
    public const string Query = "11111111-2222-3333-4444-555555555555";
    public const string Address = "https://dev.azure.com/contoso/Shop/_queries/query/" + Query + "/";
    public const string Me = "me-id";
    public List<int> InQuery { get; } = [1, 2];
    public List<int> AssignedToMe { get; } = [3];
    public Dictionary<int, JsonObject> Items { get; } = new()
    {
        [1] = Item("Bug", "Cart forgets items", "Active", null, ("Microsoft.VSTS.Common.Priority", 1), ("System.Description", "<div>Add two.<br>One is &amp; gone.</div>")),
        [2] = Item("User Story", "Pay later", "New", null, ("Custom.Effort", 5.0)),
        [3] = Item("Task", "Set up the server", "Active", Me, ("Microsoft.VSTS.Scheduling.RemainingWork", 1.5)),
    };
    public bool Offline { get; set; }
    public bool NoReviews { get; set; }
    public List<HttpRequestMessage> Asked { get; } = [];
    /// <summary>What was sent to change an item.</summary>
    public List<(int Number, JsonArray Patch)> Changes { get; } = [];
    public string? Refuse { get; set; }
    /// <summary>Parts of addresses the token has no right to, which Azure answers like a token that doesn't work.</summary>
    public List<string> Lacks { get; } = [];
    public List<JsonNode> Builds { get; } = [];
    public List<JsonNode> Approvals { get; } = [];
    public List<JsonNode> Requests { get; } =
    [
        Request(40, "Faster checkout", "sam", (Me, 0, false)),
    ];
    public List<JsonNode> Threads { get; } = [];
    /// <summary>Path and kind of change for each file of a pull request.</summary>
    public List<(string Path, string How)> Files { get; } = [("/web/cart.ts", "edit")];
    public List<int> Linked { get; } = [];
    public List<string> Teams { get; } = [];
    public List<string> Groups { get; } = [];
    public List<JsonNode> Decided { get; } = [];

    public static JsonObject Request(int number, string title, string by, params (string Who, int Vote, bool Group)[] reviewers) => new()
    {
        ["pullRequestId"] = number, ["title"] = title, ["createdBy"] = Person(by),
        ["repository"] = new JsonObject { ["id"] = "repo-web", ["name"] = "web", ["project"] = new JsonObject { ["name"] = "Shop" } },
        ["reviewers"] = new JsonArray([.. reviewers.Select(r => new JsonObject { ["id"] = r.Who, ["displayName"] = r.Who == Me ? "Robin" : r.Group ? r.Who : "Sam", ["vote"] = r.Vote, ["isContainer"] = r.Group })]),
    };

    public static JsonObject Build(int id, string result, DateTimeOffset at, string branch = "main") => new()
    {
        ["id"] = id, ["status"] = "completed", ["result"] = result, ["finishTime"] = at.ToString("O"), ["sourceBranch"] = "refs/heads/" + branch,
        ["definition"] = new JsonObject { ["id"] = 7, ["name"] = "Shop CI" },
    };

    public static JsonObject Approval(string id, string approver, string name) => new()
    {
        ["id"] = id, ["status"] = "pending", ["createdOn"] = "2026-12-30T08:40:00Z", ["instructions"] = "Check the smoke tests first.",
        ["pipeline"] = new JsonObject { ["name"] = "Deploy", ["owner"] = new JsonObject { ["name"] = "4.2.1" } },
        ["steps"] = new JsonArray(new JsonObject { ["status"] = "pending", ["assignedApprover"] = new JsonObject { ["id"] = approver, ["displayName"] = name } }),
    };
    private readonly Dictionary<int, int> _revisions = [];

    private JsonObject Whole(int n) => new() { ["id"] = n, ["rev"] = _revisions.GetValueOrDefault(n, 1), ["fields"] = Items[n].DeepClone() };

    private Task<HttpResponseMessage> Change(int n, HttpRequestMessage request, CancellationToken cancel)
    {
        var patch = JsonNode.Parse(request.Content!.ReadAsStringAsync(cancel).Result)!.AsArray();
        if (Refuse is not null)
            return Answer(HttpStatusCode.BadRequest, new JsonObject { ["message"] = Refuse }.ToJsonString());
        if ((int)patch[0]!["value"]! != _revisions.GetValueOrDefault(n, 1))
            return Answer(HttpStatusCode.PreconditionFailed, "{}");
        Changes.Add((n, patch));
        foreach (var step in patch.Skip(1))
        {
            var (name, value) = (step!["path"]!.ToString()["/fields/".Length..], step["value"]!.ToString());
            if (name == "System.AssignedTo")
                Items[n][name] = value.Length == 0 ? null : Person(value == "robin@contoso.com" ? Me : value);
            else if (name != "System.History")
                Items[n][name] = value;
        }
        _revisions[n] = _revisions.GetValueOrDefault(n, 1) + 1;
        return Answer(HttpStatusCode.OK, Whole(n).ToJsonString());
    }

    private Task<HttpResponseMessage> Create(string type, HttpRequestMessage request, CancellationToken cancel)
    {
        if (Refuse is not null)
            return Answer(HttpStatusCode.BadRequest, new JsonObject { ["message"] = Refuse }.ToJsonString());
        if (request.Content!.Headers.ContentType!.MediaType != "application/json-patch+json")
            return Answer(HttpStatusCode.UnsupportedMediaType, "{}");
        var fields = JsonNode.Parse(request.Content.ReadAsStringAsync(cancel).Result)!.AsArray()
            .ToDictionary(s => s!["path"]!.ToString()["/fields/".Length..], s => s!["value"]!.ToString());
        var number = Items.Keys.Max() + 1;
        Items[number] = Item(type, fields["System.Title"], "New", Me);
        AssignedToMe.Add(number);
        return Answer(HttpStatusCode.OK, Whole(number).ToJsonString());
    }

    public static JsonObject Item(string type, string title, string state, string? who, params (string Name, object Value)[] more)
    {
        var fields = new JsonObject { ["System.WorkItemType"] = type, ["System.Title"] = title, ["System.State"] = state, ["System.TeamProject"] = "Shop" };
        if (who is not null)
            fields["System.AssignedTo"] = Person(who);
        foreach (var (name, value) in more)
            fields[name] = value switch { int i => i, double d => d, _ => value.ToString() };
        return fields;
    }

    public static JsonObject Person(string id) => new() { ["id"] = id, ["displayName"] = id == Me ? "Robin" : "Sam" };

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancel)
    {
        Asked.Add(request);
        if (Offline)
            throw new HttpRequestException("offline");
        if (request.Headers.Authorization?.Parameter != Convert.ToBase64String(Encoding.ASCII.GetBytes(":good")))
            return Answer(HttpStatusCode.NonAuthoritativeInformation, "<html>Sign in</html>");
        var path = request.RequestUri!.AbsolutePath;
        if (Lacks.Any(request.RequestUri.AbsoluteUri.Contains))
            return Answer(HttpStatusCode.Unauthorized, "");
        if (request.Method == HttpMethod.Patch && path.EndsWith("/pipelines/approvals"))
        {
            if (request.Content!.Headers.ContentType!.MediaType != "application/json")
                return Answer(HttpStatusCode.UnsupportedMediaType, "{}");
            Decided.AddRange(JsonNode.Parse(request.Content.ReadAsStringAsync(cancel).Result)!.AsArray().Select(n => n!.DeepClone()));
            Approvals.Clear();
            return Answer(HttpStatusCode.OK, "{}");
        }
        if (request.RequestUri.Host == "vssps.dev.azure.com")
            return Answer(HttpStatusCode.OK, Values(request.RequestUri.Query.Contains("descriptors=")
                ? [.. Groups.Select(g => new JsonObject { ["id"] = g })]
                : [new JsonObject { ["memberOf"] = new JsonArray([.. Groups.Select(g => (JsonNode)("Microsoft.TeamFoundation.Identity;" + g))]) }]).ToJsonString());
        if (request.Method == HttpMethod.Post && path.StartsWith("/contoso/Shop/_apis/wit/workitems/$"))
            return Create(Uri.UnescapeDataString(path.Split('$')[^1]), request, cancel);
        if (path.StartsWith("/contoso/_apis/wit/workitems/"))
        {
            var number = int.Parse(path.Split('/')[^1]);
            return request.Method == HttpMethod.Patch ? Change(number, request, cancel) : Answer(HttpStatusCode.OK, Whole(number).ToJsonString());
        }
        JsonNode? answer = path switch
        {
            "/contoso/_apis/connectionData" => new JsonObject { ["authenticatedUser"] = new JsonObject { ["id"] = Me, ["providerDisplayName"] = "Robin", ["properties"] = new JsonObject { ["Account"] = new JsonObject { ["$value"] = "robin@contoso.com" } } } },
            "/contoso/_apis/wit/fields" => Values(new JsonObject { ["referenceName"] = "Custom.Effort", ["name"] = "Effort in hours", ["type"] = "double" }, new JsonObject { ["referenceName"] = "System.Title", ["name"] = "Title", ["type"] = "string" }),
            "/contoso/Shop/_apis/wit/queries" => Values(
                Folder("mine", "My Queries", false, Saved("22222222-2222-2222-2222-222222222222", "Bugs I reported", false, "2026-12-20T10:00:00Z")),
                Folder("shared", "Shared Queries", true,
                    new JsonObject { ["id"] = "deep", ["name"] = "Releases", ["isFolder"] = true, ["hasChildren"] = true, ["isPublic"] = true },
                    Saved(Query, "Ready for test", true, "2026-12-28T10:00:00Z"))),
            // Folders below the second level come only when asked for.
            "/contoso/Shop/_apis/wit/queries/deep" => Folder("deep", "Releases", true, Saved("33333333-3333-3333-3333-333333333333", "Release 4.3 open items", true, "2026-12-29T10:00:00Z")),
            "/contoso/Shop/_apis/wit/wiql/33333333-3333-3333-3333-333333333333" => Numbers([2]),
            "/contoso/Shop/_apis/wit/queries/" + Query => new JsonObject { ["name"] = "Ready for test" },
            "/contoso/Shop/_apis/wit/wiql/" + Query => Numbers(InQuery),
            "/contoso/_apis/wit/wiql" => Numbers(AssignedToMe),
            "/contoso/_apis/wit/workitemsbatch" => Values([.. JsonNode.Parse(request.Content!.ReadAsStringAsync(cancel).Result)!["ids"]!.AsArray()
                .Select(n => (int)n!).Select(n => Items.TryGetValue(n, out var f) ? new JsonObject { ["id"] = n, ["fields"] = f.DeepClone() } : null)]),
            "/contoso/_apis/projects" => Values(new JsonObject { ["name"] = "Shop" }),
            "/contoso/Shop/_apis/git/pullrequests" => Values([.. Requests.Select(r => r.DeepClone())]),
            "/contoso/Shop/_apis/build/builds" => Values([.. Builds.Select(r => r.DeepClone())]),
            "/contoso/Shop/_apis/pipelines/approvals" => Values([.. Approvals.Select(r => r.DeepClone())]),
            "/contoso/_apis/teams" => Values([.. Teams.Select(t => new JsonObject { ["id"] = t })]),
            _ when path.EndsWith("/iterations") => Values(new JsonObject { ["id"] = 1 }, new JsonObject { ["id"] = 2 }),
            _ when path.EndsWith("/iterations/2/changes") => new JsonObject { ["changeEntries"] = new JsonArray([.. Files.Select(f => new JsonObject { ["changeType"] = f.How, ["item"] = new JsonObject { ["path"] = f.Path } })]), ["nextSkip"] = 0 },
            _ when path.EndsWith("/workitems") && path.Contains("/pullRequests/") => Values([.. Linked.Select(n => new JsonObject { ["id"] = n.ToString() })]),
            _ when path.EndsWith("/threads") => Values([.. Threads.Select(r => r.DeepClone())]),
            "/contoso/Shop/_apis/wit/workItems/1/comments" => new JsonObject { ["comments"] = new JsonArray(new JsonObject { ["createdBy"] = Person("sam"), ["createdDate"] = "2026-12-29T10:00:00Z", ["text"] = "<p>Seen it too</p>" }) },
            _ => null,
        };
        if (NoReviews && path.EndsWith("pullrequests"))
            return Answer(HttpStatusCode.Forbidden, "{}");
        return answer is null ? Answer(HttpStatusCode.NotFound, "{}") : Answer(HttpStatusCode.OK, answer.ToJsonString());
    }

    private static JsonObject Folder(string id, string name, bool shared, params JsonNode[] inside) =>
        new() { ["id"] = id, ["name"] = name, ["isFolder"] = true, ["isPublic"] = shared, ["hasChildren"] = inside.Length > 0, ["children"] = new JsonArray(inside) };
    private static JsonObject Saved(string id, string name, bool shared, string changed) => new() { ["id"] = id, ["name"] = name, ["isPublic"] = shared, ["lastModifiedDate"] = changed };
    private static JsonObject Values(params JsonNode?[] values) => new() { ["value"] = new JsonArray(values) };
    private static JsonObject Numbers(List<int> numbers) => new() { ["workItems"] = new JsonArray([.. numbers.Select(n => new JsonObject { ["id"] = n })]) };
    private static Task<HttpResponseMessage> Answer(HttpStatusCode code, string body) => Task.FromResult(new HttpResponseMessage(code) { Content = new StringContent(body) });
}

internal sealed class MemoryTokens : ITokenStore
{
    public Dictionary<string, string> Kept { get; } = [];
    public bool Keeps => true;
    public string? Read(string organization) => Kept.GetValueOrDefault(organization);
    public void Write(string organization, string token) => Kept[organization] = token;
    public void Delete(string organization) => Kept.Remove(organization);
    /// <summary>What another app keeps.</summary>
    public Dictionary<SavedToken, string> Elsewhere { get; } = [];
    public IReadOnlyList<SavedToken> Others() => [.. Elsewhere.Keys];
    public string? Borrow(SavedToken other) => Elsewhere.GetValueOrDefault(other);
}
