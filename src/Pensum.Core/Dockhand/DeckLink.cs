using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading.Channels;

namespace Pensum.Core.Dockhand;

public enum DeckState { Off, Searching, Asking, Connected, Refused }

/// <summary>
/// Puts keys on a deck through Dockhand's interface for other apps, on this computer only. Dockhand asks once whether
/// Pensum may do that. Everything here runs where the planner lives, only the requests don't.
/// </summary>
/// <param name="launch">Starts Pensum when a key is pressed while it isn't running.</param>
public sealed class DeckLink : IDisposable
{
    public const int DefaultPort = 8766;
    private const string App = "pensum";
    private sealed class RefusedException : Exception;

    private readonly Planner _planner;
    private readonly IDeckHost _host;
    private readonly Action<Action> _onAppThread;
    private readonly string? _launch;
    private readonly HttpClient _http;
    private readonly TimeSpan _retry;
    private readonly Dictionary<string, string> _keys = [];
    private readonly Dictionary<string, string> _sent = [];
    private Channel<(string Path, string Body)>? _outbox;
    private CancellationTokenSource? _stop;
    private bool _knowsFocus;

    public DeckLink(Planner planner, IDeckHost host, Action<Action> onAppThread, string? launch = null, int port = DefaultPort, TimeSpan? retry = null)
    {
        (_planner, _host, _onAppThread, _launch, _retry) = (planner, host, onAppThread, launch, retry ?? TimeSpan.FromSeconds(5));
        _http = new(new SocketsHttpHandler { UseProxy = false }) { BaseAddress = new($"http://127.0.0.1:{port}/v1/"), Timeout = Timeout.InfiniteTimeSpan };
    }

    public bool Enabled => _planner.Plan.Deck;
    public DeckState State { get; private set; }
    public event Action? StateChanged;
    /// <summary>Whether Dockmar is with us: in focus mode, with a Dockhand that knows about it.</summary>
    public bool Visiting => _knowsFocus && _host.InFocus && _planner.Plan.DeckVisits;

    /// <summary>Switching off also removes Pensum from Dockhand, so its keys can't start the app any more.</summary>
    public void SetEnabled(bool on)
    {
        var token = Token;
        _planner.Plan.Deck = on;
        Stop();
        if (on)
            Start();
        else
        {
            if (token is { Length: > 0 })
                _ = Forget(token);
            _planner.Plan.DeckToken = null;
            Show(DeckState.Off);
        }
        _planner.Save();
    }

    public void Start()
    {
        if (!Enabled || _stop is not null)
            return;
        _stop = new();
        Show(DeckState.Searching);
        _ = Run(_stop.Token);
    }

    private void Stop()
    {
        _stop?.Cancel();
        _stop = null;
        Disconnected();
    }

    /// <summary>Sends what changed.</summary>
    public void Refresh()
    {
        if (_outbox is null)
            return;
        Send("actions", DeckKeys.Actions()); // only sent again when the language changed
        Send("lists/" + DeckKeys.Today, DeckKeys.TodayList(_planner));
        Send("focus", new() { ["on"] = _host.InFocus, ["visits"] = _planner.Plan.DeckVisits, ["quiet"] = _planner.Plan.DeckQuiet });
        foreach (var (key, action) in _keys)
            Send($"instances/{Uri.EscapeDataString(key)}/state", DeckKeys.State(_planner, _host, action));
    }

    private void Send(string path, JsonObject content)
    {
        var body = content.ToJsonString();
        if (_sent.TryGetValue(path, out var last) && last == body)
            return;
        _sent[path] = body;
        _outbox?.Writer.TryWrite((path, body));
    }

    private string? Token => _planner.Plan.DeckToken;

    private void Show(DeckState state)
    {
        if (State == state)
            return;
        State = state;
        StateChanged?.Invoke();
    }

    private void Disconnected()
    {
        _outbox = null;
        _keys.Clear();
        _sent.Clear();
        _knowsFocus = false;
    }

    private async Task Run(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            try
            {
                await Connect(ct).ConfigureAwait(false);
            }
            catch (RefusedException)
            {
                // Asking again by itself would only be a nuisance.
                await Do(ct, () =>
                {
                    (_planner.Plan.Deck, _planner.Plan.DeckToken) = (false, null);
                    Stop();
                    Show(DeckState.Refused);
                    _planner.Save();
                }).ConfigureAwait(false);
                return;
            }
            catch (Exception e) when (e is HttpRequestException or IOException or JsonException or OperationCanceledException)
            {
                // Dockhand isn't running, or just went away.
            }
            try
            {
                await Do(ct, () =>
                {
                    Disconnected();
                    Show(DeckState.Searching);
                }).ConfigureAwait(false);
                await Task.Delay(_retry, ct).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                return;
            }
        }
    }

    private async Task Connect(CancellationToken ct)
    {
        await Call(HttpMethod.Get, "", null, null, ct).ConfigureAwait(false);
        string? token = null;
        await Do(ct, () => token = Token is { Length: > 0 } t ? t : null).ConfigureAwait(false);
        if (token is not null)
            await Call(HttpMethod.Get, "apps/" + App, null, token, ct).ConfigureAwait(false); // refused when it was removed in Dockhand
        else
            await Do(ct, () => Show(DeckState.Asking)).ConfigureAwait(false);

        var hello = new JsonObject { ["app"] = App, ["name"] = "Pensum", ["icon"] = "calendar-check", ["launch"] = _launch };
        var answer = JsonNode.Parse(await Call(HttpMethod.Post, "apps", hello.ToJsonString(), token, ct).ConfigureAwait(false)) as JsonObject;
        if (DeckKeys.Text(answer, "token") is { } fresh)
        {
            token = fresh;
            await Do(ct, () =>
            {
                _planner.Plan.DeckToken = fresh;
                _planner.Save();
            }).ConfigureAwait(false);
        }

        var actions = DeckKeys.Actions().ToJsonString();
        await Call(HttpMethod.Put, $"apps/{App}/actions", actions, token, ct).ConfigureAwait(false);
        using var request = Request(HttpMethod.Get, $"apps/{App}/events", null, token);
        using var response = await _http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        using var reader = new StreamReader(await response.Content.ReadAsStreamAsync(ct).ConfigureAwait(false), Encoding.UTF8);

        using var connected = CancellationTokenSource.CreateLinkedTokenSource(ct);
        var outbox = Channel.CreateUnbounded<(string, string)>();
        await Do(ct, () =>
        {
            _outbox = outbox;
            _sent["actions"] = actions;
            Refresh();
            Show(DeckState.Connected);
        }).ConfigureAwait(false);
        var sending = Deliver(outbox.Reader, token, connected.Token);
        try
        {
            while (await reader.ReadLineAsync(ct).ConfigureAwait(false) is { } line)
                if (line.StartsWith("data: ", StringComparison.Ordinal) && JsonNode.Parse(line[6..]) is JsonObject e)
                    await Do(ct, () => Handle(e)).ConfigureAwait(false);
        }
        finally
        {
            await connected.CancelAsync().ConfigureAwait(false);
            await sending.ConfigureAwait(false);
        }
    }

    private void Handle(JsonObject e)
    {
        var (key, action) = (DeckKeys.Text(e, "instance"), DeckKeys.Text(e, "action") ?? "");
        switch (DeckKeys.Text(e, "event"))
        {
            case "appear" when key is not null:
                // Dockhand may have forgotten what this key showed.
                _sent.Remove($"instances/{Uri.EscapeDataString(key)}/state");
                _keys[key] = action;
                Refresh();
                break;
            case "disappear" when key is not null:
                _keys.Remove(key);
                break;
            case "press":
                DeckKeys.Press(_planner, _host, action);
                break;
            case "turn" when e["ticks"] is JsonValue t && t.TryGetValue<int>(out var ticks):
                DeckKeys.Turn(_planner, action, ticks);
                break;
            case "pick":
                DeckKeys.Pick(_planner, DeckKeys.Text(e, "list"), DeckKeys.Text(e, "value"));
                break;
        }
    }

    private async Task Deliver(ChannelReader<(string Path, string Body)> outbox, string? token, CancellationToken ct)
    {
        try
        {
            await foreach (var (path, body) in outbox.ReadAllAsync(ct).ConfigureAwait(false))
            {
                try
                {
                    await Call(HttpMethod.Put, $"apps/{App}/{path}", body, token, ct).ConfigureAwait(false);
                }
                catch (HttpRequestException e) when (path == "focus" && e.StatusCode == HttpStatusCode.NotFound)
                {
                    continue; // an older Dockhand, which only has the keys
                }
                if (path == "focus")
                    await Do(ct, () =>
                    {
                        if (_knowsFocus)
                            return;
                        _knowsFocus = true;
                        StateChanged?.Invoke();
                    }).ConfigureAwait(false);
            }
        }
        catch (Exception e) when (e is HttpRequestException or IOException or OperationCanceledException or RefusedException)
        {
            // The event stream ends too when the connection is gone, and that starts over.
        }
    }

    private async Task Forget(string token)
    {
        try
        {
            using var soon = new CancellationTokenSource(TimeSpan.FromSeconds(3));
            await Call(HttpMethod.Delete, "apps/" + App, null, token, soon.Token).ConfigureAwait(false);
        }
        catch (Exception e) when (e is HttpRequestException or IOException or OperationCanceledException or RefusedException)
        {
            // Dockhand isn't running. The person can remove the app there.
        }
    }

    private static HttpRequestMessage Request(HttpMethod method, string path, string? body, string? token) => new(method, path)
    {
        Content = body is null ? null : new StringContent(body, Encoding.UTF8, "application/json"),
        Headers = { Authorization = token is null ? null : new AuthenticationHeaderValue("Bearer", token) },
    };

    private async Task<string> Call(HttpMethod method, string path, string? body, string? token, CancellationToken ct)
    {
        using var request = Request(method, path, body, token);
        using var response = await _http.SendAsync(request, ct).ConfigureAwait(false);
        var text = await response.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
        if (response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
            throw new RefusedException();
        response.EnsureSuccessStatusCode();
        return text;
    }

    /// <summary>Runs where the planner lives, unless the connection was switched off in the meantime.</summary>
    private Task Do(CancellationToken ct, Action work)
    {
        var done = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _onAppThread(() =>
        {
            if (ct.IsCancellationRequested)
            {
                done.SetCanceled(ct);
                return;
            }
            try
            {
                work();
                done.SetResult();
            }
            catch (Exception e)
            {
                done.SetException(e);
            }
        });
        return done.Task;
    }

    public void Dispose()
    {
        Stop();
        _http.Dispose();
    }
}
