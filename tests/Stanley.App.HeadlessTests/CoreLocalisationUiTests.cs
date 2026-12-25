using Avalonia.Controls;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Stanley.App.Documents;
using Stanley.Localization;

namespace Stanley.App.HeadlessTests;

/// <summary>
/// The names that come from under the UI - layouts, templates (Stanley.Editing), read through the core's
/// catalogue (docs/localisation.md) - where the window shows them in Polish.
/// </summary>
[Collection("Page Editor Tests")]
public sealed class CoreLocalisationUiTests
{
    private static IEnumerable<string> Texts(Control root) =>
        root.GetVisualDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible).Select(t => t.Text ?? "");

    [Fact]
    public void File_New_names_its_layouts_and_templates_in_Polish()
    {
        using var polish = Loc.Scope(Languages.Polish);
        var window = CanvasLayoutHarness.Open(layout: InterfaceLayout.Ribbon);
        window.ViewModel.ShowBackstage(BackstagePage.New);
        Dispatcher.UIThread.RunJobs();
        var backstage = window.GetVisualDescendants().OfType<Backstage>().Single();

        var texts = Texts(backstage).ToList();
        Assert.Contains("Trzy rzędy", texts);
        Assert.Contains("Dziewięć kadrów", texts);
        Assert.Contains("Pasek codzienny", texts);
        Assert.Contains("Do przewijania", texts);
        Assert.DoesNotContain("Daily strip", texts);
        // The tile's name is made from the English, whatever the language: it's how the tile is found.
        var daily = backstage.GetVisualDescendants().OfType<Button>().Single(b => b.Name == "TemplateDailyStrip");
        Assert.Equal("Cztery kadry w rzędzie, jak w codziennym pasku z gazety.", ToolTip.GetTip(daily));
        window.Close();
    }
}
