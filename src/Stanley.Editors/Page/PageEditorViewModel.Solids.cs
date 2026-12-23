using CommunityToolkit.Mvvm.Input;
using Stanley.Editing;
using Stanley.Editing.Abstractions;
using Stanley.ProjectModel.Geometry;
using Stanley.ProjectModel.Issues;
using static Stanley.Localization.Loc;

namespace Stanley.Editors;

/// <summary>
/// 3D shapes (issue #137, docs/solid-shapes.md): one drawing tool for all of them, with the kind it
/// draws, and the selected one's kind and viewing angle. Their fill, outline and layer are any
/// shape's (<see cref="CurrentShapeStyle"/>, <see cref="CurrentElementLayer"/>).
/// </summary>
public sealed partial class PageEditorViewModel
{
    /// <summary>Size of a 3D shape placed with a click rather than a drag, in mm each way - so a box starts as a cube and a sphere round.</summary>
    public const double DefaultSolidSizeMm = 25;

    private SolidKind _newSolidKind;
    private SolidView _newSolidView = SolidView.AboveRight;

    private void InitializeSolidCommands()
    {
        UseSolidToolCommand = new RelayCommand<SolidKind>(kind =>
        {
            _newSolidKind = kind;
            Tool = PageEditorTool.Solid;
        });
        SetSolidKindCommand = new RelayCommand<SolidKind>(kind =>
        {
            _newSolidKind = kind;
            EditSelectedSolid(solid => solid with { Shape = kind });
        });
        SetSolidViewCommand = new RelayCommand<SolidView>(view =>
        {
            _newSolidView = view;
            EditSelectedSolid(solid => solid with { View = view });
        });
        ConvertSolidCommand = new RelayCommand(ConvertSelectedSolid, () => HasSelectedSolid);
    }

    /// <summary>Picks up the 3D shape tool, drawing that kind.</summary>
    public IRelayCommand<SolidKind> UseSolidToolCommand { get; private set; } = null!;

    /// <summary>Makes the selected 3D shape - or the next one - a box, a cylinder...; it keeps its size, angle and colours.</summary>
    public IRelayCommand<SolidKind> SetSolidKindCommand { get; private set; } = null!;

    /// <summary>Looks at the selected 3D shape - or the next one - from another angle, as Front / Side does for a character.</summary>
    public IRelayCommand<SolidView> SetSolidViewCommand { get; private set; } = null!;

    /// <summary>Takes the selected 3D shape down to a group of ordinary shapes that looks the same.</summary>
    public IRelayCommand ConvertSolidCommand { get; private set; } = null!;

    public bool IsSolidTool { get => Tool == PageEditorTool.Solid; set => SetToolFlag(PageEditorTool.Solid, value); }

    public SolidElement? SelectedSolid => SelectedElement as SolidElement;
    public bool HasSelectedSolid => SelectedSolid is not null;

    /// <summary>There's a kind and an angle to choose: a 3D shape is selected, or its tool is in hand.</summary>
    public bool IsSolidContext => HasSelectedSolid || IsSolidTool;

    /// <summary>The kind the 3D shape tool draws.</summary>
    public SolidKind NewSolidKind => _newSolidKind;

    /// <summary>The selected 3D shape's kind, or the next one's.</summary>
    public SolidKind CurrentSolidKind => SelectedSolid?.Shape ?? _newSolidKind;

    /// <summary>The angle the selected 3D shape is seen from, or the next one will be, as drawn: a round one has fewer.</summary>
    public SolidView CurrentSolidView => SolidShapes.Shown(CurrentSolidKind, SelectedSolid?.View ?? _newSolidView);

    public string SolidKindName => T(SolidChoices.Name(CurrentSolidKind));

    public IReadOnlyList<SolidKindChoice> SolidKindChoices =>
        Enum.GetValues<SolidKind>().Select(kind => new SolidKindChoice(kind, kind == CurrentSolidKind)).ToList();

    public IReadOnlyList<SolidViewChoice> SolidViewChoices =>
        SolidShapes.Views(CurrentSolidKind).Select(view => new SolidViewChoice(CurrentSolidKind, view, view == CurrentSolidView)).ToList();

    private object? _solidKey;

    /// <summary>Raised apart from the other things about a selected element: the kind and angle buttons are built anew each time, which a change of colour is no reason for.</summary>
    private void RaiseSolidChanged()
    {
        var key = (HasSelectedSolid, Tool, _newSolidKind, CurrentSolidKind, CurrentSolidView);
        if (Equals(key, _solidKey))
            return;
        _solidKey = key;
        OnPropertyChanged(nameof(NewSolidKind));
        OnPropertyChanged(nameof(CurrentSolidKind));
        OnPropertyChanged(nameof(CurrentSolidView));
        OnPropertyChanged(nameof(SolidKindName));
        OnPropertyChanged(nameof(SolidKindChoices));
        OnPropertyChanged(nameof(SolidViewChoices));
        OnPropertyChanged(nameof(IsSolidContext)); // the inspector's title follows it
        OnPropertyChanged(nameof(Hint)); // it names the kind
    }

    private void EditSelectedSolid(Func<SolidElement, SolidElement> change)
    {
        if (SelectedSolid is { } solid && _selectedPanelId is { } panelId && change(solid) != solid)
            Apply(EditElementInPanel(Working, panelId, _selectedElementIndex, e => EditResult<PanelElement>.Success(e is SolidElement current ? change(current) : e)));
        RaiseElementDerivedChanged();
    }

    private void ConvertSelectedSolid()
    {
        if (SelectedSolid is null || _selectedPanelId is not { } panelId)
            return;
        var index = _selectedElementIndex;
        Apply(EditElementInPanel(Working, panelId, index, e => e is SolidElement solid
            ? EditResult<PanelElement>.Success(SolidEditing.ToShapes(solid))
            : EditResult<PanelElement>.Failure(T("That isn't a 3D shape."))));
        SelectElement(panelId, index);
    }
}
