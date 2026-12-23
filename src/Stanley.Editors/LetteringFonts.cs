using Avalonia;
using Avalonia.Fonts.Inter;
using Avalonia.Media;
using Avalonia.Media.Fonts;
using Avalonia.Platform;
using Stanley.Rendering;
using static Stanley.Localization.Loc;

namespace Stanley.Editors;

/// <summary>
/// The fonts lettering can use, on the Avalonia side: installs the ones Stanley ships with
/// (<see cref="Install"/> - into <see cref="Lettering"/>, which draws the page, and into
/// Avalonia's font manager, so the inline text editor and the font box show them too) and
/// maps a family name to the Avalonia <see cref="FontFamily"/> that looks like what the page
/// draws. Stanley ships <see cref="Inter"/> (the Avalonia.Fonts.Inter package: MIT, the
/// font itself under the SIL Open Font License 1.1) as the default lettering font and a
/// handful of comic lettering fonts (<see cref="BundledFonts"/>), so a comic looks the same
/// on every computer; the fonts the open comic carries with it (<see cref="ComicFonts"/>) and
/// every font installed on the computer are offered beside them (docs/lettering-fonts.md).
/// </summary>
public static class LetteringFonts
{
    /// <summary>The bundled default lettering font.</summary>
    public const string Inter = "Inter";

    private static readonly Uri InterAssets = new("avares://Avalonia.Fonts.Inter/Assets");
    private static readonly FontFamily InterFamily = new("fonts:Inter#Inter");
    private static readonly Uri BundledKey = new("fonts:Stanley");
    private static Uri? _comicKey;
    private static readonly Dictionary<string, Uri> ComicCollections = new(StringComparer.Ordinal); // by what's in them; never taken back from Avalonia
    private static IReadOnlyList<FontBoxItem>? _boxItems;
    private static readonly Lock Gate = new();
    private static bool _installed;
    private static IReadOnlyList<FontChoice>? _choices;

    /// <summary>Registers the bundled fonts with <see cref="Lettering"/> (once; later calls do nothing) - Inter's every weight, as the default.</summary>
    public static void Install()
    {
        lock (Gate)
        {
            if (_installed)
                return;
            _installed = true;
            _choices = null;
        }

        var loader = new StandardAssetLoader(typeof(InterFontCollection).Assembly);
        foreach (var face in loader.GetAssets(InterAssets, null).Where(u => u.AbsolutePath.EndsWith(".ttf", StringComparison.OrdinalIgnoreCase)))
        {
            using var stream = loader.Open(face);
            using var bytes = new MemoryStream();
            stream.CopyTo(bytes);
            Lettering.AddBundledFace(Inter, bytes.ToArray(), isDefault: true);
        }
        BundledFonts.Register();
    }

    /// <summary>Installs the bundled fonts and makes them available to Avalonia's text too (the inline editor, the font box).</summary>
    public static AppBuilder WithLetteringFonts(this AppBuilder builder)
    {
        Install();
        return builder.WithInterFont().ConfigureFonts(fonts => fonts.AddFontCollection(new LetteringFontCollection(BundledKey, BundledFonts.Faces().Select(f => f.Data))));
    }

    /// <summary>
    /// Follows the fonts the open comic carries (<see cref="ComicFonts.Use"/>, which has just given
    /// them to <see cref="Lettering"/>): the font box lists them (its rows are made afresh, also
    /// when the comic has none), and Avalonia's text gets them too, in a collection of that
    /// comic's own.
    /// <para>
    /// A collection given to Avalonia is <b>never taken back</b> (docs/lettering-fonts.md §6):
    /// text set in one of its fonts - a font box's previews, the inline editor, anything in a
    /// window still open - throws out of its next layout pass once the collection is gone
    /// ("Could not create glyphTypeface"), and takes the window with it. The same files (the
    /// same comic opened again, its next issue) share one collection, so they don't pile up.
    /// </para>
    /// </summary>
    internal static void UseComicFonts(IReadOnlyList<byte[]> files)
    {
        lock (Gate)
        {
            _choices = null;
            _boxItems = null;
            _comicKey = null;
        }
        if (Application.Current is null || files.Count == 0)
            return; // no Avalonia text to tell (the command line, unit tests), or nothing to tell it
        try
        {
            using var hash = System.Security.Cryptography.IncrementalHash.CreateHash(System.Security.Cryptography.HashAlgorithmName.SHA256);
            foreach (var file in files)
                hash.AppendData(System.Security.Cryptography.SHA256.HashData(file));
            var content = Convert.ToHexString(hash.GetHashAndReset());

            Uri? key;
            lock (Gate)
                ComicCollections.TryGetValue(content, out key);
            if (key is null)
            {
                key = new Uri($"fonts:StanleyComic{content[..16]}");
                FontManager.Current.AddFontCollection(new LetteringFontCollection(key, files));
            }
            lock (Gate)
            {
                ComicCollections[content] = key;
                _comicKey = key;
            }
        }
        catch (Exception)
        {
            // The page still draws in them (SkiaSharp has them); the inline editor and the previews fall back (Shown).
        }
    }

    /// <summary>What <paramref name="family"/> is drawn in on the page (itself, or the default when this computer lacks it), as an Avalonia font family - one Avalonia can make text in, always (<see cref="Shown"/>).</summary>
    public static FontFamily AvaloniaFamily(string? family)
    {
        var drawn = Lettering.Resolve(family);
        if (string.Equals(drawn, Inter, StringComparison.OrdinalIgnoreCase) && Lettering.IsBundled(Inter))
            return InterFamily;
        if (BundledFonts.Find(drawn) is { } bundled && Lettering.IsBundled(drawn))
            return Shown(new FontFamily($"{BundledKey}#{bundled.Name}"));
        if (Lettering.IsFromComic(drawn))
        {
            Uri? comic;
            lock (Gate)
                comic = _comicKey;
            // Avalonia knows a comic's font by the name the font gives itself, whatever its folder is called.
            return comic is null ? InterFamily : Shown(new FontFamily($"{comic}#{Lettering.Typeface(drawn).FamilyName}"));
        }
        return new FontFamily(drawn); // the computer's own: Avalonia falls back by itself for a name it doesn't know
    }

    /// <summary>
    /// <paramref name="family"/> if Avalonia can really make text in it, the default lettering
    /// font if not. A family in one of our own collections that Avalonia can't make a glyph
    /// typeface for doesn't fall back: it throws from the layout pass of whatever shows it. So
    /// none is handed out unproved - a font file Avalonia couldn't read where SkiaSharp could, a
    /// collection that never got registered. Without an Avalonia application there's no text to
    /// break, and the family is only a name.
    /// </summary>
    private static FontFamily Shown(FontFamily family)
    {
        if (Application.Current is null)
            return family;
        try
        {
            return FontManager.Current.TryGetGlyphTypeface(new Typeface(family), out _) ? family : InterFamily;
        }
        catch (Exception)
        {
            return InterFamily;
        }
    }

    /// <summary>Every font the font box offers: the bundled ones first, then the open comic's own, then the computer's, by name.</summary>
    public static IReadOnlyList<FontChoice> Choices
    {
        get
        {
            lock (Gate)
            {
                if (_choices is not null)
                    return _choices;
                var comic = Lettering.ComicFamilies;
                return _choices = Lettering.BundledFamilies.Select(f => new FontChoice(f, FontSource.Stanley))
                    .Concat(comic.Select(f => new FontChoice(f, FontSource.Comic)))
                    .Concat(Lettering.SystemFamilies.Except(comic, StringComparer.OrdinalIgnoreCase).Select(f => new FontChoice(f, FontSource.Computer)))
                    .ToList();
            }
        }
    }

    /// <summary>
    /// What the font box lists: <see cref="Choices"/> under a heading for where each lot comes
    /// from - "Comes with Stanley" (the same on every computer), "In this comic" (kept in its
    /// <c>fonts/</c> folder) and "On this computer". A heading can't be picked.
    /// </summary>
    public static IReadOnlyList<FontBoxItem> BoxItems
    {
        get
        {
            var choices = Choices;
            lock (Gate)
            {
                return _boxItems ??= choices.GroupBy(c => c.Source).OrderBy(g => g.Key)
                    .SelectMany(g => new FontBoxItem[] { new FontHeading(FontHeading.TitleOf(g.Key), FontHeading.TipOf(g.Key)) }.Concat(g))
                    .ToList();
            }
        }
    }

    /// <summary>The font box's entry for <paramref name="family"/> (null: the default font), or null when this computer doesn't have it.</summary>
    public static FontChoice? Find(string? family)
    {
        var name = string.IsNullOrWhiteSpace(family) ? Lettering.DefaultFamily : family.Trim();
        return Choices.FirstOrDefault(c => string.Equals(c.Name, name, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>The name to store for a picked font: null for the default lettering font, so a comic keeps following the default.</summary>
    public static string? Stored(string? family) =>
        string.IsNullOrWhiteSpace(family) || string.Equals(family.Trim(), Lettering.DefaultFamily, StringComparison.OrdinalIgnoreCase) ? null : family.Trim();
}

/// <summary>Where a font in the font box comes from, in the order the box lists them.</summary>
public enum FontSource
{
    /// <summary>Shipped with Stanley: the same on every computer.</summary>
    Stanley,

    /// <summary>Kept in the open comic's <c>fonts/</c> folder: the same wherever the comic goes.</summary>
    Comic,

    /// <summary>Installed on this computer.</summary>
    Computer
}

/// <summary>A row of the font box: a <see cref="FontChoice"/>, or the <see cref="FontHeading"/> over a lot of them.</summary>
public abstract class FontBoxItem
{
    /// <summary>A heading: shown, never picked.</summary>
    public bool IsHeading => this is FontHeading;
}

/// <summary>The line over each lot of fonts in the font box, saying where they come from.</summary>
public sealed class FontHeading(string title, string tip) : FontBoxItem
{
    // Translated when read, not when made: the box's items are kept for the process (BoxItems).
    public string Title => T(title);

    public string Tip => T(tip);

    public static string TitleOf(FontSource source) => source switch
    {
        FontSource.Stanley => N("Comes with Stanley"),
        FontSource.Comic => N("In this comic"),
        _ => N("On this computer")
    };

    public static string TipOf(FontSource source) => source switch
    {
        FontSource.Stanley => N("These look the same on every computer"),
        FontSource.Comic => N("Kept in the comic's fonts folder, so they go wherever it goes"),
        _ => N("Installed here - Stanley keeps a copy with the comic when you save, if the font allows it")
    };

    public override string ToString() => Title;
}

/// <summary>One entry in the font box: a family name, shown in its own face.</summary>
public sealed class FontChoice(string name, FontSource source) : FontBoxItem
{
    public string Name { get; } = name;

    /// <summary>Where it comes from: its heading in the font box.</summary>
    public FontSource Source { get; } = source;

    /// <summary>Shipped with Stanley, so it looks the same on every computer.</summary>
    public bool IsBundled => Source == FontSource.Stanley;

    public bool IsDefault => string.Equals(Name, Lettering.DefaultFamily, StringComparison.OrdinalIgnoreCase);

    /// <summary>The small note beside the name: the default, or what a font Stanley ships is for ("dialogue", "shouting").</summary>
    public string Note => IsDefault ? T("default") : IsBundled ? T(BundledFonts.Find(Name)?.Use ?? N("built in")) : "";

    public FontFamily Preview => field ??= LetteringFonts.AvaloniaFamily(Name);

    public override string ToString() => Name;
}

/// <summary>Fonts from bytes rather than from Avalonia resources, for Avalonia's own text (the inline editor, the font box's previews): the ones Stanley ships, or the open comic's.</summary>
internal sealed class LetteringFontCollection : FontCollectionBase
{
    public LetteringFontCollection(Uri key, IEnumerable<byte[]> files)
    {
        Key = key;
        foreach (var file in files)
        {
            using var stream = new MemoryStream(file, writable: false);
            TryAddGlyphTypeface(stream, out _); // a file Avalonia can't read just isn't offered to it
        }
    }

    public override Uri Key { get; }
}
