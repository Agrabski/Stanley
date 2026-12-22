using Avalonia.Input;
using Stanley.ProjectModel.Objects;

namespace Stanley.Editors;

/// <summary>The drag-and-drop payload of tiles dragged onto a pack on File › My Assets: a line for each, its kind and id.</summary>
public static class AssetDrag
{
    public static readonly DataFormat<string> Format = DataFormat.CreateStringApplicationFormat("stanley-asset");

    public static string Write(IEnumerable<AssetPackMember> members) => string.Join('\n', members.Select(m => $"{m.Kind} {m.Id}"));

    public static IReadOnlyList<AssetPackMember> Read(string? text) =>
        (text ?? "").Split('\n').Select(line => line.Split(' ')).Where(parts => parts.Length == 2)
            .Select(parts => Enum.TryParse<AssetKind>(parts[0], out var kind) ? new AssetPackMember(kind, parts[1]) : null)
            .OfType<AssetPackMember>().ToList();
}
