using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Chrome;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using OtterKit.Ui;
using static Pensum.Core.Texts;
using static Pensum.Look;

namespace Pensum;

/// <summary>The one bar at the top: the logo and pages, the field for thoughts, and the settings. It is the title bar too.</summary>
internal sealed partial class MainWindow
{
    internal const double BarHeight = 52;
    // What the window's own buttons take at the right end.
    private const double CaptionWidth = 140;
    private Border _bar = new();
    private DockPanel _inside = new();

    private void FrameWindow()
    {
        (_bar, _inside) = TitleBar.Add(this, _whole, new Panel());
        _inside.Paint(Panel.BackgroundProperty, "Page");
        _bar.Paint(Border.BackgroundProperty, "Soft").Paint(Border.BorderBrushProperty, "Line");
        _bar.BorderThickness = new(0, 0, 0, 1);
        _bar.Height = BarHeight;
        // The pages are in the bar, so it stays also where the system keeps its own title bar.
        _bar.IsVisible = true;
        ExtendClientAreaTitleBarHeightHint = BarHeight;
        // otter-kit sets the margin for its own, lower bar.
        PropertyChanged += (_, e) =>
        {
            if (e.Property == WindowDecorationMarginProperty && WindowDecorationMargin is { Top: > 0 } m)
                _inside.Margin = new(m.Left, m.Top - BarHeight, m.Right, m.Bottom);
        };
        if (WindowDecorationMargin is { Top: > 0 } now)
            _inside.Margin = new(now.Left, now.Top - BarHeight, now.Right, now.Bottom);
    }

    private Control TopBar()
    {
        _tabs = Row(2);
        _tabs.VerticalAlignment = VerticalAlignment.Center;
        var name = Heading("Pensum", 18);
        name.VerticalAlignment = VerticalAlignment.Center;
        name.IsHitTestVisible = false;
        var mark = new Mark(26) { IsHitTestVisible = false };
        var left = Row(9, mark, name, _tabs);
        left.Margin = new(14, 0, 10, 0);
        _tabs.Margin = new(6, 0, 0, 0);

        var thought = new TextBox { Name = "Thought", PlaceholderText = T("What's on your mind?", "Was geht dir durch den Kopf?"), MaxWidth = 420, MinHeight = 34, CornerRadius = new(17), Padding = new(14, 4), TextAlignment = TextAlignment.Center, VerticalAlignment = VerticalAlignment.Center }
            .Say(T("New thought", "Neuer Gedanke"));
        void Keep()
        {
            if (_planner.Think(thought.Text ?? "") is not null)
                thought.Text = "";
        }
        thought.KeyDown += (_, e) => { if (e.Key == Key.Enter) Keep(); };
        // A small sign that Enter keeps it, only while you are at it.
        var keep = Button("Keep", "↵", Keep).Say(T("Save", "Merken"));
        (keep.MinHeight, keep.Padding, keep.Margin, keep.CornerRadius, keep.IsVisible) = (24, new(8, 0), new(0, 0, 6, 0), new(8), false);
        ToolTip.SetTip(keep, T("Enter saves", "Enter merkt es"));
        thought.InnerRightContent = keep;
        void Appendix()
        {
            var busy = thought.IsKeyboardFocusWithin || thought.Text is { Length: > 0 };
            keep.IsVisible = busy;
            thought.TextAlignment = busy ? TextAlignment.Left : TextAlignment.Center;
        }
        thought.TextChanged += (_, _) => Appendix();
        thought.PropertyChanged += (_, e) => { if (e.Property == IsKeyboardFocusWithinProperty) Appendix(); };

        var settings = Button("TabSettings", "⚙", () => Go(Tab.Settings)).Say(T("Settings", "Einstellungen"));
        (settings.FontSize, settings.Padding, settings.BorderThickness, settings.Background) = (19, new(10, 0), new(0), Brushes.Transparent);
        ToolTip.SetTip(settings, T("Settings", "Einstellungen"));
        _cog = settings;
        var right = Row(8);
        _updateLine = null;
        _whatsNew = null;
        if (_updates is not null)
        {
            _updateLine = new(_updates, NewVersions(), PlacementMode.BottomEdgeAlignedRight) { VerticalAlignment = VerticalAlignment.Center };
            right.Children.Add(_updateLine);
        }
        right.Children.Add(settings);
        right.HorizontalAlignment = HorizontalAlignment.Right;

        // Windows treats the bar as its title bar, so what can be clicked in it has to say so.
        foreach (var control in new Control[] { _tabs, thought, right })
            WindowDecorationProperties.SetElementRole(control, WindowDecorationsElementRole.User);

        var bar = new DockPanel();
        DockPanel.SetDock(left, Dock.Left);
        DockPanel.SetDock(right, Dock.Right);
        bar.Children.AddRange([left, right, thought]);
        // The field sits in the middle of the window, not of what is left between the two sides.
        void Arrange()
        {
            right.Margin = new(0, 0, IsExtendedIntoWindowDecorations ? CaptionWidth : 8, 0);
            name.IsVisible = bar.Bounds.Width is 0 or >= 1000;
            var (l, r) = (left.DesiredSize.Width, right.DesiredSize.Width);
            var spare = Math.Max(0, bar.Bounds.Width - 2 * Math.Max(l, r) - 420);
            thought.Margin = spare > 0 ? new(Math.Max(0, r - l), 0, Math.Max(0, l - r), 0) : new(8, 0);
        }
        bar.SizeChanged += (_, _) => Arrange();
        left.SizeChanged += (_, _) => Arrange();
        Arrange();
        return bar;
    }

    private Button _cog = new();
}
