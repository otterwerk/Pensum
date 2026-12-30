using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Pensum.Core;
using static Pensum.Core.Texts;
using static Pensum.Look;

namespace Pensum;

/// <summary>Where your work comes from: a card for each source, in the settings.</summary>
internal sealed partial class MainWindow
{
    private Control SourcesSection()
    {
        var column = Column(10, Heading(T("Sources", "Quellen"), 20),
            Label(T("Where your work comes from. Each source brings its own lists into the backlog.", "Woher deine Arbeit kommt. Jede Quelle bringt ihre eigenen Listen ins Backlog."), 14, color: "Dim"));
        column.Children.Add(AzureCard());
        column.Children.Add(SourceCard("✎", T("Your thoughts", "Deine Gedanken"), T("What you type in the top bar. Always on, only on this computer.", "Was du oben eintippst. Immer da, nur auf diesem Computer.")));
        foreach (var planned in SourceKind.All.Where(k => !k.Ready))
        {
            var later = Label(T("Later", "Später"), 12, color: "Dim");
            var card = SourceCard(planned.Mark, planned.Name, About(planned), new Border { BorderThickness = new(1), CornerRadius = new(10), Padding = new(9, 2), Child = later, VerticalAlignment = VerticalAlignment.Center }
                .Paint(Border.BorderBrushProperty, "Line"));
            card.Opacity = .75;
            column.Children.Add(card);
        }
        column.Children.Add(Label(T("More sources will follow.", "Weitere Quellen folgen."), 13, color: "Dim"));
        column.Margin = new(0, 0, 0, 30);
        return column;
    }

    private static string About(SourceKind kind) => kind == SourceKind.GitHub ? T("Issues and review requests", "Issues und Review-Anfragen") : "";

    /// <summary>A source's sign, name and state, what you can press, and below that whatever is unfolded.</summary>
    private static Border SourceCard(string mark, string name, string about, Control? actions = null, Control? inside = null)
    {
        var sign = new Border { Width = 36, Height = 36, CornerRadius = new(9), Margin = new(0, 0, 12, 0), VerticalAlignment = VerticalAlignment.Top, Child = Label(mark, 14, FontWeight.Bold, "Accent") }
            .Paint(Border.BackgroundProperty, "Soft");
        ((TextBlock)sign.Child!).HorizontalAlignment = HorizontalAlignment.Center;
        var head = new DockPanel();
        DockPanel.SetDock(sign, Dock.Left);
        head.Children.Add(sign);
        if (actions is not null)
        {
            actions.Margin = new(10, 0, 0, 0);
            DockPanel.SetDock(actions, Dock.Right);
            head.Children.Add(actions);
        }
        head.Children.Add(Column(1, Label(name, 16, FontWeight.SemiBold), Label(about, 13, color: "Dim")));
        var all = Column(14, head);
        if (inside is not null)
            all.Children.Add(inside);
        var card = Card(all, radius: 14);
        card.Padding = new(16, 14);
        return card;
    }
}
