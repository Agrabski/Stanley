using CommunityToolkit.Mvvm.Input;
using Stanley.Editing;
using Stanley.Editing.Abstractions;
using Stanley.ProjectModel.Geometry;
using Stanley.ProjectModel.Issues;

namespace Stanley.Editors;

/// <summary>
/// Rotate (issue #138, docs/rotation.md): the selected character, shape, text, picture or group
/// turned about its middle - by the round handle over it on the page, or Arrange › Rotate.
/// Panels, bubbles and speed lines don't turn.
/// </summary>
public sealed partial class PageEditorViewModel
{
    /// <summary>How close to a right angle a drag has to come to settle on it.</summary>
    private const double RightAnglePullDegrees = 4;

    /// <summary>What Shift keeps a drag to multiples of.</summary>
    private const double ShiftStepDegrees = 15;

    private bool _isRotating;

    private void InitializeRotationCommands()
    {
        RotateRightCommand = new RelayCommand(() => SetRotation(SelectedRotation + 90), () => CanRotate);
        RotateLeftCommand = new RelayCommand(() => SetRotation(SelectedRotation - 90), () => CanRotate);
        StraightenCommand = new RelayCommand(() => SetRotation(0), () => CanRotate && SelectedRotation != 0);
    }

    /// <summary>Arrange › a quarter turn clockwise.</summary>
    public IRelayCommand RotateRightCommand { get; private set; } = null!;

    /// <summary>Arrange › a quarter turn anticlockwise.</summary>
    public IRelayCommand RotateLeftCommand { get; private set; } = null!;

    /// <summary>Arrange › Straighten: upright again.</summary>
    public IRelayCommand StraightenCommand { get; private set; } = null!;

    /// <summary>One thing that can turn is selected: a character, or any element but speed lines.</summary>
    public bool CanRotate => !HasMultiSelection && (HasSelectedCharacter || SelectedElement is { } element && ElementRotation.CanRotate(element));

    /// <summary>How far the selection is turned, in degrees clockwise from upright (-180 to 180). Setting it is one undo step.</summary>
    public double SelectedRotation
    {
        get => SelectedCharacter?.Placement.Rotation ?? SelectedElement?.Rotation ?? 0;
        set
        {
            SetRotation(value);
            OnPropertyChanged(); // 270 typed is -90 kept: the box shows what it became
        }
    }

    /// <summary>The selected character's or element's box, turned with it - what its handles sit on. Null for anything else.</summary>
    public RotatedRect? SelectedFrame =>
        SelectedCharacter is { } character ? CharacterFrame(character)
        : SelectedElement is { } element ? PanelElements.Frame(element)
        : null;

    /// <summary>A placed character's box on the page, turned with it.</summary>
    public RotatedRect CharacterFrame(CharacterInstance instance) => instance.Placement.Frame(InstanceExtent(instance));

    private void SetRotation(double degrees)
    {
        if (!CanRotate || RotatedRect.Normalize(degrees) == SelectedRotation)
            return;
        Apply(WithRotation(Working, degrees));
        RaiseRotationChanged();
    }

    private EditResult<PageDocument> WithRotation(PageDocument document, double degrees) => HasSelectedCharacter
        ? EditCharacterInPanel(document, _selectedPanelId!.Value, _selectedCharacterIndex, c => CharacterPlacementEditing.SetRotation(c, InstanceExtent(c), degrees))
        : EditElementInPanel(document, _selectedPanelId!.Value, _selectedElementIndex, e => EditResult<PanelElement>.Success(ElementRotation.SetRotation(e, degrees)));

    /// <summary>Starts turning the selection by its handle.</summary>
    public void BeginRotate()
    {
        if (!CanRotate)
            return;
        BeginGesture();
        _isRotating = true;
    }

    /// <summary>
    /// Turns the selection to <paramref name="degrees"/>, by whole degrees: <paramref name="step"/>
    /// (Shift) keeps to every 15°, <paramref name="free"/> (Alt) keeps it from settling on the
    /// right angles it otherwise does.
    /// </summary>
    public void UpdateRotate(double degrees, bool step, bool free)
    {
        if (!_isRotating || !IsGestureActive)
            return;
        var rightAngle = Math.Round(degrees / 90) * 90;
        var to = step ? Math.Round(degrees / ShiftStepDegrees) * ShiftStepDegrees
            : !free && SnapEnabled && Math.Abs(degrees - rightAngle) <= RightAnglePullDegrees ? rightAngle
            : Math.Round(degrees);
        UpdateGesture(WithRotation(Committed, to));
        RaiseRotationChanged();
    }

    public void EndRotate(bool commit)
    {
        _isRotating = false;
        EndGesture(commit);
        RaiseRotationChanged();
        OnPropertyChanged(nameof(Hint));
    }

    private void RaiseRotationChanged()
    {
        OnPropertyChanged(nameof(CanRotate));
        OnPropertyChanged(nameof(SelectedRotation));
        RotateRightCommand?.NotifyCanExecuteChanged(); // null while the constructor is still setting up
        RotateLeftCommand?.NotifyCanExecuteChanged();
        StraightenCommand?.NotifyCanExecuteChanged();
    }
}
