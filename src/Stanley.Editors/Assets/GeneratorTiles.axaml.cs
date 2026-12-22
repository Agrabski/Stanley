using System.Windows.Input;
using Avalonia;
using Avalonia.Controls;

namespace Stanley.Editors;

/// <summary>Tiles of generated drawings (<see cref="GeneratorChoice"/>), each running <see cref="Pick"/> with its choice; see GeneratorTiles.axaml.</summary>
public partial class GeneratorTiles : UserControl
{
    public static readonly StyledProperty<IReadOnlyList<GeneratorChoice>?> ItemsSourceProperty =
        AvaloniaProperty.Register<GeneratorTiles, IReadOnlyList<GeneratorChoice>?>(nameof(ItemsSource));

    public static readonly StyledProperty<ICommand?> PickProperty = AvaloniaProperty.Register<GeneratorTiles, ICommand?>(nameof(Pick));

    public GeneratorTiles()
    {
        InitializeComponent();
    }

    public IReadOnlyList<GeneratorChoice>? ItemsSource { get => GetValue(ItemsSourceProperty); set => SetValue(ItemsSourceProperty, value); }

    public ICommand? Pick { get => GetValue(PickProperty); set => SetValue(PickProperty, value); }
}
