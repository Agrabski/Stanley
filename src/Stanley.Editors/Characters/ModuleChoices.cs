using Avalonia.Media;
using Stanley.ProjectModel.Characters;
using Stanley.ProjectModel.Geometry;
using Stanley.StickerLibrary;
using static Stanley.Localization.Loc;

namespace Stanley.Editors;

/// <summary>One creature preset in the Shapes tab's gallery, previewed as this character (its colours and what it wears) built that way.</summary>
public sealed record CreaturePresetChoice(CreaturePreset Preset, CharacterDefinition Preview, bool IsCurrent)
{
    public string Name => T(Preset.Name);

    public string Tip => IsCurrent
        ? T("{0} - built this way now; click a part on the stage to change it", Name)
        : T("Build them as {0} - colours and what they wear stay; every part stays editable", Name);
}

/// <summary>
/// One of the four parts on the Shapes tab: a click picks it for the Module tab, or - when
/// the character hasn't got it - puts the library's default back on.
/// </summary>
/// <param name="Icon">What the button draws: the part's own outline (flipped as it's worn), a limb's tube, or nothing for a missing part.</param>
/// <param name="Aspect">The icon's width over its height.</param>
public sealed record ModulePartChoice(ModulePart Part, bool IsPresent, bool IsSelected, ModuleShape? Icon, double Aspect, IBrush Fill)
{
    public string Label => ModuleNames.Label(Part);

    public bool IsMissing => !IsPresent;

    public string Tip => IsPresent
        ? IsSelected
            ? Part.IsLimb() ? T("The {0} - picked; change them on the {1} tab", ModuleNames.Noun(Part), Label) : T("The {0} - picked; change it on the {1} tab", ModuleNames.Noun(Part), Label)
            : Part.IsLimb() ? T("Pick the {0} to change them (or click them on the character)", ModuleNames.Noun(Part)) : T("Pick the {0} to change it (or click it on the character)", ModuleNames.Noun(Part))
        : Part.IsLimb() ? T("Add {0} - the library's default, to change as you like", ModuleNames.Noun(Part)) : T("Add a {0} - the library's default, to change as you like", ModuleNames.Noun(Part));
}

/// <summary>
/// A shape gallery on the Module tab - a head's or torso's outline, a limb's hand or foot, or
/// one of its pieces: the current shape (for the dropdown's face) and the choices by category.
/// </summary>
/// <param name="Label">The gallery's name: "Shape", "Hand", "Foot", "Upper", "Lower".</param>
/// <param name="Current">The current shape's name, "Round" / "Capsule" for none, or "Your own" for an edited one.</param>
/// <param name="Pick">What a choice's click runs, with the choice.</param>
public sealed record ModuleShapeGallery(string Label, string Current, ModuleShape? CurrentShape, double Aspect, IBrush Fill, IReadOnlyList<ModuleShapeSection> Sections, string Tip,
    System.Windows.Input.ICommand Pick);

/// <summary>One category of a shape gallery: Organic, Geometric or Abstract, or the other part's shapes.</summary>
public sealed record ModuleShapeSection(string Label, IReadOnlyList<ModuleShapeChoice> Choices);

/// <summary>
/// A shape on offer: a library shape (<paramref name="Library"/>), one kept in My Assets
/// (<paramref name="Kept"/>, the gallery's My shapes), or none - a limb's own round end or a
/// plain capsule piece. <paramref name="Icon"/> is what the button draws.
/// </summary>
public sealed record ModuleShapeChoice(string Label, ModulePart Part, LimbPiece? Piece, LibraryShape? Library, ModuleShape Icon, double Aspect, IBrush Fill, bool IsCurrent, string Tip,
    Stanley.ProjectModel.Objects.ShapeAsset? Kept = null);

/// <summary>A limb style on the Module tab (Tube, Taper, Pieces, Stick).</summary>
public sealed record LimbStyleChoice(LimbStyle Style, bool IsCurrent)
{
    public string Label => Style switch
    {
        LimbStyle.Tube => T("Tube"),
        LimbStyle.Taper => Tc("limb", "Taper"),
        LimbStyle.Pieces => Tc("limb", "Pieces"),
        _ => T("Stick")
    };

    public string Tip => Style switch
    {
        LimbStyle.Tube => T("A round tube, as thick all the way"),
        LimbStyle.Taper => T("A tube thinning towards the end - set how much with Taper"),
        LimbStyle.Pieces => T("Two pieces, one each side of the bend - pick their shapes"),
        _ => T("A thin line, like a stick figure's")
    };
}

/// <summary>How parts and their colours are named to the user.</summary>
internal static class ModuleNames
{
    public static string Title(ModulePart part) => part switch
    {
        ModulePart.Head => N("Head"),
        ModulePart.Torso => N("Torso"),
        ModulePart.Arms => N("Arms"),
        _ => N("Legs")
    };

    /// <summary>The part's name as the user reads it, in the UI's language; <see cref="Title"/> is the English one colour slots are named from.</summary>
    public static string Label(ModulePart part) => T(Title(part));

    /// <summary>The part's name inside a sentence, in the UI's language: "head", "torso", "arms", "legs".</summary>
    public static string Noun(ModulePart part) => part switch
    {
        ModulePart.Head => T("head"),
        ModulePart.Torso => T("torso"),
        ModulePart.Arms => T("arms"),
        _ => T("legs")
    };

    /// <summary>"the head", "the arms": the part as a sentence names it on its own.</summary>
    public static string The(ModulePart part) => part switch
    {
        ModulePart.Head => T("the head"),
        ModulePart.Torso => T("the torso"),
        ModulePart.Arms => T("the arms"),
        _ => T("the legs")
    };

    /// <summary>The colour slot a part gets when it's given a colour of its own (docs/shape-characters.md §4.1).</summary>
    public static string ColorSlot(ModulePart part) => "body" + Title(part);

    /// <summary>The part a colour slot of <see cref="ColorSlot"/>'s colours, or null.</summary>
    public static ModulePart? PartOfColorSlot(string slot) =>
        ModuleParts.All.Cast<ModulePart?>().FirstOrDefault(p => ColorSlot(p!.Value) == slot);

    public static IBrush Brush(ColorValue color) => new SolidColorBrush(Color.Parse(ColorSwatchChoice.ColorHex(color)));
}
