using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Layout;
using Avalonia.Markup.Xaml.MarkupExtensions;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using Avalonia.Styling;
using Pensum.Core;

namespace Pensum;

/// <summary>Colours, fonts and the few controls everything is built from. Lavender with sage, and evening purple in the dark.</summary>
internal static class Look
{
    public static readonly FontFamily Text = new("avares://Pensum/Assets/Fonts#Figtree");
    public static readonly FontFamily Head = new("avares://Pensum/Assets/Fonts#Nunito");

    internal static readonly Dictionary<string, (string Light, string Dark)> Palette = new()
    {
        ["Bg"] = ("#FFFFFF", "#211D30"),
        ["Page"] = ("#FAF7F2", "#14111F"),
        ["Ink"] = ("#2C2742", "#EEEBF7"),
        ["Dim"] = ("#635D78", "#B0A9C6"),
        ["Line"] = ("#E3DDEE", "#393350"),
        ["Soft"] = ("#F6F3FB", "#2A253C"),
        ["Field"] = ("#8D86A3", "#7D759A"),
        ["Accent"] = ("#5B4B8A", "#C5B9F0"),
        ["Go"] = ("#5B4B8A", "#6F5DAB"),
        ["GoOver"] = ("#6F5DAB", "#7F6CC0"),
        ["Edge"] = ("#8A78C6", "#9283CC"),
        ["Stopped"] = ("#FFF3DD", "#3B3327"),
        ["Mist"] = ("#E8E2F5", "#2F2947"),
        ["Over"] = ("#B4533C", "#FF9C86"),
        // The valley behind the date and the calm moments.
        ["ValleySky"] = ("#EFEAF8", "#241E3C"),
        ["ValleyFar"] = ("#D5CBEC", "#3A3260"),
        ["ValleyNear"] = ("#A9CBB4", "#2F4A45"),
        ["ValleyGround"] = ("#8DB79C", "#243B37"),
        ["ValleySun"] = ("#F5B94B", "#A192DC"),
        ["Petal"] = ("#FFFFFF", "#EDEAF6"),
        ["Stem"] = ("#5E8A70", "#4F7560"),
        // The colours you can give a list.
        ["ListRed"] = ("#D1495B", "#E8808E"),
        ["ListAmber"] = ("#B97A0C", "#EDB45A"),
        ["ListGreen"] = ("#2F9468", "#72CBA3"),
        ["ListTeal"] = ("#128893", "#63CBD3"),
        ["ListBlue"] = ("#2670BF", "#7DB7EE"),
        ["ListLavender"] = ("#7D68C4", "#B9A4F0"),
        ["ListPink"] = ("#B84D88", "#E796C2"),
        ["ListGrey"] = ("#6B7080", "#A9AFBE"),
        ["Story"] = ("#0A8FBD", "#6CC4E0"),
        ["Bug"] = ("#C4293B", "#F0808C"),
        ["Task"] = ("#A07C08", "#E0BE55"),
        ["TestCase"] = ("#57606A", "#A9B2BD"),
        ["Review"] = ("#2F9468", "#72CBA3"),
        ["Thought"] = ("#C98A1B", "#EDB45A"),
        ["Other"] = ("#7A5BC0", "#B9A4F0"),
    };

    public static IBrush Paint(string color) => new ImmutableSolidColorBrush(Color.Parse(color));

    public static void Apply(Application app)
    {
        ResourceDictionary light = [], dark = [];
        foreach (var (name, (l, d)) in Palette)
            (light[name], dark[name]) = (Paint(l), Paint(d));
        // The Fluent theme's own controls in the same colours
        foreach (var (key, name) in new[]
        {
            ("ButtonBackground", "Bg"), ("ButtonBackgroundPointerOver", "Mist"), ("ButtonBackgroundPressed", "Line"), ("ButtonBackgroundDisabled", "Bg"),
            ("ButtonBorderBrush", "Line"), ("ButtonBorderBrushPointerOver", "Edge"), ("ButtonBorderBrushPressed", "Edge"),
            ("ButtonForeground", "Ink"), ("ButtonForegroundPointerOver", "Ink"), ("ButtonForegroundPressed", "Ink"),
            ("TextControlBackground", "Bg"), ("TextControlBackgroundPointerOver", "Bg"), ("TextControlBackgroundFocused", "Bg"),
            ("TextControlBorderBrush", "Field"), ("TextControlBorderBrushFocused", "Edge"), ("ComboBoxBorderBrush", "Field"),
            ("TextControlForeground", "Ink"), ("TextControlForegroundPointerOver", "Ink"), ("TextControlForegroundFocused", "Ink"),
            ("TextControlPlaceholderForeground", "Dim"), ("TextControlPlaceholderForegroundPointerOver", "Dim"), ("TextControlPlaceholderForegroundFocused", "Dim"),
            ("FlyoutPresenterBackground", "Bg"), ("FlyoutBorderThemeBrush", "Line"),
        })
            (light[key], dark[key]) = (light[name], dark[name]);
        app.Resources.ThemeDictionaries[ThemeVariant.Light] = light;
        app.Resources.ThemeDictionaries[ThemeVariant.Dark] = dark;
        app.Resources["SystemAccentColor"] = Color.Parse("#6F5DAB");
        app.Resources["ContentControlThemeFontFamily"] = Text; // popups are not inside a window
        app.Resources["ControlCornerRadius"] = new CornerRadius(9);
        app.Resources["OverlayCornerRadius"] = new CornerRadius(12);

        app.Styles.Add(new Style(x => x.Is<Window>()) { Setters = { new Setter(Window.FontFamilyProperty, Text), new Setter(Window.FontSizeProperty, 15d) } });
        app.Styles.Add(new Style(x => x.OfType<Button>()) { Setters = { new Setter(Layoutable.MinHeightProperty, 36d), new Setter(Avalonia.Controls.Button.PaddingProperty, new Thickness(13, 5)), new Setter(Avalonia.Controls.Button.BorderThicknessProperty, new Thickness(1)) } });
        app.Styles.Add(new Style(x => x.OfType<TextBox>()) { Setters = { new Setter(Layoutable.MinHeightProperty, 38d), new Setter(TextBox.VerticalContentAlignmentProperty, VerticalAlignment.Center) } });
        // Focus mode: the top bar steps back until you need it.
        app.Styles.Add(new Style(x => x.Is<Control>().Class("dim")) { Setters = { new Setter(Visual.OpacityProperty, .2) } });
        foreach (var state in new[] { ":pointerover", ":focus-within" })
            app.Styles.Add(new Style(x => x.Is<Control>().Class("dim").Class(state)) { Setters = { new Setter(Visual.OpacityProperty, 1d) } });
        // Buttons of a backlog row wait until you point at it.
        app.Styles.Add(new Style(x => x.OfType<StackPanel>().Class("act")) { Setters = { new Setter(Visual.OpacityProperty, 0d) } });
        foreach (var state in new[] { ":pointerover", ":focus-within" })
            app.Styles.Add(new Style(x => x.OfType<Border>().Class("line").Class(state).Descendant().OfType<StackPanel>().Class("act")) { Setters = { new Setter(Visual.OpacityProperty, 1d) } });
        app.Styles.Add(new Style(x => x.OfType<Border>().Class("line")) { Setters = { new Setter(Border.BackgroundProperty, Brushes.Transparent) } });
        app.Styles.Add(new Style(x => x.OfType<Border>().Class("line").Class(":pointerover")) { Setters = { new Setter(Border.BackgroundProperty, new DynamicResourceExtension("Soft")) } });
        TitleColors(app);
        app.ActualThemeVariantChanged += (_, _) => TitleColors(app);
    }

    private static void TitleColors(Application app)
    {
        var dark = app.ActualThemeVariant == ThemeVariant.Dark;
        TitleBar.Style(app, Paint(dark ? Palette["Ink"].Dark : Palette["Ink"].Light), Paint("#22808080"), Paint("#18808080"));
    }

    /// <summary>Binds a brush property to one of the colours above.</summary>
    public static T Paint<T>(this T control, AvaloniaProperty property, string color) where T : Control
    {
        control[!property] = new DynamicResourceExtension(color);
        return control;
    }

    /// <summary>What a screen reader says.</summary>
    public static T Say<T>(this T control, string text) where T : Control
    {
        AutomationProperties.SetName(control, text);
        return control;
    }

    public static TextBlock Label(string text, double size = 15, FontWeight weight = FontWeight.Normal, string color = "Ink") =>
        new TextBlock { Text = text, FontSize = size, FontWeight = weight, TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center }.Paint(TextBlock.ForegroundProperty, color);

    public static TextBlock Heading(string text, double size) => new TextBlock { Text = text, FontSize = size, FontFamily = Head, FontWeight = FontWeight.ExtraBold, TextWrapping = TextWrapping.Wrap }.Paint(TextBlock.ForegroundProperty, "Ink");

    public static Button Button(string name, object content, Action click, bool main = false)
    {
        var button = new Button { Name = name, Content = content, HorizontalContentAlignment = HorizontalAlignment.Center, VerticalContentAlignment = VerticalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        if (main)
        {
            button.Paint(Avalonia.Controls.Button.BackgroundProperty, "Go");
            button.Foreground = Brushes.White;
            button.Classes.Add("accent");
        }
        button.Click += (_, _) => click();
        return button;
    }

    /// <summary>A button that looks like text.</summary>
    public static Button Plain(string name, object content, Action click)
    {
        var button = Button(name, content, click);
        (button.Background, button.BorderThickness, button.HorizontalContentAlignment) = (Brushes.Transparent, new(0), HorizontalAlignment.Left);
        return button;
    }

    public static StackPanel Row(double spacing, params Control[] children)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = spacing };
        row.Children.AddRange(children);
        return row;
    }

    public static StackPanel Column(double spacing, params Control[] children)
    {
        var column = new StackPanel { Spacing = spacing };
        column.Children.AddRange(children);
        return column;
    }

    public static Border Card(Control content, string background = "Bg", string border = "Line", double radius = 11) =>
        new Border { Child = content, CornerRadius = new(radius), BorderThickness = new(1), Padding = new(12, 8) }
            .Paint(Border.BackgroundProperty, background).Paint(Border.BorderBrushProperty, border);

    public static string Name(Kind kind) => kind switch
    {
        Kind.Story => Texts.T("User story", "User Story"), Kind.Bug => "Bug", Kind.Task => Texts.T("Task", "Aufgabe"),
        Kind.TestCase => Texts.T("Test case", "Testfall"), Kind.Review => "Review", Kind.Thought => Texts.T("My thought", "Mein Gedanke"), _ => "Item",
    };

    private static string Icon(Kind kind) => kind switch
    {
        Kind.Story => "M8 4C6 3 4 3 2 4V13C4 12 6 12 8 13C10 12 12 12 14 13V4C12 3 10 3 8 4V13",
        Kind.Bug => "M5 7A3 3 0 0 1 11 7V10A3 3 0 0 1 5 10ZM5 8H2M14 8H11M5 11L3 13M11 11L13 13M5.5 5L4 3M10.5 5L12 3",
        Kind.Task => "M3 3H13V14H3ZM6 2H10V4H6ZM5.5 9L7.5 11L11 7",
        Kind.TestCase => "M6 2H10M7 2V6L3.5 13A1 1 0 0 0 4.5 14H11.5A1 1 0 0 0 12.5 13L9 6V2M5.5 10H10.5",
        Kind.Other => "M3 2.5H13V13.5H3ZM5.5 6H10.5M5.5 9.5H9",
        Kind.Review => "M1.5 8C4 3.5 12 3.5 14.5 8C12 12.5 4 12.5 1.5 8ZM8 6.2A1.8 1.8 0 1 0 8 9.8A1.8 1.8 0 1 0 8 6.2",
        _ => "M8 2A4.2 4.2 0 0 1 10.5 9.5V11.5H5.5V9.5A4.2 4.2 0 0 1 8 2M6 14H10",
    };

    /// <summary>The sign of a kind of item on a pale square of its colour.</summary>
    public static Control Sign(Kind kind)
    {
        var path = new Avalonia.Controls.Shapes.Path { Data = Geometry.Parse(Icon(kind)), StrokeThickness = 1.4, Width = 16, Height = 16, StrokeJoin = PenLineJoin.Round, StrokeLineCap = PenLineCap.Round }
            .Paint(Shape.StrokeProperty, kind.ToString());
        var back = new Border { CornerRadius = new(7), Opacity = .16 }.Paint(Border.BackgroundProperty, kind.ToString());
        return new Panel { Width = 26, Height = 26, VerticalAlignment = VerticalAlignment.Center, Children = { back, new Border { Child = path, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center } } }.Say(Name(kind));
    }
}
