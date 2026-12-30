using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using static Pensum.Core.Texts;
using static Pensum.Look;

namespace Pensum;

internal sealed partial class MainWindow
{
    /// <summary>The first start, over the page: connect now, or look around first.</summary>
    private Control Welcome()
    {
        void Done(Tab tab)
        {
            _planner.Plan.Welcomed = true;
            _planner.Save();
            Go(tab);
        }
        var otter = new Image { Source = Otters.Calmilla("hello"), Height = 180, HorizontalAlignment = HorizontalAlignment.Center }.Say(T("Calmilla the otter", "Calmilla, der Otter"));
        var title = Heading(T("Hello, I'm Calmilla.", "Hallo, ich bin Calmilla."), 24);
        var about = Label(T("I help you keep your work in one place, and not take on more than fits your day. Connect Azure DevOps to see your own items, or look around with invented ones first.",
            "Ich helfe dir, deine Arbeit an einem Ort zu behalten und nicht mehr zu nehmen, als in deinen Tag passt. Verbinde Azure DevOps für deine eigenen Einträge, oder schau dich erst mit erfundenen um."));
        title.TextAlignment = about.TextAlignment = TextAlignment.Center;
        var buttons = Row(10,
            Button("WelcomeConnect", T("Connect Azure DevOps", "Azure DevOps verbinden"), () => Done(Tab.Settings), main: true),
            Button("WelcomeLook", T("Look around first", "Erst umschauen"), () => Done(Tab.Day)));
        buttons.HorizontalAlignment = HorizontalAlignment.Center;
        var card = Card(Column(14, otter, title, about, buttons), radius: 16);
        (card.MaxWidth, card.Padding, card.HorizontalAlignment, card.VerticalAlignment) = (520, new(32, 26), HorizontalAlignment.Center, VerticalAlignment.Center);
        return new Border { Child = card }.Paint(Border.BackgroundProperty, "Soft");
    }
}
