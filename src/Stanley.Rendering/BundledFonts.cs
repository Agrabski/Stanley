using System.Reflection;
using static Stanley.Localization.Loc;

namespace Stanley.Rendering;

/// <summary>
/// The comic lettering fonts Stanley ships with (docs/lettering-fonts.md): embedded in this
/// assembly from <c>Fonts/&lt;Folder&gt;/</c>, each beside its licence, and all under the SIL Open
/// Font License 1.1 or Apache-2.0 - the only two a font bundled here may have (CLAUDE.md,
/// "Licensing constraint"). Every one covers the Polish alphabet, which is checked by a test:
/// a font that can't letter "Zażółć gęślą jaźń" doesn't belong here.
/// <para>
/// <see cref="Register"/> needs nothing but SkiaSharp, so the command line and any other
/// headless drawing can have them without Avalonia. The default lettering font (Inter) isn't
/// among them: it comes with the Avalonia.Fonts.Inter package, and <c>LetteringFonts.Install</c>
/// in Stanley.Editors registers it and these together (it doesn't start Avalonia either).
/// </para>
/// </summary>
public static class BundledFonts
{
    /// <summary>One bundled family.</summary>
    /// <param name="Name">The family's name, as a comic stores it and the font itself gives it.</param>
    /// <param name="Use">What it's for, in a word or two: the note beside it in the font box.</param>
    /// <param name="Licence">"OFL-1.1" or "Apache-2.0".</param>
    /// <param name="Folder">Its folder under <c>Fonts/</c>.</param>
    /// <param name="LicenceFile">The licence text's file name in that folder.</param>
    public sealed record Family(string Name, string Use, string Licence, string Folder, string LicenceFile);

    private const string ResourcePrefix = "Stanley.Fonts/";
    private static readonly Lock Gate = new();
    private static bool _registered;

    /// <summary>Every bundled family, in the order the font box lists them.</summary>
    public static IReadOnlyList<Family> Families { get; } =
    [
        new("Comic Neue", N("dialogue"), "OFL-1.1", "ComicNeue", "OFL.txt"),
        new("Patrick Hand", N("handwriting"), "OFL-1.1", "PatrickHand", "OFL.txt"),
        new("Bangers", N("shouting"), "OFL-1.1", "Bangers", "OFL.txt"),
        new("Luckiest Guy", N("sound effects"), "Apache-2.0", "LuckiestGuy", "LICENSE.txt"),
        new("Anton", N("titles"), "OFL-1.1", "Anton", "OFL.txt"),
        new("Special Elite", N("typewriter"), "Apache-2.0", "SpecialElite", "LICENSE.txt"),
        new("Butcherman", N("horror"), "OFL-1.1", "Butcherman", "OFL.txt")
    ];

    /// <summary>The bundled family called <paramref name="name"/>, or null.</summary>
    public static Family? Find(string? name) =>
        string.IsNullOrWhiteSpace(name) ? null : Families.FirstOrDefault(f => string.Equals(f.Name, name.Trim(), StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// Registers every bundled face with <see cref="Lettering"/> (once; later calls do nothing),
    /// so pages draw in them on any computer. Doesn't choose the default lettering font.
    /// </summary>
    public static void Register()
    {
        lock (Gate)
        {
            if (_registered)
                return;
            _registered = true;
        }
        foreach (var (family, data) in Faces())
            Lettering.AddBundledFace(family.Name, data);
    }

    /// <summary>Every bundled font file's bytes with the family it belongs to - for a text stack other than SkiaSharp's (Avalonia's) to load them too.</summary>
    public static IEnumerable<(Family Family, byte[] Data)> Faces()
    {
        var assembly = typeof(BundledFonts).Assembly;
        var names = assembly.GetManifestResourceNames().Order(StringComparer.Ordinal).ToList();
        foreach (var family in Families)
        {
            var prefix = ResourcePrefix + family.Folder + "/";
            foreach (var name in names.Where(n => Slashed(n).StartsWith(prefix, StringComparison.Ordinal) && n.EndsWith(".ttf", StringComparison.OrdinalIgnoreCase)))
                yield return (family, Read(assembly, name));
        }
    }

    // A build on Windows names the resource with the folder's backslash.
    private static string Slashed(string resource) => resource.Replace('\\', '/');

    /// <summary>The licence <paramref name="family"/> is shipped under, in full.</summary>
    public static string LicenceText(Family family) =>
        System.Text.Encoding.UTF8.GetString(Read(typeof(BundledFonts).Assembly, ResourcePrefix + family.Folder + "/" + family.LicenceFile));

    private static byte[] Read(Assembly assembly, string resource)
    {
        var actual = assembly.GetManifestResourceNames().FirstOrDefault(n => Slashed(n) == resource) ?? resource;
        using var stream = assembly.GetManifestResourceStream(actual) ?? throw new InvalidOperationException($"The bundled font file '{resource}' is missing from Stanley.Rendering.");
        using var bytes = new MemoryStream();
        stream.CopyTo(bytes);
        return bytes.ToArray();
    }
}
