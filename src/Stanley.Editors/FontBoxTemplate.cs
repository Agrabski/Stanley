using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Metadata;

namespace Stanley.Editors;

/// <summary>The font box's two kinds of row (RibbonStyles.axaml, <c>ComboBox.fontBox</c>): a font in its own face, or the heading over a lot of them.</summary>
public sealed class FontBoxTemplate : IDataTemplate
{
    [Content]
    public IDataTemplate? Font { get; set; }

    public IDataTemplate? Heading { get; set; }

    public bool Match(object? data) => data is FontBoxItem;

    public Control? Build(object? param) => (param is FontHeading ? Heading : Font)?.Build(param);
}
