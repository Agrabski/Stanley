using Stanley.ProjectModel.Bubbles;
using Stanley.ProjectModel.Geometry;
using Stanley.ProjectModel.Issues;

namespace Stanley.Editors;

/// <summary>
/// What a screen reader says the page is showing: which page, and what's selected on it, in the
/// Layers pane's words (<see cref="LayerLabels"/>) - "Page 2, Panel 1: Speech bubble “Hello
/// there”, 1 of 3 things". The page is one drawn picture, so this sentence is all a screen
/// reader has of it (docs/accessibility.md §4).
/// </summary>
public static class SelectionSpeech
{
    public static string Describe(PageEditorViewModel editor)
    {
        var page = editor.TabName;
        var document = editor.Working;
        if (editor.CurrentSelectionStop is not { } stop || !document.Panels.TryGetValue(stop.Panel, out var panel))
            return $"{page}, nothing selected, {Count(document.PanelOrder.Count, "panel")}";

        var panelName = PanelName(editor, stop.Panel);
        var things = PanelStack.Order(panel).Where(item => item.IsWhole).Reverse().ToList();
        if (stop.Item is not { } item)
            return $"{page}, {panelName} of {document.PanelOrder.Count}, {(things.Count == 0 ? "empty" : Count(things.Count, "thing"))}";
        if (editor.HasMultiSelection)
            return $"{page}, {panelName}: {editor.SelectionCount} things selected";
        return $"{page}, {panelName}: {ThingName(editor, panel, item)}, {things.IndexOf(item) + 1} of {Count(things.Count, "thing")}";
    }

    /// <summary>
    /// What the status bar is saying beyond its usual hint, to be said after the selection: a
    /// refused edit's reason - in red there, "Problem:" here, since colour says nothing aloud -
    /// or a notice.
    /// </summary>
    public static string Status(PageEditorViewModel editor) =>
        (editor.LastError is { Length: > 0 } problem ? $". {ProblemPrefix}{problem}" : "")
        + (editor.Notice is { Length: > 0 } notice ? $". {notice}" : "");

    /// <summary>What a problem is called aloud, where a sighted person sees red.</summary>
    public const string ProblemPrefix = "Problem: ";

    /// <summary>"Panel 2" or "Thought cloud", numbered as the Layers pane numbers them.</summary>
    public static string PanelName(PageEditorViewModel editor, ProjectModel.Ids.PanelId id)
    {
        var document = editor.Working;
        var clouds = document.PanelOrder.Count(other => document.Panels.TryGetValue(other, out var p) && p.Kind == PanelKind.Cloud);
        int panels = 0, cloudsSoFar = 0;
        foreach (var other in document.PanelOrder)
        {
            if (!document.Panels.TryGetValue(other, out var panel))
                continue;
            var isCloud = panel.Kind == PanelKind.Cloud;
            var name = isCloud ? LayerLabels.Cloud(++cloudsSoFar, clouds) : LayerLabels.Panel(++panels);
            if (other == id)
                return name;
        }
        return LayerLabels.Panel(1);
    }

    /// <summary>A bubble, character or drawing by name, with a glimpse of its words in quotes.</summary>
    public static string ThingName(PageEditorViewModel editor, Panel panel, StackItem item)
    {
        switch (item.Kind)
        {
            case StackKind.Bubble when item.Index < panel.Bubbles.Count:
                var bubble = panel.Bubbles[item.Index];
                return LayerLabels.BubbleName(bubble.Style) + (BubbleJoins.IsJoined(panel.Bubbles, item.Index) ? ", joined" : "") + Quoted(LayerLabels.Preview(bubble.Text));
            case StackKind.Character when item.Index < panel.CharacterInstances.Count:
                return editor.CharacterSnapshot.TryGetValue(panel.CharacterInstances[item.Index].CharacterId, out var character) ? character.Name : "Missing character";
            case StackKind.Element when item.Index < panel.Elements.Count:
                var element = panel.Elements[item.Index];
                var detail = LayerLabels.ElementDetail(element);
                return LayerLabels.ElementName(element) + (element is TextElement ? Quoted(detail) : detail.Length > 0 ? ", " + detail : "");
            default:
                return "Nothing";
        }
    }

    private static string Quoted(string text) => text.Length > 0 ? $" “{text}”" : "";

    private static string Count(int count, string what) => count == 1 ? $"1 {what}" : $"{count} {what}s";
}
