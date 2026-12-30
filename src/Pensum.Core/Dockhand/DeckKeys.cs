using System.Globalization;
using System.Text.Json.Nodes;
using static Pensum.Core.Texts;

namespace Pensum.Core.Dockhand;

/// <summary>What the keys can ask of the window.</summary>
public interface IDeckHost
{
    /// <summary>Whether focus mode is on.</summary>
    bool InFocus { get; }
    void ToggleFocus();
    void Open();
    /// <summary>Opens the window on the field for what came up.</summary>
    void CameUp();
    /// <summary>Opens the window on the field for a thought.</summary>
    void Thought();
}

/// <summary>The keys Pensum offers to Dockhand: what each one shows and does. The format is Dockhand's docs/CONNECT.md.</summary>
internal static class DeckKeys
{
    /// <summary>Keys in a deck's profile refer to these names, so they never change.</summary>
    public const string Now = "now", Focus = "focus", Done = "done", CameUp = "came-up", Room = "room", Thought = "thought", NotNow = "not-now", DayHours = "hours", Today = "today";
    private const string Lavender = "#8A78C6", Sage = "#6F9F86", Coral = "#E0705A", Grey = "#8A9099";

    public static JsonObject Actions() => new()
    {
        ["actions"] = new JsonArray(
            Action(Now, T("Current item", "Aktueller Eintrag"), T("Shows what you are on. A press opens Pensum.", "Zeigt, woran du bist. Drücken öffnet Pensum."), "circle-dot"),
            Action(Focus, T("Focus mode", "Fokusmodus"), T("Turns focus mode on and off", "Schaltet den Fokusmodus ein und aus"), "target"),
            Action(Done, T("Done", "Erledigt"), T("Finishes the current item", "Schließt den aktuellen Eintrag ab"), "check"),
            Action(CameUp, T("Something came up", "Da kam was dazwischen"), T("Opens Pensum to note it and where you stopped", "Öffnet Pensum, um es und deinen Stand zu notieren"), "zap"),
            Action(NotNow, T("Not now", "Jetzt nicht"), T("Puts the current item behind the others of today", "Stellt den aktuellen Eintrag hinter die anderen von heute"), "skip-forward"),
            Action(Room, T("Room today", "Heute frei"), T("How many productive hours are still free. A press opens Pensum.", "Wie viele produktive Stunden noch frei sind. Drücken öffnet Pensum."), "gauge"),
            Action(Thought, T("New thought", "Neuer Gedanke"), T("Opens Pensum on the field for a thought", "Öffnet Pensum beim Feld für einen Gedanken"), "lightbulb"),
            Action(DayHours, T("Productive hours", "Produktive Stunden"), T("Turn for half an hour more or less today", "Drehen für eine halbe Stunde mehr oder weniger heute"), "clock", "knob")),
    };

    /// <summary>Today's open items, as a menu on the deck.</summary>
    public static JsonObject TodayList(Planner p) => new()
    {
        ["items"] = new JsonArray([.. p.Day.Where(i => !i.Done && i.Colleague is null).Take(200)
            .Select(i => new JsonObject { ["value"] = i.Id.ToString(CultureInfo.InvariantCulture), ["label"] = Cut(i.Title, 60) })]),
    };

    public static void Press(Planner p, IDeckHost host, string action)
    {
        switch (action)
        {
            case Now or Room:
                host.Open();
                break;
            case Focus:
                host.ToggleFocus();
                break;
            case Done when p.Now is { } now:
                p.SetDone(now, true);
                break;
            case CameUp when p.Now is not null:
                host.CameUp();
                break;
            case NotNow:
                p.NotNow();
                break;
            case Thought:
                host.Thought();
                break;
        }
    }

    public static void Turn(Planner p, string action, int ticks)
    {
        if (action == DayHours && ticks != 0)
            p.MoreHoursToday(.5 * Math.Clamp(ticks, -8, 8));
    }

    /// <summary>An entry of today's menu was chosen.</summary>
    public static void Pick(Planner p, string? list, string? value)
    {
        if (list == Today && int.TryParse(value, CultureInfo.InvariantCulture, out var id) && p.Find(id) is { Place: Place.Today, Done: false, Colleague: null } item)
            p.DoNow(item);
    }

    public static JsonObject State(Planner p, IDeckHost host, string action)
    {
        var now = p.Now;
        switch (action)
        {
            case Now:
                return now is null ? Show(T("Nothing planned", "Nichts geplant"), color: Grey)
                    : Show(Cut(now.Title, 64), now.Number?.ToString(CultureInfo.InvariantCulture), Lavender);
            case Focus:
                return Show(host.InFocus ? T("Leave focus", "Fokus beenden") : T("Focus", "Fokus"), color: now is null ? Grey : Lavender, busy: host.InFocus);
            case Done:
                return Show(T("Done", "Erledigt"), color: now is null ? Grey : Sage);
            case CameUp:
                return Show(T("Came up", "Dazwischen"), color: now is null ? Grey : Coral);
            case NotNow:
                return Show(T("Not now", "Jetzt nicht"), color: now is null ? Grey : Lavender);
            case Room or DayHours:
                var (room, capacity) = (p.RoomToday, p.HoursOn(p.Today));
                return action == DayHours ? Show(T("Productive today", "Heute produktiv"), Hours(capacity), Lavender)
                    : Show(room < 0 ? T("Too much", "Zu viel") : T("Room today", "Heute frei"), Hours(Math.Abs(room)), room < 0 ? Coral : Lavender,
                        progress: capacity > 0 ? Math.Clamp(p.PlannedToday / capacity, 0, 1) : 1);
            case Thought:
                return Show(T("Thought", "Gedanke"), color: Lavender);
            default:
                return Show(null);
        }
    }

    public static string? Text(JsonObject? from, string name) => from?[name] is JsonValue v && v.TryGetValue<string>(out var text) ? text : null;

    private static string Cut(string text, int length) => text.Length > length ? text[..(length - 1)] + "…" : text;

    private static JsonObject Action(string id, string name, string description, string icon, string placement = "press") =>
        new() { ["id"] = id, ["name"] = name, ["description"] = description, ["icon"] = icon, ["placement"] = placement, ["live"] = true };

    // Every field is sent, so what the key showed before is cleared.
    private static JsonObject Show(string? title, string? value = null, string? color = null, double? progress = null, bool busy = false) =>
        new() { ["title"] = title, ["value"] = value, ["color"] = color, ["progress"] = progress, ["busy"] = busy };
}
