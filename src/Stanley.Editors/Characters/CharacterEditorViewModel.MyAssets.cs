namespace Stanley.Editors;

public sealed partial class CharacterEditorViewModel
{
    /// <summary>This character's entry in the Characters pane, which knows how it stands to My Assets - for the bar at the top of the stage.</summary>
    public CharacterItem? Item { get; internal set; }
}
