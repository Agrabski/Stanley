using System.Text;
using System.Xml;
using System.Xml.Linq;
using SkiaSharp;

namespace Stanley.Rendering;

/// <summary>An SVG the reader would hang on, or run out of stack or memory with.</summary>
public sealed class SvgTooMuchException(string message) : Exception(message);

/// <summary>
/// Follows an SVG the way VectSharp's parser is about to, and stops it (<see cref="SvgTooMuchException"/>)
/// where that would never end, overflow the stack - which no catch can stop - or take far too long
/// (docs/sticker-system.md §6.5). It judges nothing else: what a stranger's file may hold is
/// <c>SharedSvg</c>'s business, and a user's own file with scripts, links or a DTD passes.
/// One guard serves one drawing: what its layers take is added up.
/// </summary>
internal sealed class SvgGuard
{
    /// <summary>Levels a reader with <see cref="StackBytes"/> of stack manages with plenty to spare, and the most let through.</summary>
    private const int MaxDepth = 1000;

    /// <summary>Levels any thread has the stack for.</summary>
    private const int PlainDepth = 64;

    private const int StackBytes = 32 * 1024 * 1024;

    /// <summary>Elements read, drawn or copied; the reader takes over a kilobyte for each.</summary>
    private const long MaxElements = 400_000;

    /// <summary>
    /// About what the reader may take, in nanoseconds: some five times what a traced drawing of ten thousand shapes
    /// needs, and a thousand times the most of anything in the starter library. The costs below were measured (VectSharp.SVG 1.10.2), rounded up.
    /// </summary>
    internal const long MaxWork = 6_000_000_000;

    /// <summary>
    /// About what drawing the art once, <see cref="DrawnPixels"/> large, may take, in nanoseconds (<see cref="DrawingCost"/>).
    /// The same ten thousand shapes take less than a tenth of it, with outlines too.
    /// </summary>
    internal const double MaxDrawing = 10_000_000_000;

    /// <summary>
    /// The same for art worn by a character, which has no stand-in (<see cref="PictureRenderer"/>): it's bent to the
    /// body and outlined for every pose, and drawn afresh each time.
    /// </summary>
    internal const double MaxWornDrawing = 3_000_000_000;

    internal const int DrawnPixels = 800;

    private const int MaxEmbedded = 20;
    private const string Embedded = "data:image/svg+xml;base64,";

    private long _elements;
    private long _work;
    private readonly Dictionary<string, XElement> _embedded = new(StringComparer.Ordinal);

    /// <summary>What this drawing takes by the guard's reckoning, in nanoseconds.</summary>
    internal long Work => _work;

    private void Charge(long elements, long work)
    {
        _elements += elements;
        _work += work;
        if (_elements > MaxElements || _work > MaxWork || _elements < 0 || _work < 0)
            throw new SvgTooMuchException("drawing that unfolds into too much");
    }

    /// <summary>Where two clips in each other both let through: exactly, or as regions if they're too tangled for that (<see cref="FigureGeometry.Tangled"/>).</summary>
    public SKPath CutToEachOther(SKPath a, SKPath b)
    {
        var points = (long)a.PointCount + b.PointCount;
        var crossings = FigureGeometry.Crossings(a, b);
        if (crossings is { } few)
        {
            Charge(0, 50_000 + points * 5_000 + few * 2_000L);
            if (FigureGeometry.Exactly(a, b, SKPathOp.Intersect) is { } both)
                return both;
        }
        Charge(0, 10_000_000 + points * 5_000);
        return FigureGeometry.RegionIntersect(a, b);
    }

    /// <summary>Refuses art that would take too long to draw: it would again on every change to its page.</summary>
    public static void CheckDrawing(ParsedArt art)
    {
        art.DrawingWork = DrawingCost.Of(art, DrawnPixels);
        if (!(art.DrawingWork <= MaxDrawing))
            throw new SvgTooMuchException("drawing that takes too long to draw");
    }

    /// <summary>Runs <paramref name="read"/> with the stack that <paramref name="depth"/> nested levels need.</summary>
    public static T WithStack<T>(int depth, Func<T> read)
    {
        if (depth <= PlainDepth)
            return read();
        T result = default!;
        System.Runtime.ExceptionServices.ExceptionDispatchInfo? failed = null;
        var thread = new Thread(() =>
        {
            try
            {
                result = read();
            }
            catch (Exception e)
            {
                failed = System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(e);
            }
        }, StackBytes) { IsBackground = true };
        thread.Start();
        thread.Join();
        failed?.Throw();
        return result;
    }

    /// <summary>
    /// How deep <paramref name="text"/>'s elements nest, read straight through: nothing is built
    /// from a file that turns out to be too deep or too long. DTDs are read as <see cref="XDocument.Parse(string)"/> reads them.
    /// </summary>
    public static int DepthOf(string text)
    {
        using var reader = XmlReader.Create(new StringReader(text), new XmlReaderSettings { DtdProcessing = DtdProcessing.Parse, XmlResolver = null, MaxCharactersFromEntities = 10_000_000 });
        var (deepest, elements) = (0, 0L);
        while (reader.Read())
        {
            deepest = Math.Max(deepest, reader.Depth);
            if (deepest > MaxDepth)
                throw new SvgTooMuchException("drawing nested too deep");
            if (reader.NodeType == XmlNodeType.Element && ++elements > MaxElements)
                throw new SvgTooMuchException("drawing with too many elements");
        }
        return deepest;
    }

    // ---------------------------------------------------------------- drawings inside the drawing

    /// <summary>
    /// The reader draws an SVG given as an image's <c>data:</c> link, whatever is in it. Each is put
    /// back as plain XML, so what <see cref="Follow"/> looks at is exactly what the reader gets.
    /// </summary>
    public void PrepareEmbedded(XElement root, int level = 0)
    {
        foreach (var link in root.DescendantsAndSelf().Where(e => Is(e, "image")).SelectMany(e => e.Attributes()).Where(a => a.Name.LocalName == "href").ToList())
        {
            if (EmbeddedText(link.Value) is not { } text)
                continue;
            if (level >= MaxEmbedded)
                throw new SvgTooMuchException("drawing nested too deep");
            XElement inner;
            try
            {
                DepthOf(text);
                Charge(0, text.Length * 100L);
                inner = XDocument.Parse(text).Root!;
            }
            catch (XmlException)
            {
                link.Value = Embedded + "PA=="; // "<": as unreadable to the reader, if it ever gets to it
                continue;
            }
            PrepareEmbedded(inner, level + 1);
            link.Value = Embedded + Convert.ToBase64String(Encoding.UTF8.GetBytes(inner.ToString(SaveOptions.DisableFormatting)));
            _embedded[link.Value] = inner;
        }
    }

    /// <summary>The SVG in a <c>data:</c> link, taken apart as VectSharp does; null for anything else, or one it can't take apart either.</summary>
    private static string? EmbeddedText(string uri)
    {
        if (!uri.StartsWith("data:", StringComparison.Ordinal))
            return null;
        var (colon, semicolon, comma) = (uri.IndexOf(':'), uri.IndexOf(';'), uri.IndexOf(','));
        if (semicolon < 0 || comma < semicolon || uri[(colon + 1)..semicolon] != "image/svg+xml")
            return null;
        var data = uri[(comma + 1)..];
        string text;
        switch (uri[(semicolon + 1)..comma])
        {
            case "base64":
                try
                {
                    text = Encoding.UTF8.GetString(Convert.FromBase64String(data));
                    break;
                }
                catch (FormatException)
                {
                    return null;
                }
            case "" or "charset=utf-8" or "utf-8" or "utf8" or "charset=ascii" or "ascii":
                text = System.Web.HttpUtility.UrlDecode(data);
                break;
            default:
                return null;
        }
        var end = text.IndexOf('\n');
        var first = (end < 0 ? text : text[..end]).TrimEnd('\r');
        return end >= 0 && first.StartsWith("<?xml", StringComparison.Ordinal) && first.EndsWith("?>", StringComparison.Ordinal) ? text[(end + 1)..].TrimStart() : text;
    }

    // ---------------------------------------------------------------- following it

    /// <summary>Goes where the reader will go in <paramref name="svg"/>, and returns how deep that is.</summary>
    public int Follow(XElement svg)
    {
        Charge(0, 50_000); // for calling the reader at all: a file can have fifty thousand layers
        return Follow(svg, 1);
    }

    private int Follow(XElement svg, int depth) => new Walk(this, svg).Run(depth);

    private static bool Is(XElement e, string name) => e.Name.LocalName.Equals(name, StringComparison.OrdinalIgnoreCase);

    private enum How { Drawn, Text, Clip }

    private sealed class Node(XElement element, int index)
    {
        public readonly XElement Element = element;
        public readonly int Index = index;
        public readonly List<Node> Children = [];
        public Node? Parent;
        public long Cost;

        /// <summary>Elements in it by now: the reader leaves a copy of what a <c>use</c> refers to inside the <c>use</c>, and copies that copy with it next time.</summary>
        public long Size = 1;

        /// <summary>Its size once a copy of it was drawn, which is what a later reference finds if the copy comes first in the document.</summary>
        public long CopiedSize;

        public bool Open;
    }

    private sealed class Walk
    {
        private readonly SvgGuard _guard;
        private readonly List<Node> _nodes = [];
        private readonly Dictionary<string, List<Node>> _byId = new(StringComparer.Ordinal);
        private readonly bool _stylesGiveIds;
        private readonly int _firstUse;
        private readonly long _perShape;
        private readonly long _perLetter = 40_000;
        private long _copied;
        private int _deepest;

        public Walk(SvgGuard guard, XElement svg)
        {
            _guard = guard;
            _firstUse = int.MaxValue;
            var nodes = new Dictionary<XElement, Node>();
            foreach (var element in svg.DescendantsAndSelf())
            {
                var node = new Node(element, _nodes.Count);
                _nodes.Add(node);
                nodes[element] = node;
                if (element.Parent is { } parent && nodes.TryGetValue(parent, out var above))
                {
                    above.Children.Add(node);
                    node.Parent = above;
                }
                if (Is(element, "use"))
                    _firstUse = Math.Min(_firstUse, node.Index);
                var styled = Styled(element, "id");
                _stylesGiveIds |= styled is not null;
                foreach (var id in new[] { (string?)element.Attribute("id"), styled }.OfType<string>().Distinct())
                {
                    if (!_byId.TryGetValue(id, out var named))
                        _byId[id] = named = [];
                    named.Add(node);
                }
            }

            // What every shape may take over from the styles, a dash pattern or a gradient.
            long rules = 0, longestRule = 0, stops = 0, dashes = 0, gradients = 0;
            foreach (var node in _nodes)
            {
                var element = node.Element;
                if (Is(element, "style"))
                {
                    var css = element.Value;
                    guard.Charge(0, css.Length * 1_000L);
                    if (Brackets(css) > MaxDepth)
                        throw new SvgTooMuchException("style nested too deep");
                    _deepest = Math.Max(_deepest, Brackets(css));
                    if (FontNeverEnds(css))
                        throw new SvgTooMuchException("font without an end");
                    if (css.Contains("@font-face", StringComparison.OrdinalIgnoreCase))
                        _perLetter = 500_000; // its letters can be as intricate as SvgFonts lets them
                    var open = css.IndexOf('{');
                    while (open >= 0)
                    {
                        rules++;
                        var next = css.IndexOf('{', open + 1);
                        longestRule = Math.Max(longestRule, (next < 0 ? css.Length : next) - open);
                        open = next;
                    }
                }
                else if (Is(element, "linearGradient") || Is(element, "radialGradient"))
                {
                    gradients++;
                    stops = Math.Max(stops, node.Children.Count);
                }
                foreach (var dash in new[] { (string?)element.Attribute("stroke-dasharray"), Styled(element, "stroke-dasharray") })
                    dashes = Math.Max(dashes, dash?.Length ?? 0);
            }
            if (rules > 0)
                dashes = Math.Max(dashes, longestRule);
            _perShape = 5_000 + stops * 500 + dashes * 50;
            guard.Charge(_nodes.Count, 1_000L * _nodes.Count + gradients * stops * 1_100);
            foreach (var node in _nodes)
                node.Cost = CostOf(node.Element, rules, longestRule);
            for (var i = _nodes.Count - 1; i >= 0; i--)
                _nodes[i].Size += _nodes[i].Children.Sum(c => c.Size);
        }

        public int Run(int depth)
        {
            // Masks are drawn first, whether or not anything uses them.
            foreach (var mask in _nodes.Where(n => Is(n.Element, "mask") && n.Element.Parent is { } p && (Is(p, "svg") || Is(p, "defs"))))
            {
                var grown = Visit(mask, depth, How.Drawn, inPlace: true);
                for (var above = mask.Parent; above is not null; above = above.Parent)
                    above.Size += grown;
            }
            foreach (var svg in Is(_nodes[0].Element, "svg") ? [_nodes[0]] : _nodes.Where(n => Is(n.Element, "svg")))
                Visit(svg, depth, How.Drawn, inPlace: true);
            return _deepest;
        }

        /// <summary>Draws <paramref name="node"/> as the reader would, and returns how many elements that leaves in the document. <paramref name="inPlace"/>: itself, not a copy a <c>use</c> made.</summary>
        private long Visit(Node node, int depth, How how, bool inPlace)
        {
            var element = node.Element;
            var isUse = how == How.Drawn && Is(element, "use");
            var isGroup = Is(element, "svg") || Is(element, "g") || Is(element, "symbol") || Is(element, "mask");
            var isText = how == How.Text || Is(element, "text");
            if (how == How.Drawn && !isUse && !isGroup && !isText && !IsShape(element))
                return 0;
            if (depth > MaxDepth)
                throw new SvgTooMuchException("drawing nested too deep");
            if (node.Open)
                throw new SvgTooMuchException("drawing that contains itself");
            node.Open = true;
            _deepest = Math.Max(_deepest, depth);
            _guard.Charge(1, node.Cost + _perShape + depth * 20L);
            if (isText)
                _guard.Charge(0, 80_000 + element.Nodes().OfType<XText>().Sum(t => (long)t.Value.Length) * _perLetter);

            foreach (var clip in Values(element, "clip-path").Where(v => v.StartsWith("url(#", StringComparison.Ordinal)).SelectMany(v => Find(v[5..^1])))
            {
                if (clip.Children.Count == 1) // the only kind the reader takes
                    Visit(clip, depth + 1, How.Clip, inPlace: false);
            }

            long grown = 0;
            if (isUse)
            {
                foreach (var target in element.Attributes().Where(a => a.Name.LocalName == "href").Select(a => a.Value).Append(Styled(element, "href") ?? "")
                             .Where(v => v.StartsWith('#')).Distinct().SelectMany(v => Find(v[1..])))
                {
                    var size = target.Index > _firstUse ? Math.Max(target.Size, target.CopiedSize) : target.Size;
                    _guard.Charge(size, size * 1_000);
                    _copied += size;
                    var more = Visit(target, depth + 2, How.Drawn, inPlace: false);
                    if (target.CopiedSize == 0)
                        target.CopiedSize = size + more;
                    grown += size + more;
                }
            }
            else if (isGroup || isText || how == How.Clip)
            {
                foreach (var child in node.Children)
                    grown += Visit(child, depth + 1, how == How.Clip ? How.Clip : isText ? How.Text : How.Drawn, inPlace);
            }
            else if (Is(element, "image"))
            {
                foreach (var link in element.Attributes().Where(a => a.Name.LocalName == "href"))
                {
                    if (_guard._embedded.TryGetValue(link.Value, out var inner))
                        _deepest = Math.Max(_deepest, _guard.Follow(inner, depth + 1));
                }
            }
            if (_deepest > MaxDepth)
                throw new SvgTooMuchException("drawing nested too deep");
            node.Open = false;
            if (inPlace)
                node.Size += grown;
            return grown;
        }

        /// <summary>What the reader finds by an id: the first in the document that has it - as far as that's certain, or else every one.</summary>
        private IEnumerable<Node> Find(string id)
        {
            if (id.Contains('\'')) // it goes into an XPath as it is, and ends the text there: the rest could ask for anything
                throw new SvgTooMuchException("reference that can't be followed");
            var found = _byId.GetValueOrDefault(id);
            var first = found is null ? _nodes.Count : found[0].Index;
            _guard.Charge(0, 90 * (first + (found is null || first > _firstUse ? _copied : 0)));
            if (found is null)
                return [];
            // A copy made earlier in the document can bring a later one of the same name before the first.
            return _stylesGiveIds || first > _firstUse ? found : found.Take(1);
        }

        private static bool IsShape(XElement e) =>
            Is(e, "path") || Is(e, "rect") || Is(e, "circle") || Is(e, "ellipse") || Is(e, "line") || Is(e, "polyline") || Is(e, "polygon") || Is(e, "image");

        /// <summary>An attribute's value and the one its <c>style</c> gives it, which the reader writes over the first once it has come by.
        /// (A style sheet can't: of what matters here, the reader's CSS parser keeps none.)</summary>
        private static IEnumerable<string> Values(XElement element, string name) =>
            new[] { (string?)element.Attribute(name), Styled(element, name) }.OfType<string>().Distinct();

        /// <summary>What <paramref name="element"/>'s own style says for <paramref name="name"/>, taken apart as crudely as the reader does.</summary>
        private static string? Styled(XElement element, string name)
        {
            if ((string?)element.Attribute("style") is not { } style || !style.Contains(name, StringComparison.Ordinal))
                return null;
            return style.Split(';').Select(s => s.Split(':')).Where(s => s.Length == 2 && s[0].Trim() == name).Select(s => s[1].Trim()).LastOrDefault();
        }

        private static long CostOf(XElement element, long rules, long longestRule)
        {
            long cost = 0, attributes = 0;
            foreach (var attribute in element.Attributes())
            {
                attributes++;
                var value = attribute.Value;
                switch (attribute.Name.LocalName)
                {
                    case "d" or "points" or "transform":
                        cost += value.Length * 200L + Digits(value);
                        break;
                    case "style":
                        long items = value.Count(c => c == ';');
                        cost += value.Length * 50L + items * items * 4 + Digits(value);
                        break;
                    case "class":
                        long classes = value.Split(' ', StringSplitOptions.RemoveEmptyEntries).Length;
                        cost += classes * rules * 160 + (rules > 0 ? longestRule * 50 : 0);
                        break;
                    default:
                        cost += value.Length * 5L;
                        break;
                }
            }
            return cost + (attributes > 100 ? attributes * 7_000 : 0); // each is looked through again for every one that's asked for
        }

        /// <summary>The reader puts a number together one digit at a time, copying what it has.</summary>
        private static long Digits(string value)
        {
            long run = 0, cost = 0;
            foreach (var c in value)
            {
                if (char.IsAsciiDigit(c) || c is 'e' or 'E')
                {
                    run++;
                    continue;
                }
                cost += run > 1_000 ? run * run / 4 : 0;
                run = 0;
            }
            return cost + (run > 1_000 ? run * run / 4 : 0);
        }

        private static int Brackets(string css)
        {
            var (depth, deepest) = (0, 0);
            foreach (var c in css)
            {
                if (c is '{' or '(' or '[')
                    deepest = Math.Max(deepest, ++depth);
                else if (c is '}' or ')' or ']' && depth > 0)
                    depth--;
            }
            return deepest;
        }

        /// <summary>
        /// Whether the reader would look for the end of an <c>@font-face</c> for ever: it takes the style apart
        /// at <c>: ; , { }</c> outside quotes and brackets, and never notices the text has run out.
        /// </summary>
        private static bool FontNeverEnds(string css)
        {
            var inFont = false;
            for (var at = 0; at < css.Length;)
            {
                var start = at;
                var (quoted, brackets) = (false, 0);
                do
                {
                    var c = css[at++];
                    quoted ^= c == '"';
                    brackets += c == '(' ? 1 : c == ')' ? -1 : 0;
                }
                while (at < css.Length && (!IsBreak(css[at == start + 1 ? start : at]) || quoted || brackets > 0));
                var token = css.AsSpan(start, at - start).Trim();
                inFont = inFont ? token is not "}" : token.Equals("@font-face", StringComparison.OrdinalIgnoreCase);
            }
            return inFont;
        }

        private static bool IsBreak(char c) => c is ':' or ';' or ',' or '{' or '}';
    }
}
