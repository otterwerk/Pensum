using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json.Nodes;
using Pensum.Core;
using Pensum.Core.Dockhand;

namespace Pensum.Tests;

public sealed class DeckTests
{
    private static readonly DateTime Start = new(2026, 12, 30, 9, 0, 0);
    private static Planner Sample() => new(Samples.Plan(DateOnly.FromDateTime(Start), Language.English), new FixedClock(Start));

    private sealed class Window : IDeckHost
    {
        public List<string> Asked { get; } = [];
        public bool InFocus { get; set; }
        public void ToggleFocus() { InFocus = !InFocus; Asked.Add("focus"); }
        public void Open() => Asked.Add("open");
        public void CameUp() => Asked.Add("came up");
        public void Thought() => Asked.Add("thought");
    }

    [Fact]
    public void Keys_show_the_day_and_change_it()
    {
        var (p, window) = (Sample(), new Window());
        var first = p.Now!;
        Assert.Equal(first.Title, (string?)DeckKeys.State(p, window, DeckKeys.Now)["title"]);
        Assert.Equal("2.5 h", (string?)DeckKeys.State(p, window, DeckKeys.Room)["value"]);

        foreach (var key in new[] { DeckKeys.Now, DeckKeys.Focus, DeckKeys.CameUp, DeckKeys.Thought })
            DeckKeys.Press(p, window, key);
        Assert.Equal(["open", "focus", "came up", "thought"], window.Asked);
        Assert.True((bool?)DeckKeys.State(p, window, DeckKeys.Focus)["busy"]);

        DeckKeys.Press(p, window, DeckKeys.NotNow);
        Assert.NotEqual(first, p.Now);
        var second = p.Now!;
        DeckKeys.Press(p, window, DeckKeys.Done);
        Assert.True(second.Done);

        DeckKeys.Turn(p, DeckKeys.DayHours, 2);
        Assert.Equal(7, p.HoursOn(p.Today));

        DeckKeys.Pick(p, DeckKeys.Today, first.Id.ToString());
        Assert.Equal(first, p.Now);
        DeckKeys.Pick(p, DeckKeys.Today, second.Id.ToString()); // done, so no longer in the menu
        Assert.Equal(first, p.Now);
    }

    [Fact]
    public void Ids_of_the_keys_are_what_profiles_already_hold()
    {
        var ids = DeckKeys.Actions()["actions"]!.AsArray().Select(a => (string?)a!["id"]);
        Assert.Equal(["now", "focus", "done", "came-up", "not-now", "room", "thought", "hours"], ids);
    }

    /// <summary>Enough of Dockhand's interface to talk to: it allows the app, and sends what the test says.</summary>
    internal sealed class FakeDockhand : IDisposable
    {
        private readonly HttpListener _listener = new();
        private readonly CancellationTokenSource _stop = new();
        private Stream? _events;
        public int Port { get; }
        public bool Refuse { get; set; }
        /// <summary>A Dockhand from before the otters visited.</summary>
        public bool Older { get; set; }
        public List<(string Method, string Path, string Body)> Calls { get; } = [];

        public FakeDockhand()
        {
            var free = new TcpListener(IPAddress.Loopback, 0);
            free.Start();
            Port = ((IPEndPoint)free.LocalEndpoint).Port;
            free.Stop();
            _listener.Prefixes.Add($"http://127.0.0.1:{Port}/");
            _listener.Start();
            _ = Serve();
        }

        public async Task Event(string json)
        {
            var line = Encoding.UTF8.GetBytes($"data: {json}\n\n");
            await _events!.WriteAsync(line);
            await _events.FlushAsync();
        }

        private async Task Serve()
        {
            try
            {
                while (!_stop.IsCancellationRequested)
                {
                    var context = await _listener.GetContextAsync();
                    var (request, response) = (context.Request, context.Response);
                    var body = await new StreamReader(request.InputStream).ReadToEndAsync();
                    var path = request.Url!.AbsolutePath;
                    lock (Calls)
                        Calls.Add((request.HttpMethod, path, body));
                    if (path.EndsWith("/events"))
                    {
                        response.SendChunked = true;
                        response.ContentType = "text/event-stream";
                        _events = response.OutputStream;
                        await Event("""{"event":"hello"}""");
                        continue;
                    }
                    response.StatusCode = Refuse && request.HttpMethod == "POST" ? 403 : Older && path.EndsWith("/focus") ? 404 : 200;
                    var answer = request.HttpMethod == "POST" ? """{"ok":true,"token":"secret"}""" : """{"ok":true}""";
                    response.Close(Encoding.UTF8.GetBytes(answer), false);
                }
            }
            catch (Exception e) when (e is HttpListenerException or ObjectDisposedException or IOException)
            {
            }
        }

        public List<string> Bodies(string pathEnd)
        {
            lock (Calls)
                return Calls.Where(c => c.Path.EndsWith(pathEnd)).Select(c => c.Body).ToList();
        }

        public void Dispose()
        {
            _stop.Cancel();
            _listener.Close();
        }
    }

    private static async Task Until(Func<bool> done)
    {
        for (var i = 0; i < 500 && !done(); i++)
            await Task.Delay(10, TestContext.Current.CancellationToken);
        Assert.True(done());
    }

    [Fact]
    public async Task Switched_on_it_registers_follows_its_keys_and_leaves_when_switched_off()
    {
        using var dockhand = new FakeDockhand();
        var (p, window) = (Sample(), new Window());
        var turn = new Lock();
        using var link = new DeckLink(p, window, work => { lock (turn) work(); }, "pensum", dockhand.Port, TimeSpan.FromMilliseconds(20));
        link.Start(); // off until you switch it on
        Assert.Equal(DeckState.Off, link.State);

        link.SetEnabled(true);
        await Until(() => link.State == DeckState.Connected);
        Assert.Equal("secret", p.Plan.DeckToken);
        Assert.Contains("\"came-up\"", dockhand.Bodies("/actions")[0]);

        await dockhand.Event("""{"event":"appear","action":"now","instance":"main:key0"}""");
        await Until(() => dockhand.Bodies("/state").Count == 1);
        Assert.Contains(p.Now!.Title, (string?)JsonNode.Parse(dockhand.Bodies("/state")[0])!["title"]);

        await dockhand.Event("""{"event":"press","action":"done","instance":"main:key1"}""");
        await Until(() => p.Day.Any(i => i.Done));

        link.SetEnabled(false);
        await Until(() => dockhand.Calls.Any(c => c is ("DELETE", "/v1/apps/pensum", _)));
        Assert.Null(p.Plan.DeckToken);
        Assert.Equal(DeckState.Off, link.State);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Focus_mode_is_told_to_Dockhand_and_an_older_one_keeps_its_keys(bool older)
    {
        using var dockhand = new FakeDockhand { Older = older };
        var (p, window) = (Sample(), new Window());
        var turn = new Lock();
        using var link = new DeckLink(p, window, work => { lock (turn) work(); }, "pensum", dockhand.Port, TimeSpan.FromMilliseconds(20));
        link.SetEnabled(true);
        await Until(() => link.State == DeckState.Connected && dockhand.Bodies("/focus").Count == 1);
        await dockhand.Event("""{"event":"appear","action":"focus","instance":"main:key0"}""");
        await Until(() => dockhand.Bodies("/state").Count == 1);
        Assert.False(link.Visiting);

        lock (turn)
        {
            window.InFocus = true;
            link.Refresh();
        }
        await Until(() => dockhand.Bodies("/focus").Count == 2 && dockhand.Bodies("/state").Count == 2);
        var sent = JsonNode.Parse(dockhand.Bodies("/focus")[1])!;
        Assert.Equal((true, true, true), ((bool)sent["on"]!, (bool)sent["visits"]!, (bool)sent["quiet"]!));
        if (!older)
            await Until(() => link.Visiting);
        Assert.Equal(!older, link.Visiting);
        Assert.Equal(DeckState.Connected, link.State);
    }

    [Fact]
    public async Task A_no_in_Dockhand_switches_it_off()
    {
        using var dockhand = new FakeDockhand { Refuse = true };
        var p = Sample();
        using var link = new DeckLink(p, new Window(), work => work(), null, dockhand.Port);
        link.SetEnabled(true);
        await Until(() => link.State == DeckState.Refused);
        Assert.False(p.Plan.Deck);
    }
}
