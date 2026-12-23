using static Stanley.Localization.Loc;

namespace Stanley.Editors;

/// <summary>Whether resizing a character takes the rest of its panel along - "Resize together" in the inspector and on the Character tab.</summary>
public sealed partial class PageEditorViewModel
{
    /// <summary>
    /// Off (the default), a corner drag and Bigger / Smaller resize only the character they're
    /// done to; on, everyone in its panel by the same amount. Shift does the other for one drag.
    /// The navigator keeps it the same on every page.
    /// </summary>
    public bool ResizeTogether
    {
        get;
        set
        {
            if (!SetProperty(ref field, value))
                return;
            OnPropertyChanged(nameof(ResizeTogetherHint));
            OnPropertyChanged(nameof(Hint));
        }
    }

    /// <summary>Whether the selected character has anyone in its panel to be resized with.</summary>
    public bool CanResizeTogether => HasSelectedCharacter && SelectedPanel is { CharacterInstances.Count: > 1 };

    public string ResizeTogetherHint => ResizeTogether
        ? T("Dragging a corner resizes everyone in the panel; hold Shift for just this one.")
        : T("Dragging a corner resizes just this one; hold Shift for everyone in the panel.");
}
