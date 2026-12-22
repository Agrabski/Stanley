using System.Text.Json.Serialization;
using Stanley.ProjectModel.Backgrounds;
using Stanley.ProjectModel.Characters;
using Stanley.ProjectModel.Issues;
using Stanley.ProjectModel.Objects;
using Stanley.ProjectModel.Poses;
using Stanley.ProjectModel.Props;

namespace Stanley.ProjectModel.Serialization;

/// <summary>
/// Source-generated serialization metadata for every JSON file the project format
/// writes, so no part of (de)serialization relies on runtime reflection - required for
/// NativeAOT. Property ordering/casing here is a starting point only; the actual
/// git-friendliness conventions (alphabetical keys, indent, trailing newline) are
/// applied on top by <see cref="ProjectJsonOptions"/>.
/// Metadata only: the generator's other half, ready-made writers for each type, writes keys in
/// declaration order whatever <see cref="ProjectJsonOptions"/> says, and the serializer picks them
/// up for a list once some value in it was the first thing written.
/// </summary>
[JsonSourceGenerationOptions(
    GenerationMode = JsonSourceGenerationMode.Metadata,
    WriteIndented = true,
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull)]
[JsonSerializable(typeof(SeriesManifest))]
[JsonSerializable(typeof(CharacterDefinition))]
[JsonSerializable(typeof(CharacterRevision))]
[JsonSerializable(typeof(Sticker))]
[JsonSerializable(typeof(ModuleShape))]
[JsonSerializable(typeof(CharacterInstanceOverrides))]
[JsonSerializable(typeof(Pose))]
[JsonSerializable(typeof(Prop))]
[JsonSerializable(typeof(Background))]
[JsonSerializable(typeof(BackgroundRevision))]
[JsonSerializable(typeof(Issue))]
[JsonSerializable(typeof(Page))]
[JsonSerializable(typeof(Panel))]
[JsonSerializable(typeof(ObjectGroup))]
[JsonSerializable(typeof(AssetPack))]
[JsonSerializable(typeof(ShapeAsset))]
[JsonSerializable(typeof(PatternAsset))]
[JsonSerializable(typeof(BackgroundAsset))]
public sealed partial class StanleyJsonContext : JsonSerializerContext;
