using Stanley.ProjectModel.Bubbles;
using Stanley.ProjectModel.Characters;
using Stanley.ProjectModel.Issues;
using static Stanley.Localization.Loc;

namespace Stanley.Editors;

/// <summary>The words the Layers pane uses for things that have no name of their own: what a layer is, and a glimpse of what it says.</summary>
public static class LayerLabels
{
    /// <summary>The longest stretch of someone's lettering shown on a row.</summary>
    public const int MaxTextChars = 28;

    public static string Panel(int number) => T("Panel {0}", number);

    /// <summary>A thought cloud; numbered only when the page has several.</summary>
    public static string Cloud(int number, int clouds) => clouds > 1 ? T("Thought cloud {0}", number) : T("Thought cloud");

    public static string PanelDetail(int layers) => layers switch
    {
        0 => T("empty"),
        _ => Tn(layers, "{0} layer", "{0} layers")
    };

    public static string BubbleName(BubbleStylePreset style) => style switch
    {
        BubbleStylePreset.Shout => T("Shout bubble"),
        BubbleStylePreset.Whisper => T("Whisper bubble"),
        BubbleStylePreset.Thought => T("Thought bubble"),
        BubbleStylePreset.Radio => T("Radio bubble"),
        BubbleStylePreset.Caption => T("Caption box"),
        BubbleStylePreset.Burst => T("Burst bubble"),
        BubbleStylePreset.Wobbly => T("Wobbly bubble"),
        _ => T("Speech bubble")
    };

    public static string BubbleIcon(BubbleStylePreset style) => style switch
    {
        BubbleStylePreset.Shout => "ShoutIcon",
        BubbleStylePreset.Whisper => "WhisperIcon",
        BubbleStylePreset.Thought => "ThoughtIcon",
        BubbleStylePreset.Radio => "RadioBubbleIcon",
        BubbleStylePreset.Caption => "CaptionIcon",
        BubbleStylePreset.Burst => "BurstIcon",
        BubbleStylePreset.Wobbly => "WobblyIcon",
        _ => "SpeechIcon"
    };

    public static string ElementName(PanelElement element) => element switch
    {
        ShapeElement { Closed: true } => T("Shape"),
        ShapeElement => T("Line"),
        TextElement => T("Text"),
        PictureElement => T("Picture"),
        SpeedLinesElement => T("Speed lines"),
        SolidElement solid => T(SolidChoices.Name(solid.Shape)),
        GroupElement { Recipe: { } recipe } => T(GeneratorNames.Of(recipe)),
        GroupElement => Tc("noun", "Group"),
        FaceElement face => FaceName(face),
        LimbElement { Part: LimbPart.Arm } => T("Arm"),
        LimbElement => T("Leg"),
        _ => T("Drawing")
    };

    /// <summary>A single feature by its own name, anything more is a face.</summary>
    private static string FaceName(FaceElement face) => face.Features is not { Count: 1 } only ? T("Face")
        : face.OneEye is not null ? T("Eye")
        : FaceElement.Slots.Contains(only.Keys.First()) ? T(StickerSlots.Get(only.Keys.First()).Label) : T("Face");

    public static string ElementIcon(PanelElement element) => element switch
    {
        ShapeElement { Closed: true } => "RectangleIcon",
        ShapeElement => "LineIcon",
        TextElement => "TextIcon",
        PictureElement => "BackgroundIcon",
        SpeedLinesElement => "SpeedLinesIcon",
        SolidElement => "SolidIcon",
        GroupElement { Recipe: not null } => "SceneryIcon",
        GroupElement => "DuplicateIcon",
        FaceElement => "FaceIcon",
        LimbElement => "LimbIcon",
        _ => "PenIcon"
    };

    /// <summary>What to say about an element beyond its name: a text's words, how many things a group holds.</summary>
    public static string ElementDetail(PanelElement element) => element switch
    {
        TextElement text => Preview(text.Text),
        GroupElement { Recipe: not null } => "",
        GroupElement group => Tn(group.Children.Count, "{0} item", "{0} items"),
        _ => ""
    };

    /// <summary>What fills the panel behind everything.</summary>
    public static string BackgroundDetail(PanelBackground? background) => background switch
    {
        null => T("plain paper"),
        InlineBackground => T("Picture"),
        _ => DrawingPalette.Backgrounds.FirstOrDefault(b => Equals(b.Background, background)) is { } choice ? T(choice.Name) : T("Custom")
    };

    /// <summary>The first line of <paramref name="text"/>, cut to fit a row; empty for nothing worth showing.</summary>
    public static string Preview(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
            return "";
        var line = text.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).FirstOrDefault() ?? "";
        return line.Length <= MaxTextChars ? line : line[..(MaxTextChars - 1)].TrimEnd() + "…";
    }
}
