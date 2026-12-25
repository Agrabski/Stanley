using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Stanley.App.Documents;
using Stanley.Editors;
using Stanley.ProjectModel.Geometry;

namespace Stanley.App.HeadlessTests;

/// <summary>Every control a person operates tells a screen reader what it is, in both layouts (docs/accessibility.md).</summary>
[Collection("Page Editor Tests")]
public class AccessibilityNameTests
{
    /// <summary>
    /// Walks the app through its main states - nothing selected, each kind of thing selected, every
    /// File page, the character editor - opening every ribbon tab, flyout and menu on the way, and
    /// audits each: what has no name, and how many controls were looked at.
    /// </summary>
    internal static (List<string> Unnamed, int Looked, List<string> Names) Audit(InterfaceLayout layout)
    {
        var unnamed = new List<string>();
        var names = new List<string>();
        var seen = new HashSet<Control>();
        var opened = new HashSet<string>();
        var window = CanvasLayoutHarness.Open(layout: layout);
        var editor = window.Editor;

        void Walk(string where)
        {
            Dispatcher.UIThread.RunJobs();
            foreach (var control in window.GetVisualDescendants().OfType<Control>().Where(c => AccessibilityAudit.IsInteractive(c) && c.IsEffectivelyVisible))
            {
                var name = AccessibilityAudit.NameOf(control);
                if (!AccessibilityAudit.IsName(name))
                    unnamed.Add($"{where}: {AccessibilityAudit.Describe(control)}");
                if (seen.Add(control))
                    names.Add($"{name}  <=  {AccessibilityAudit.Describe(control)}");
            }
        }

        // What's behind a button: its flyout, and every submenu in that.
        void OpenFlyouts(string where)
        {
            foreach (var host in window.GetVisualDescendants().OfType<Control>().Where(c => c.IsEffectivelyVisible && c.IsEffectivelyEnabled).ToList())
            {
                var flyout = (host as Button)?.Flyout ?? (host as SplitButton)?.Flyout;
                if (flyout is null || !opened.Add(AccessibilityAudit.Describe(host)) || !host.IsAttachedToVisualTree())
                    continue;
                flyout.ShowAt(host);
                Walk($"{where} › {AccessibilityAudit.NameOf(host)}");
                foreach (var item in window.GetVisualDescendants().OfType<MenuItem>().Where(m => m.ItemCount > 0).ToList())
                {
                    item.Open();
                    Walk($"{where} › {AccessibilityAudit.NameOf(host)} › {AccessibilityAudit.NameOf(item)}");
                    item.Close();
                }
                flyout.Hide();
                Dispatcher.UIThread.RunJobs();
            }
        }

        void Look(string where)
        {
            Dispatcher.UIThread.RunJobs();
            var tabs = window.GetVisualDescendants().OfType<TabControl>().FirstOrDefault(t => t.IsEffectivelyVisible && t.FindAncestorOfType<PageEditorRibbon>() is not null || t.FindAncestorOfType<CharacterEditorRibbon>() is not null);
            if (tabs is null || window.ViewModel.IsBackstageOpen)
            {
                Walk(where);
                if (!window.ViewModel.IsBackstageOpen)
                    OpenFlyouts(where);
                return;
            }
            var first = tabs.SelectedIndex;
            foreach (var tab in tabs.Items.OfType<TabItem>().Where(t => t.IsVisible).ToList())
            {
                tabs.SelectedItem = tab;
                Walk($"{where}, {tab.Header} tab");
                OpenFlyouts($"{where}, {tab.Header} tab");
            }
            tabs.SelectedIndex = first;
        }

        Look("page");
        var panel = editor.Working.PanelOrder[0];
        editor.Select(panel);
        Look("panel");
        editor.AddBubbleToSelectedPanel();
        Look("bubble");
        var created = window.ViewModel.Characters!.CreateCharacter();
        editor.Select(panel, characterIndex: editor.InsertCharacter(created.Id, panel));
        Look("character on the page");
        editor.Tool = PageEditorTool.Rectangle;
        editor.BeginDrawShape(panel);
        editor.UpdateDrawShape(new Point2D(20, 20), new Point2D(60, 50));
        editor.CommitDrawShape();
        Look("shape");
        editor.Select(panel);
        editor.InsertText(default);
        Look("text");
        editor.Select(panel);
        editor.InsertSpeedLinesCommand.Execute(null);
        Look("speed lines");
        editor.Tool = PageEditorTool.Draw;
        Look("pen in hand");
        editor.Tool = PageEditorTool.Select;

        foreach (var page in Enum.GetValues<BackstagePage>())
        {
            window.ViewModel.OpenBackstageCommand.Execute(page);
            Look("File › " + page);
        }
        window.ViewModel.CloseBackstageCommand.Execute(null);

        window.ViewModel.Characters!.NewCharacterCommand.Execute(null);
        Look("character editor");

        window.Close();
        return ([.. unnamed.Distinct()], seen.Count, names);
    }

    [Theory]
    [InlineData(InterfaceLayout.Ribbon)]
    [InlineData(InterfaceLayout.Canvas)]
    public void Every_control_has_a_name(InterfaceLayout layout)
    {
        var (unnamed, looked, names) = Audit(layout);
        if (Environment.GetEnvironmentVariable("STANLEY_A11Y_DUMP") is { Length: > 0 } folder)
            File.WriteAllLines(Path.Combine(folder, $"names-{layout}.txt"), names.Concat(unnamed.Select(u => "UNNAMED " + u)));
        Assert.True(looked > 400, $"only {looked} controls were looked at");
        Assert.True(unnamed.Count == 0, $"{unnamed.Count} of {looked} controls have no name for a screen reader:\n" + string.Join("\n", unnamed));
    }
}
