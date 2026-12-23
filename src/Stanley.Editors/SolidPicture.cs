using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Stanley.ProjectModel.Geometry;
using TextProperties = Avalonia.Controls.Documents.TextElement;
using static Stanley.Localization.Loc;

namespace Stanley.Editors;

/// <summary>What the 3D shapes and their viewing angles are called in menus, tooltips and the Layers pane.</summary>
public static class SolidChoices
{
    public static string Name(SolidKind kind) => kind switch
    {
        SolidKind.Box => T("Box"),
        SolidKind.Cylinder => T("Cylinder"),
        SolidKind.Cone => T("Cone"),
        SolidKind.Sphere => T("Sphere"),
        SolidKind.Pyramid => T("Pyramid"),
        _ => T("Prism")
    };

    public static string Name(SolidView view) => view switch
    {
        SolidView.AboveLeft => T("From above, left"),
        SolidView.Above => T("From above"),
        SolidView.AboveRight => T("From above, right"),
        SolidView.Left => T("From the left"),
        SolidView.Right => T("From the right"),
        SolidView.BelowLeft => T("From below, left"),
        SolidView.Below => T("From below"),
        SolidView.BelowRight => T("From below, right"),
        _ => T("Straight on")
    };
}

/// <summary>A kind of 3D shape on offer, and whether it's the one showing.</summary>
public sealed record SolidKindChoice(SolidKind Kind, bool IsCurrent)
{
    public string Name => SolidChoices.Name(Kind);
}

/// <summary>A viewing angle on offer for <paramref name="Kind"/>, and whether it's the one showing.</summary>
public sealed record SolidViewChoice(SolidKind Kind, SolidView View, bool IsCurrent)
{
    public string Name => SolidChoices.Name(View);
}

/// <summary>A small line picture of a solid seen from an angle, in the text colour around it - for menus and the kind and angle buttons.</summary>
public sealed class SolidPicture : Control
{
    public static readonly StyledProperty<SolidKind> KindProperty = AvaloniaProperty.Register<SolidPicture, SolidKind>(nameof(Kind));

    public static readonly StyledProperty<SolidView> ViewProperty = AvaloniaProperty.Register<SolidPicture, SolidView>(nameof(View), SolidView.AboveRight);

    static SolidPicture()
    {
        AffectsRender<SolidPicture>(KindProperty, ViewProperty, TextProperties.ForegroundProperty);
    }

    public SolidKind Kind
    {
        get => GetValue(KindProperty);
        set => SetValue(KindProperty, value);
    }

    public SolidView View
    {
        get => GetValue(ViewProperty);
        set => SetValue(ViewProperty, value);
    }

    /// <summary>An icon's size unless given one: a menu item measures its icon to see how big it is.</summary>
    protected override Size MeasureOverride(Size availableSize) => new Size(16, 16).Constrain(availableSize);

    public override void Render(DrawingContext context)
    {
        var side = Math.Min(Bounds.Width, Bounds.Height) - 2;
        if (side < 2)
            return;
        var drawing = SolidShapes.Draw(Kind, View, new Rect2D((Bounds.Width - side) / 2, (Bounds.Height - side) / 2, side, side));
        var ink = TextProperties.GetForeground(this) ?? Brushes.Black;
        var pen = new Pen(ink, 1.2, lineJoin: PenLineJoin.Round, lineCap: PenLineCap.Round);

        foreach (var face in drawing.Faces.Where(f => f.Shade < 0))
        {
            using (context.PushOpacity(-face.Shade))
                context.DrawGeometry(ink, null, Path(face.Anchors, closed: true));
        }
        context.DrawGeometry(null, pen, Path(drawing.Outline, closed: true));
        foreach (var edge in drawing.Edges)
            context.DrawGeometry(null, pen, Path(edge, closed: false));
    }

    private static StreamGeometry Path(IReadOnlyList<ShapeAnchor> anchors, bool closed)
    {
        static Point P(Point2D p) => new(p.X, p.Y);
        var geometry = new StreamGeometry();
        using var g = geometry.Open();
        g.BeginFigure(P(anchors[0].Point), closed);
        for (var i = 0; i < (closed ? anchors.Count : anchors.Count - 1); i++)
        {
            var next = anchors[(i + 1) % anchors.Count];
            g.CubicBezierTo(P(anchors[i].OutHandle), P(next.InHandle), P(next.Point));
        }
        g.EndFigure(closed);
        return geometry;
    }
}
