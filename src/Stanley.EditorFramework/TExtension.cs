namespace Stanley.Localization;

/// <summary>
/// XAML's <c>T("...")</c> (docs/localisation.md): <c>Content="{l:T 'Delete'}"</c> with
/// <c>xmlns:l="using:Stanley.Localization"</c> reads "Delete" in the UI's language. Read once, when the
/// view is built - the language only ever changes with a restart. A <c>'</c> in the text is written
/// <c>\'</c>, a line break <c>&amp;#x0a;</c>, and a binding's format goes through it too:
/// <c>{Binding Count, StringFormat={l:T 'Page {0}'}}</c>.
/// </summary>
public sealed class TExtension
{
    public TExtension()
    {
    }

    public TExtension(string text) => Text = text;

    /// <summary>The English text, which is also its key in the catalogues.</summary>
    public string Text { get; set; } = "";

    /// <summary>What tells this use of a short word from another that translates differently (<see cref="Loc.Tc(string, string)"/>).</summary>
    public string? Context { get; set; }

    public string ProvideValue(IServiceProvider serviceProvider) => Loc.Catalogue.Translate(Text, Context);
}
