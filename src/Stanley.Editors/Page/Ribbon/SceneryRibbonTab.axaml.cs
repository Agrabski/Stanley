using Avalonia.Controls;
using Avalonia.Threading;

namespace Stanley.Editors;

/// <summary>The page ribbon's contextual Scenery tab: a generated plant's settings; see SceneryRibbonTab.axaml. Everything goes through <see cref="PageEditorViewModel"/> commands.</summary>
public partial class SceneryRibbonTab : UserControl
{
    public SceneryRibbonTab()
    {
        InitializeComponent();
        SceneryKindGallery.AddHandler(Button.ClickEvent, (_, _) => Dispatcher.UIThread.Post(() => SceneryKindButton.Flyout?.Hide()));
    }
}
