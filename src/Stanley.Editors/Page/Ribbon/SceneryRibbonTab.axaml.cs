using Avalonia.Controls;
using Avalonia.Threading;

namespace Stanley.Editors;

/// <summary>The page ribbon's contextual Scenery tab: the settings of a generated plant or building; see SceneryRibbonTab.axaml. Everything goes through <see cref="PageEditorViewModel"/> commands.</summary>
public partial class SceneryRibbonTab : UserControl
{
    public SceneryRibbonTab()
    {
        InitializeComponent();
        foreach (var button in new[] { SceneryKindButton, BuildingRoofButton, BuildingWallsButton, BuildingWindowsButton })
            ((Control)((Flyout)button.Flyout!).Content!).AddHandler(Button.ClickEvent, (_, _) => Dispatcher.UIThread.Post(() => button.Flyout?.Hide()));
    }
}
