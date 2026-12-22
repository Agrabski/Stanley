namespace Stanley.EditorFramework;

/// <summary>An editor pane whose document can be renamed from its tab: double-click the tab and type, like a spreadsheet's sheet tab.</summary>
public interface IRenamablePane : IEditorPane
{
    /// <summary>The name on the tab. Setting it is one undo step; an empty one is ignored.</summary>
    string TabName { get; set; }
}
