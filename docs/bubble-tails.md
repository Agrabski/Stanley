# Bubble tails - curving them

**Status: implemented** (issue #172).

## 1. What the user gets

A tail is straight until told otherwise. With a bubble selected its current tail (the one
**Remove tail** rings) shows a small dot in its middle: drag it and the tail bows that way,
drag it back on to the line between base and tip and it snaps straight. **Curved tail** on the
Bubble tab, the inspector's Bubble section and the tail's right-click menu turn a gentle bow on
and off in one click.

## 2. The model

`BubbleTail.Bend` is one number: how far the curve's middle is from the middle of the straight
line, as a fraction of that line's length, and to which side. Straight is 0 and isn't written to
the file, so older comics and diffs don't change. Being relative it needs no upkeep: moving
the bubble, the tip or the base, and scaling the panel, all keep the look of the curve.
`Control` and `PointOn` are the only places that turn it into geometry - the renderer, the
handle and the hit test all go through them.

`BubbleEditing` holds it to `MaxTailBend`; `BendTail` takes the point the pointer is at.

## 3. Drawing (`TailPath`)

- **Speech, whisper**: a ribbon round the centre line, tapering to the tip (`CurvedPath`). Its
  width is measured *square across the curve*. Offsetting the two edges along the bubble's
  outline instead looks simpler but pinches shut and crosses itself whenever the tail leaves at
  a slant - which curved ones mostly do. Only the first `BaseBlend` of it swings over from the
  outline's own two base points, so the union with the bubble has no gap.
- **Shout**: still a zigzag; its kink sits on the curve.
- **Thought**: the dots sit along the curve.
- **Radio, Caption, Burst, Wobbly** (docs/bubble-styles.md §3): outlines with too many anchors
  for the builders above, so `ProfilePath` builds the tail from a profile laid along the same
  centre line - a taper, or the `Lightning` kind's bolt - with its base measured in
  millimetres and closed through the bubble's middle.

## 4. Gotchas

- The bend dot is hidden while the tail is short on screen (`TailBendHandle`), where it would
  cover the tip's or base's own dot. The button and menu still work there.
