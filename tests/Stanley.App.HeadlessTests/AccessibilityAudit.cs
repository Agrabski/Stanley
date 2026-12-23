using Avalonia;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.LogicalTree;
using Avalonia.VisualTree;

namespace Stanley.App.HeadlessTests;

/// <summary>
/// What a screen reader would be told about the controls under a root: walks the visual tree
/// and asks each interactive control's automation peer for its name, the way AT-SPI, UI
/// Automation and NSAccessibility do. See docs/accessibility.md.
/// </summary>
internal static class AccessibilityAudit
{
    /// <summary>Whether <paramref name="control"/> is something a person operates, so must say what it is.</summary>
    public static bool IsInteractive(Control control) => control switch
    {
        // Parts of another control's template speak through that control - but a text box is where the keyboard really is.
        TextBox => true,
        { TemplatedParent: not null } => false,
        Button or SplitButton or ToggleSwitch or MenuItem or ComboBox or Slider or NumericUpDown or ListBoxItem or TabItem or TreeViewItem => true,
        _ => false
    };

    /// <summary>The name its automation peer gives <paramref name="control"/>; empty if none.</summary>
    public static string NameOf(Control control) => ControlAutomationPeer.CreatePeerForElement(control).GetName() ?? "";

    /// <summary>Whether <paramref name="name"/> says anything: not empty, and not a type's name, which is what a peer makes of content that isn't text.</summary>
    public static bool IsName(string name) =>
        !string.IsNullOrWhiteSpace(name) && !name.StartsWith("Avalonia.", StringComparison.Ordinal) && !name.StartsWith("Stanley.", StringComparison.Ordinal)
        && !name.StartsWith("System.", StringComparison.Ordinal) && !name.StartsWith("Dock.", StringComparison.Ordinal);

    /// <summary>Every interactive control on screen under <paramref name="root"/> that has no name, described well enough to find it.</summary>
    public static List<string> Unnamed(Visual root, string where) =>
        [.. root.GetVisualDescendants().OfType<Control>()
            .Where(c => IsInteractive(c) && c.IsEffectivelyVisible && !IsName(NameOf(c)))
            .Select(c => $"{where}: {Describe(c)}")];

    public static int CountInteractive(Visual root) =>
        root.GetVisualDescendants().OfType<Control>().Count(c => IsInteractive(c) && c.IsEffectivelyVisible);

    /// <summary>The control's type, its name or classes, the view it's in and what it's bound to.</summary>
    public static string Describe(Control control)
    {
        var owner = control.GetLogicalAncestors().OfType<UserControl>().FirstOrDefault()?.GetType().Name
            ?? control.GetVisualAncestors().OfType<UserControl>().FirstOrDefault()?.GetType().Name ?? "?";
        var tip = ToolTip.GetTip(control) is { } t ? $" tip=\"{t}\"" : "";
        var context = control.DataContext is { } dc && control.DataContext != (control.Parent as Control)?.DataContext ? $" data={dc.GetType().Name}" : "";
        var templated = control.TemplatedParent is { } parent ? $" in {parent.GetType().Name}" : "";
        return $"{control.GetType().Name} {(control.Name is { } n ? "#" + n : "")}{string.Join("", control.Classes.Where(c => !c.StartsWith(':')).Select(c => "." + c))} [{owner}{templated}]{tip}{context}";
    }
}
