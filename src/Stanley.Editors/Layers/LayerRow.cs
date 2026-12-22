using Avalonia;
using Avalonia.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Stanley.ProjectModel.Characters;
using Stanley.ProjectModel.Ids;

namespace Stanley.Editors;

/// <summary>What a row of the Layers pane stands for.</summary>
public enum LayerRowKind
{
    /// <summary>A panel - or a thought cloud - of the page: the header its layers sit under.</summary>
    Panel,
    Bubble,
    Character,
    /// <summary>A drawn shape, text, picture, speed lines or group.</summary>
    Element,
    /// <summary>What fills the panel behind everything: always the last row of its panel, never movable.</summary>
    Background
}

/// <summary>
/// One row of the Layers pane. Rows keep where they point as a panel plus an index into one of
/// the panel's lists - the same addressing the editor's selection uses - and are rebuilt
/// whenever the page changes, so an index is never stale by the time it's clicked.
/// </summary>
public sealed class LayerRow : ObservableObject
{
    private bool _isSelected;
    private bool _isDragged;
    private bool _showDropLine;

    public LayerRow(LayerRowKind kind, PanelId panelId, int index, string label, string detail, string iconKey)
    {
        Kind = kind;
        PanelId = panelId;
        Index = index;
        Label = label;
        Detail = detail;
        IconKey = iconKey;
    }

    public LayerRowKind Kind { get; }

    public PanelId PanelId { get; }

    /// <summary>Which bubble, character or element of the panel this is; -1 for a panel or its background.</summary>
    public int Index { get; }

    /// <summary>For a character's row: the limb lifted out of it this row stands for (docs/limb-layers.md); null for the character itself.</summary>
    public BodyPart? Part { get; init; }

    public bool IsLimb => Part is not null;

    /// <summary>Joins a lifted limb on to its body again, which takes its row away; null for every other row.</summary>
    public IRelayCommand? PutBackCommand { get; init; }

    public string Label { get; }

    /// <summary>The quieter second line: what a bubble says, what a group holds. Empty for none.</summary>
    public string Detail { get; }

    /// <summary>The name of an icon geometry in the app's resources (<see cref="IconKeyConverter"/>).</summary>
    public string IconKey { get; }

    public bool IsPanel => Kind == LayerRowKind.Panel;

    public bool HasDetail => Detail.Length > 0;

    /// <summary>A panel's header stands out from the layers under it.</summary>
    public FontWeight LabelWeight => IsPanel ? FontWeight.SemiBold : FontWeight.Normal;

    /// <summary>Indents what sits under a panel's header, and a limb a step further: it's part of a character.</summary>
    public Thickness Indent => IsPanel ? default : new Thickness(IsLimb ? 38 : 22, 0, 0, 0);

    /// <summary>Whether a panel row is open, showing its layers.</summary>
    public bool IsExpanded { get; init; }

    /// <summary>Opens or closes a panel row; null for the rows that don't open.</summary>
    public IRelayCommand? ToggleCommand { get; init; }

    /// <summary>Whether this is part of what's selected on the page.</summary>
    public bool IsSelected
    {
        get => _isSelected;
        set => SetProperty(ref _isSelected, value);
    }

    /// <summary>A bubble, character or drawing: what can be dragged to another place in its panel's stack. Panels keep their reading order, and a background is always at the back.</summary>
    public bool IsLayer => Kind is LayerRowKind.Bubble or LayerRowKind.Character or LayerRowKind.Element;

    /// <summary>Being dragged to another place in the list; it fades while it is.</summary>
    public bool IsDragged
    {
        get => _isDragged;
        set => SetProperty(ref _isDragged, value);
    }

    /// <summary>The layer being dragged would land just above this row: a line shows where.</summary>
    public bool ShowDropLine
    {
        get => _showDropLine;
        set => SetProperty(ref _showDropLine, value);
    }

    public string Tip => HasDetail ? $"{Label} - {Detail}" : Label;
}
