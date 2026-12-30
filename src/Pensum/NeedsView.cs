using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Pensum.Core;
using static Pensum.Core.Texts;
using static Pensum.Look;

namespace Pensum;

/// <summary>What waits for you in Azure DevOps, the question whether to approve, and the rights of the token.</summary>
internal sealed partial class MainWindow
{
    // Approvals you put off until the next start, and the one you are looking at.
    private readonly HashSet<string> _later = [];
    private string? _reviewing, _decideError;
    private bool? _sure;
    private bool _deciding;
    private string _comment = "";

    private void Visit(string link) => _ = TopLevel.GetTopLevel(this)?.Launcher.LaunchUriAsync(new Uri(link));

    private void ShowToken()
    {
        _azureOpen = true;
        Go(Tab.Settings);
    }

    private static string Dot(SignalKind kind) => kind switch
    {
        SignalKind.Build or SignalKind.Refused => "Bug",
        SignalKind.Approved => "Review",
        _ => "Task",
    };

    /// <summary>The list of what needs you, or null when there is nothing to say.</summary>
    private Control? NeedsCard()
    {
        if (_connection is null || _planner.Plan.Azure is not { } azure)
            return null;
        var rows = Column(0);
        void Add(string color, Control words, params Control[] actions)
        {
            var line = new DockPanel();
            var dot = new Border { Width = 8, Height = 8, CornerRadius = new(4), Margin = new(2, 0, 12, 0), VerticalAlignment = VerticalAlignment.Center }.Paint(Border.BackgroundProperty, color);
            var buttons = Row(8, actions);
            buttons.Margin = new(10, 0, 0, 0);
            DockPanel.SetDock(dot, Dock.Left);
            DockPanel.SetDock(buttons, Dock.Right);
            line.Children.AddRange([dot, buttons, words]);
            rows.Children.Add(new Border { Child = line, Padding = new(0, 9), BorderThickness = new(0, 1, 0, 0) }.Paint(Border.BorderBrushProperty, "Line"));
        }
        void Cannot(Right right, string name, string what, string about)
        {
            if (_connection.Rights.TryGetValue(right, out var has) && !has)
                Add("Bug", Column(1, Label(what, 14, color: "Over"), Label(about, 12.5, color: "Dim")), Button("Token" + name, T("Show token", "Token zeigen"), ShowToken));
        }
        string Lacks(Right right) => T($"Your token is missing “{Connection.Name(right)}”. Everything else still works.", $"Deinem Token fehlt „{Connection.Name(right)}“. Alles andere geht weiter.");
        if (azure.Builds || azure.Approvals)
            Cannot(Right.Build, "Build", T("Failed builds and approvals can't be read", "Fehlgeschlagene Builds und Freigaben sind nicht lesbar"), Lacks(Right.Build));
        if (azure.Feedback)
            Cannot(Right.Code, "Code", T("Your pull requests can't be read", "Deine Pull Requests sind nicht lesbar"), Lacks(Right.Code));
        Cannot(Right.Identity, "Identity", T("Some of what your groups get may be missing", "Manches für deine Gruppen fehlt vielleicht"),
            T("Your token is missing “Identity: Read”, so only your teams are known.", "Deinem Token fehlt „Identity: Read“, deshalb sind nur deine Teams bekannt."));

        foreach (var need in _connection.Needs)
        {
            List<Control> actions = [];
            if (need.Kind == SignalKind.Approval)
                actions.Add(Button("Review" + need.Key, T("Review", "Prüfen"), () => { (_reviewing, _sure, _comment, _decideError) = (need.Key, null, "", null); Draw(); }, main: true));
            else
                actions.Add(Plain("Visit" + need.Key, T("Open in Azure", "In Azure öffnen"), () => Visit(need.Link)));
            if (_planner.Taken(need.Key) is null)
                actions.Add(Button("Take" + need.Key, T("+ My day", "+ Mein Tag"), () => _planner.Take(need)));
            else
            {
                var there = Label(T("In your day", "In deinem Tag"), 12.5, color: "Dim");
                actions.Add(there);
                actions.Add(Plain("PutBack" + need.Key, T("Undo", "Zurück"), () => _planner.PutBack(need.Key)));
            }
            var title = Label(need.Title, 14);
            Add(Dot(need.Kind), Column(1, title, Label(need.About, 12.5, color: "Dim")), [.. actions]);
        }
        if (rows.Children.Count == 0)
            return null;
        var head = Row(10, Label(T("Needs you", "Braucht dich"), 16, FontWeight.SemiBold), Label(_connection.Needs.Count.ToString(), 14, color: "Dim"));
        head.Margin = new(0, 2, 0, 9);
        var card = Card(Column(0, head, rows), radius: 15);
        (card.Name, card.Padding) = ("Needs", new(18, 10, 18, 2));
        return card;
    }

    /// <summary>A new approval asks for you in the corner, until you decide or put it off.</summary>
    private Control? ApprovalPopup()
    {
        if (_connection is null || _planner.Plan.Azure is not { Approvals: true })
            return null;
        var waiting = _connection.Needs.Where(n => n.Kind == SignalKind.Approval).ToList();
        var need = waiting.Find(n => n.Key == _reviewing) ?? waiting.Find(n => !_later.Contains(n.Key));
        if (need is null)
            return null;
        // Another one took its place: nothing you typed or confirmed belongs to it.
        if (_reviewing != need.Key)
            (_reviewing, _sure, _comment, _decideError) = (need.Key, null, "", null);

        var all = Column(10, Label(T("Waiting for approval", "Wartet auf Freigabe"), 13, color: "Dim"), Label(need.Title, 16, FontWeight.SemiBold), Label(need.About, 13, color: "Dim"));
        if (need.Instructions.Length > 0)
            all.Children.Add(Label(need.Instructions, 13));
        void Put(bool? sure) { (_sure, _decideError) = (sure, null); Draw(); }
        if (_sure is { } approve)
        {
            all.Children.Add(Label(approve ? T("Approving lets the pipeline go on. You can't take it back.", "Mit der Freigabe läuft die Pipeline weiter. Das lässt sich nicht zurücknehmen.")
                : T("Rejecting stops this run here. You can't take it back.", "Mit der Ablehnung endet dieser Lauf hier. Das lässt sich nicht zurücknehmen."), 14));
            var yes = Button("Decide", _deciding ? T("Sending…", "Sende…") : approve ? T("Yes, approve", "Ja, freigeben") : T("Yes, reject", "Ja, ablehnen"), () => Decide(need, approve), main: true);
            yes.IsEnabled = !_deciding;
            all.Children.Add(Row(8, yes, Button("Back", T("Back", "Zurück"), () => Put(null))));
        }
        else
        {
            var comment = new TextBox { Name = "ApprovalComment", Text = _comment, PlaceholderText = T("Comment (optional)", "Kommentar (optional)") }.Say(T("Comment", "Kommentar"));
            comment.TextChanged += (_, _) => _comment = comment.Text ?? "";
            all.Children.Add(comment);
            all.Children.Add(Row(8, Button("Approve", T("Approve", "Freigeben"), () => Put(true), main: true), Button("Reject", T("Reject", "Ablehnen"), () => Put(false)),
                Plain("Later", T("Later", "Später"), () => { _later.Add(need.Key); _reviewing = null; Draw(); })));
            all.Children.Add(Plain("VisitApproval", T("Open in Azure", "In Azure öffnen"), () => Visit(need.Link)));
        }
        if (_decideError is { } wrong)
            all.Children.Add(Label(wrong, 13, color: "Over"));
        var card = Card(all, radius: 16);
        (card.Name, card.Padding, card.Width, card.Margin) = ("Popup", new(18), 400, new(22));
        (card.HorizontalAlignment, card.VerticalAlignment, card.BoxShadow) = (HorizontalAlignment.Right, VerticalAlignment.Bottom, BoxShadows.Parse("0 14 40 0 #40000000"));
        return card;
    }

    private async void Decide(Signal need, bool approve)
    {
        if (_deciding || _connection is null)
            return;
        _deciding = true;
        Draw();
        try
        {
            _decideError = await _connection.Decide(need, approve, _comment);
            if (_decideError is null)
                (_reviewing, _sure, _comment) = (null, null, "");
        }
        finally
        {
            _deciding = false;
            Draw();
        }
    }

    /// <summary>The rights of the token, and what Pensum picks up with them. Part of the Azure DevOps card.</summary>
    private IEnumerable<Control> TokenAndPicks(AzureSettings azure)
    {
        if (_connection is null)
            yield break;
        yield return Sub(T("Token", "Token"));
        var checkedAt = _connection.CheckedAt is { } at ? T($"checked at {at:HH:mm}", $"geprüft um {at:HH:mm}") : T("not checked yet", "noch nicht geprüft");
        if (azure.Expires is { } until)
            checkedAt += T($" · expires {DayOfYear(until)}", $" · läuft ab am {DayOfYear(until)}");
        var check = new DockPanel();
        var again = Button("CheckRights", T("Check again", "Neu prüfen"), () => Run(async () => { await _connection.CheckRights(); await _connection.Refresh(); }));
        DockPanel.SetDock(again, Dock.Right);
        check.Children.AddRange([again, Label(checkedAt, 13, color: "Dim")]);
        yield return check;
        foreach (var right in Enum.GetValues<Right>().Where(_connection.Rights.ContainsKey))
        {
            var has = _connection.Rights[right];
            var mark = Label(has ? T("✓ Allowed", "✓ Erlaubt") : T("✕ Missing", "✕ Fehlt"), 13, has ? FontWeight.Normal : FontWeight.SemiBold, has ? "Review" : "Over");
            var line = new DockPanel();
            DockPanel.SetDock(mark, Dock.Right);
            line.Children.AddRange([mark, Column(0, Label(Connection.Name(right), 14), Label(right switch
            {
                Right.WorkItems => T("Your items", "Deine Einträge"),
                Right.Code => T("Reviews and your pull requests", "Reviews und deine Pull Requests"),
                Right.Teams => T("Your projects and teams", "Deine Projekte und Teams"),
                Right.Build => T("Failed builds and approvals", "Fehlgeschlagene Builds und Freigaben"),
                _ => T("Finding your groups", "Deine Gruppen finden"),
            }, 12.5, color: "Dim"))]);
            yield return line;
        }
        yield return Label(T("Changing items needs Work Items: Read & write, approving needs Build: Read & execute. These two show up the first time you use them.",
            "Einträge ändern braucht Work Items: Read & write, Freigeben braucht Build: Read & execute. Diese zwei zeigen sich beim ersten Mal."), 12.5, color: "Dim");
        if (_connection.Rights.Values.Contains(false))
        {
            var page = Button("TokenPage", T("Open the token page", "Token-Seite öffnen"), () => Visit($"https://dev.azure.com/{azure.Organization}/_usersSettings/tokens"));
            page.HorizontalAlignment = HorizontalAlignment.Left;
            yield return page;
        }

        yield return Sub(T("What Pensum picks up", "Was Pensum aufgreift"));
        Control Pick(string name, string label, bool on, Action<bool> set)
        {
            var toggle = new ToggleSwitch { Name = name, IsChecked = on, OnContent = "", OffContent = "", MinWidth = 0 }.Say(label);
            toggle.IsCheckedChanged += (_, _) =>
            {
                set(toggle.IsChecked == true);
                _planner.Save();
                Run(() => _connection.Refresh());
            };
            var line = new DockPanel();
            DockPanel.SetDock(toggle, Dock.Right);
            line.Children.AddRange([toggle, Label(label, 14)]);
            return line;
        }
        yield return Pick("PickBuilds", T("Builds you started that fail", "Deine Builds, die fehlschlagen"), azure.Builds, v => azure.Builds = v);
        yield return Pick("PickApprovals", T("Pipeline approvals for you or your groups", "Pipeline-Freigaben für dich oder deine Gruppen"), azure.Approvals, v => azure.Approvals = v);
        yield return Pick("PickFeedback", T("Feedback on your pull requests", "Rückmeldungen zu deinen Pull Requests"), azure.Feedback, v => azure.Feedback = v);
    }
}
