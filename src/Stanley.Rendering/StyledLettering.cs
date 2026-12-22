using SkiaSharp;
using Stanley.ProjectModel.Issues;

namespace Stanley.Rendering;

/// <summary>
/// Lettering with a stressed word in it: a bubble's or a free text's words where some
/// stretches (<see cref="EmphasisSpan"/>) are bolder or more slanted than the rest
/// (docs/inline-text-editing.md §6). The same greedy word wrap as <see cref="Lettering.Wrap"/> -
/// same paragraphs, same words, runs of spaces counted as one - but each line is a row of
/// <see cref="Run"/>s, each measured and drawn in its own face (<see cref="Lettering.Font"/>:
/// the family's real bold / italic where it has them, faked where it doesn't).
/// <para>
/// Text nothing is stressed in never comes here (<see cref="For"/> answers null), so it
/// wraps and draws exactly as it did before there was any emphasis.
/// </para>
/// </summary>
public sealed class StyledLettering : IDisposable
{
    /// <summary>Part of a line in one face.</summary>
    public readonly record struct Run(string Text, bool Bold, bool Italic);

    /// <summary>One wrapped line: its runs left to right and how wide they are together.</summary>
    public sealed record Line(IReadOnlyList<Run> Runs, float Width)
    {
        /// <summary>The line's words, whatever they're lettered in.</summary>
        public string Text => string.Concat(Runs.Select(r => r.Text));
    }

    private readonly string _text;
    private readonly bool[] _bold;
    private readonly bool[] _italic;
    private readonly bool _baseBold;
    private readonly bool _baseItalic;
    private readonly string? _family;
    private readonly SKFont?[] _fonts = new SKFont?[4];
    private readonly Lettering.Measurer?[] _measurers = new Lettering.Measurer?[4];

    private StyledLettering(string text, bool[] bold, bool[] italic, float size, bool baseBold, bool baseItalic, string? family)
    {
        _text = text;
        _bold = bold;
        _italic = italic;
        Size = size;
        _baseBold = baseBold;
        _baseItalic = baseItalic;
        _family = family;
    }

    /// <summary>
    /// The lettering of <paramref name="text"/> at <paramref name="size"/> with
    /// <paramref name="emphasis"/> on it, or null when that's no different from the whole
    /// text's own <paramref name="bold"/> and <paramref name="italic"/> - the caller then
    /// letters it the plain way.
    /// </summary>
    public static StyledLettering? For(string text, IReadOnlyList<EmphasisSpan>? emphasis, float size, bool bold, bool italic, string? family)
    {
        if (emphasis is null || emphasis.Count == 0 || text.Length == 0)
            return null;
        var (spanBold, spanItalic) = EmphasisSpans.Expand(emphasis, text.Length);
        var isBold = new bool[text.Length];
        var isItalic = new bool[text.Length];
        var differs = false;
        for (var i = 0; i < text.Length; i++)
        {
            isBold[i] = spanBold[i] ?? bold;
            isItalic[i] = spanItalic[i] ?? italic;
            // A space looks the same in any face; only letters make it mixed.
            differs |= !char.IsWhiteSpace(text[i]) && (isBold[i] != bold || isItalic[i] != italic);
        }
        return differs ? new StyledLettering(text, isBold, isItalic, size, bold, italic, family) : null;
    }

    /// <summary>The letters' size, in the canvas's units.</summary>
    public float Size { get; }

    /// <summary>The same lettering at another size (a text shrunk to fit its box).</summary>
    public StyledLettering Resized(float size) => new(_text, _bold, _italic, size, _baseBold, _baseItalic, _family);

    /// <summary>The distance from one baseline to the next: the whole text's own face's, so stressing a word never moves the lines.</summary>
    public float Spacing => Font(_baseBold, _baseItalic).Spacing;

    /// <summary>How far above the baseline the whole text's own face reaches (negative, as Skia has it).</summary>
    public float Ascent => Font(_baseBold, _baseItalic).Metrics.Ascent;

    private SKFont Font(bool bold, bool italic) =>
        _fonts[Index(bold, italic)] ??= Lettering.Font(Size, bold, italic, _family);

    private Lettering.Measurer Measurer(bool bold, bool italic) =>
        _measurers[Index(bold, italic)] ??= new Lettering.Measurer(Font(bold, italic));

    private static int Index(bool bold, bool italic) => (bold ? 1 : 0) | (italic ? 2 : 0);

    /// <summary>Splits the text into lines no wider than <paramref name="maxWidth"/> at word breaks, as <see cref="Lettering.Wrap"/> does (a single over-long word keeps its own line; <c>\n</c> always starts a new one).</summary>
    public List<Line> Wrap(SKPaint paint, float maxWidth)
    {
        var lines = new List<Line>();
        var paragraphStart = 0;
        while (paragraphStart <= _text.Length)
        {
            var paragraphEnd = _text.IndexOf('\n', paragraphStart);
            if (paragraphEnd < 0)
                paragraphEnd = _text.Length;
            WrapParagraph(paragraphStart, paragraphEnd, paint, maxWidth, lines);
            paragraphStart = paragraphEnd + 1;
        }
        return lines;
    }

    private void WrapParagraph(int from, int to, SKPaint paint, float maxWidth, List<Line> lines)
    {
        var current = new List<Run>();
        var width = 0f;
        var any = false;
        for (var i = from; i < to;)
        {
            if (_text[i] == ' ')
            {
                i++;
                continue;
            }
            var wordStart = i;
            while (i < to && _text[i] != ' ')
                i++;

            var word = new List<Run>();
            var wordWidth = Append(word, wordStart, i, paint);
            if (!any)
            {
                current = word;
                width = wordWidth;
                any = true;
                continue;
            }

            // The gap before a word is one space, lettered as the first space typed there was.
            var gap = FirstSpaceBefore(wordStart);
            var gapWidth = Measurer(_bold[gap], _italic[gap]).Width(" ", paint);
            if (width + gapWidth + wordWidth <= maxWidth)
            {
                Add(current, new Run(" ", _bold[gap], _italic[gap]));
                foreach (var run in word)
                    Add(current, run);
                width += gapWidth + wordWidth;
            }
            else
            {
                lines.Add(new Line(current, width));
                current = word;
                width = wordWidth;
            }
        }
        lines.Add(new Line(current, width));
    }

    private int FirstSpaceBefore(int wordStart)
    {
        var i = wordStart - 1;
        while (i > 0 && _text[i - 1] == ' ')
            i--;
        return i;
    }

    /// <summary>Adds the text's characters [from, to) to <paramref name="runs"/>, split where the face changes, and returns their width.</summary>
    private float Append(List<Run> runs, int from, int to, SKPaint paint)
    {
        var width = 0f;
        for (var i = from; i < to;)
        {
            var start = i;
            while (i < to && _bold[i] == _bold[start] && _italic[i] == _italic[start])
                i++;
            var run = new Run(_text[start..i], _bold[start], _italic[start]);
            runs.Add(run);
            width += Measurer(run.Bold, run.Italic).Width(run.Text, paint);
        }
        return width;
    }

    private static void Add(List<Run> runs, Run run)
    {
        if (runs.Count > 0 && runs[^1] is var last && last.Bold == run.Bold && last.Italic == run.Italic)
            runs[^1] = last with { Text = last.Text + run.Text };
        else
            runs.Add(run);
    }

    /// <summary>
    /// Draws <paramref name="line"/> with its baseline at <paramref name="y"/>, lined up on
    /// <paramref name="x"/> the way <see cref="SKCanvas.DrawText(string, float, float, SKTextAlign, SKFont, SKPaint)"/>
    /// lines a plain one up: starting there, centred on it or ending there.
    /// </summary>
    public void Draw(SKCanvas canvas, Line line, float x, float y, SKTextAlign align, SKPaint paint)
    {
        x -= align switch
        {
            SKTextAlign.Center => line.Width / 2,
            SKTextAlign.Right => line.Width,
            _ => 0
        };
        foreach (var run in line.Runs)
        {
            canvas.DrawText(run.Text, x, y, SKTextAlign.Left, Font(run.Bold, run.Italic), paint);
            x += Measurer(run.Bold, run.Italic).Width(run.Text, paint);
        }
    }

    public void Dispose()
    {
        foreach (var measurer in _measurers)
            measurer?.Dispose();
        foreach (var font in _fonts)
            font?.Dispose();
    }
}
