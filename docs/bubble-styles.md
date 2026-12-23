# Bubble styles, joined bubbles and bent lettering

**Status: implemented.** Tails have their own doc (docs/bubble-tails.md); how a bubble grows to
fit its words is in docs/inline-text-editing.md.

## 1. What the user gets

- **Eight bubble styles.** Speech, Shout, Whisper and Thought, and now **Radio** (a saw-toothed
  box with a lightning-bolt tail: phones, radios, robots), **Caption box** (a plain rectangle
  for narration, pale yellow, no tail until you add one), **Burst** (a many-pointed explosion)
  and **Wobbly** (a wavering outline: weak, ill, drunk). They are in the top bar's bubble menu,
  the inspector's Bubble section (two rows of icons), Insert and Bubble on the ribbon, and a
  bubble's right-click › Style.
- **Fill.** A bubble can be any colour (Fill in the Bubble section / Bubble tab); *Automatic*
  goes back to the style's own (white, or the caption's yellow).
- **Joined bubbles.** One speaker saying two things in a row: with a bubble selected, **Add
  joined** puts a second one below it, joined by a short neck, ready to type in. With two or
  more bubbles selected the same button reads **Join** and joins those. **Separate** parts
  them. A joined run is drawn as one outline - no line across the neck - and the neck follows
  whichever bubble moves.
- **Bent lettering.** Free text can arch: the **Bend** slider (Text section / Text tab), or the
  orange dot in the middle of a selected text, dragged up or down. **Boom** and **Zap** are
  one-click sound effects (bold, outlined, arched) next to the existing Sound effect kind.

## 2. Styles (`BubbleStylePreset`, `BubbleStylePresets`)

A style is an enum value plus what `BubbleStylePresets` says about it - add a style there and
everything else follows:

| | outline (`GenerateShape`) | tail (`TailKindFor`) | own fill | starts with a tail |
|---|---|---|---|---|
| Radio | `SawBox`: a rectangle with saw teeth | `Lightning` | white | yes |
| Caption | `AnchorRing.Rectangle` | `SmoothTriangle` | `CaptionYellow` | no |
| Burst | `Burst`: long and short spikes, seeded by nothing (same every time) | `SmoothTriangle` | white | yes |
| Wobbly | `Wavy`: `WaveCount` smooth waves round an ellipse | `SmoothTriangle` | white | yes |

`All` is the order every menu lists them in, `Name` / `Description` the label and tooltip
(the view model's `BubbleStyleChoices` is what the right-click menu is built from),
`TextPadding` how much of the box the words must stay clear of - a caption's words go nearly
edge to edge, a burst's stay well inside its spikes. `BubbleTextRenderer` reads the padding from
there; that is the only thing this feature changed in it.

The shape is regenerated from the style whenever the bubble is resized or restyled, as before,
so none of the outlines is stored as anything special: an old reader would still draw the
anchors, and only trip over the unknown `style` / tail `kind` word.

`Bubble.Fill` is null for "the style's own" and is not written then (`SetBubbleFill` turns the
style's own colour back into null). `BubbleRenderer.FillOf` is the one place that resolves it.

**Insert › Caption (the text kind) still makes free text**, not a caption box: free text turns,
fits to its words and can sit behind the characters, and comics and tests rely on it. The caption
box is for narration that should behave like a bubble (grows to fit, tails, joins, the Layers
pane's bubble rows). Old comics are untouched either way.

## 3. Tails on the new outlines (`TailPath.ProfilePath`)

The original tail builders walk the outline's *parameter* to find the two base points, which
works on an oval or a rounded box but not on an outline with dozens of anchors (a base 0.02 of
the way round a burst is a fraction of one spike). So for any outline that isn't "plain"
(`HasPlainOutline`: at most 8 anchors, one of them smooth) and for every `Lightning` tail,
`Generate` goes to `ProfilePath`: the base is measured in millimetres square across the tail's
direction, the shape is closed through the bubble's centre (so the union with the outline can't
leave a gap whatever the spikes do), and the sides follow a *profile* - a list of
(along, across) points - `TaperProfile` for a plain tail, `BoltProfile` for the lightning bolt.
A bend (docs/bubble-tails.md) bends the centre line the profile is laid along.

The first four styles' tails are drawn exactly as before - a test holds that.

## 4. Joined bubbles

**Model.** `Bubble.JoinedTo` is the id of *one* other bubble in the same panel; null and not
written when it isn't joined. Nothing else is stored - no neck geometry, no group object - so
a diff of joining two bubbles is one line. `BubbleJoins` (ProjectModel) reads it:

- joins have no direction: a group is a connected component (`Group`, `Leads`), so A→B, B→C
  is one run of three, and the same run can be written several ways;
- an id that isn't in the panel, or the bubble's own, is ignored - a hand-edited or
  half-merged file never breaks drawing;
- `Neck(a, b)` is a straight band from centre to centre, `NeckWidthFraction` of the smaller
  bubble's shorter side wide. Being worked out each time, it follows a moved bubble and
  simply gets longer when they are apart. Overlapping bubbles need no neck, and the band
  then vanishes inside them.

**Editing** (`BubbleJoining` in Stanley.Editing, called from
`PageEditorViewModel.BubbleStyles.cs`): `Join` chains the picked bubbles in reading order
(top to bottom, then left to right) and never makes a ring; `Separate` clears the picked
bubbles' joins and any pointing at them; `Without` is what **delete** uses - a bubble taken
out of the middle of a run hands its join on, so the rest stay joined, and one of a pair
leaves the other whole; `Rejoined` is what **copy / paste / duplicate / Alt+drag** use - a
copied bubble on its own comes out unjoined (`Clippings.Copy` clears it), bubbles copied
together are joined to *each other's copies*, never back to the originals. A whole copied panel
keeps its joins the same way. All of it is ordinary document edits, so undo and redo need
nothing special.

`AddJoinedBubble` makes the second bubble in the first's style, fill and lettering, without a
tail (the speaker is already pointed at), below and a little right of it or wherever it fits
in the panel, and opens the text editor on it.

**Drawing.** `PageRenderer` calls `BubbleRenderer.DrawInPanel` for every bubble in the stack.
An unjoined bubble draws as always. A joined group is drawn **once, where its lead is** (the
member lowest in `Panel.Bubbles`), by `BuildJoinedPath`: the union of every member's outline,
tails and necks, filled and stroked in the lead's fill; then each member's words. The other
members draw nothing at their own place in the stack.

**Gotchas.**

- Because the group draws at its lead, sending *one* member behind a character in the Layers
  pane does nothing visible unless it is the lead. The pane marks members ("Speech bubble,
  joined") so this isn't a mystery.
- Members keep their own style: a shout joined to a whisper unions fine but is stroked plain
  (the lead's fill, the page's stroke) - a whisper's dashes don't survive a union. Joining
  bubbles of one style is the case that looks right.
- The neck isn't a thing you can click: hit-testing, selection outlines and handles are still
  per bubble.
- Joins are within one panel. Cut one of a pair into another panel and it arrives unjoined.

## 5. Bent lettering

`TextStyle.Bend` is how far the middle of a line rises above its ends, as a fraction of the
text box's width: positive arches up, negative sags, 0 (the default, not written) is straight;
held to `TextStyle.MaxBend`. Living in the style, it travels with presets, "next text"
settings, copy and paste for free. `TextEditing.SetBend` / `BendTo` / `BendHandle` are the
editing side; the view model's `TextBend` is the slider (-100..100) and `TextBendHandle` the
dot.

`ElementRenderer.DrawText` lays the lines out as it always does and, when `Bend` isn't 0, hands
them to `BentText.Draw` instead of drawing them straight. `BentText.Layout` puts each letter
(text element, so emoji and combining marks stay whole) on a circle through the line's ends
and its raised middle, turned to follow it; lines of a multi-line text sit on concentric arcs.
Outlines are drawn for the whole text first and fills after, so a thick outline never covers
its neighbour's fill. Letter widths come from the same `Lettering` measuring straight text
uses.

**Gotchas.**

- The dot shows only on a single selected text that has words and no box (a boxed caption
  bent inside a straight box looks wrong, though the slider will still do it), and not while
  the text is being typed in.
- The box doesn't grow for the arch: a strongly bent text pokes out above its selection frame
  (or below, bent down). Fit to text measures the straight text.
- The inline editor shows the text straight while typing; it bends on Enter.
- Bent text is laid out a letter at a time, so kerning pairs and ligatures are not applied,
  and anything `DrawText` does per run for straight text must be done again in `BentText` to
  show on bent text.
- Under about 0.03 a dragged bend snaps to straight.
