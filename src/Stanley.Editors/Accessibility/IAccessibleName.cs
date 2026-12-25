namespace Stanley.Editors;

/// <summary>
/// A row's data that knows what a screen reader should call the row - for a list whose items
/// show a picture and little or no text (a page's thumbnail with "3" under it is "Page 3").
/// <see cref="AccessibleNames"/> asks for it. See docs/accessibility.md.
/// </summary>
public interface IAccessibleName
{
    string AccessibleName { get; }
}
