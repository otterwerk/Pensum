using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Styling;

namespace Pensum;

/// <summary>The P that is a chamomile: bloom, stalk and leaf.</summary>
internal sealed class Mark : Control
{
    public Mark(double size) => (Width, Height, VerticalAlignment) = (size, size, Avalonia.Layout.VerticalAlignment.Center);

    public override void Render(DrawingContext context)
    {
        var dark = ActualThemeVariant == ThemeVariant.Dark;
        var (bloom, leaf) = (Look.Paint(dark ? "#A192DC" : "#8A78C6"), Look.Paint(dark ? "#86B89C" : "#6F9F86"));
        using var scale = context.PushTransform(Matrix.CreateScale(Width / 100, Height / 100));
        context.DrawGeometry(leaf, null, Geometry.Parse("M20 38H36V86A8 8 0 0 1 20 86Z"));
        context.DrawGeometry(leaf, null, Geometry.Parse("M40 91C40 77 50 70 66 71C66 84 57 92 40 91Z"));
        context.DrawEllipse(bloom, null, new Point(51, 36), 31, 31);
        for (var petal = 0; petal < 8; petal++)
        {
            using var turn = context.PushTransform(Matrix.CreateRotation(petal * Math.PI / 4) * Matrix.CreateTranslation(51, 36));
            context.DrawEllipse(Brushes.White, null, new Point(0, -14), 5.8, 9);
        }
        context.DrawEllipse(Look.Paint("#F5A623"), null, new Point(51, 36), 8, 8);
    }
}

/// <summary>How full the day or week is: one piece for each item, and what is left.</summary>
internal sealed class Meter : Control
{
    private readonly IReadOnlyList<(string Color, double Hours)> _pieces;
    private readonly double _capacity;

    public Meter(IReadOnlyList<(string Color, double Hours)> pieces, double capacity)
    {
        (_pieces, _capacity, Height) = (pieces, capacity, 16);
        ActualThemeVariantChanged += (_, _) => InvalidateVisual();
    }

    private IBrush Brush(string name) => this.TryFindResource(name, ActualThemeVariant, out var b) && b is IBrush brush ? brush : Brushes.Gray;

    public override void Render(DrawingContext context)
    {
        var all = new Rect(Bounds.Size);
        using var round = context.PushClip(new RoundedRect(all, 8));
        context.FillRectangle(Brush("Bg"), all);
        var total = Math.Max(Math.Max(_capacity, _pieces.Sum(p => p.Hours)), .5);
        var x = 0.0;
        foreach (var (color, hours) in _pieces)
        {
            var width = hours / total * Bounds.Width;
            using (context.PushOpacity(.6))
                context.FillRectangle(Brush(color), new Rect(x, 0, Math.Max(0, width - 2), Bounds.Height));
            x += width;
        }
        // Where the productive hours end, if more is planned
        if (_pieces.Sum(p => p.Hours) > _capacity)
            context.FillRectangle(Brush("Over"), new Rect(_capacity / total * Bounds.Width - 1.5, 0, 3, Bounds.Height));
        context.DrawRectangle(new Pen(Brush("Line")), all, 8);
    }
}

internal static class Otters
{
    private static readonly Dictionary<string, Bitmap> Loaded = [];

    /// <summary>Dockhand's otter, who comes to visit. The kit has him.</summary>
    public static Bitmap Dockmar => OtterArt.Picture("dockmar-sit");

    /// <summary>Feierabend's otter.</summary>
    public static Bitmap Helpmut => OtterArt.Picture("helpmut-sit");

    public static Bitmap Calmilla(string pose)
    {
        if (!Loaded.TryGetValue(pose, out var picture))
            Loaded[pose] = picture = new Bitmap(AssetLoader.Open(new Uri($"avares://Pensum/Assets/Otters/calmilla-{pose}.png")));
        return picture;
    }
}
