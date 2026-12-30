using Pensum.Core;

namespace Pensum.Tests;

public sealed class AzureTests
{
    private readonly FakeAzure _azure = new();
    private readonly MemoryTokens _tokens = new();
    private readonly Planner _planner;
    private readonly Connection _connection;

    public AzureTests()
    {
        var at = new DateTime(2026, 12, 30, 9, 0, 0);
        var clock = new FixedClock(at);
        _planner = new(Samples.Plan(DateOnly.FromDateTime(at), Language.English), clock);
        _connection = new(_planner, _tokens, new(_azure), clock);
    }

    private Item Number(int n) => _planner.Plan.Items.Single(i => i.Number == n && i.Kind != Kind.Thought);

    private async Task Connected()
    {
        Assert.Null(await _connection.Connect("contoso", "good", null));
        Assert.Null(await _connection.AddQuery(FakeAzure.Address));
    }

    [Fact]
    public async Task Notes_stay_when_you_connect_with_a_new_token()
    {
        await Connected();
        Number(1).Notes = "Happens with two carts";
        _connection.Disconnect();
        Assert.DoesNotContain(_planner.Plan.Items, i => i.Number == 1);
        await Connected();
        Assert.Equal("Happens with two carts", Number(1).Notes);
        // Your notes never go to Azure.
        Assert.Empty(_azure.Changes);
    }

    [Fact]
    public async Task What_arrives_later_is_marked_as_new()
    {
        await Connected();
        Assert.DoesNotContain(_planner.Plan.Items, i => i.New);
        _azure.Items[9] = FakeAzure.Item("Bug", "Arrived later", "New", null);
        _azure.InQuery.Add(9);
        await _connection.Refresh();
        Assert.Equal(9, Assert.Single(_planner.Plan.Items, i => i.New).Number);
    }

    [Fact]
    public async Task A_thought_becomes_a_work_item_only_when_changes_are_allowed()
    {
        await Connected();
        var thought = _planner.Think("Tidy up the test data", Place.Week)!;
        Assert.False(await _connection.MakeWorkItem(thought, "Shop", "Task"));
        Assert.DoesNotContain(_azure.Asked, r => r.RequestUri!.AbsolutePath.Contains('$'));

        _planner.Plan.Azure!.Writes = true;
        _azure.Refuse = "No such type";
        Assert.False(await _connection.MakeWorkItem(thought, "Shop", "Tsak"));
        Assert.Equal(Kind.Thought, thought.Kind);
        Assert.Contains("No such type", _connection.Refused);

        _azure.Refuse = null;
        Assert.True(await _connection.MakeWorkItem(thought, "Shop", "Task"));
        await _connection.Refresh();
        Assert.Equal((Kind.Task, Place.Week, true), (thought.Kind, thought.Place, thought.Mine));
        Assert.Same(thought, Assert.Single(_planner.Plan.Items, i => i.Title == "Tidy up the test data"));
        Assert.Null(_connection.Refused);
    }

    [Theory]
    [InlineData("contoso", "contoso")]
    [InlineData("https://dev.azure.com/contoso/Shop", "contoso")]
    [InlineData("dev.azure.com/contoso", "contoso")]
    [InlineData("https://contoso.visualstudio.com/Shop", "contoso")]
    [InlineData("https://example.com/contoso", null)]
    [InlineData("con toso", null)]
    public void The_organization_is_read_from_what_you_paste(string pasted, string? name) => Assert.Equal(name, AzureLinks.Organization(pasted));

    [Fact]
    public void Only_addresses_of_your_organization_are_queries()
    {
        Assert.Equal(("Shop", FakeAzure.Query), AzureLinks.Query(FakeAzure.Address, "contoso"));
        Assert.Equal(("My Shop", FakeAzure.Query), AzureLinks.Query($"https://contoso.visualstudio.com/My%20Shop/_queries/query-edit/{FakeAzure.Query}", "contoso"));
        Assert.Null(AzureLinks.Query(FakeAzure.Address, "other"));
        Assert.Null(AzureLinks.Query("https://dev.azure.com/contoso/Shop/_queries", "contoso"));
    }

    [Fact]
    public async Task A_wrong_token_changes_nothing()
    {
        var before = _planner.Plan.Items.Count;
        Assert.Equal(AzureProblem.Token, await _connection.Connect("contoso", "bad", null));
        Assert.Null(_planner.Plan.Azure);
        Assert.Equal(before, _planner.Plan.Items.Count);
        Assert.Empty(_tokens.Kept);
    }

    [Fact]
    public async Task Your_items_take_the_place_of_the_samples_and_your_thoughts_stay()
    {
        _planner.Think("Water the plant")!.Place = Place.Today;
        await Connected();
        Assert.DoesNotContain(_planner.Plan.Items, i => i.Sample);
        Assert.Contains(_planner.Plan.Items, i => i.Title == "Water the plant");
        Assert.Equal([1, 2], _planner.Backlog(FakeAzure.Query).Select(i => i.Number!.Value).Order());
        Assert.Equal("Ready for test", _planner.Plan.Azure!.Queries.Single().Name);
        Assert.Equal((Kind.Bug, 1, "Add two.\nOne is & gone."), (Number(1).Kind, Number(1).Priority, Number(1).Description));
        Assert.True(Number(3).Mine);
        Assert.Equal(1.5, Number(3).BoardHours);
        Assert.Equal("Faster checkout", _planner.Backlog(Lists.Reviews).Single().Title);
        // Your groups are asked for at the second address, everything else at the first.
        Assert.All(_azure.Asked, r => Assert.Equal(r.RequestUri!.AbsolutePath.EndsWith("/identities") ? "vssps.dev.azure.com" : "dev.azure.com", r.RequestUri.Host));
        // Nothing is changed in Azure while you haven't allowed it: apart from asking for items and searching, everything is a plain look.
        Assert.All(_azure.Asked.Where(r => r.Method != HttpMethod.Get), r => Assert.Matches("/_apis/wit/(workitemsbatch|wiql)$", r.RequestUri!.AbsolutePath));
    }

    [Fact]
    public async Task Reading_again_keeps_your_plan_and_your_hours()
    {
        await Connected();
        _planner.Move(Number(1), Place.Today);
        _planner.SetHours(Number(1), 4);
        Number(1).StoppedAt = "Half way";
        _azure.Items[1]["System.Title"] = "Cart forgets everything";
        await _connection.Refresh();
        Assert.Equal(("Cart forgets everything", Place.Today, 4.0, "Half way"), (Number(1).Title, Number(1).Place, Number(1).Hours, Number(1).StoppedAt));
    }

    [Fact]
    public async Task What_a_colleague_takes_or_closes_shows_in_your_plan()
    {
        await Connected();
        _planner.Move(Number(1), Place.Today);
        _planner.Move(Number(2), Place.Week);
        _azure.Items[1]["System.AssignedTo"] = FakeAzure.Person("sam");
        _azure.Items[2]["System.State"] = "Closed";
        _azure.InQuery.Clear();
        await _connection.Refresh();
        Assert.Equal(("Sam", true), (Number(1).Colleague, Number(1).Gone));
        Assert.True(Number(2).Done);
        Assert.Contains("Sam has", Calmilla.Today(_planner).Line);
    }

    [Fact]
    public async Task What_leaves_every_list_leaves_your_backlog()
    {
        await Connected();
        _azure.InQuery.Remove(2);
        await _connection.Refresh();
        Assert.DoesNotContain(_planner.Plan.Items, i => i.Number == 2);
    }

    [Fact]
    public async Task Without_a_connection_everything_stays_as_it_was()
    {
        await Connected();
        var before = _planner.Plan.Items.Count;
        _azure.Offline = true;
        await _connection.Refresh();
        Assert.Equal(AzureProblem.Offline, _connection.Problem);
        Assert.Equal(before, _planner.Plan.Items.Count);
    }

    [Fact]
    public async Task A_list_that_fails_keeps_its_items()
    {
        await Connected();
        _azure.NoReviews = true;
        await _connection.Refresh();
        Assert.Null(_connection.Problem);
        Assert.Contains(Lists.Reviews, _connection.Failed.Keys);
        Assert.Single(_planner.Backlog(Lists.Reviews));
    }

    [Fact]
    public async Task The_hours_come_from_the_field_you_choose_for_a_project()
    {
        await Connected();
        Assert.True(Number(2).Guessed);
        _connection.ChooseHoursField("Shop", "Custom.Effort");
        Assert.Equal((false, 5.0), (Number(2).Guessed, Number(2).Hours));
    }

    [Fact]
    public async Task Comments_are_read_when_asked_and_disconnecting_forgets_the_token()
    {
        await Connected();
        var comment = Assert.Single((await _connection.Comments(Number(1)))!);
        Assert.Equal(("Sam", "Seen it too"), (comment.Author, comment.Text));
        _connection.Disconnect();
        Assert.Empty(_tokens.Kept);
        Assert.Null(_planner.Plan.Azure);
        Assert.DoesNotContain(_planner.Plan.Items, i => i.Kind != Kind.Thought);
    }

    private async Task Allowed()
    {
        await Connected();
        _planner.Plan.Azure!.Writes = true;
    }

    private string Sent(int change, string field) => _azure.Changes[change].Patch.Single(s => s!["path"]!.ToString() == "/fields/" + field)!["value"]!.ToString();

    [Fact]
    public async Task Nothing_is_changed_until_you_allow_it()
    {
        await Connected();
        _planner.Move(Number(1), Place.Today);
        await _connection.Settled;
        Assert.Empty(_azure.Changes);
    }

    [Fact]
    public async Task A_free_item_is_yours_while_it_is_in_your_day()
    {
        await Allowed();
        _planner.Move(Number(1), Place.Today);
        await _connection.Settled;
        Assert.Equal(("robin@contoso.com", true, true), (Sent(0, "System.AssignedTo"), Number(1).Mine, Number(1).Claimed));
        Assert.Equal("test", _azure.Changes[0].Patch[0]!["op"]!.ToString());
        _planner.Move(Number(1), Place.Week);
        await _connection.Settled;
        Assert.Equal(("", false, false), (Sent(1, "System.AssignedTo"), Number(1).Mine, Number(1).Claimed));
        Assert.Equal(2, _azure.Changes.Count);
    }

    [Fact]
    public async Task What_was_yours_before_stays_yours()
    {
        await Allowed();
        _planner.Move(Number(3), Place.Today);
        _planner.Move(Number(3), Place.Backlog);
        await _connection.Settled;
        Assert.Empty(_azure.Changes);
    }

    [Fact]
    public async Task An_item_somebody_took_meanwhile_is_left_to_them()
    {
        await Allowed();
        _azure.Items[1]["System.AssignedTo"] = FakeAzure.Person("sam");
        _planner.Move(Number(1), Place.Today);
        await _connection.Settled;
        Assert.Empty(_azure.Changes);
        Assert.Equal("Sam", Number(1).Colleague);
    }

    [Fact]
    public async Task You_can_take_a_colleagues_item_over()
    {
        _azure.Items[1]["System.AssignedTo"] = FakeAzure.Person("sam");
        await Allowed();
        Assert.True(await _connection.TakeOver(Number(1)));
        Assert.Equal((true, Place.Today), (Number(1).Mine, Number(1).Place));
    }

    [Fact]
    public async Task A_button_does_what_you_set_and_finishes_your_part()
    {
        _azure.Items[1]["System.Tags"] = "UI";
        _azure.Items[1]["Microsoft.VSTS.Common.ResolvedBy"] = new System.Text.Json.Nodes.JsonObject { ["uniqueName"] = "sam@contoso.com" };
        await Allowed();
        var button = new ActionButton { Name = "Back", State = "Active", Tag = "Again", Asks = true, GiveTo = GiveTo.Resolver };
        Assert.True(await _connection.Press(Number(1), button, "Still <broken>"));
        Assert.Equal("Still &lt;broken&gt;", Sent(0, "System.History"));
        Assert.Equal("UI; Again", Sent(0, "System.Tags"));
        Assert.Equal("sam@contoso.com", Sent(0, "System.AssignedTo"));
        Assert.True(Number(1).Done);
    }

    [Fact]
    public async Task An_item_a_button_frees_is_not_taken_again()
    {
        await Allowed();
        _planner.Move(Number(1), Place.Today);
        await _connection.Settled;
        Assert.True(await _connection.Press(Number(1), new() { Name = "Ready", State = "Resolved", GiveTo = GiveTo.Nobody }));
        await _connection.Settled;
        Assert.Equal((false, true, 2), (Number(1).Mine, Number(1).Done, _azure.Changes.Count));
    }

    [Fact]
    public async Task What_Azure_refuses_is_said_in_its_words_and_changes_nothing()
    {
        await Allowed();
        _azure.Refuse = "The field 'State' has no value 'Tested'.";
        Assert.False(await _connection.Press(Number(1), new() { Name = "OK", State = "Tested" }));
        Assert.Contains("no value 'Tested'", _connection.Refused);
        Assert.False(Number(1).Done);
    }
}
