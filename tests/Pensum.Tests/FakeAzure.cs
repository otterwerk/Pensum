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
        JsonNode? answer = path switch
        {
            "/contoso/_apis/connectionData" => new JsonObject { ["authenticatedUser"] = new JsonObject { ["id"] = Me, ["providerDisplayName"] = "Robin" } },
            "/contoso/_apis/wit/fields" => Values(new JsonObject { ["referenceName"] = "Custom.Effort", ["name"] = "Effort in hours", ["type"] = "double" }, new JsonObject { ["referenceName"] = "System.Title", ["name"] = "Title", ["type"] = "string" }),
            "/contoso/Shop/_apis/wit/queries/" + Query => new JsonObject { ["name"] = "Ready for test" },
            "/contoso/Shop/_apis/wit/wiql/" + Query => Numbers(InQuery),
            "/contoso/_apis/wit/wiql" => Numbers(AssignedToMe),
            "/contoso/_apis/wit/workitemsbatch" => Values([.. JsonNode.Parse(request.Content!.ReadAsStringAsync(cancel).Result)!["ids"]!.AsArray()
                .Select(n => (int)n!).Select(n => Items.TryGetValue(n, out var f) ? new JsonObject { ["id"] = n, ["fields"] = f.DeepClone() } : null)]),
            "/contoso/_apis/projects" => Values(new JsonObject { ["name"] = "Shop" }),
            "/contoso/Shop/_apis/git/pullrequests" => Values(new JsonObject
            {
                ["pullRequestId"] = 40, ["title"] = "Faster checkout", ["repository"] = new JsonObject { ["name"] = "web" },
                ["reviewers"] = new JsonArray(new JsonObject { ["id"] = Me, ["vote"] = 0 }),
            }),
            "/contoso/Shop/_apis/wit/workItems/1/comments" => new JsonObject { ["comments"] = new JsonArray(new JsonObject { ["createdBy"] = Person("sam"), ["createdDate"] = "2026-12-29T10:00:00Z", ["text"] = "<p>Seen it too</p>" }) },
            _ => null,
        };
        if (NoReviews && path.EndsWith("pullrequests"))
            return Answer(HttpStatusCode.Forbidden, "{}");
        return answer is null ? Answer(HttpStatusCode.NotFound, "{}") : Answer(HttpStatusCode.OK, answer.ToJsonString());
    }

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
}
