using System.Text.Json.Serialization;
using Stanley.ProjectModel.Characters;
using Stanley.ProjectModel.Ids;
using Stanley.ProjectModel.Issues;

namespace Stanley.ProjectModel.Objects;

/// <summary>
/// <c>backgrounds/&lt;id&gt;-slug/</c> in My Assets (docs/asset-packs.md §5, §10.5): what fills a
/// panel - a colour, a gradient or a picture - kept so every comic's Background picker offers
/// it. A picture is in <c>art/</c> beside <c>background.json</c>, named after its content as
/// in a comic. (Unrelated to <see cref="Backgrounds.Background"/>, a comic's locations.)
/// </summary>
public sealed record BackgroundAsset(BackgroundId Id, string Name, PanelBackground Background)
{
    [JsonIgnore]
    public IReadOnlyDictionary<string, ArtFile> ArtFiles { get; init; } = new Dictionary<string, ArtFile>(StringComparer.Ordinal);

    /// <summary>A panel's <paramref name="background"/> with what it shows from the comic's <paramref name="pictures"/>; null if there's nothing to keep: its picture is gone, or it's a reference into the comic.</summary>
    public static BackgroundAsset? From(BackgroundId id, string name, PanelBackground? background, IReadOnlyDictionary<string, ArtFile> pictures) => background switch
    {
        ColorBackground or GradientBackground => new(id, name, background),
        InlineBackground picture when pictures.TryGetValue(picture.ArtFileName, out var file) =>
            new(id, name, picture) { ArtFiles = new Dictionary<string, ArtFile>(StringComparer.Ordinal) { [picture.ArtFileName] = file } },
        _ => null
    };
}
