using System.Text.Json.Nodes;
using Pensum.Core;

namespace Pensum.Tests;

public sealed class NeedsTests
{
    private readonly FakeAzure _azure = new();
    private readonly Planner _planner;
    private readonly Connection _connection;
    private readonly DateTimeOffset _now;

    public NeedsTests()
    {
        var at = new DateTime(2026, 12, 30, 9, 0, 0);
        var clock = new FixedClock(at);
        _now = clock.GetUtcNow();
        _planner = new(Samples.Plan(DateOnly.FromDateTime(at), Language.English), clock);
        _connection = new(_planner, new MemoryTokens(), new(_azure), clock);
    }

    private async Task Connected() => Assert.Null(await _connection.Connect("contoso", "good", null));

    private IEnumerable<SignalKind> Kinds => _connection.Needs.Select(n => n.Kind);

    [Fact]
    public async Task A_failed_build_waits_until_a_newer_run_succeeds()
    {
        _azure.Builds.Add(FakeAzure.Build(1, "failed", _now.AddHours(-2)));
        await Connected();
        Assert.Equal(SignalKind.Build, Assert.Single(_connection.Needs).Kind);

        _azure.Builds.Add(FakeAzure.Build(2, "succeeded", _now.AddHours(-1)));
        await _connection.Refresh();
        Assert.Empty(_connection.Needs);
    }

    [Fact]
    public async Task You_can_approve_what_your_group_is_asked_for()
    {
        _azure.Groups.Add("release-approvers");
        _azure.Approvals.Add(FakeAzure.Approval("a1", "release-approvers", "Release approvers"));
        _azure.Approvals.Add(FakeAzure.Approval("a2", "somebody-else", "Others"));
        await Connected();
        var need = Assert.Single(_connection.Needs);
        Assert.Contains("for Release approvers", need.About);

        Assert.Null(await _connection.Decide(need, true, " Looks good "));
        var sent = Assert.Single(_azure.Decided);
        Assert.Equal(("a1", "approved", "Looks good"), ($"{sent["approvalId"]}", $"{sent["status"]}", $"{sent["comment"]}"));
        Assert.Empty(_connection.Needs);
    }

    [Fact]
    public async Task A_review_for_your_team_is_yours_until_somebody_of_it_voted()
    {
        _azure.Teams.Add("testers");
        _azure.Requests.Add(FakeAzure.Request(41, "For the team", "sam", ("testers", 0, true)));
        _azure.Requests.Add(FakeAzure.Request(42, "Already looked at", "sam", ("testers", 10, true)));
        await Connected();
        Assert.Equal([40, 41], _planner.Plan.Items.Where(i => i.Kind == Kind.Review).Select(i => i.Number!.Value).Order());
    }

    [Fact]
    public async Task What_reviewers_say_about_your_pull_request_needs_you()
    {
        _azure.Requests.Add(FakeAzure.Request(50, "Mine to fix", FakeAzure.Me, ("sam", -5, false)));
        _azure.Requests.Add(FakeAzure.Request(51, "Mine to finish", FakeAzure.Me, ("sam", 10, false)));
        _azure.Threads.Add(new JsonObject { ["status"] = "active", ["comments"] = new JsonArray(new JsonObject { ["commentType"] = "text" }) });
        _azure.Threads.Add(new JsonObject { ["status"] = "active", ["comments"] = new JsonArray(new JsonObject { ["commentType"] = "system" }) });
        await Connected();
        Assert.Equal([SignalKind.Refused, SignalKind.Comments, SignalKind.Approved, SignalKind.Comments], Kinds);
        Assert.StartsWith("An open comment", _connection.Needs[1].Title);
    }

    [Fact]
    public async Task A_missing_right_is_named_and_the_rest_still_works()
    {
        _azure.Lacks.Add("_apis/build/");
        _azure.Lacks.Add("/approvals");
        _azure.Lacks.Add("vssps.dev.azure.com");
        await Connected();
        Assert.Null(_connection.Problem);
        Assert.False(_connection.Rights[Right.Build]);
        Assert.False(_connection.Rights[Right.Identity]);
        Assert.True(_connection.Rights[Right.Code]);
        Assert.Contains(_planner.Plan.Items, i => i.Number == 3);

        _azure.Lacks.Clear();
        await _connection.CheckRights();
        Assert.All(_connection.Rights.Values, Assert.True);
    }

    [Fact]
    public async Task A_missing_right_for_work_items_is_not_called_a_wrong_token()
    {
        _azure.Lacks.Add("_apis/wit/");
        Assert.Equal(AzureProblem.NotAllowed, await _connection.Connect("contoso", "good", null));
        Assert.False(_connection.Rights[Right.WorkItems]);
    }

    [Fact]
    public async Task A_review_takes_as_long_as_it_is_big()
    {
        _azure.Files.Clear();
        _azure.Files.AddRange(Enumerable.Range(1, 12).Select(n => ($"/web/{(n > 6 ? "cart" : "pay")}/file{n}.ts", "edit")));
        _azure.Files.AddRange([("/package-lock.json", "edit"), ("/web/old.ts", "rename")]);
        _azure.Linked.Add(2);
        _azure.Threads.Add(new JsonObject { ["status"] = "active", ["comments"] = new JsonArray(new JsonObject { ["commentType"] = "text" }) });
        await Connected();
        var review = _planner.Plan.Items.Single(i => i.Kind == Kind.Review);
        var size = review.Size!;
        Assert.Equal((12, 2, 2, 1), (size.Files, size.Folders, size.Skipped, size.Comments));
        Assert.Equal("2 Pay later", Assert.Single(size.Linked));
        Assert.Equal((1d, true), (review.Hours, review.Guessed));

        // Your own number wins.
        _planner.SetHours(review, 3);
        await _connection.Refresh();
        Assert.Equal(3, review.Hours);
    }

    [Fact]
    public async Task What_needs_you_can_go_into_your_day_and_back()
    {
        _azure.Builds.Add(FakeAzure.Build(1, "failed", _now.AddHours(-2)));
        await Connected();
        var need = Assert.Single(_connection.Needs);
        _planner.Take(need);
        await _connection.Refresh();
        Assert.Equal(Place.Today, _planner.Taken(need.Key)!.Place);
        _planner.PutBack(need.Key);
        Assert.Null(_planner.Taken(need.Key));
    }
}
