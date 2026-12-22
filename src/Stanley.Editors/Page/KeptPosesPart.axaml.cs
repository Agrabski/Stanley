using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.LogicalTree;
using Avalonia.Threading;

namespace Stanley.Editors;

/// <summary>The poses kept in My Assets, and keeping the selected character's. See KeptPosesPart.axaml.</summary>
public partial class KeptPosesPart : UserControl
{
    public KeptPosesPart()
    {
        InitializeComponent();
        // Picking a pose closes the flyout, as picking a ready-made one does - after the
        // button has run its command (see CharacterSection).
        KeptPoses.AddHandler(Button.ClickEvent, (_, _) => Dispatcher.UIThread.Post(() => this.FindLogicalAncestorOfType<Popup>()?.Close()));
    }
}
