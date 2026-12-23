using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Styling;

namespace Stanley.App.HeadlessTests;

/// <summary>
/// Stanley's own colours can be read: every pair of them used as words on a background meets
/// WCAG AA (4.5:1), and what's only a mark or an icon 3:1, in the light theme and the dark one
/// (docs/accessibility.md §5). A new brush that carries text gets a line here.
/// </summary>
[Collection("Page Editor Tests")]
public class AccessibilityContrastTests
{
    private const string Ribbon = "SystemControlBackgroundChromeMediumLowBrush";

    /// <summary>What's drawn on what: a brush's key or a colour, on a background that may have tints laid over it (last on top).</summary>
    public static TheoryData<string, string, string[], double> Pairs()
    {
        var data = new TheoryData<string, string, string[], double>();
        void Text(string what, string foreground, params string[] background) => data.Add(what, foreground, background, 4.5);
        void Mark(string what, string foreground, params string[] background) => data.Add(what, foreground, background, 3.0);

        // The ribbon's contextual tab headings, on the ribbon and on their own tint of it.
        Text("Panel tab", "StanleyPanelTextBrush", Ribbon);
        Text("Bubble tab", "StanleyBubbleTextBrush", Ribbon, "#1FF58A07");
        Text("Character tab", "StanleyCharacterTextBrush", Ribbon, "#1A2E9E5B");
        Text("Shape tab", "StanleyShapeTextBrush", Ribbon, "#1A8E44AD");
        Text("Lettering tab", "StanleyLetteringTextBrush", Ribbon, "#1A117A9C");
        Text("Group label", "StanleyGroupLabelBrush", Ribbon);
        Text("Tab header", "StanleyTabHeaderBrush", Ribbon);
        // Messages: the status bar's, the File view's, the inspector's.
        Text("Problem in the status bar", "StanleyErrorBrush", Ribbon);
        Text("Problem in the File view", "StanleyErrorBrush", "StanleyBackstageBrush");
        Text("Notice in the File view", "StanleySuccessBrush", "StanleyBackstageBrush");
        Text("Problem in the inspector", "StanleyErrorBrush", "StanleyInspectorBrush");
        Text("Notice in the inspector", "StanleySuccessBrush", "StanleyInspectorBrush");
        // The title bar.
        Text("Title bar", "#FFFFFF", "StanleyChromeBrush");
        Text("Title bar, hovered", "#FFFFFF", "StanleyChromeHoverBrush");
        Text("Title bar, checked", "#FFFFFF", "StanleyChromeCheckedBrush");
        Text("Problem in the title bar", "#FFE3E3", "StanleyChromeBrush");
        // Buttons that can't be undone.
        Text("Danger button", "#FFFFFF", "StanleyDangerBrush");
        Text("Danger button, hovered", "#FFFFFF", "StanleyDangerHoverBrush");
        Text("Danger button, pressed", "#FFFFFF", "StanleyDangerPressedBrush");
        // Selection.
        Text("On the selection colour", "StanleyOnSelectionBrush", "StanleySelectionBrush");
        Text("Selected layer's name", "StanleySelectionBrush", Ribbon, "StanleySelectedTintBrush");
        Text("Selected layer's name, hovered", "StanleySelectionBrush", Ribbon, "StanleySelectedHoverTintBrush");
        // The canvas layout.
        Text("Inspector label", "StanleyCanvasMutedTextBrush", "StanleyInspectorBrush");
        Text("Top bar label", "StanleyCanvasMutedTextBrush", "StanleyCanvasBarBrush");
        Text("Label on a hovered row", "StanleyCanvasMutedTextBrush", "StanleyCanvasHoverBrush");
        // Marks and icons.
        Mark("Chosen item's frame and tick", "StanleySelectionBrush", "StanleyInspectorBrush");
        Mark("Chosen item's frame on the ribbon", "StanleySelectionBrush", Ribbon);
        Mark("Chosen item's frame in the File view", "StanleySelectionBrush", "StanleyBackstageBrush");
        return data;
    }

    [Theory]
    [MemberData(nameof(Pairs))]
    public void Stanleys_colours_can_be_read_in_both_themes(string what, string foreground, string[] background, double needed)
    {
        foreach (var theme in new[] { ThemeVariant.Light, ThemeVariant.Dark })
        {
            var behind = Colors.White;
            foreach (var layer in background)
                behind = Over(Colour(layer, theme), behind);
            var ratio = Contrast(Over(Colour(foreground, theme), behind), behind);
            Assert.True(ratio >= needed, $"{what}, {theme}: {foreground} on {string.Join(" + ", background)} is {ratio:0.00}:1, needs {needed}:1");
        }
    }

    [Theory]
    [InlineData("#000000", "#FFFFFF", 21.0)]
    [InlineData("#777777", "#FFFFFF", 4.48)]
    [InlineData("#FFFFFF", "#1E5AA8", 6.81)]
    public void Contrast_is_worked_out_as_WCAG_does(string a, string b, double expected) =>
        Assert.Equal(expected, Contrast(Color.Parse(a), Color.Parse(b)), 0.05);

    private static Color Colour(string keyOrColour, ThemeVariant theme)
    {
        if (keyOrColour.StartsWith('#'))
            return Color.Parse(keyOrColour);
        Assert.True(Application.Current!.TryGetResource(keyOrColour, theme, out var found), $"No resource called {keyOrColour}.");
        return found switch
        {
            ISolidColorBrush brush => Color.FromArgb((byte)Math.Round(brush.Color.A * brush.Opacity), brush.Color.R, brush.Color.G, brush.Color.B),
            Color colour => colour,
            _ => throw new InvalidOperationException($"{keyOrColour} isn't a plain colour.")
        };
    }

    /// <summary><paramref name="top"/> laid over an opaque <paramref name="under"/>.</summary>
    private static Color Over(Color top, Color under)
    {
        var a = top.A / 255.0;
        byte Mix(byte t, byte u) => (byte)Math.Round(t * a + u * (1 - a));
        return Color.FromRgb(Mix(top.R, under.R), Mix(top.G, under.G), Mix(top.B, under.B));
    }

    public static double Contrast(Color a, Color b)
    {
        var (la, lb) = (Luminance(a), Luminance(b));
        return (Math.Max(la, lb) + 0.05) / (Math.Min(la, lb) + 0.05);
    }

    private static double Luminance(Color colour)
    {
        static double Channel(byte value)
        {
            var c = value / 255.0;
            return c <= 0.03928 ? c / 12.92 : Math.Pow((c + 0.055) / 1.055, 2.4);
        }
        return 0.2126 * Channel(colour.R) + 0.7152 * Channel(colour.G) + 0.0722 * Channel(colour.B);
    }
}
