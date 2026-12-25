using System.Globalization;

namespace Stanley.Localization;

/// <summary>
/// The UI's language (docs/localisation.md). Every text a user reads goes through <see cref="T(string)"/>
/// with its English as the key - <c>using static Stanley.Localization.Loc;</c> then <c>T("Delete")</c> - and
/// reads in English wherever the language has no entry for it. English until <see cref="Use(string)"/> says
/// otherwise, which only the app's own start-up does: tests never call it, so they read English on any machine.
/// </summary>
public static class Loc
{
    private static Catalogue s_catalogue = Catalogue.English;
    private static readonly AsyncLocal<Catalogue?> s_scoped = new();

    /// <summary>The translations in use.</summary>
    public static Catalogue Catalogue => s_scoped.Value ?? s_catalogue;

    /// <summary>The language in use: <c>en</c>, <c>pl</c>.</summary>
    public static string Language => Catalogue.Language;

    /// <summary>Sets the language for the whole process, once, before any UI is built: what's already on screen doesn't change.</summary>
    public static void Use(string language) => s_catalogue = Catalogue.Load(language);

    /// <summary>
    /// The language for the code inside a <c>using</c>, on this thread of execution only - for a test that
    /// looks at the UI in another language without changing it for the tests running beside it.
    /// </summary>
    public static IDisposable Scope(string language) => Scope(Catalogue.Load(language));

    /// <inheritdoc cref="Scope(string)"/>
    public static IDisposable Scope(Catalogue catalogue)
    {
        var previous = s_scoped.Value;
        s_scoped.Value = catalogue;
        return new Restore(previous);
    }

    /// <summary><paramref name="english"/> in the UI's language. Pass a literal: the catalogues are checked against the source.</summary>
    public static string T(string english) => Catalogue.Translate(english);

    /// <summary><paramref name="english"/> in the UI's language, its <c>{0}</c>, <c>{1}</c>... then filled in: <c>T("Saved to {0}", path)</c>.</summary>
    public static string T(string english, params object?[] args) => Format(Catalogue.Translate(english), args);

    /// <summary>
    /// A short word that translates differently by where it stands - <c>Tc("verb", "Open")</c> (Otwórz)
    /// beside <c>Tc("state", "Open")</c> (Otwarty). Its catalogue key is <c>"verb::Open"</c>.
    /// </summary>
    public static string Tc(string context, string english) => Catalogue.Translate(english, context);

    /// <inheritdoc cref="Tc(string, string)"/>
    public static string Tc(string context, string english, params object?[] args) => Format(Catalogue.Translate(english, context), args);

    /// <summary>
    /// A counted phrase: <c>Tn(pages, "{0} page", "{0} pages")</c>. <c>{0}</c> is the count and any
    /// <paramref name="args"/> follow as <c>{1}</c>, <c>{2}</c>... The catalogue's entry, under the singular, has
    /// one form per plural form of the language (Polish: "{0} strona", "{0} strony", "{0} stron").
    /// </summary>
    public static string Tn(long count, string one, string other, params object?[] args) =>
        Format(Catalogue.Plural(count, one, other), [count, .. args]);

    /// <summary>
    /// Marks <paramref name="english"/> as a text for the catalogues and returns it as it is: for a name or
    /// phrase kept in English where it's written - in a static table, or handed to something that logs it too -
    /// and put through <see cref="T(string)"/> where it's shown.
    /// </summary>
    public static string N(string english) => english;

    /// <summary>A date and time as the UI's language writes them briefly: 23.12.2026 14:05 in Polish.</summary>
    public static string ShortDateTime(DateTime at) => at.ToString(Catalogue.Language == Languages.Polish ? "dd.MM.yyyy HH:mm" : "g", CultureInfo.InvariantCulture);

    private static string Format(string text, object?[] args)
    {
        try
        {
            return string.Format(Catalogue.Numbers, text, args);
        }
        catch (FormatException)
        {
            return text; // a translation with a placeholder too many: show it raw rather than fail
        }
    }

    private sealed class Restore(Catalogue? previous) : IDisposable
    {
        public void Dispose() => s_scoped.Value = previous;
    }
}
