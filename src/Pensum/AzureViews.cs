using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Pensum.Core;
using static Pensum.Core.Texts;
using static Pensum.Look;

namespace Pensum;

internal sealed partial class MainWindow
{
    // What you typed survives the page being drawn again.
    private string _organization = "", _token = "", _query = "", _release = "";
    private DateTime? _due;
    private DateTime? _expires;
    private AzureProblem? _formProblem;
    private bool _working;
    private readonly Dictionary<int, List<(string Author, DateTimeOffset At, string Text)>> _comments = [];

    private static string Say(AzureProblem problem) => problem switch
    {
        AzureProblem.Token => T("Azure DevOps didn't accept the token. Is it still valid, and made for this organization?", "Azure DevOps hat das Token nicht angenommen. Ist es noch gültig und für diese Organisation erstellt?"),
        AzureProblem.NotAllowed => T("The token isn't allowed to read this.", "Das Token darf das nicht lesen."),
        AzureProblem.NotFound => T("Azure DevOps has nothing at that address.", "Unter dieser Adresse gibt es in Azure DevOps nichts."),
        AzureProblem.Offline => T("Azure DevOps can't be reached right now.", "Azure DevOps ist gerade nicht erreichbar."),
        _ => T("Azure DevOps answered with an error.", "Azure DevOps hat mit einem Fehler geantwortet."),
    };

    private async void Run(Func<Task> work)
    {
        if (_working || _connection is null)
            return;
        _working = true;
        Draw();
        try
        {
            await work();
        }
        finally
        {
            _working = false;
            Draw();
        }
    }

    /// <summary>One line over the pages when something with Azure needs you.</summary>
    private Control? Notice()
    {
        if (_connection is null || _planner.Plan.Azure is null)
            return null;
        if (_connection.Refused is { } refused)
        {
            var said = Row(10, Label(T($"Azure DevOps didn't make the change. {refused}", $"Azure DevOps hat die Änderung nicht gemacht. {refused}"), 14), Button("DismissRefused", "OK", _connection.Dismiss));
            return new Border { Padding = new(24, 6), Child = said }.Paint(Border.BackgroundProperty, "Stopped");
        }
        var text = _connection.Problem is { } problem ? Say(problem)
            : _connection.DaysLeft is { } days and <= 7 ? days < 0 ? T("Your token has expired.", "Dein Token ist abgelaufen.")
                : days == 0 ? T("Your token expires today.", "Dein Token läuft heute ab.")
                : T($"Your token expires in {(days == 1 ? "one day" : $"{days} days")}.", $"Dein Token läuft in {(days == 1 ? "einem Tag" : $"{days} Tagen")} ab.")
            : null;
        if (text is null || _tab == Tab.Settings)
            return null;
        var line = Row(10, Label(text, 14), Button("Notice", T("Open the settings", "Zu den Einstellungen"), () => Go(Tab.Settings)));
        return new Border { Padding = new(24, 6), Child = line }.Paint(Border.BackgroundProperty, "Stopped");
    }

    private Control AzureSection()
    {
        var column = Column(10, Heading("Azure DevOps", 20));
        TextBlock Dim(string text) => Label(text, 14, color: "Dim");
        TextBox Field(string name, string label, string value, Action<string> set, string placeholder = "")
        {
            var box = new TextBox { Name = name, Text = value, PlaceholderText = placeholder, Width = 420, HorizontalAlignment = HorizontalAlignment.Left }.Say(label);
            box.TextChanged += (_, _) => set(box.Text ?? "");
            return box;
        }

        if (_planner.Plan.Azure is not { } azure)
        {
            column.Children.Add(Dim(T("Until you connect, Pensum shows invented sample items. It changes nothing there unless you allow it.",
                "Bis du verbunden bist, zeigt Pensum erfundene Beispiele. Dort ändert es nichts, solange du es nicht erlaubst.")));
            column.Children.Add(Dim(T("Organization: its name, or any address of it", "Organisation: ihr Name oder eine beliebige Adresse daraus")));
            column.Children.Add(Field("Organization", T("Organization", "Organisation"), _organization, v => _organization = v, "https://dev.azure.com/…"));
            column.Children.Add(Dim(T("Personal access token with Read for Work Items, Code, and Project and Team. For changes, Work Items needs Read & write.", "Persönliches Zugriffstoken mit Lesen für Work Items, Code sowie Project and Team. Für Änderungen braucht Work Items Lesen und Schreiben.")));
            var token = Field("Token", T("Token", "Token"), _token, v => _token = v);
            token.PasswordChar = '•';
            column.Children.Add(token);
            column.Children.Add(Dim(T("When the token expires, so Pensum can tell you in time (optional)", "Wann das Token abläuft, damit Pensum rechtzeitig Bescheid sagt (optional)")));
            var expires = new CalendarDatePicker { Name = "Expires", SelectedDate = _expires, PlaceholderText = T("Date", "Datum"), Width = 220 }.Say(T("Token expires on", "Token läuft ab am"));
            expires.SelectedDateChanged += (_, _) => _expires = expires.SelectedDate;
            column.Children.Add(expires);
            if (_connection is { KeepsToken: false })
                column.Children.Add(Dim(T("This computer has no password store that Pensum can reach, so you'll paste the token again after a restart.",
                    "Dieser Computer hat keinen Passwortspeicher, den Pensum erreicht. Nach einem Neustart fügst du das Token also neu ein.")));
            var connect = Button("Connect", _working ? T("Connecting…", "Verbinde…") : T("Connect", "Verbinden"), () => Run(async () =>
            {
                _formProblem = await _connection!.Connect(_organization, _token, _expires is { } d ? DateOnly.FromDateTime(d) : null);
                if (_planner.Plan.Azure is not null)
                    (_token, _organization) = ("", "");
            }), main: true);
            connect.IsEnabled = !_working && _connection is not null;
            column.Children.Add(connect);
        }
        else
        {
            var read = _connection?.ReadAt is { } at ? T($"last read at {at:HH:mm}", $"zuletzt gelesen um {at:HH:mm}") : T("not read yet", "noch nicht gelesen");
            column.Children.Add(Label(T($"{azure.Organization}, signed in as {azure.MyName}, {read}", $"{azure.Organization}, angemeldet als {azure.MyName}, {read}")));
            if (_connection?.Problem is { } problem)
                column.Children.Add(Label(Say(problem), color: "Over"));
            var refresh = Button("Refresh", _working || _connection?.Busy == true ? T("Reading…", "Lese…") : T("Read again", "Neu lesen"), () => Run(() => _connection!.Refresh()));
            column.Children.Add(Row(8, refresh, Button("Disconnect", T("Disconnect", "Trennen"), () => { _connection?.Disconnect(); _formProblem = null; _comments.Clear(); Draw(); })));
            if (_connection?.Problem == AzureProblem.Token)
                column.Children.Add(Dim(T("To use a new token, disconnect and connect again. Your week is then built anew.", "Für ein neues Token trennen und neu verbinden. Deine Woche wird dann neu aufgebaut.")));

            column.Children.Add(Sub(T("Your lists", "Deine Listen")));
            column.Children.Add(Dim(T("Open a query in Azure DevOps and paste its address here. It becomes a list in your backlog.", "Öffne eine Abfrage in Azure DevOps und füge ihre Adresse hier ein. Sie wird eine Liste in deinem Backlog.")));
            foreach (var query in azure.Queries)
            {
                var name = Label($"{query.Name}  ·  {query.Project}");
                var remove = Button("Remove" + query.Id, T("Remove", "Entfernen"), () => { _connection?.RemoveQuery(query.Id); Draw(); });
                var line = new DockPanel();
                DockPanel.SetDock(remove, Dock.Right);
                line.Children.AddRange([remove, name]);
                column.Children.Add(line);
                if (_connection?.Failed.ContainsKey(query.Id) == true)
                    column.Children.Add(Label(T("This query could not be read.", "Diese Abfrage konnte nicht gelesen werden."), 13, color: "Over"));
            }
            void Add() => Run(async () =>
            {
                _formProblem = await _connection!.AddQuery(_query);
                if (_formProblem is null)
                    _query = "";
            });
            var box = Field("Query", T("Address of a query", "Adresse einer Abfrage"), _query, v => _query = v, "https://dev.azure.com/…/_queries/query/…");
            box.KeyDown += (_, e) => { if (e.Key == Key.Enter) Add(); };
            column.Children.Add(Row(8, box, Button("AddQuery", T("Add list", "Liste hinzufügen"), Add)));
            column.Children.Add(Sub(T("Releases", "Releases")));
            column.Children.Add(Dim(T("A release is a shared query with a date only you see. Releases stay on top of the backlog, and Pensum says whether the work still fits.",
                "Ein Release ist eine geteilte Abfrage mit einem Datum, das nur du siehst. Releases stehen oben im Backlog, und Pensum sagt, ob die Arbeit noch passt.")));
            column.Children.Add(Releases());
            void AddRelease() => Run(async () =>
            {
                if (_due is not { } due)
                    return;
                _formProblem = await _connection!.AddRelease(_release, DateOnly.FromDateTime(due));
                if (_formProblem is null)
                    (_release, _due) = ("", null);
            });
            var address = Field("Release", T("Address of a release query", "Adresse einer Release-Abfrage"), _release, v => _release = v, "https://dev.azure.com/…/_queries/query/…");
            var date = new CalendarDatePicker { Name = "Due", SelectedDate = _due, PlaceholderText = T("Date", "Datum"), Width = 160 }.Say(T("Due date", "Fällig am"));
            date.SelectedDateChanged += (_, _) => _due = date.SelectedDate;
            var add = Button("AddRelease", T("Add release", "Release hinzufügen"), AddRelease);
            column.Children.Add(new WrapPanel { ItemSpacing = 8, LineSpacing = 8, Children = { address, date, add } });
            column.Children.Add(Dim(T("Both the address and the date are needed.", "Adresse und Datum werden beide gebraucht.")));
            if (_connection?.Failed.ContainsKey(Lists.Reviews) == true)
                column.Children.Add(Dim(T("Reviews could not be read. The token needs Read for Code.", "Reviews konnten nicht gelesen werden. Das Token braucht Lesen für Code.")));

            column.Children.Add(Changes(azure));

            var projects = _planner.Plan.Items.Where(i => i.Kind != Kind.Review && i.Project.Length > 0).Select(i => i.Project).Concat(azure.HoursFields.Keys).Distinct().Order().ToList();
            if (projects.Count > 0)
            {
                column.Children.Add(Sub(T("Where each board keeps its hours", "Wo jedes Board seine Stunden führt")));
                var fields = azure.NumberFields.OrderBy(f => f.Value).ToList();
                foreach (var project in projects)
                {
                    var choices = new[] { T("The usual fields", "Die üblichen Felder") }.Concat(fields.Select(f => f.Value)).ToArray();
                    var chosen = azure.HoursFields.TryGetValue(project, out var field) ? fields.FindIndex(f => f.Key == field) + 1 : 0;
                    var combo = new ComboBox { Name = "HoursField", ItemsSource = choices, SelectedIndex = chosen, MinWidth = 260 }.Say(T($"Hours field of {project}", $"Stundenfeld von {project}"));
                    combo.SelectionChanged += (_, _) => _connection?.ChooseHoursField(project, combo.SelectedIndex > 0 ? fields[combo.SelectedIndex - 1].Key : null);
                    var line = new DockPanel();
                    DockPanel.SetDock(combo, Dock.Right);
                    line.Children.AddRange([combo, Label(project)]);
                    column.Children.Add(line);
                }
            }
        }
        if (_formProblem is { } wrong)
            column.Children.Add(Label(Say(wrong), color: "Over"));
        column.Margin = new(0, 0, 0, 30);
        return column;
    }

    /// <summary>The parts of the details that come from Azure.</summary>
    private IEnumerable<Control> FromAzure(Item item)
    {
        if (item.Description.Length > 0)
        {
            yield return Sub(T("Description", "Beschreibung"));
            yield return Label(item.Description, 14);
        }
        if (_comments.TryGetValue(item.Id, out var comments) && comments.Count > 0)
        {
            yield return Sub(T("Comments", "Kommentare"));
            foreach (var (author, at, text) in comments)
                yield return Column(2, Label($"{author} · {at.LocalDateTime:d}", 13, color: "Dim"), Label(text, 14));
        }
        if (item.Link is { } link)
            yield return Button("OpenInAzure", T("Open in Azure DevOps", "In Azure DevOps öffnen"), () => _ = TopLevel.GetTopLevel(this)?.Launcher.LaunchUriAsync(new Uri(link)));
    }

    private void Open(Item item)
    {
        (_open, _waitFor) = (item, null);
        if (item.New)
        {
            item.New = false;
            _planner.Save();
        }
        else
            Draw();
        LoadComments(item);
    }

    // Asked for once each time the app runs, also when there was no answer.
    private readonly HashSet<int> _askedComments = [];

    private async void LoadComments(Item item)
    {
        if (_connection is null || item.Number is null || item.Sample || !_askedComments.Add(item.Id))
            return;
        if (await _connection.Comments(item) is not { } comments)
        {
            // Opening it another time tries again.
            if (_open == item)
                _askedComments.Remove(item.Id);
            return;
        }
        _comments[item.Id] = comments;
        if (_open == item || _tab == Tab.Day && _planner.Now == item)
            Draw();
    }
}
