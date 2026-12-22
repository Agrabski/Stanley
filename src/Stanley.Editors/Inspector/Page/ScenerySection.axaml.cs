using Avalonia.Controls;
using Avalonia.Threading;

namespace Stanley.Editors;

/// <summary>The selected generated plant or building: its kind, settings and colours, and Shuffle. See ScenerySection.axaml.</summary>
public partial class ScenerySection : UserControl
{
    public ScenerySection()
    {
        InitializeComponent();
        // Posted: a button runs its command after its Click event, and a closed flyout's have lost it.
        foreach (var button in new[] { SceneryKindButton, BuildingRoofButton, BuildingWallsButton, BuildingWindowsButton })
            ((Control)((Flyout)button.Flyout!).Content!).AddHandler(Button.ClickEvent, (_, _) => Dispatcher.UIThread.Post(() => button.Flyout?.Hide()));
    }
}
