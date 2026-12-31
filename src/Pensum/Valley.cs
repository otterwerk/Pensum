using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using Avalonia.Threading;
using static Pensum.Look;

namespace Pensum;

/// <summary>
/// The hills and chamomile of the README's header, drawn in the app's colours and kept behind things. Its edges melt into
/// whatever is around it. It moves only where nobody is at work.
/// </summary>
internal sealed class Valley : Control
{
    // In a field 1000 wide and 120 high, as art/scenes/chamomile.py of otter-kit has it.
    private static readonly Geometry Far = Geometry.Parse("M0 52C140 16 300 20 450 46S720 70 860 34 970 24 1000 34V120H0Z");
    private static readonly Geometry Near = Geometry.Parse("M0 82C200 52 360 60 540 80S860 102 1000 66V120H0Z");
    private static readonly Geometry Ground = Geometry.Parse("M0 102C260 82 620 92 1000 88V120H0Z");
    private static readonly (double X, double Y, double Size, double Late)[] Blooms = Sow();
    private static readonly IBrush Heart = Look.Paint("#F5A623");

    private readonly DispatcherTimer? _wind;
    private readonly DateTime _since = DateTime.UtcNow;

    private Valley(bool moves)
    {
        IsHitTestVisible = false;
        if (moves)
            _wind = new DispatcherTimer(TimeSpan.FromMilliseconds(66), DispatcherPriority.Background, (_, _) => InvalidateVisual()) { IsEnabled = false };
        ActualThemeVariantChanged += (_, _) => InvalidateVisual();
    }

    /// <summary>A band of valley, faded at the given edges. Put it first in a panel, so it stays behind.</summary>
    public static Control Band(bool moves = false, bool sides = true)
    {
        Control valley = new Valley(moves);
        if (sides)
            valley = new Border { Child = valley, OpacityMask = Fade(new(1, 0, RelativeUnit.Relative), (0, 0), (.09, 1), (.91, 1), (1, 0)) };
        var down = sides ? Fade(new(0, 1, RelativeUnit.Relative), (0, 0), (.3, 1), (.78, 1), (1, 0)) : Fade(new(0, 1, RelativeUnit.Relative), (0, 0), (.6, 1));
        return new Border { Name = "Valley", Child = valley, OpacityMask = down, Opacity = .9, IsHitTestVisible = false };
    }

    private static ImmutableLinearGradientBrush Fade(RelativePoint to, params (double At, double Alpha)[] stops) =>
        new([.. stops.Select(s => new ImmutableGradientStop(s.At, Color.FromArgb((byte)(s.Alpha * 255), 0, 0, 0)))], startPoint: new(0, 0, RelativeUnit.Relative), endPoint: to);

    private static (double, double, double, double)[] Sow()
    {
        var chance = new Random(4);
        double Between(double from, double to) => from + chance.NextDouble() * (to - from);
        return [.. Enumerable.Range(0, 46).Select(i => (20 + i * 21.3 + Between(-9, 9), Between(82, 108), Between(.55, 1.05), Between(0, 5)))];
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _wind?.Start();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        _wind?.Stop();
        base.OnDetachedFromVisualTree(e);
    }

    private IBrush Colour(string name) => this.TryFindResource(name, ActualThemeVariant, out var found) && found is IBrush brush ? brush : Brushes.Transparent;

    public override void Render(DrawingContext context)
    {
        var (width, height) = (Bounds.Width, Bounds.Height);
        if (width <= 0 || height <= 0)
            return;
        // Fills the room, keeps the middle and the ground.
        var scale = Math.Max(width / 1000, height / 120);
        using var clip = context.PushClip(new Rect(Bounds.Size));
        using var place = context.PushTransform(Matrix.CreateScale(scale, scale) * Matrix.CreateTranslation((width - 1000 * scale) / 2, height - 120 * scale));
        foreach (var (radius, strength) in new[] { (80d, .2), (52d, .3) })
        {
            using var faint = context.PushOpacity(strength);
            context.DrawEllipse(Colour("ValleySun"), null, new Point(784, 88), radius, radius);
        }
        context.DrawGeometry(Colour("ValleyFar"), null, Far);
        context.DrawGeometry(Colour("ValleyNear"), null, Near);
        context.DrawGeometry(Colour("ValleyGround"), null, Ground);

        var (petal, stem) = (Colour("Petal"), new Pen(Colour("Stem"), 3, lineCap: PenLineCap.Round));
        var seconds = (DateTime.UtcNow - _since).TotalSeconds;
        foreach (var (x, y, size, late) in Blooms)
        {
            // From one side to the other and back, five seconds each way.
            var lean = _wind is null ? 0 : .5 - 4.5 * Math.Cos((seconds + late) * Math.PI / 5);
            using var at = context.PushTransform(Matrix.CreateRotation(lean * Math.PI / 180) * Matrix.CreateScale(size, size) * Matrix.CreateTranslation(x, y));
            context.DrawLine(stem, new Point(0, 0), new Point(0, 26));
            for (var i = 0; i < 8; i++)
            {
                using var turn = context.PushTransform(Matrix.CreateRotation(i * Math.PI / 4));
                context.DrawEllipse(petal, null, new Point(0, -9), 3.6, 6.5);
            }
            context.DrawEllipse(Heart, null, new Point(0, 0), 5.4, 5.4);
        }
    }

    /// <summary>The evening or morning sky behind the valley.</summary>
    public static Border Sky(bool fadesBelow)
    {
        var sky = new Border { IsHitTestVisible = false };
        void Tint()
        {
            Color Of(string name) => sky.TryFindResource(name, sky.ActualThemeVariant, out var found) && found is ISolidColorBrush brush ? brush.Color : Colors.Transparent;
            var stops = fadesBelow
                ? new[] { new ImmutableGradientStop(0, Of("Page")), new ImmutableGradientStop(.55, Of("ValleySky")), new ImmutableGradientStop(1, Of("Page")) }
                : [new ImmutableGradientStop(.4, Of("Page")), new ImmutableGradientStop(1, Of("ValleySky"))];
            sky.Background = new ImmutableLinearGradientBrush(stops, startPoint: new(0, 0, RelativeUnit.Relative), endPoint: new(0, 1, RelativeUnit.Relative));
        }
        sky.AttachedToVisualTree += (_, _) => Tint();
        sky.ActualThemeVariantChanged += (_, _) => Tint();
        return sky;
    }

    /// <summary>A whole page for a calm moment: sky, the valley along the bottom, and what is said on top.</summary>
    public static Panel Behind(Control content)
    {
        var land = Band(moves: true, sides: false);
        (land.Height, land.VerticalAlignment) = (230, Avalonia.Layout.VerticalAlignment.Bottom);
        return new Panel { Children = { Sky(fadesBelow: false), land, content } };
    }
}
