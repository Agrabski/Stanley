using Avalonia.Controls;
using Avalonia.Threading;

namespace Stanley.Editors;

/// <summary>The selected generated plant: its kind, fullness and colours, and Shuffle. See ScenerySection.axaml.</summary>
public partial class ScenerySection : UserControl
{
    public ScenerySection()
    {
        InitializeComponent();
        // Posted: a button runs its command after its Click event, and a closed flyout's have lost it.
        SceneryKindGallery.AddHandler(Button.ClickEvent, (_, _) => Dispatcher.UIThread.Post(() => SceneryKindButton.Flyout?.Hide()));
    }
}
