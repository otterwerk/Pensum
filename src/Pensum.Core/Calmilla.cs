using static Pensum.Core.Texts;

namespace Pensum.Core;

/// <summary>What Calmilla says. The fact first, then a way out, never a reproach, one line at a time.</summary>
public static class Calmilla
{
    /// <summary>The line for today, and the pose that goes with it.</summary>
    public static (string Pose, string Line) Today(Planner p)
    {
        var open = p.Day.Count(i => !i.Done && i.Colleague is null);
        if (open == 0 && p.Day.Any(i => i.Done))
            return ("glad", T("That's it for today. The rest will keep.", "Das war's für heute. Der Rest läuft nicht weg."));
        if (p.RoomToday < 0)
            return ("breathe", T($"That's {Hours(-p.RoomToday)} more than fits today. Shall we see what can wait?", $"Das sind {Hours(-p.RoomToday)} mehr, als heute reinpasst. Schauen wir, was warten kann?"));
        if (p.Plan.Items.FirstOrDefault(i => i.Place == Place.Today && !i.Done && i.Colleague is not null) is { } taken)
            return ("keeps", T($"{taken.Colleague} has “{taken.Title}” now. You can let it go.", $"„{taken.Title}“ liegt jetzt bei {taken.Colleague}. Du kannst loslassen."));
        if (p.Now is { CameUp: true })
            return ("keeps", T("Go ahead. I'll remember where you stopped.", "Geh ruhig. Ich merk mir, wo du warst."));
        if (p.Now is { StoppedAt: not null })
            return ("keeps", T("There you are. Your note is still here.", "Da bist du wieder. Deine Notiz ist noch da."));
        if (open == 0)
            return ("hello", T("Nothing planned yet. Take what fits from your week.", "Noch nichts geplant. Nimm dir aus deiner Woche, was passt."));
        var room = p.RoomToday > 0 ? T($", and still room for {Hours(p.RoomToday)}", $", und noch {Hours(p.RoomToday)} Luft") : T(", and the day is full", ", und der Tag ist voll");
        return ("tea", T($"{(open == 1 ? "One thing" : $"{open} things")} today{room}.", $"{(open == 1 ? "Eine Sache" : $"{open} Dinge")} heute{room}."));
    }

    /// <summary>The line in focus mode, where she works along.</summary>
    public static string Focus(Planner p) => p.Now is { StoppedAt: not null }
        ? T("There you are. Your note is still here.", "Da bist du wieder. Deine Notiz ist noch da.")
        : T("Just this one. The rest can wait.", "Nur diese eine Sache. Der Rest kann warten.");

    public static string Week(Planner p)
    {
        var room = p.HoursThisWeek - p.PlannedThisWeek;
        return room < 0
            ? T($"This week is {Hours(-room)} too full. Some of it can wait for next week.", $"Die Woche ist um {Hours(-room)} zu voll. Ein Teil davon kann auf nächste Woche warten.")
            : T($"There's still room for {Hours(room)} this week.", $"Diese Woche hast du noch {Hours(room)} Luft.");
    }
}
