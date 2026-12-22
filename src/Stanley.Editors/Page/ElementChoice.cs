using System.Windows.Input;
using Stanley.ProjectModel.Geometry;
using Stanley.ProjectModel.Issues;

namespace Stanley.Editors;

/// <summary>
/// A tile showing what a click gives (docs/faces-and-limbs.md): a face to insert, a hand for the
/// selected arm, the selected face laughing.
/// </summary>
/// <param name="Name">What the tile is called.</param>
/// <param name="Tip">What clicking it does.</param>
/// <param name="Element">What's drawn on it, scaled to fit; null for "None".</param>
/// <param name="Apply">What a click runs.</param>
/// <param name="IsCurrent">The one the selection has now.</param>
/// <param name="Within">The box to fit into the tile instead of the element's own, so tiles side by side share a scale.</param>
public sealed record ElementChoice(string Name, string Tip, PanelElement? Element, ICommand Apply, bool IsCurrent = false, Rect2D? Within = null);

/// <summary>A labelled row of tiles: one feature's designs, or its expressions.</summary>
public sealed record ElementChoiceRow(string Label, IReadOnlyList<ElementChoice> Choices);

/// <summary>One colour of a face on its own - its eyes', its lips' - and the command that changes it.</summary>
/// <param name="Default">The colour the art is drawn in, which "As drawn" goes back to.</param>
public sealed record FaceColorChoice(string Slot, string Label, string Tip, string Default, ColorValue? Current, ICommand Set);
