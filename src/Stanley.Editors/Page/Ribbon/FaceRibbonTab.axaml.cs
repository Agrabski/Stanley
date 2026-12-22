using Avalonia.Controls;

namespace Stanley.Editors;

/// <summary>The page ribbon's contextual Face tab, for a face on its own; see FaceRibbonTab.axaml. Everything goes through <see cref="PageEditorViewModel"/> commands.</summary>
public partial class FaceRibbonTab : UserControl
{
    public FaceRibbonTab()
    {
        InitializeComponent();
    }
}
