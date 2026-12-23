using CommunityToolkit.Mvvm.Input;
using Stanley.Editing;
using Stanley.Editing.Abstractions;
using Stanley.ProjectModel.Characters;
using Stanley.ProjectModel.Geometry;
using Stanley.ProjectModel.Ids;
using Stanley.ProjectModel.Issues;
using Stanley.Rendering;
using Stanley.StickerLibrary;
using static Stanley.Localization.Loc;

namespace Stanley.Editors;

/// <summary>
/// Faces, single features and limbs that belong to no character (docs/faces-and-limbs.md):
/// inserting them, and what the inspector and the Face and Limb tabs show and change.
/// </summary>
public sealed partial class PageEditorViewModel
{
    /// <summary>The skin colour and outline the next limb, hand or foot gets: the last one picked for one, so a second arm matches the first.</summary>
    private ShapeStyle _newLimbStyle = new(TextStylePresets.Ink, CharacterDefinition.DefaultSkin, PageRenderer.CharacterStrokeMm);

    /// <summary>What the last part put on something was put on, so the next one lands there too without going back to select it: eyes, then a mouth.</summary>
    private (ElementId Part, ElementId Host)? _lastPlaced;

    private object? _bodyPartsKey;

    private void InitializeBodyPartCommands()
    {
        FlipElementCommand = new RelayCommand(() =>
        {
            if (HasSelectedFace)
                EditSelectedFace(face => EditResult<FaceElement>.Success(FaceEditing.Flip(face)));
            else
                EditSelectedLimb(LimbEditing.Flip);
        }, () => IsFaceContext || IsLimbContext);
        SetLimbSkinCommand = new RelayCommand<SkinSwatch>(swatch =>
        {
            if (swatch is not null && HasSelectedLimb)
                SetCurrentShapeStyle(CurrentShapeStyle with { Fill = swatch.Color });
        });
        (FaceChoices, FeatureChoices, LimbChoices) = InsertChoices();
    }

    private void NotifyBodyPartCommands()
    {
        FlipElementCommand.NotifyCanExecuteChanged();
        foreach (var choice in FaceChoices.Concat(FeatureChoices).Concat(LimbChoices))
            ((IRelayCommand)choice.Apply).NotifyCanExecuteChanged();
    }

    public FaceElement? SelectedFace => SelectedElement as FaceElement;
    public LimbElement? SelectedLimb => SelectedElement as LimbElement;
    public bool HasSelectedFace => SelectedFace is not null;
    public bool HasSelectedLimb => SelectedLimb is not null;

    /// <summary>A face, or a feature of one, is selected: its inspector section and ribbon tab show.</summary>
    public bool IsFaceContext => HasSelectedFace;

    /// <summary>An arm or a leg of no character is selected.</summary>
    public bool IsLimbContext => HasSelectedLimb;

    // ---------------------------------------------------------------- inserting

    /// <summary>Insert › Faces and limbs: whole faces, each already in an expression.</summary>
    public IReadOnlyList<ElementChoice> FaceChoices { get; private set; } = [];

    /// <summary>Single features of a face.</summary>
    public IReadOnlyList<ElementChoice> FeatureChoices { get; private set; } = [];

    /// <summary>Arms and legs to bend, and hands, feet, heads and bodies as plain shapes.</summary>
    public IReadOnlyList<ElementChoice> LimbChoices { get; private set; } = [];

    private (IReadOnlyList<ElementChoice> Faces, IReadOnlyList<ElementChoice> Features, IReadOnlyList<ElementChoice> Limbs) InsertChoices()
    {
        var sample = new Rect2D(0, 0, 100, 100);
        ElementChoice Choice(string name, string tip, Func<Rect2D, bool, PanelElement> make) =>
            new(name, tip, make(sample, false), new RelayCommand(() => InsertBodyPart(make), () => Working.PanelOrder.Count > 0));
        // A face takes up most of what it's the face of - as much as fits in a circle.
        static double Share(bool onShape) => onShape ? 0.6 : 0.36;
        ElementChoice Face(ExpressionPreset preset)
        {
            var expression = ExpressionPresets.Get(preset);
            return Choice(T(expression.Name), T("A face with no head or skin, in the selected panel - or on the selected shape: {0} to begin with", T(expression.Name).ToLowerInvariant()),
                (box, onShape) => FaceEditing.Apply(FaceEditing.Place(box, DefaultFeatures, ElementLayer.Foreground, share: Share(onShape)), expression));
        }
        ElementChoice Feature(string name, string slot, string design, LimbSide? oneEye = null) =>
            Choice(name, T("{0} on its own, in the selected panel or on the selected shape - with every expression to pick from", name),
                (box, onShape) => FaceEditing.Place(box, new Dictionary<string, string> { [slot] = design }, ElementLayer.Foreground, oneEye: oneEye, share: Share(onShape)));
        ElementChoice Limb(string name, LimbPart part) =>
            Choice(name, part == LimbPart.Arm ? T("{0} of its own, in the selected panel or on the selected shape - drag its hand or elbow to bend it", name) : T("{0} of its own, in the selected panel or on the selected shape - drag its foot or knee to bend it", name),
                (box, onShape) => NewLimb(part, box, onShape));
        ElementChoice Shape(string name, string key, double size) =>
            Choice(name, T("{0}, as a shape to colour and reshape", name), (box, _) => NewPartShape(key, box, size));

        return (
            [
                Face(ExpressionPreset.Happy), Face(ExpressionPreset.Laughing), Face(ExpressionPreset.Neutral), Face(ExpressionPreset.Sad),
                Face(ExpressionPreset.Angry), Face(ExpressionPreset.Surprised), Face(ExpressionPreset.Wink)
            ],
            [
                Feature(T("Eyes"), StickerSlots.Eyes, "round"), Feature(T("One eye"), StickerSlots.Eyes, "round", LimbSide.Left), Feature(T("Brows"), StickerSlots.Brows, "thick"),
                Feature(T("Nose"), StickerSlots.Nose, "pointed"), Feature(T("Mouth"), StickerSlots.Mouth, "simple")
            ],
            [
                Limb(T("Arm"), LimbPart.Arm), Limb(T("Leg"), LimbPart.Leg),
                Shape(T("Hand"), "hand/organic/mitten", 0.2), Shape(T("Foot"), "foot/organic/shoe", 0.25), Shape(T("Head"), "head/organic/egg", 0.4), Shape(Tc("part", "Body"), "torso/organic/pear", 0.45)
            ]);
    }

    /// <summary>A new face's features: eyes with whites, so they show on any colour, and a plain mouth. No nose - it's one click in the inspector.</summary>
    private static IReadOnlyDictionary<string, string> DefaultFeatures { get; } =
        new Dictionary<string, string> { [StickerSlots.Eyes] = "round", [StickerSlots.Brows] = "thin", [StickerSlots.Mouth] = "simple" };

    private LimbElement NewLimb(LimbPart part, Rect2D box, bool onShape)
    {
        var arm = part == LimbPart.Arm;
        var length = Math.Min(box.Width, box.Height) * (onShape ? 0.7 : 0.45);
        var end = ShapeLibrary.Instantiate(arm ? "hand/organic/mitten" : "foot/organic/shoe");
        return LimbEditing.Place(box, part, new LimbForm(LimbStyle.Tube, length * (arm ? 0.16 : 0.18), End: end, EndSizeMm: length * (arm ? 0.32 : 0.5)), length, _newLimbStyle, ElementLayer.Foreground);
    }

    private ShapeElement NewPartShape(string key, Rect2D box, double size)
    {
        var side = Math.Min(box.Width, box.Height) * size;
        var shape = ShapeLibrary.Instantiate(key);
        return new ShapeElement(ElementId.New(), ElementLayer.Foreground, new ModuleFrame(new Point2D(box.MidX, box.MidY), side, side, 0).Place(shape.Anchors), true, _newLimbStyle);
    }

    /// <summary>
    /// Puts a face, a feature or a limb in the selected (or first) panel and selects it, in one
    /// undo step. With a shape, picture or group selected it goes on that, sized to it and in its
    /// layer - a face in its middle, an arm at its side, a leg under it - and so does whatever's inserted next.
    /// </summary>
    private void InsertBodyPart(Func<Rect2D, bool, PanelElement> make)
    {
        if (_selectedPanelId is not { } panelId || !Working.Panels.TryGetValue(panelId, out var panel))
        {
            if (Working.PanelOrder.Count == 0)
                return;
            panelId = Working.PanelOrder[0];
            panel = Working.Panels[panelId];
        }

        var selected = SelectedElement;
        var host = selected is ShapeElement or PictureElement or GroupElement or SpeedLinesElement ? selected
            : _lastPlaced is { } last && selected?.Id == last.Part ? panel.Elements.FirstOrDefault(e => e.Id == last.Host)
            : null;
        var room = Bounds(panel);
        var element = make(host is null ? room : PanelElements.VisualBounds(host), host is not null);
        if (host is not null)
        {
            element = ElementEditing.SetLayer(element, host.Layer);
            if (element is LimbElement limb)
                element = Attached(limb, PanelElements.VisualBounds(host), panel);
        }
        else
        {
            // The same thing twice isn't put exactly over itself.
            while (panel.Elements.Any(e => e.GetType() == element.GetType() && PanelElements.Bounds(e) is var there && PanelElements.Bounds(element) is var here
                       && Math.Abs(there.Left - here.Left) < 0.5 && Math.Abs(there.Top - here.Top) < 0.5))
                element = ElementEditing.Move(element, 4, 4);
        }

        Apply(EditPanel(Working, panelId, p => EditResult<Panel>.Success(p with { Elements = [.. p.Elements, element] })));
        var index = IndexOfElement(panelId, element.Id);
        if (index < 0)
            return;
        _lastPlaced = host is null ? null : (element.Id, host.Id);
        Tool = PageEditorTool.Select;
        SelectElement(panelId, index);
    }

    /// <summary>A new limb where it would grow out of <paramref name="box"/>: an arm from its right side and then its left, a leg from under it, either side of the middle.</summary>
    private static LimbElement Attached(LimbElement limb, Rect2D box, Panel panel)
    {
        var flipped = LimbEditing.Flip(limb);
        (LimbElement Limb, Point2D At)[] places = limb.Part == LimbPart.Arm
            ? [(limb, new Point2D(box.Right - box.Width * 0.04, box.MidY)), (flipped, new Point2D(box.Left + box.Width * 0.04, box.MidY))]
            : [(limb, new Point2D(box.MidX - box.Width * 0.2, box.Bottom - box.Height * 0.06)), (flipped, new Point2D(box.MidX + box.Width * 0.2, box.Bottom - box.Height * 0.06))];
        var taken = panel.Elements.OfType<LimbElement>().Where(l => l.Part == limb.Part).Select(l => l.Root).ToList();
        var (placed, at) = places.FirstOrDefault(p => !taken.Any(t => Math.Abs(t.X - p.At.X) < 1 && Math.Abs(t.Y - p.At.Y) < 1), places[0]);
        return LimbEditing.Move(placed, at.X - placed.Root.X, at.Y - placed.Root.Y);
    }

    // ---------------------------------------------------------------- a face

    private static readonly FaceElement BlankFace = new(default, ElementLayer.Foreground, new Rect2D(0, 0, 10, 10), []);

    /// <summary>A tile of the face as <paramref name="face"/>: just its look, at one size and upright.</summary>
    private static FaceElement Sample(FaceElement face)
    {
        var frame = FaceFrames.Of(face);
        return face with { Rotation = 0, Bounds = new Rect2D(0, 0, frame.Width / 5, frame.Height / 5) };
    }

    private IReadOnlyList<ElementChoiceRow>? _faceExpressionRows;
    private IReadOnlyList<ElementChoice>? _faceExpressionChoices;
    private IReadOnlyList<ElementChoiceRow>? _faceFeatureRows;
    private IReadOnlyList<FaceColorChoice>? _faceColorChoices;
    private IReadOnlyList<ElementChoice>? _limbEndChoices;
    private IReadOnlyList<ElementChoice>? _limbStyleChoices;

    /// <summary>The expression presets, on the selected face; none for a single feature, whose own row says it all.</summary>
    public IReadOnlyList<ElementChoice> FaceExpressionChoices => _faceExpressionChoices ??= SelectedFace is { } face && FaceEditing.ExpressionSlots(face).Count(face.Has) > 1
        ? ExpressionPresets.All.Select(preset => new ElementChoice(T(preset.Name), T(preset.Name), Sample(FaceEditing.Apply(face, preset)),
            new RelayCommand(() => EditSelectedFace(f => EditResult<FaceElement>.Success(FaceEditing.Apply(f, preset)))), FaceEditing.PresetOf(face) == preset)).ToList()
        : [];

    public bool HasFaceExpressionChoices => FaceExpressionChoices.Count > 0;

    /// <summary>Mix your own: a row of expressions for each feature the face has that changes with them.</summary>
    public IReadOnlyList<ElementChoiceRow> FaceExpressionRows => _faceExpressionRows ??= SelectedFace is not { } face ? [] : FaceEditing.ExpressionSlots(face).Select(slot =>
    {
        var current = FaceEditing.VariantOf(face, slot);
        return new ElementChoiceRow(slot == StickerSlots.Eyes && face.OneEye is not null ? T("Eye") : T(StickerSlots.Get(slot).Label), ExpressionPresets.Vocabulary[slot]
            .Where(v => v != "wink" || face.OneEye is null) // takes two
            .Select(v => new ElementChoice(T(ExpressionPresets.VariantName(slot, v)), T(ExpressionPresets.VariantName(slot, v)), Sample(FaceEditing.SetVariant(face, slot, v)),
                new RelayCommand(() => EditSelectedFace(f => EditResult<FaceElement>.Success(FaceEditing.SetVariant(f, slot, v)))), v == current)).ToList());
    }).ToList();

    /// <summary>Whether the selected face has an expression at all - a nose hasn't.</summary>
    public bool HasFaceExpressions => FaceExpressionRows.Count > 0;

    /// <summary>What the expression button says: the preset's name, a single feature's own, or "My mix".</summary>
    public string FaceExpressionName => SelectedFace is not { } face || FaceEditing.ExpressionSlots(face) is not { Count: > 0 } slots ? ""
        : slots.Where(s => FaceEditing.VariantOf(face, s) != ExpressionPresets.Neutral || face.Has(s)).ToList() is [var only] ? T(ExpressionPresets.VariantName(only, FaceEditing.VariantOf(face, only)))
        : FaceEditing.PresetOf(face) is { } preset ? T(preset.Name) : T("My mix");

    /// <summary>A row for each feature a face can have: its designs in the library, and None.</summary>
    public IReadOnlyList<ElementChoiceRow> FaceFeatureRows => _faceFeatureRows ??= SelectedFace is not { } face ? [] : FaceElement.Slots.Select(slot =>
    {
        var worn = face.Features.GetValueOrDefault(slot);
        ElementChoice Choice(string name, string tip, string? design, PanelElement? shown) =>
            new(name, tip, shown, new RelayCommand(() => EditSelectedFace(f => FaceEditing.SetFeature(f, slot, design))), design == worn);
        var label = T(StickerSlots.Get(slot).Label);
        List<ElementChoice> choices = [Choice(T("None"), worn is not null && face.Features.Count == 1 ? T("{0} is all there is here - delete it instead", label) : T("No {0}", label.ToLowerInvariant()), null, null)];
        choices.AddRange(StickerLibrary.StickerLibrary.ForSlot(slot).Select(s =>
        {
            var design = s.Key.Split('/')[1];
            var alone = BlankFace with { Features = new SortedDictionary<string, string> { [slot] = design }, Colors = face.Colors };
            return Choice(T(s.Name), T(s.Name), design, Sample(alone));
        }));
        return new ElementChoiceRow(label, choices);
    }).ToList();

    /// <summary>The colours the selected face's designs use, each to change.</summary>
    public IReadOnlyList<FaceColorChoice> FaceColorChoices => _faceColorChoices ??= FaceColors();

    public bool HasFaceColors => FaceColorChoices.Count > 0;

    private IReadOnlyList<FaceColorChoice> FaceColors()
    {
        if (SelectedFace is not { } face)
            return [];
        var drawn = new Dictionary<string, ColorValue>(StringComparer.Ordinal);
        foreach (var (slot, design) in face.Features)
            foreach (var (key, color) in StickerLibrary.StickerLibrary.Find(slot + "/" + design)?.Asset.Sticker.Colors ?? [])
                drawn.TryAdd(key, color);
        (string Slot, string Label, string Tip)[] known =
        [
            (StickerSlots.Eyes, T("Eyes"), T("The colour of the eyes")),
            (StickerSlots.Hair, T("Brows"), T("The colour of the brows")),
            ("lips", T("Lips"), T("The colour of the lips")),
            (CharacterDefinition.SkinSlot, T("Skin"), T("The colour of what skin there is: the eyelids when they're half closed, the nose"))
        ];
        return known.Where(k => drawn.ContainsKey(k.Slot)).Select(k => new FaceColorChoice(k.Slot, k.Label, k.Tip, drawn[k.Slot].Hex, face.Colors?.GetValueOrDefault(k.Slot) is { Hex: not null } c && face.Colors.ContainsKey(k.Slot) ? c : null,
            new RelayCommand<PaletteColor>(picked =>
            {
                if (picked is not null)
                    EditSelectedFace(f => EditResult<FaceElement>.Success(FaceEditing.SetColor(f, k.Slot, picked.Color)));
            }))).ToList();
    }

    /// <summary>Whether the face has a pair of eyes to move apart.</summary>
    public bool HasFaceEyes => SelectedFace?.Has(StickerSlots.Eyes) == true;

    public bool CanSpaceFaceEyes => HasFaceEyes && !IsOneEyed;

    /// <summary>How far apart the eyes are, in percent of how they're drawn - a gesture while dragged, one undo step.</summary>
    public double FaceEyeSpacing
    {
        get => (SelectedFace?.EyeSpacing ?? 1) * 100;
        set
        {
            if (Math.Abs(value - FaceEyeSpacing) >= 0.5)
                EditSelectedFace(f => EditResult<FaceElement>.Success(FaceEditing.SetEyeSpacing(f, value / 100)));
        }
    }

    /// <summary>Just one eye, for a cyclops - put in again for a creature with three.</summary>
    public bool IsOneEyed
    {
        get => SelectedFace?.OneEye is not null;
        set
        {
            if (value != IsOneEyed)
                EditSelectedFace(f => EditResult<FaceElement>.Success(FaceEditing.SetOneEye(f, value ? LimbSide.Left : null)));
        }
    }

    /// <summary>Mirrors the selected face or limb.</summary>
    public IRelayCommand FlipElementCommand { get; private set; } = null!;

    private void EditSelectedFace(Func<FaceElement, EditResult<FaceElement>> edit) =>
        EditSelectedElement(e => e is FaceElement face ? edit(face) is var result && result.IsValid ? EditResult<PanelElement>.Success(result.Value) : EditResult<PanelElement>.Failure(result.Error!)
            : EditResult<PanelElement>.Failure(T("That isn't a face.")));

    private void EditSelectedLimb(Func<LimbElement, LimbElement> edit) =>
        EditSelectedElement(e => e is LimbElement limb ? EditResult<PanelElement>.Success(edit(limb)) : EditResult<PanelElement>.Failure(T("That isn't an arm or a leg.")));

    /// <summary>Changes the selected element: live while a slider is being dragged, one undo step either way, and none at all when nothing changes.</summary>
    private void EditSelectedElement(Func<PanelElement, EditResult<PanelElement>> edit)
    {
        if (SelectedElement is not { } element || _selectedPanelId is not { } panelId)
            return;
        if (edit(element) is { IsValid: true } same && Equals(same.Value, element))
            return;
        var result = EditElementInPanel(Working, panelId, _selectedElementIndex, edit);
        if (IsGestureActive)
            UpdateGesture(result);
        else
            Apply(result);
        RaiseElementDerivedChanged();
    }

    // ---------------------------------------------------------------- a limb

    /// <summary>What the end of the selected limb is called: "Hand" or "Foot".</summary>
    public string LimbEndLabel => SelectedLimb?.Part == LimbPart.Leg ? T("Foot") : T("Hand");

    /// <summary>The hands (or feet) in the shape library, and none.</summary>
    public IReadOnlyList<ElementChoice> LimbEndChoices => _limbEndChoices ??= LimbEnds();

    private IReadOnlyList<ElementChoice> LimbEnds()
    {
        if (SelectedLimb is not { } limb)
            return [];
        var worn = limb.Form.End is { } end ? ShapeLibrary.SourceOf(end) : null;
        RelayCommand Set(ModuleShape? shape) => new(() => EditSelectedLimb(l => LimbEditing.SetForm(l, l.Form with { End = shape })));
        List<ElementChoice> choices = [new(T("None"), limb.Part == LimbPart.Leg ? T("No foot - it just ends") : T("No hand - it just ends"), null, Set(null), limb.Form.End is null)];
        choices.AddRange(ShapeLibrary.ForKind(limb.Part == LimbPart.Arm ? ShapeLibrary.Hand : ShapeLibrary.Foot).Select(s =>
            new ElementChoice(T(s.DisplayName), T(s.DisplayName), new ShapeElement(default, ElementLayer.Foreground, new ModuleFrame(default, 8, 8, 0).Place(s.Instantiate().Anchors), true, limb.Style), Set(s.Instantiate()), s == worn)));
        return choices;
    }

    /// <summary>How the limb is drawn: an even tube, tapering, in two pieces, or a thin line.</summary>
    public IReadOnlyList<ElementChoice> LimbStyleChoices => _limbStyleChoices ??= SelectedLimb is not { } limb ? [] : new[]
    {
        (LimbStyle.Tube, T("Tube"), T("As thick all the way")), (LimbStyle.Taper, T("Taper"), T("Thinner towards the end")),
        (LimbStyle.Pieces, T("Pieces"), T("Two separate pieces, like a puppet's")), (LimbStyle.Stick, T("Stick"), T("A thin line, like a stick figure's"))
    }.Select(s =>
    {
        var form = limb.Form with { Style = s.Item1 };
        if (s.Item1 == LimbStyle.Pieces && form.Upper is null)
        {
            var piece = ShapeLibrary.Instantiate("piece/geometric/block");
            form = form with { Upper = piece, Lower = piece };
        }
        var sample = new LimbElement(default, ElementLayer.Foreground, limb.Part, new Point2D(0, 0), new Point2D(5, 5), new Point2D(11, 1),
            new LimbForm(form.Style, 3, form.Taper, Upper: form.Upper, Lower: form.Lower), limb.Style with { StrokeWidthMm = Math.Min(limb.Style.StrokeWidthMm, 0.6) });
        return new ElementChoice(s.Item2, s.Item3, sample,
            new RelayCommand(() => EditSelectedLimb(l => LimbEditing.SetForm(l, l.Form with { Style = form.Style, Upper = form.Upper, Lower = form.Lower }))), limb.Form.Style == s.Item1);
    }).ToList();

    public double LimbLength
    {
        get => SelectedLimb is { } limb ? LimbEditing.Length(limb) : 0;
        set => SetLimb(value, LimbLength, MaxLimbLength, l => LimbEditing.SetLength(l, value));
    }

    public double LimbThickness
    {
        get => SelectedLimb?.Form.ThicknessMm ?? 0;
        set => SetLimb(value, LimbThickness, MaxLimbThickness, l => LimbEditing.SetForm(l, l.Form with { ThicknessMm = value }));
    }

    public double LimbEndSize
    {
        get => SelectedLimb is { Form: var form } ? form.EndSizeMm ?? 2 * form.ThicknessMm : 0;
        set => SetLimb(value, LimbEndSize, MaxLimbEndSize, l => LimbEditing.SetForm(l, l.Form with { EndSizeMm = value }));
    }

    public bool HasLimbEnd => SelectedLimb?.Form.End is not null;

    // A slider clamps a size past its end when it's bound; that mustn't change the limb.
    private void SetLimb(double value, double current, double max, Func<LimbElement, LimbElement> edit)
    {
        if (HasSelectedLimb && Math.Abs(value - current) > 0.01 && (current <= max || IsGestureActive))
            EditSelectedLimb(edit);
    }

    // How far the limb sliders go; a limb made bigger by its handles stays as it is.
    public const double MaxLimbLength = 200;
    public const double MaxLimbThickness = 50;
    public const double MaxLimbEndSize = 80;

    /// <summary>The skin colours, as the character editor offers them.</summary>
    public IReadOnlyList<SkinSwatch> LimbSkins => CharacterEditorViewModel.Swatches;

    public IRelayCommand<SkinSwatch> SetLimbSkinCommand { get; private set; } = null!;

    // ---------------------------------------------------------------- posing a limb

    /// <summary>The selected limb's wrist or ankle and its elbow or knee, on the page: the dots that pose it.</summary>
    public IReadOnlyList<Point2D> LimbElementHandles => SelectedLimb is { } limb && !HasMultiSelection && LimbEditing.Baked(limb) is var baked ? [baked.Tip, baked.Joint] : [];

    public void BeginPoseLimbElement(PanelId panelId, int index) => BeginGesture();

    /// <summary>The hand (or foot) reaching for <paramref name="target"/> - or, for the <paramref name="joint"/>, the whole limb swung to point its elbow there.</summary>
    public void UpdatePoseLimbElement(PanelId panelId, int index, bool joint, Point2D target) =>
        UpdateGesture(EditElementInPanel(Committed, panelId, index, e => e is LimbElement limb
            ? EditResult<PanelElement>.Success(joint ? LimbEditing.Swing(limb, target) : LimbEditing.Reach(limb, target))
            : EditResult<PanelElement>.Failure(T("That isn't an arm or a leg."))));

    // ---------------------------------------------------------------- telling the views

    private void RaiseBodyPartSelectionChanged()
    {
        OnPropertyChanged(nameof(HasSelectedFace));
        OnPropertyChanged(nameof(HasSelectedLimb));
        OnPropertyChanged(nameof(IsFaceContext));
        OnPropertyChanged(nameof(IsLimbContext));
        FlipElementCommand.NotifyCanExecuteChanged();
    }

    /// <summary>Raised only when something the inspector shows changed: moving or turning a face mustn't redraw forty tiles on every pointer move.</summary>
    private void RaiseBodyPartsChanged()
    {
        object? key = SelectedElement switch
        {
            FaceElement face => face with { Bounds = default, Rotation = 0, Layer = default },
            LimbElement limb => (limb.Id, limb.Form, limb.Style, limb.Flipped, Math.Round(LimbEditing.Length(limb), 3)),
            _ => null
        };
        if (Equals(key, _bodyPartsKey))
            return;
        _bodyPartsKey = key;
        (_faceExpressionRows, _faceExpressionChoices, _faceFeatureRows, _faceColorChoices, _limbEndChoices, _limbStyleChoices) = (null, null, null, null, null, null);
        foreach (var name in (ReadOnlySpan<string>)
                 [
                     nameof(FaceExpressionChoices), nameof(HasFaceExpressionChoices), nameof(FaceExpressionRows), nameof(HasFaceExpressions), nameof(FaceExpressionName),
                     nameof(FaceFeatureRows), nameof(FaceColorChoices), nameof(HasFaceColors), nameof(HasFaceEyes), nameof(CanSpaceFaceEyes), nameof(FaceEyeSpacing), nameof(IsOneEyed),
                     nameof(LimbEndLabel), nameof(LimbEndChoices), nameof(LimbStyleChoices), nameof(LimbLength), nameof(LimbThickness), nameof(LimbEndSize), nameof(HasLimbEnd)
                 ])
            OnPropertyChanged(name);
    }
}
