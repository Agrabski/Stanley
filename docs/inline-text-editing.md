# Inline text editing — typing into a bubble or text box

**Status: implemented** (issue #19). How the text box that opens over a bubble (or a
free-text element) is kept looking like the lettering it will become once Enter keeps
it, and the traps that made it drift before.

Scope: `PageEditorView` (the inline `TextBox`, lettered by `EmphasisTextPresenter`), `PageCanvasControl` /
`PageCanvasDrawOperation` (what the canvas draws meanwhile), and the measurement in
`Stanley.Rendering` (`Lettering`, `BubbleTextRenderer`) they share. How a bubble's
shape or a text box's style is edited is elsewhere.

## 1. The goal

What you see while typing is what you get after Enter: same letter size, same words on
each line, the bubble (or text box) already the size it will be. The page draws lettering
with SkiaSharp (`BubbleTextRenderer.Draw`, `ElementRenderer.DrawText`); the editor is an
Avalonia `TextBox`. Two text engines, so every difference between them has to be removed
on purpose. The headless tests in `InlineTextFidelityTests` pin each one below.

## 2. The pieces

- **`PageEditorView.RefreshDraft`** works out what Enter would keep of the words typed so
  far, by asking the view model: `PreviewBubbleText` / `PreviewElementText`. They run the
  very edit `SetBubbleText` / `SetElementText` run (the shared `WithBubbleText` /
  `WithElementText`) on `Working` without applying it, so the preview can't drift from the
  commit - the bubble grown to fit (`BubbleEditing.GrowToFit`), pulled back inside its panel.
- The result is the **draft**: `EditingBubble.Draft` (a bubble) or
  `PageCanvasControl.EditingTextDraft` (a text element). `PageCanvasDrawOperation.WithoutEditedText`
  draws the draft in place of the stored one (the bubble's text blanked - the editor draws
  it), so the outline and box are the size Enter will leave them. Nothing is committed
  until Enter / focus loss; Esc throws the draft away.
- **`PositionTextEditor`** puts the box over the *draft's* text area
  (`BubbleTextRenderer.TextArea` / `ElementRenderer.TextArea`) at the lettering's real
  on-screen size. It re-runs on text change, restyle (`Working` changed), zoom and size
  changes. Left/right-aligned text keeps its box on that side when the box is widened.
- Words that haven't changed get **no draft**: `EndTextEdit` doesn't commit them, so a
  bubble someone dragged smaller than its text must keep spilling, not snap bigger on
  opening the editor.

## 3. What made them differ (don't reintroduce)

1. **A size fudge.** The editor used `size * zoom * 0.95` clamped to 11-160 px. Any zoom
   where that wasn't the real size changed where lines broke, worse the longer the
   text. The font size is now exactly `FontPoints.ToMm(pt) * zoom` (floor of 1 px only
   so it can't be zero). Zoomed far out, typing is small - that's the page's real size.
2. **The bubble grew only on Enter.** A long line overflowed the old bubble while typing,
   then the bubble grew (and re-wrapped) on commit. The draft grows it live.
3. **Layout rounding.** Avalonia rounds a box up to whole pixels (`UseLayoutRounding`);
   81.2 px became 82 px, wide enough to fit a word the page wraps. The editor has
   `UseLayoutRounding="False"` so its width is the text area's, exactly.
4. **Kerning and ligatures.** The page draws glyph by glyph (`canvas.DrawText`, no
   shaper); Avalonia's HarfBuzz shaping kerns pairs and applies `liga`/`clig`/`calt`,
   setting text narrower (6% on "AVATAR WAVY Ty To"). `PageEditorView.PlainGlyphs` turns
   those off (`FontFeatures`). If the page ever gains a shaper, drop this and kern both.
5. **Skia measures short at small sizes.** `SKFont.MeasureText` at the page's size
   (a few millimetres) comes out ~0.35% narrower than the real width - the font engine
   rounds the size - while the page draws those glyphs scaled up by the zoom and Avalonia
   lays out at screen size. `Lettering.Wrap` and `BubbleTextRenderer.NeededScale` measure
   through `Lettering.Measurer` (a copy of the font at 64x, answer scaled back), which
   matches Avalonia to three decimals. Use it for any new wrapping measurement.
6. **Grow-to-fit landing on a knife edge.** `NeededScale` bisects to the *smallest*
   scale that fits, so after growing, the widest line's width equals the area's width to
   within float noise, and two engines can break that tie differently. `FitSlack`
   (0.5%) gives the bubble a hair more room.

Line height and baseline already match (`font.Spacing` and `font.Metrics.Ascent` equal
Avalonia's line height and baseline, checked for the bundled Inter), so the editor sets
neither. A lettering font whose metrics Avalonia reads differently would be the place to
look first if a line pitch ever drifts.

## 4. Boxes that fit their text (#79)

A free text's box is either a size of its own that only ever grows downwards
(`TextEditing.GrowToFit`, the default) or kept as big as its words
(`TextElement.FitToText`, written only when on; *Fit to text* on the Text tab and in the
canvas layout's Box section). `PageEditorViewModel.SizedToText` is the one place that
picks, and every change of words or style goes through it, the inline editor's draft
included - so a new way to change a text must too.

- `ElementRenderer.NeededSize` measures: only the typed line breaks, unless a line is wider
  than the panel, which wraps it. It leaves 0.5% + 0.05 mm of slack for §3.6's knife edge.
- `TextEditing.FitToText` keeps the top and the aligned edge still, and slides the box back
  into its panel only if it was inside to begin with.
- It's measured with fields filled in. A field that changes later (the comic is renamed)
  doesn't refit the box until the text is next changed.
- Sizing the box by hand (`TextEditing.Resize`) turns it off; moving, copying and scaling
  with the panel don't.

## 5. Gotchas

- `TextBox.TextChanged` fires while `OpenTextEditor` fills the box; `_editing` is set
  first so the draft exists from the first frame.
- `EditingBubble` is a `record struct`; the canvas only repaints when the value changes,
  and `Draft` takes part in that equality (bubbles are records).
- `PageCanvasControl` doesn't import `ProjectModel.Issues` (it clashes with
  `Avalonia.Controls.Documents.TextElement`), so its draft property names the type in full.
- The test text should be long enough to need several lines; the failing cases are on
  the wrap boundary, which short strings never reach.
- The tests read the editor's own lines from `TextPresenter.TextLayout` (Avalonia 12); if
  that moves, the test helper `EditorLines` is the one place to fix.

## 6. A stressed word (mixed bold and italic, `Emphasis`)

Comics stress one word - **bold italics** in the middle of a plain line. Whole-text Bold and
Italic (`Bubble.Bold`, `TextStyle.Bold`) stay what they were; on top of them a bubble or a
free text can have `Emphasis`: stretches of its words that are bolder or more slanted (or
less) than the rest. Sticker prints don't have it.

**What the user does.** While typing, select words and press Ctrl+B / Ctrl+I (the `Bold` and
`Italic` shortcuts, changeable) or the Font group's B / I: just those words change, the editor
stays open, and the buttons show the selection's state (pressed only when all of it is).
With nothing selected - or not typing at all - the same keys and buttons are the whole bubble
or text, as before. What's typed inside or at the end of a stressed word is stressed too.
Enter keeps words and stress as one undo step; Esc throws both away.

### 6.1 The file format, and why

`Text` stays a plain string. Beside it, only where something is stressed:

```json
"emphasis": [
  "7,2 bold italic"
],
"text": "I said no!"
```

One string per stretch: start, length (C# string indexes: UTF-16 units, a line break is one),
then `bold` or `regular` and/or `italic` or `upright` (`EmphasisSpan`, its own converter).
A word left out means "as the whole text is", so `regular` / `upright` exist for the one
plain word in a bold bubble, and a bold stretch in a bold bubble simply stays bold.

Marks inside the text (`*no*`) would read better by hand, but were turned down:

- **Old comics.** A text that already has asterisks ("2 * 3", "\*sigh\*" lettered as typed)
  must draw as it did, so marks would need an opt-in flag per text anyway - two fields, like
  this, and two meanings of `text`.
- **Everything else reads `Text`.** The Layers pane's rows, fields (`{title}`), the text
  limits, tests, and whatever comes later (a search, a script export): with marks each
  would have to strip them or show asterisks; with spans each keeps working and at worst
  ignores the stress.
- **The editor is offsets too.** A text box's selection is a start and a length; spans are
  the same thing, with no escaping rules in between.

What it costs: an offset means nothing without counting, and a hand edit of the words above
a span leaves it on the wrong letters. So reading is forgiving - spans are clamped to the
text, may overlap (the later wins), and `EmphasisSpans.Normalize` tidies them into the
fewest, in order, whenever the words are set; a malformed string is an error like any other
bad JSON. A text with nothing stressed has no `emphasis` key at all (`null`, never `[]`), so
comics from before load and save byte for byte.

### 6.2 The pieces

- **Model** (`Stanley.ProjectModel`): `Bubble.Emphasis`, `TextElement.Emphasis` -
  `IReadOnlyList<EmphasisSpan>?`. `EmphasisSpans.Expand` turns spans into one answer per
  character and `Collapse` back; all the arithmetic is done on those two arrays, which is
  what keeps it short. `TextFields.Fill(bubble)` / `Fill(text)` fill fields in *and* move the
  spans along (a value is lettered as its field's `{` was) - use them, not
  `with { Text = fields.Fill(...) }`, or the stress lands on the wrong letters.
- **Editing** (`Stanley.Editing.EmphasisEditing`): `Set` (a stretch on or off; what equals
  the whole text's own setting is stored as nothing, so stressing and un-stressing leaves no
  trace), `IsAll` (the buttons' state) and `AfterEdit` (the spans after the words changed:
  the common start and end keep theirs, what's new takes after what it replaced or follows,
  but not across a line break). `BubbleEditing.SetText(bubble, text)` and
  `TextEditing.SetText` run `AfterEdit` themselves, so any caller that only knows the new
  words (a field appended, a test) keeps the stress on the right ones; the overloads taking
  spans are for the inline editor, which knows exactly.
- **Rendering** (`Stanley.Rendering.StyledLettering`): the same greedy wrap as
  `Lettering.Wrap` over runs, each measured (`Lettering.Measurer`, §3.5) and drawn in its own
  face from `Lettering.Font` - the family's real bold / italic face where it has one, Skia's
  embolden / skew where it doesn't, exactly as the whole-text flags. `StyledLettering.For`
  answers null when nothing drawn differs from the whole text (no spans, spans equal to it,
  spans on spaces only), and then `BubbleTextRenderer` / `ElementRenderer` take the path
  they always took - so plain text is pixel-for-pixel what it was. `Draw`, `NeededScale`
  (grow-to-fit), `NeededHeight`, `NeededSize` (fit-to-text) and the text's shrink-to-fit all
  branch on it. Line pitch and baseline are the whole text's own face's, so stressing a word
  never moves the lines. Export (PDF, PNG), thumbnails and the canvas all go through
  `PageRenderer` and so through these.
- **The editor** (`EmphasisTextPresenter`): an Avalonia `TextBox` letters everything in one
  face, so the inline editor's template (in `PageEditorView.axaml`: the Fluent one, less
  what this box never uses) swaps the stock `TextPresenter` for a subclass whose
  `CreateTextLayout` adds one `TextRunProperties` override per stressed stretch. The caret,
  selection and line breaks are then Avalonia's own over the mixed faces, and match the
  page's (`InlineEmphasisTests` pins lines and widths). The selection-colour override the
  base makes is folded into the same list - two lists can't be passed.
- **The view** (`PageEditorView`): `_emphasis` is the draft's spans, moved by `AfterEdit` on
  every `TextChanged` and handed to `PreviewBubbleText` / `SetBubbleText` (and the element
  ones) with the words, so the draft grows for the stressed word's width too. "Unchanged"
  now means same words *and* same stress (`EmphasisSpans.Same`).
- **The buttons** (`PageEditorViewModel.Emphasis.cs`): the view reports a non-empty selection
  as `InlineSelection` (its bold / italic state); while it's set, `IsTextBold` /
  `IsTextItalic` read it and their setters raise `InlineEmphasisRequested` instead of
  restyling the whole thing. The ribbon's and the inspector's B / I are the same two
  properties, and neither takes focus, so the editor stays open.

### 6.3 Gotchas

- **`+` is escaped in the comic's JSON** (`\u002B`, System.Text.Json's default encoder) -
  which is why a span is `7,2`, not `7+2`. Keep any new compact string free of `+ & < > '`.
- **Setting `CaretIndex` on a `TextBox` drops its selection** (as a click does). Tests select
  by setting `SelectionStart` / `SelectionEnd` after the caret.
- **Filling the box is a text change.** `OpenTextEditor` clears `_emphasis` before setting
  `Text` and sets it after, or the previous bubble's words would be diffed against this one's.
- **`AfterEdit` is a prefix / suffix diff**, exact for typing, deleting, pasting and replacing
  a selection (one contiguous change), a guess for anything else.
- **No "pending" style.** With no selection Ctrl+B is the whole bubble; there's no "bold from
  here on" at a bare caret. Type the word, select it, stress it.
- **A family whose bold face has taller metrics** than its regular would give Avalonia a
  taller line for the stressed row than the page draws (the page uses the whole text's face
  for every row). Inter's faces share theirs; look here first if a row's pitch drifts.
- Record equality on `Bubble` / `TextElement` compares `Emphasis` by reference (as `Tails`):
  compare with `EmphasisSpans.Same` or `SequenceEqual`.
