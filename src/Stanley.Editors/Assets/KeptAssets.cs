using System.Text.Json;
using System.Text.Json.Nodes;
using Stanley.Editing;
using Stanley.ProjectModel.Characters;
using Stanley.ProjectModel.Geometry;
using Stanley.ProjectModel.Ids;
using Stanley.ProjectModel.Issues;
using Stanley.ProjectModel.Objects;
using Stanley.ProjectModel.Serialization;
using Stanley.ProjectModel.Storage;

namespace Stanley.Editors;

/// <summary>A character as My Assets has it, with its fingerprint.</summary>
public sealed record KeptCharacter(CharacterDefinition Character, string Version)
{
    private string? _essentials;

    /// <summary>The fingerprint without what a comic's save tidies away (<see cref="KeptAssets.Essentials"/>).</summary>
    public string EssentialVersion => _essentials ??= KeptAssets.EssentialVersion(Character);

    public bool Is(string? version) => version != null && (version == Version || version == EssentialVersion);
}

/// <summary>An object group as My Assets has it, with its fingerprint.</summary>
public sealed record KeptGroup(ObjectGroup Group, string Version);

/// <summary>Comparing a comic's copies of kept things with My Assets' (docs/asset-packs.md §7.3).</summary>
public static class KeptAssets
{
    /// <summary>How far apart two numbers of a drawing may be, in mm or degrees, and still be the same: rounding, never anything visible.</summary>
    private const double Tolerance = 0.005;

    // ---------------------------------------------------------------- characters

    /// <summary>
    /// The character without library stickers and pattern tiles that were only tried on. A
    /// comic's save leaves those out, so counting them would make a character look changed just
    /// for having been saved. What a single panel puts on belongs to that comic, not the character.
    /// </summary>
    public static CharacterDefinition Essentials(CharacterDefinition character) => ComicProject.Tidied(character, []);

    public static string EssentialVersion(CharacterDefinition character) => AssetFingerprint.CharacterFingerprint(Essentials(character));

    /// <param name="version">The My Assets version the comic says it last matched.</param>
    public static KeptState StateOf(CharacterDefinition here, string? version, KeptCharacter? there)
    {
        if (there is null)
            return KeptState.NotKept;
        var essentials = EssentialVersion(here);
        var same = essentials == there.EssentialVersion;
        if (same && version is null)
            return KeptState.NotKept; // the same, but this comic isn't following it
        return AssetSync.State(same, version != null,
            changedHere: essentials != version && AssetFingerprint.CharacterFingerprint(here) != version,
            changedThere: !there.Is(version));
    }

    // ---------------------------------------------------------------- object groups

    /// <param name="copy">The comic's own copy from <c>objects/</c>, if it has one: the drawing as it was at the version it records.</param>
    public static KeptState StateOf(GroupElement placed, ObjectGroup? copy, KeptGroup? there, IReadOnlyDictionary<string, ArtFile> pictures)
    {
        if (placed.SourceId is not { } id || there is null)
            return KeptState.NotKept;
        if (IsSameDrawing(placed, there.Group))
            return KeptState.Kept;

        var version = placed.MyAssetsVersion ?? copy?.MyAssetsVersion;
        var basis = copy != null && copy.MyAssetsVersion == version ? copy : null;
        return AssetSync.State(same: false, linked: version != null,
            changedHere: !(basis != null && IsSameDrawing(placed, basis))
                && AssetFingerprint.ObjectGroupFingerprint(ObjectGroupLibrary.FromElement(placed, id, copy?.Name ?? there.Group.Name, pictures)) != version,
            // Only renamed there is no change to the drawing.
            changedThere: there.Version != version && !(basis != null && IsSameDrawing(ObjectGroupLibrary.ToElement(basis), there.Group)));
    }

    /// <summary>
    /// Whether what's on the page is <paramref name="kept"/>, wherever it was put: moved, turned,
    /// in front of or behind the characters, or bigger or smaller all over. Stretched one way
    /// it's a changed drawing.
    /// </summary>
    public static bool IsSameDrawing(GroupElement placed, ObjectGroup kept) => PlacementOf(placed, kept) != null;

    /// <summary>How far <paramref name="kept"/> was turned and how many times bigger it was made to become <paramref name="placed"/>; null if it's another drawing.</summary>
    private static (double Rotation, double Scale)? PlacementOf(GroupElement placed, ObjectGroup kept)
    {
        if (ScaleOf(placed with { Rotation = 0 }, kept) is { } scale)
            return (placed.Rotation, scale);
        // It was already turned when it was kept: the turn is in the kept children.
        return placed.Rotation != 0 && ScaleOf(ElementRotation.HandedDown(placed), kept) is { } asKept ? (0, asKept) : null;
    }

    private static double? ScaleOf(GroupElement upright, ObjectGroup kept)
    {
        if (upright.Children.Count != kept.Children.Count || kept.Children.Count == 0)
            return null;
        // One kept before recipes were is still the same drawing.
        var recipe = upright.Recipe is null || kept.Recipe is null ? null : kept.Recipe;
        upright = upright with { Recipe = recipe is null ? null : upright.Recipe };
        var original = (GroupElement)ElementEditing.SetLayer(ObjectGroupLibrary.ToElement(kept), upright.Layer);

        var (now, was) = (PanelElements.Bounds(upright), PanelElements.Bounds(original));
        var scale = Math.Max(was.Width, was.Height) < 1e-6 ? 1 : was.Width >= was.Height ? now.Width / was.Width : now.Height / was.Height;
        if (!double.IsFinite(scale) || scale <= 0 || Math.Abs(now.Width - was.Width * scale) > 0.02 || Math.Abs(now.Height - was.Height * scale) > 0.02)
            return null;

        if (Math.Abs(scale - 1) < 1e-3)
            return AreSame(upright, original with { Recipe = recipe }) ? 1 : null;
        // Made bigger by its handles, or along with its panel: the two treat lettering differently.
        var resized = ElementEditing.Resize(original, new Rect2D(was.X, was.Y, was.Width * scale, was.Height * scale));
        if (resized.IsValid && AreSame(upright, (GroupElement)resized.Value with { Recipe = recipe }))
            return scale;
        return AreSame(upright, (GroupElement)ElementEditing.Scale(original, new PanelContentScale(scale, 0, 0)) with { Recipe = recipe }) ? scale : null;
    }

    private static bool AreSame(GroupElement a, GroupElement b)
    {
        var id = ObjectGroupId.FromValue("same");
        JsonNode? Node(GroupElement element) =>
            JsonNode.Parse(ProjectJson.Serialize(ObjectGroupLibrary.FromElement(element, id, "", new Dictionary<string, ArtFile>())));
        return NearlyEqual(Node(a), Node(b));
    }

    private static bool NearlyEqual(JsonNode? a, JsonNode? b) => (a, b) switch
    {
        (null, null) => true,
        (JsonObject x, JsonObject y) => x.Count == y.Count && x.All(p => y.TryGetPropertyValue(p.Key, out var other) && NearlyEqual(p.Value, other)),
        (JsonArray x, JsonArray y) => x.Count == y.Count && x.Zip(y).All(p => NearlyEqual(p.First, p.Second)),
        (JsonValue x, JsonValue y) => x.GetValueKind() == JsonValueKind.Number && y.GetValueKind() == JsonValueKind.Number
            ? Math.Abs(x.GetValue<double>() - y.GetValue<double>()) <= Tolerance
            : JsonNode.DeepEquals(x, y),
        _ => false
    };

    /// <summary>
    /// My Assets' version in <paramref name="placed"/>'s place: around the same middle, on the
    /// same side of the characters, turned as much and as many times bigger as this one is of
    /// <paramref name="copy"/> (the version it came from) - or, if that can't be told, to fit the
    /// box it had. It keeps its id, so its place in the panel's stack too.
    /// </summary>
    public static GroupElement InPlaceOf(GroupElement placed, KeptGroup there, ObjectGroup? copy)
    {
        var fresh = (GroupElement)ElementEditing.SetLayer(ObjectGroupLibrary.ToElement(there.Group), placed.Layer);
        var (box, size) = (PanelElements.Bounds(placed), PanelElements.Bounds(fresh));
        var (rotation, scale) = copy != null && PlacementOf(placed, copy) is { } known
            ? known
            : (placed.Rotation, Math.Min(box.Width / Math.Max(size.Width, 1e-6), box.Height / Math.Max(size.Height, 1e-6)));
        if (Math.Abs(scale - 1) >= 1e-3 && ElementEditing.Resize(fresh, new Rect2D(size.X, size.Y, size.Width * scale, size.Height * scale)) is { IsValid: true } resized)
        {
            fresh = (GroupElement)resized.Value;
            size = PanelElements.Bounds(fresh);
        }
        fresh = (GroupElement)ElementEditing.Move(fresh, box.MidX - size.MidX, box.MidY - size.MidY);
        return ObjectGroupLibrary.WithStableIds(fresh, placed.Id.Value) with
        {
            Id = placed.Id,
            Link = placed.Link,
            Rotation = rotation,
            SourceId = there.Group.Id,
            MyAssetsVersion = there.Version
        };
    }
}
