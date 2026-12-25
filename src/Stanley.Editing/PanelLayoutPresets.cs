using static Stanley.Localization.Loc;

namespace Stanley.Editing;

/// <summary>A one-click page layout: rows of equal height, each split into a number of equal-width panels.</summary>
public sealed record PanelLayoutPreset(string Name, IReadOnlyList<int> ColumnsPerRow);

/// <summary>The classic comic page grids, for filling a page in one click before fine-tuning by dragging gutters.</summary>
public static class PanelLayoutPresets
{
    public static IReadOnlyList<PanelLayoutPreset> All { get; } =
    [
        new(N("Splash"), [1]),
        new(N("Two tiers"), [1, 1]),
        new(N("Three tiers"), [1, 1, 1]),
        new(N("Four panels"), [2, 2]),
        new(N("Wide top"), [1, 2]),
        new(N("Wide bottom"), [2, 1]),
        new(N("Five panels"), [2, 1, 2]),
        new(N("Six panels"), [2, 2, 2]),
        new(N("Seven panels"), [2, 3, 2]),
        new(N("Nine panels"), [3, 3, 3]),
    ];
}
