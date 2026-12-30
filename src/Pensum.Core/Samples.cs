using static Pensum.Core.Texts;

namespace Pensum.Core;

/// <summary>Invented items to try the app with, until it reads from Azure.</summary>
public static class Samples
{
    public static Plan Plan(DateOnly today, Language language)
    {
        Use(language);
        var plan = new Plan { Day = today, Language = language };
        void Add(Kind kind, string list, Place place, int? priority, int? number, string title, double? hours, string? colleague, string state) =>
            plan.Items.Add(new() { Id = plan.Items.Count + 1, Kind = kind, InLists = [list], Sample = true, Mine = list == Lists.Mine, Place = place, Priority = priority, Number = number, Title = title, BoardHours = hours, Colleague = colleague, State = state });
        Add(Kind.Story, Lists.Next, Place.Today, 2, 1842, T("Remember last folder", "Letzten Ordner merken"), 2.5, null, "Active");
        Add(Kind.Review, Lists.Reviews, Place.Today, null, 512, T("Settings page", "Einstellungsseite"), null, null, "Waiting for you");
        Add(Kind.Thought, Lists.Thoughts, Place.Today, null, null, T("Ask Max about the test server", "Max nach dem Testserver fragen"), null, null, "");
        Add(Kind.Bug, Lists.Next, Place.Week, 2, 1850, T("Export dates in the right format", "Datum im Export richtig formatieren"), null, null, "Active");
        Add(Kind.TestCase, Lists.Mine, Place.Week, null, 1839, T("Login after a restart", "Anmelden nach einem Neustart"), null, null, "Design");
        Add(Kind.Thought, Lists.Thoughts, Place.Week, null, null, T("Clean up my test databases", "Meine Testdatenbanken aufräumen"), null, null, "");
        Add(Kind.Bug, Lists.Next, Place.Backlog, 1, 1863, T("Settings are lost after an update", "Einstellungen gehen beim Update verloren"), null, null, "New");
        Add(Kind.Story, Lists.Next, Place.Backlog, 2, 1871, T("Sort projects by name", "Projekte nach Namen sortieren"), 5, null, "New");
        Add(Kind.Bug, Lists.Next, Place.Backlog, 2, 1898, T("Session ends too early", "Sitzung endet zu früh"), null, null, "New");
        Add(Kind.Bug, Lists.Next, Place.Backlog, 3, 1864, T("Error text is cut off in German", "Fehlertext wird auf Deutsch abgeschnitten"), null, null, "New");
        Add(Kind.Bug, Lists.Next, Place.Backlog, 2, 1866, T("Import stops at empty lines", "Import bricht bei Leerzeilen ab"), null, "Lena", "Active");
        Add(Kind.Task, Lists.Mine, Place.Backlog, 2, 1903, T("Set up the new test machine", "Neuen Testrechner einrichten"), null, null, "New");
        Add(Kind.TestCase, Lists.Mine, Place.Backlog, null, 1911, T("Print a long report", "Langen Bericht drucken"), null, null, "Design");
        Add(Kind.Story, Lists.Mine, Place.Backlog, 3, 1795, T("Keyboard shortcuts in lists", "Tastenkürzel in Listen"), 8, null, "Active");
        Add(Kind.Task, Lists.Mine, Place.Backlog, 3, 1822, T("Update the test plan", "Testplan aktualisieren"), null, null, "New");
        Add(Kind.Bug, Lists.Mine, Place.Backlog, 4, 1707, T("Tooltip stays open", "Tooltip bleibt offen"), null, null, "Active");
        Add(Kind.Review, Lists.Reviews, Place.Backlog, null, 518, T("Faster search", "Schnellere Suche"), null, null, "Waiting for you");
        Add(Kind.Thought, Lists.Thoughts, Place.Backlog, null, null, T("A checklist for release day", "Checkliste für den Release-Tag"), null, null, "");
        Add(Kind.Thought, Lists.Thoughts, Place.Backlog, null, null, T("Could the logs be easier to read?", "Könnten die Logs lesbarer sein?"), null, null, "");
        plan.Releases.Add(new() { Id = "release", Name = T("Release 4.2", "Release 4.2"), Due = today.AddDays(5), Sample = true });
        foreach (var item in plan.Items.Where(i => i.Number is 1850 or 1863 or 1864 or 1898 or 1866))
            item.InLists.Add("release");
        plan.Items.First(i => i.Title == T("A checklist for release day", "Checkliste für den Release-Tag")).Added = today.AddDays(-20);
        plan.Items[0].StoppedAt = T("Import works, export still to check", "Import geht, Export noch prüfen");
        var first = plan.Items[0];
        first.Description = T("When I open a file, the window should start in the folder I used last, also after a restart.\n\nDone when it works for import and export, and a folder that is gone leads to the documents folder.",
            "Wenn ich eine Datei öffne, soll das Fenster im zuletzt benutzten Ordner starten, auch nach einem Neustart.\n\nFertig, wenn es für Import und Export klappt und ein gelöschter Ordner zu den Dokumenten führt.");
        first.Steps = [new() { Text = T("Import", "Import"), Done = true }, new() { Text = T("Import after a restart", "Import nach einem Neustart"), Done = true }, new() { Text = "Export" }, new() { Text = T("A folder that is gone", "Ein Ordner, den es nicht mehr gibt") }];
        first.Notes = T("Test files are in the shared folder. Ask Lena about network drives.", "Testdateien liegen im geteilten Ordner. Lena nach Netzlaufwerken fragen.");
        return plan;
    }
}
