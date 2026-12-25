using System.Net;
using System.Text;
using System.Text.RegularExpressions;

namespace Stanley.Localization.Tests;

/// <summary>A text the source puts through the UI's language: its catalogue key, where it is, and whether it's a counted phrase.</summary>
public sealed record SourceString(string Key, string File, bool IsPlural);

/// <summary>
/// Reads the source for the texts it shows (docs/localisation.md §6): <c>T("...")</c>, <c>Tc</c>, <c>Tn</c>
/// and <c>N("...")</c> in C#, <c>{l:T '...'}</c> in XAML - and the XAML texts that don't go through it yet.
/// Shared by the guard-rail tests of every area.
/// </summary>
public static partial class SourceStrings
{
    /// <summary>The repository's root: the folder with <c>Stanley.slnx</c>, found from where the tests run.</summary>
    public static string Root { get; } = FindRoot();

    private static string FindRoot()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir != null; dir = dir.Parent)
        {
            if (File.Exists(Path.Combine(dir.FullName, "Stanley.slnx")))
                return dir.FullName;
        }
        throw new InvalidOperationException("Stanley.slnx not found above " + AppContext.BaseDirectory);
    }

    /// <summary>A path under the root, with forward slashes on every system.</summary>
    public static string Relative(string path) => Path.GetRelativePath(Root, path).Replace('\\', '/');

    /// <summary>The source files with <paramref name="extension"/> under <paramref name="directory"/> (relative to the root), build output left out.</summary>
    public static IEnumerable<string> Files(string directory, string extension) =>
        Directory.EnumerateFiles(Path.Combine(Root, directory), "*" + extension, SearchOption.AllDirectories)
            .Where(f => !Relative(f).Contains("/obj/", StringComparison.Ordinal) && !Relative(f).Contains("/bin/", StringComparison.Ordinal))
            .Order(StringComparer.Ordinal);

    /// <summary>Every text <paramref name="directory"/>'s C# and XAML put through the UI's language, and the names in the library's data (<see cref="LibraryNames"/>).</summary>
    public static IReadOnlyList<SourceString> In(string directory) =>
    [
        .. Files(directory, ".cs").SelectMany(f => InCSharp(File.ReadAllText(f), Relative(f))),
        .. Files(directory, ".axaml").SelectMany(f => InXaml(File.ReadAllText(f), Relative(f))),
        .. LibraryNames.In(directory)
    ];

    // ---------------------------------------------------------------- C#

    private const string Literal = """
        "((?:[^"\\]|\\.)*)"
        """;

    [GeneratedRegex(@"(?<![\w.])(?:Loc\.)?[TN]\(\s*" + Literal, RegexOptions.IgnorePatternWhitespace)]
    private static partial Regex PlainCall();

    [GeneratedRegex(@"(?<![\w.])(?:Loc\.)?Tc\(\s*" + Literal + @"\s*,\s*" + Literal, RegexOptions.IgnorePatternWhitespace)]
    private static partial Regex ContextCall();

    [GeneratedRegex(@"(?<![\w.])(?:Loc\.)?Tn\([^""]*?,\s*" + Literal + @"\s*,\s*" + Literal, RegexOptions.IgnorePatternWhitespace)]
    private static partial Regex PluralCall();

    /// <summary>The keys of the <c>T</c>, <c>N</c>, <c>Tc</c> and <c>Tn</c> calls in C# source. Only a plain <c>"..."</c> literal is seen - which is why the text has to be one.</summary>
    public static IEnumerable<SourceString> InCSharp(string source, string file)
    {
        source = CommentLine().Replace(source, ""); // an example in a comment isn't a text anyone sees
        foreach (Match m in PlainCall().Matches(source))
            yield return new(UnescapeCSharp(m.Groups[1].Value), file, false);
        foreach (Match m in ContextCall().Matches(source))
            yield return new(Catalogue.Key(UnescapeCSharp(m.Groups[2].Value), UnescapeCSharp(m.Groups[1].Value)), file, false);
        foreach (Match m in PluralCall().Matches(source))
            yield return new(UnescapeCSharp(m.Groups[1].Value), file, true);
    }

    [GeneratedRegex(@"^\s*//.*$", RegexOptions.Multiline)]
    private static partial Regex CommentLine();

    private static string UnescapeCSharp(string literal)
    {
        var text = new StringBuilder(literal.Length);
        for (var i = 0; i < literal.Length; i++)
        {
            if (literal[i] != '\\' || i + 1 == literal.Length)
            {
                text.Append(literal[i]);
                continue;
            }
            var next = literal[++i];
            switch (next)
            {
                case 'n': text.Append('\n'); break;
                case 't': text.Append('\t'); break;
                case 'r': text.Append('\r'); break;
                case '0': text.Append('\0'); break;
                case 'u' when i + 4 < literal.Length:
                    text.Append((char)Convert.ToInt32(literal.Substring(i + 1, 4), 16));
                    i += 4;
                    break;
                default: text.Append(next); break;
            }
        }
        return text.ToString();
    }

    [GeneratedRegex(@"\bstatic\b[^;(){}=]*(?:\{\s*get;\s*\}\s*)?=(?!>)[^;]*?(?<![\w.])(?:Loc\.)?T[nc]?\(\s*""")]
    private static partial Regex StaticInitializer();

    /// <summary>
    /// Static fields and properties whose initializer translates: read once, whenever the type is first used,
    /// so in the wrong language if that's before the language is set - or for good in a test's.
    /// </summary>
    public static IEnumerable<string> TranslatedStatics(string source) =>
        StaticInitializer().Matches(CommentLine().Replace(source, "")).Select(m => m.Value.Split('\n')[0].Trim());

    // ---------------------------------------------------------------- XAML

    [GeneratedRegex(@"\{l:T\s+'((?:[^'\\]|\\.)*)'(?:\s*,\s*Context=([^}\s,']+|'[^']*'))?\s*\}")]
    private static partial Regex Extension();

    [GeneratedRegex(@"\{l:T\b")]
    private static partial Regex AnyExtension();

    /// <summary>The keys of the <c>{l:T '...'}</c> uses in XAML source.</summary>
    public static IEnumerable<SourceString> InXaml(string source, string file)
    {
        foreach (Match m in Extension().Matches(source))
        {
            var context = m.Groups[2].Success ? m.Groups[2].Value.Trim('\'') : null;
            yield return new(Catalogue.Key(UnescapeMarkup(WebUtility.HtmlDecode(m.Groups[1].Value)), context), file, false);
        }
    }

    /// <summary>How many <c>{l:T</c> in <paramref name="source"/> aren't written the one way the scanner reads: <c>{l:T 'text'}</c> or <c>{l:T 'text', Context=word}</c>.</summary>
    public static int UnreadableExtensions(string source) => AnyExtension().Count(source) - Extension().Count(source);

    private static string UnescapeMarkup(string text) => MarkupEscape().Replace(text, "$1");

    [GeneratedRegex(@"\\(.)", RegexOptions.Singleline)]
    private static partial Regex MarkupEscape();

    /// <summary>The attributes whose value a user reads.</summary>
    public static readonly string[] TextAttributes =
    [
        "Text", "Content", "Header", "ToolTip.Tip", "Watermark", "PlaceholderText", "AutomationProperties.Name",
        "AutomationProperties.HelpText", "Title", "Label", "NoneLabel", "MoreLabel", "Description", "OnContent", "OffContent"
    ];

    [GeneratedRegex(@"<!--.*?-->", RegexOptions.Singleline)]
    private static partial Regex Comment();

    [GeneratedRegex(@"(?<![\w.:])([\w.]+)=""([^""{][^""]*)""")]
    private static partial Regex LiteralAttribute();

    [GeneratedRegex(@"<Setter\s+Property=""([\w.]+)""\s+Value=""([^""{][^""]*)""")]
    private static partial Regex LiteralSetter();

    [GeneratedRegex(@"StringFormat='((?:[^'\\]|\\.)*)'")]
    private static partial Regex LiteralFormat();

    [GeneratedRegex(@">([^<>{}]+)<")]
    private static partial Regex ElementText();

    [GeneratedRegex(@"\{[^}]*\}")]
    private static partial Regex Placeholder();

    [GeneratedRegex(@"\p{L}{2}")]
    private static partial Regex Word();

    /// <summary>
    /// The texts in XAML source a user reads that are written straight in it rather than through <c>{l:T}</c>:
    /// literal text attributes (<see cref="TextAttributes"/>, on an element or in a Setter), a binding's
    /// <c>StringFormat</c> with words in it, and text between tags. Something with no letter in it (a "+", "100%") isn't text to translate.
    /// </summary>
    public static IReadOnlyList<string> LiteralsInXaml(string source)
    {
        source = Comment().Replace(source, "");
        var found = new List<string>();
        foreach (Match m in LiteralAttribute().Matches(source))
        {
            if (TextAttributes.Contains(m.Groups[1].Value) && HasLetter(m.Groups[2].Value))
                found.Add($"{m.Groups[1].Value}=\"{m.Groups[2].Value}\"");
        }
        foreach (Match m in LiteralSetter().Matches(source))
        {
            if (TextAttributes.Contains(m.Groups[1].Value) && HasLetter(m.Groups[2].Value))
                found.Add($"Setter {m.Groups[1].Value}=\"{m.Groups[2].Value}\"");
        }
        foreach (Match m in LiteralFormat().Matches(source))
        {
            if (HasLetter(Placeholder().Replace(m.Groups[1].Value, "")))
                found.Add(m.Value);
        }
        foreach (Match m in ElementText().Matches(source))
        {
            // Two letters together make a word; path data between tags ("M9,3 V8 H14 Z") never has them.
            if (Word().IsMatch(WebUtility.HtmlDecode(m.Groups[1].Value)))
                found.Add(m.Groups[1].Value.Trim());
        }
        return found;
    }

    private static bool HasLetter(string xmlText) => WebUtility.HtmlDecode(xmlText).Any(char.IsLetter);
}
