using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;
using Stanley.ProjectModel.Characters;

namespace Stanley.ProjectModel.Sharing;

/// <summary>
/// SVG drawings that go to, or come from, someone else. <see cref="Clean"/> takes out what
/// isn't the drawing before one is shared; <see cref="Problem"/> looks one over before Stanley's
/// SVG reader gets it. That reader follows references wherever they lead: a drawing that uses
/// itself hangs it or runs it out of stack, which no catch can stop, so it has to be found first.
/// </summary>
public static partial class SharedSvg
{
    private const int MaxCharacters = 8_000_000;
    private const int MaxElements = 100_000;
    private const int MaxDepth = 64;

    /// <summary>How deep elements may go counting what they refer to, and how many there may be then.</summary>
    private const int MaxFollowedDepth = 150;
    private const long MaxFollowedElements = 200_000;

    private const string Svg = "http://www.w3.org/2000/svg";
    private const string Inkscape = "http://www.inkscape.org/namespaces/inkscape";

    /// <summary>Nothing Stanley draws: scripts, other documents, pictures inside the drawing (its reader skips those).</summary>
    private static readonly HashSet<string> Unwanted = new(StringComparer.OrdinalIgnoreCase) { "script", "foreignObject", "image", "feImage", "iframe", "handler", "metadata" };

    [GeneratedRegex("""url\(\s*(?:"([^"]*)"|'([^']*)'|([^)"']*))\s*\)""", RegexOptions.IgnoreCase)]
    private static partial Regex UrlPattern();

    [GeneratedRegex(@"@import[^;]*;?|@font-face\s*\{[^}]*\}", RegexOptions.IgnoreCase)]
    private static partial Regex OutsideRules();

    [GeneratedRegex(@"([^{}]*)\{([^{}]*)\}")]
    private static partial Regex StyleRule();

    [GeneratedRegex(@"[A-Za-z0-9_-]+")]
    private static partial Regex Word();

    private static string Target(Match url) => (url.Groups[1].Value + url.Groups[2].Value + url.Groups[3].Value).Trim();

    // ---------------------------------------------------------------- before giving one away

    private static readonly ConditionalWeakTable<ArtFile, ArtFile> Cleaned = new();

    /// <summary>
    /// The drawing without scripts, links and fonts from elsewhere, comments, and what an
    /// editor notes about its own file and where it was exported to. One with none of that is
    /// returned as it is, byte for byte; so is one that isn't readable, for the caller to find out.
    /// </summary>
    public static ArtFile Clean(ArtFile file) => file.Text is { } text ? Cleaned.GetValue(file, _ => CleanText(text) is { } clean ? ArtFile.Svg(clean) : file) : file;

    private static string? CleanText(string text)
    {
        XDocument document;
        try
        {
            using var reader = XmlReader.Create(new StringReader(text), new XmlReaderSettings
            {
                DtdProcessing = DtdProcessing.Parse, // Illustrator writes one, with entities
                XmlResolver = null,
                MaxCharactersFromEntities = 1_000_000
            });
            document = XDocument.Load(reader, LoadOptions.PreserveWhitespace);
        }
        catch (Exception e) when (e is XmlException or InvalidOperationException)
        {
            return null;
        }

        var changed = false;
        void Remove(IEnumerable<XObject> all)
        {
            foreach (var thing in all.ToList())
            {
                changed = true;
                if (thing is XAttribute attribute)
                    attribute.Remove();
                else if (thing is XNode { Parent: not null } or XNode { Document: not null })
                    ((XNode)thing).Remove();
            }
        }

        Remove(document.DescendantNodes().Where(n => n is XComment or XProcessingInstruction or XDocumentType));
        Remove(document.Root!.Descendants().Where(e => Unwanted.Contains(e.Name.LocalName) || e.Name.NamespaceName is not (Svg or "")));
        foreach (var element in document.Root.DescendantsAndSelf())
        {
            Remove(element.Attributes().Where(a => !a.IsNamespaceDeclaration && !IsPartOfTheDrawing(a)));
            foreach (var attribute in element.Attributes().Where(a => !a.IsNamespaceDeclaration).ToList())
            {
                var inside = OnlyInside(attribute.Value);
                if (inside == attribute.Value)
                    continue;
                changed = true;
                attribute.Value = inside;
            }
        }
        foreach (var style in document.Root.Descendants().Where(e => e.Name.LocalName == "style").ToList())
        {
            var inside = OnlyInside(OutsideRules().Replace(style.Value, ""));
            if (inside == style.Value)
                continue;
            changed = true;
            style.Value = inside;
        }
        return changed ? document.Root.ToString(SaveOptions.DisableFormatting) : null;
    }

    private static string OnlyInside(string value) =>
        value.Contains("url(", StringComparison.OrdinalIgnoreCase) ? UrlPattern().Replace(value, m => Target(m).StartsWith('#') ? m.Value : "none") : value;

    private static bool IsPartOfTheDrawing(XAttribute attribute)
    {
        var (space, name) = (attribute.Name.NamespaceName, attribute.Name.LocalName);
        if (name == "href")
            return attribute.Value.StartsWith('#');
        if (space == Inkscape)
            return name is "label" or "groupmode"; // the layers a sticker's parts are read from
        return space is "" or Svg or "http://www.w3.org/XML/1998/namespace" && name != "base" && !name.StartsWith("on", StringComparison.OrdinalIgnoreCase);
    }

    // ---------------------------------------------------------------- before reading a stranger's

    /// <summary>Why <paramref name="text"/> isn't let in, or null if it's a plain drawing of a sensible size. It may still not be one Stanley can draw.</summary>
    public static string? Problem(string text)
    {
        try
        {
            if (text.Length > MaxCharacters)
                return "drawing too long";
            if (SizeProblem(text) is { } size)
                return size;
            using var reader = Reader(text);
            var root = XDocument.Load(reader).Root!;
            if (root.Name.LocalName != "svg")
                return "not an SVG";
            return OutsideProblem(root) ?? new Followed(root).Problem();
        }
        catch (Exception e) when (e is XmlException or InvalidOperationException)
        {
            return "not readable as XML: " + e.Message;
        }
    }

    private static XmlReader Reader(string text) =>
        XmlReader.Create(new StringReader(text), new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null, MaxCharactersInDocument = MaxCharacters });

    // On its own first, reading straight through: nothing is built from a file that turns out to be too deep.
    private static string? SizeProblem(string text)
    {
        using var reader = Reader(text);
        var elements = 0;
        while (reader.Read())
        {
            if (reader.Depth > MaxDepth)
                return "drawing nested too deep";
            if (reader.NodeType == XmlNodeType.Element && ++elements > MaxElements)
                return "drawing with too many elements";
            if (reader.NodeType == XmlNodeType.ProcessingInstruction)
                return "drawing with a processing instruction";
        }
        return null;
    }

    private static string? OutsideProblem(XElement root)
    {
        foreach (var element in root.DescendantsAndSelf())
        {
            if (Unwanted.Contains(element.Name.LocalName))
                return $"drawing with <{element.Name.LocalName}>";
            foreach (var attribute in element.Attributes().Where(a => !a.IsNamespaceDeclaration))
            {
                var name = attribute.Name.LocalName;
                if (name.StartsWith("on", StringComparison.OrdinalIgnoreCase))
                    return "drawing with a script";
                if (name == "href" && !attribute.Value.StartsWith('#') || name == "base" || HasOutsideUrl(attribute.Value))
                    return "drawing that refers to something outside it";
                if (name == "style" && attribute.Value.Contains('\\'))
                    return "drawing with an escaped style"; // could spell url( another way
            }
            if (element.Name.LocalName == "style" && (element.Value.Contains('\\') || HasOutsideUrl(element.Value) || OutsideRules().IsMatch(element.Value)))
                return "drawing whose style refers to something outside it";
        }
        return null;
    }

    private static bool HasOutsideUrl(string value)
    {
        if (!value.Contains("url", StringComparison.OrdinalIgnoreCase))
            return false;
        var urls = UrlPattern().Matches(value);
        // One the pattern can't take apart isn't trusted either.
        return urls.Any(m => !Target(m).StartsWith('#')) || UrlPattern().Replace(value, "").Contains("url(", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>The drawing with every reference followed, the way a reader does: a loop, or a small file that unfolds into a huge one, shows here.</summary>
    private sealed class Followed
    {
        private readonly XElement _root;
        private readonly Dictionary<string, List<XElement>> _byId = new(StringComparer.Ordinal);
        private readonly List<(HashSet<string> Words, bool Any, List<string> Targets)> _rules = [];
        private readonly Dictionary<XElement, (long Elements, int Depth)> _done = [];
        private readonly HashSet<XElement> _open = [];

        public Followed(XElement root)
        {
            _root = root;
            foreach (var element in root.DescendantsAndSelf())
            {
                if ((string?)element.Attribute("id") is { Length: > 0 } id)
                {
                    if (!_byId.TryGetValue(id, out var named))
                        _byId[id] = named = [];
                    named.Add(element);
                }
                if (element.Name.LocalName != "style")
                    continue;
                foreach (Match rule in StyleRule().Matches(element.Value))
                {
                    var targets = Urls(rule.Groups[2].Value).ToList();
                    if (targets.Count > 0)
                        _rules.Add((Word().Matches(rule.Groups[1].Value).Select(w => w.Value).ToHashSet(StringComparer.Ordinal), rule.Groups[1].Value.IndexOfAny(['*', '[', ':']) >= 0, targets));
                }
            }
        }

        public string? Problem()
        {
            if (_rules.Count > 2000)
                return "drawing with too many styles";
            // Each layer is read by itself, together with everything they share.
            long layers = _root.Elements().Count(e => e.Name.LocalName == "g");
            long shared = _root.Elements().Where(e => e.Name.LocalName is "defs" or "style" or "symbol").Sum(e => (long)e.DescendantsAndSelf().Count());
            if (layers * shared > 20 * MaxFollowedElements)
                return "drawing with too many layers";
            return Follow(_root, 0, out var all) ?? (all.Elements > MaxFollowedElements ? "drawing that unfolds into too much" : null);
        }

        private string? Follow(XElement element, int depth, out (long Elements, int Depth) total)
        {
            if (_done.TryGetValue(element, out total))
                return depth + total.Depth > MaxFollowedDepth ? "drawing nested too deep" : null;
            if (depth > MaxFollowedDepth)
                return "drawing nested too deep";
            if (!_open.Add(element))
                return "drawing that contains itself";
            total = (1, 1);
            foreach (var next in element.Elements().Concat(Targets(element).SelectMany(id => _byId.GetValueOrDefault(id) ?? [])))
            {
                if (Follow(next, depth + 1, out var inner) is { } problem)
                    return problem;
                total = (Math.Min(total.Elements + inner.Elements, MaxFollowedElements + 1), Math.Max(total.Depth, inner.Depth + 1));
            }
            _open.Remove(element);
            _done[element] = total;
            return null;
        }

        private IEnumerable<string> Targets(XElement element)
        {
            foreach (var attribute in element.Attributes())
            {
                if (attribute.Name.LocalName == "href")
                    yield return attribute.Value.TrimStart('#').Trim();
                foreach (var target in Urls(attribute.Value))
                    yield return target;
            }
            if (_rules.Count == 0)
                yield break;
            // Any word of a selector that could mean this element counts: better to follow one too many.
            var words = Word().Matches($"{element.Name.LocalName} {(string?)element.Attribute("id")} {(string?)element.Attribute("class")}").Select(w => w.Value).ToHashSet(StringComparer.Ordinal);
            foreach (var rule in _rules)
            {
                if (!rule.Any && !rule.Words.Overlaps(words))
                    continue;
                foreach (var target in rule.Targets)
                    yield return target;
            }
        }

        private static IEnumerable<string> Urls(string value) =>
            value.Contains("url", StringComparison.OrdinalIgnoreCase) ? UrlPattern().Matches(value).Select(m => Target(m).TrimStart('#').Trim()) : [];
    }
}
