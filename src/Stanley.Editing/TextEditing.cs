using System.Globalization;
using Stanley.Editing.Abstractions;
using Stanley.ProjectModel.Geometry;
using Stanley.ProjectModel.Ids;
using Stanley.ProjectModel.Issues;
using static Stanley.Localization.Loc;

namespace Stanley.Editing;

/// <summary>The ready-made kinds of free text - the "ease of use" default path; every setting stays adjustable afterwards.</summary>
public enum TextStylePreset
{
    /// <summary>Narration in a box, usually in a panel's corner.</summary>
    Caption,

    /// <summary>Bare lettering - a sign, a label, a thought.</summary>
    Plain,

    /// <summary>Big, bold, outlined - BLAM.</summary>
    SoundEffect,

    /// <summary>A sound effect arched like a rainbow, heavy and red - BOOM.</summary>
    Boom,

    /// <summary>A sound effect sagging and slanted, thin-edged and electric - ZAP.</summary>
    Zap
}

/// <summary>What each <see cref="TextStylePreset"/> looks like, and how wide it starts out. Same enum-plus-static-lookup shape as <c>BubbleStylePresets</c>.</summary>
public static class TextStylePresets
{
    public static readonly ColorValue Ink = ColorValue.FromHex("#1c1c1c");
    public static readonly ColorValue CaptionYellow = ColorValue.FromHex("#fff4c2");
    public static readonly ColorValue EffectYellow = ColorValue.FromHex("#ffd21f");
    public static readonly ColorValue BoomRed = ColorValue.FromHex("#e8372c");
    public static readonly ColorValue ZapBlue = ColorValue.FromHex("#5fd0ff");

    public static IReadOnlyList<TextStylePreset> All { get; } = Enum.GetValues<TextStylePreset>();

    public static TextStyle Style(TextStylePreset preset) => preset switch
    {
        TextStylePreset.Caption => new TextStyle(10, Ink, Align: TextAlign.Left, BoxFill: CaptionYellow, BoxStroke: Ink),
        TextStylePreset.Plain => new TextStyle(10, Ink),
        TextStylePreset.SoundEffect => new TextStyle(28, EffectYellow, Bold: true, Italic: true, Outline: Ink),
        TextStylePreset.Boom => new TextStyle(36, BoomRed, Bold: true, Outline: Ink, OutlineWidthMm: 1.2, Bend: 0.18),
        TextStylePreset.Zap => new TextStyle(28, ZapBlue, Bold: true, Italic: true, Outline: Ink, OutlineWidthMm: 0.6, Bend: -0.12),
        _ => throw new ArgumentOutOfRangeException(nameof(preset), preset, null)
    };

    public static string Name(TextStylePreset preset) => preset switch
    {
        TextStylePreset.Caption => T("Caption"),
        TextStylePreset.Plain => Tc("text", "Plain"),
        TextStylePreset.SoundEffect => T("Sound effect"),
        TextStylePreset.Boom => T("Boom"),
        TextStylePreset.Zap => T("Zap"),
        _ => preset.ToString()
    };

    /// <summary>What the kind is for, in a line - its tooltip in every gallery.</summary>
    public static string Description(TextStylePreset preset) => preset switch
    {
        TextStylePreset.Caption => T("Caption - narration in a box"),
        TextStylePreset.Plain => T("Plain - bare lettering"),
        TextStylePreset.SoundEffect => T("Sound effect - big, bold and outlined"),
        TextStylePreset.Boom => T("Boom - a sound effect arched like a rainbow, heavy and red"),
        TextStylePreset.Zap => T("Zap - a sound effect that sags and slants, thin-edged and electric"),
        _ => throw new ArgumentOutOfRangeException(nameof(preset), preset, null)
    };

    /// <summary>Whether the kind is a sound effect: lettering dropped in the middle of the panel, not a line of reading.</summary>
    public static bool IsSoundEffect(TextStylePreset preset) => preset is TextStylePreset.SoundEffect or TextStylePreset.Boom or TextStylePreset.Zap;

    /// <summary>A new text's width before the user sizes it: roughly one short line.</summary>
    public static double DefaultWidthMm(TextStylePreset preset) => preset switch
    {
        TextStylePreset.Caption => 45,
        TextStylePreset.SoundEffect or TextStylePreset.Zap => 50,
        TextStylePreset.Boom => 60,
        _ => 35
    };

    /// <summary>The preset <paramref name="style"/> is, if it's exactly one (size and font aside - a bigger caption, or one in another font, is still a caption).</summary>
    public static TextStylePreset? Of(TextStyle style) =>
        All.Cast<TextStylePreset?>().FirstOrDefault(p => Style(p!.Value) with { FontSizePt = style.FontSizePt, FontFamily = style.FontFamily } == style);
}

/// <summary>
/// Every valid way to change free text (<see cref="TextElement"/>): pure functions, one
/// implementation for live preview and commit alike, like <see cref="BubbleEditing"/>.
/// </summary>
public static class TextEditing
{
    public const double MinWidthMm = 5;
    public const double MinHeightMm = 2;
    /// <summary>Word's smallest and largest font sizes, in points.</summary>
    public const double MinFontSizePt = 1;
    public const double MaxFontSizePt = 1638;
    public const int MaxTextLength = 2000;
    public const int MaxFontNameLength = 100;

    /// <summary>Word's font size list, in points (10 is the usual dialogue size) - what the size box lists and Bigger/Smaller step through.</summary>
    public static IReadOnlyList<double> SizeSteps { get; } = [8, 9, 10, 10.5, 11, 12, 14, 16, 18, 20, 22, 24, 26, 28, 36, 48, 72];

    /// <summary>Why a size was refused: Word's range.</summary>
    public static string SizeRangeError => T("Font size must be between {0} and {1} points.", MinFontSizePt, MaxFontSizePt);

    public static EditResult<TextElement> Create(Rect2D bounds, TextStyle style, ElementLayer layer = ElementLayer.Foreground, string text = "")
    {
        if (bounds.Width < MinWidthMm || bounds.Height < MinHeightMm)
            return EditResult<TextElement>.Failure(T("A text box must be at least {0}x{1}mm.", MinWidthMm, MinHeightMm));
        return EditResult<TextElement>.Success(new TextElement(ElementId.New(), layer, bounds, text, style));
    }

    /// <summary>Changes the words. What was stressed stays on the words it was on (<see cref="EmphasisEditing.AfterEdit"/>).</summary>
    public static EditResult<TextElement> SetText(TextElement text, string value) =>
        SetText(text, value, EmphasisEditing.AfterEdit(text.Emphasis, text.Text, value));

    /// <summary>Changes the words and which of them are stressed (<see cref="TextElement.Emphasis"/>), tidied to fit the new words.</summary>
    public static EditResult<TextElement> SetText(TextElement text, string value, IReadOnlyList<EmphasisSpan>? emphasis) =>
        value.Length > MaxTextLength
            ? EditResult<TextElement>.Failure(T("Text can't exceed {0} characters.", MaxTextLength))
            : EditResult<TextElement>.Success(text with { Text = value, Emphasis = EmphasisSpans.Normalize(emphasis, value.Length) });

    public static EditResult<TextElement> SetStyle(TextElement text, TextStyle style)
    {
        if (!IsValidSize(style.FontSizePt))
            return EditResult<TextElement>.Failure(SizeRangeError);
        var font = CleanFontName(style.FontFamily);
        return font.IsValid
            ? EditResult<TextElement>.Success(text with { Style = style with { FontFamily = font.Value, Bend = CleanBend(style.Bend) } })
            : EditResult<TextElement>.Failure(font.Error!);
    }

    /// <summary>A font family name as it's stored: trimmed, and null (the default lettering font) when blank. Names are free text - any installed family, even one this computer lacks - but short and on one line.</summary>
    public static EditResult<string?> CleanFontName(string? family)
    {
        var name = family?.Trim();
        if (string.IsNullOrEmpty(name))
            return EditResult<string?>.Success(null);
        if (name.Length > MaxFontNameLength || name.Any(char.IsControl))
            return EditResult<string?>.Failure(T("That isn't a font name."));
        return EditResult<string?>.Success(name);
    }

    /// <summary>A bend this near straight springs back to it, so lettering can be straightened by hand.</summary>
    private const double StraightBend = 0.03;

    /// <summary>Arches the lettering by <paramref name="bend"/> (<see cref="TextStyle.Bend"/>), held to a half circle either way.</summary>
    public static TextElement SetBend(TextElement text, double bend) =>
        text with { Style = text.Style with { Bend = CleanBend(bend) } };

    /// <summary>A bend as it's stored: finite, within <see cref="TextStyle.MaxBend"/>, to four places.</summary>
    public static double CleanBend(double bend) =>
        double.IsFinite(bend) ? Math.Round(Math.Clamp(bend, -TextStyle.MaxBend, TextStyle.MaxBend), 4) : 0;

    /// <summary>
    /// Arches the lettering so its middle comes to <paramref name="pointer"/>'s height - the
    /// drag of the dot <see cref="BendHandle"/> puts on a selected text; near the box's middle
    /// it snaps straight. The box may be turned: the pointer is read in its own frame.
    /// </summary>
    public static TextElement BendTo(TextElement text, Point2D pointer)
    {
        if (text.Bounds.Width <= 0)
            return text;
        var local = PanelElements.Frame(text).ToLocal(pointer);
        var bend = (text.Bounds.MidY - local.Y) / text.Bounds.Width;
        return SetBend(text, Math.Abs(bend) < StraightBend ? 0 : bend);
    }

    /// <summary>Where the dot that bends a text sits (page mm): over the box's middle, as far up or down as its lines' middles are bent.</summary>
    public static Point2D BendHandle(TextElement text) =>
        PanelElements.Frame(text).ToPage(new Point2D(text.Bounds.MidX, text.Bounds.MidY - text.Style.Bend * text.Bounds.Width));

    public static EditResult<TextElement> Resize(TextElement text, Rect2D bounds) =>
        bounds.Width < MinWidthMm - 1e-9 || bounds.Height < MinHeightMm - 1e-9
            ? EditResult<TextElement>.Failure(T("A text box must be at least {0}x{1}mm.", MinWidthMm, MinHeightMm))
            // Sized by hand: from here on it's that size, not the text's.
            : EditResult<TextElement>.Success(text with { Bounds = bounds, FitToText = text.FitToText && bounds == text.Bounds });

    public static TextElement Move(TextElement text, double dx, double dy) =>
        text with { Bounds = text.Bounds with { X = text.Bounds.X + dx, Y = text.Bounds.Y + dy } };

    /// <summary>Grows the box downwards to <paramref name="neededHeight"/> (from the renderer's measurement) so typed text never has to shrink to fit; never shrinks a box the user made bigger.</summary>
    public static TextElement GrowToFit(TextElement text, double neededHeight) =>
        neededHeight > text.Bounds.Height + 1e-6 ? ElementRotation.KeepAnchored(text, text with { Bounds = text.Bounds with { Height = neededHeight } }) : text;

    /// <summary>
    /// Makes the box exactly as big as its text needs (<paramref name="neededWidth"/> by
    /// <paramref name="neededHeight"/>, from the renderer's measurement), smaller as well as
    /// bigger: the top stays, and so does the edge the text is aligned to (the middle, if
    /// centred), so the first letters don't move as you type. A box that was inside its panel
    /// (<paramref name="panel"/>) is slid to stay there.
    /// </summary>
    public static TextElement FitToText(TextElement text, double neededWidth, double neededHeight, Rect2D panel)
    {
        var was = text.Bounds;
        var (width, height) = (Math.Max(neededWidth, MinWidthMm), Math.Max(neededHeight, MinHeightMm));
        var left = text.Style.Align switch
        {
            TextAlign.Left => was.Left,
            TextAlign.Right => was.Right - width,
            _ => was.MidX - width / 2
        };
        // (A turned box isn't slid: the panel's edges aren't its own.)
        if (text.Rotation == 0 && was.Left >= panel.Left && was.Right <= panel.Right && width <= panel.Width)
            left = Math.Clamp(left, panel.Left, panel.Right - width);
        var top = was.Top;
        if (text.Rotation == 0 && was.Top >= panel.Top && was.Bottom <= panel.Bottom && height <= panel.Height)
            top = Math.Clamp(top, panel.Top, panel.Bottom - height);
        return ElementRotation.KeepAnchored(text, text with { Bounds = new Rect2D(left, top, width, height), FitToText = true });
    }

    public static bool IsValidSize(double points) => double.IsFinite(points) && points >= MinFontSizePt && points <= MaxFontSizePt;

    /// <summary><paramref name="points"/> made <paramref name="scale"/> times bigger along with the panel it's in, kept to sizes Word would take.</summary>
    public static double ScaleFontSize(double points, double scale) => Math.Clamp(points * scale, MinFontSizePt, MaxFontSizePt);

    /// <summary>
    /// Carries text along when its panel is resized (<see cref="PanelContentScale"/>): its box
    /// and its letters - their outline too, which is part of how they're drawn - scale
    /// together, so it wraps and reads exactly as before. The box's border is ink, the same
    /// weight at any size.
    /// </summary>
    public static TextElement Scale(TextElement text, PanelContentScale scale) => text with
    {
        Bounds = scale.Map(text.Bounds),
        Style = scale.Scale == 1 ? text.Style : text.Style with
        {
            FontSizePt = ScaleFontSize(text.Style.FontSizePt, scale.Scale),
            OutlineWidthMm = text.Style.OutlineWidthMm * scale.Scale
        }
    };

    /// <summary>
    /// A size typed into the font size box, in points as in Word: "12", "10.5", "10,5" or
    /// "12 pt", rounded to the half point like Word's; "5 mm" is taken too, and turned into
    /// points. Refused, with a reason, when it isn't a number or Word wouldn't take it.
    /// </summary>
    public static EditResult<double> ParseSize(string? entry)
    {
        var text = (entry ?? string.Empty).Trim();
        var millimetres = false;
        if (text.EndsWith("pt", StringComparison.OrdinalIgnoreCase))
        {
            text = text[..^2].TrimEnd();
        }
        else if (text.EndsWith("mm", StringComparison.OrdinalIgnoreCase))
        {
            text = text[..^2].TrimEnd();
            millimetres = true;
        }
        if (!double.TryParse(text.Replace(',', '.'), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var size) || !double.IsFinite(size))
            return EditResult<double>.Failure(T("Type a font size in points, like 12."));
        if (millimetres)
            size = FontPoints.FromMm(size);
        size = Math.Round(size * 2, MidpointRounding.AwayFromZero) / 2;
        return IsValidSize(size) ? EditResult<double>.Success(size) : EditResult<double>.Failure(SizeRangeError);
    }

    /// <summary>
    /// Word's Grow Font: the next size up <see cref="SizeSteps"/>; below it, a point at a
    /// time; above it, to the next ten, up to <see cref="MaxFontSizePt"/>.
    /// </summary>
    public static double Bigger(double size)
    {
        if (size < SizeSteps[0])
            return Math.Min(Math.Floor(size) + 1, SizeSteps[0]);
        var next = SizeSteps.FirstOrDefault(s => s > size + 1e-6);
        return next > 0 ? next : Math.Min(Math.Floor(size / 10 + 1e-9) * 10 + 10, MaxFontSizePt);
    }

    /// <summary>Word's Shrink Font: the next size down <see cref="SizeSteps"/>; below it, a point at a time down to <see cref="MinFontSizePt"/>; above it, to the ten below, down to the list's last size.</summary>
    public static double Smaller(double size)
    {
        if (size <= SizeSteps[0] + 1e-6)
            return Math.Max(Math.Ceiling(size - 1e-9) - 1, MinFontSizePt);
        var last = SizeSteps[^1];
        if (size > last + 1e-6)
            return Math.Max(Math.Ceiling(size / 10 - 1e-9) * 10 - 10, last);
        return SizeSteps.Last(s => s < size - 1e-6);
    }
}
