using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Media;
using static Pensum.Core.Texts;
using static Pensum.Look;

namespace Pensum;

/// <summary>The thin signs you can give a list, and their names.</summary>
internal static class ListIcons
{
    private static readonly Dictionary<string, string> Lines = new()
    {
        ["Rocket"] = "M12 3C16 5 18 9 17 14L14 16H10L7 14C6 9 8 5 12 3ZM12 7.4A1.6 1.6 0 1 0 12 10.6A1.6 1.6 0 1 0 12 7.4M7 14L4 17L8 18M17 14L20 17L16 18M11 19V21M13 19V21",
        ["Arrow"] = "M5 12H18M13 6L19 12L13 18",
        ["Person"] = "M12 4A4 4 0 1 0 12 12A4 4 0 1 0 12 4M4 20C5 16 8 14 12 14S19 16 20 20",
        ["Eye"] = "M2 12C2 12 6 6 12 6S22 12 22 12S18 18 12 18S2 12 2 12ZM12 9.5A2.5 2.5 0 1 0 12 14.5A2.5 2.5 0 1 0 12 9.5",
        ["Bulb"] = "M9 17H15M10 20H14M8 13A6 6 0 1 1 16 13C15 14 15 15 15 15H9C9 15 9 14 8 13Z",
        ["Bug"] = "M8 12A4 4 0 0 1 16 12V15A4 4 0 0 1 8 15ZM9 8A3 3 0 0 1 15 8M4 12H8M16 12H20M5 19L8 17M19 19L16 17M5 6L8 9M19 6L16 9",
        ["Star"] = "M12 3L14.6 8.6L20.6 9.3L16.2 13.5L17.4 19.5L12 16.6L6.6 19.5L7.8 13.5L3.4 9.3L9.4 8.6Z",
        ["Flag"] = "M6 21V4M6 5H17L15 9L17 13H6",
        ["Flask"] = "M9 3H15M10 3V9L5 18C4 20 5 21 7 21H17C19 21 20 20 19 18L14 9V3M8 15H16",
    };

    public static Control Draw(string icon, string color, double size = 18)
    {
        var path = new Avalonia.Controls.Shapes.Path { Data = Geometry.Parse(Lines.GetValueOrDefault(icon, Lines["Star"])), StrokeThickness = 1.7, Width = 24, Height = 24, StrokeJoin = PenLineJoin.Round, StrokeLineCap = PenLineCap.Round }
            .Paint(Shape.StrokeProperty, "List" + color);
        return new Viewbox { Width = size, Height = size, Child = path, VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center };
    }

    public static string Name(string icon) => icon switch
    {
        "Rocket" => T("Rocket", "Rakete"), "Arrow" => T("Arrow", "Pfeil"), "Person" => T("Person", "Person"), "Eye" => T("Eye", "Auge"),
        "Bulb" => T("Light bulb", "Glühbirne"), "Bug" => T("Beetle", "Käfer"), "Flag" => T("Flag", "Fahne"), "Flask" => T("Flask", "Kolben"), _ => T("Star", "Stern"),
    };

    public static string ColorName(string color) => color switch
    {
        "Red" => T("Red", "Rot"), "Amber" => T("Amber", "Bernstein"), "Green" => T("Green", "Grün"), "Teal" => T("Teal", "Türkis"),
        "Blue" => T("Blue", "Blau"), "Lavender" => T("Lavender", "Lavendel"), "Pink" => T("Pink", "Rosa"), _ => T("Grey", "Grau"),
    };
}
