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
        Assert.All(_azure.Asked, r => Assert.Equal("dev.azure.com", r.RequestUri!.Host));
        // Nothing is changed in Azure: apart from asking for items and searching, everything is a plain look.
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
}
