using Stanley.ProjectModel.Geometry;
using static Stanley.Localization.Loc;
namespace Stanley.Editors;

/// <summary>A skin colour the ribbon offers as a one-click swatch.</summary>
public sealed record SkinSwatch(string Name, ColorValue Color)
{
	/// <summary>The colour's name in the UI's language, for its tooltip.</summary>
	public string Label => T(Name);

	public Avalonia.Media.IBrush Brush { get; } = new Avalonia.Media.SolidColorBrush(Avalonia.Media.Color.Parse(Color.Hex));
}