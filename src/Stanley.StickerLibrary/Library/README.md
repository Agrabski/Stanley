# Stanley starter library

The stickers and pattern tiles in this folder are the art Stanley ships for dressing
characters. Wearing one copies it into the user's project, so comics made with them
carry these files.

**They are released under CC0 1.0** (see `LICENSE`): no rights reserved, so a comic
using them carries no licence obligations. This applies to the art in this folder only;
Stanley's code is AGPL-3.0.

Only add art that is your own original work (and that you release here under CC0) or
that is already CC0. No third-party art under any other licence.

Layout: `<slot>/<key>/sticker.json` in Stanley's project format, plus any
`variants/<variant>/<view>.svg` art, and `patterns/<name>.svg` tiles. A library
sticker's `id` is a placeholder; a fresh one is minted when it's worn.

Drawn art follows the template conventions (`StickerTemplates.Export`): the default
body is 1000 units tall with the origin on the ground between the feet, each part is
a top-level layer named after it, `class="slot-<name>"` makes a shape follow that
colour slot (greys such as the ink outline stay as drawn), and a 3-unit line matches
the body's outline. Faces carry the expression vocabulary as variants (eyes: neutral,
happy, sad, angry, wide, closed, wink, halfClosed; brows: neutral, raised, angry, sad,
skeptical; mouth: neutral, smile, grin, open, shout, frown, o, smirk, doubtful,
sinister). Pattern tiles are one repeat per view box, with `slot-ground`, `slot-1`
and `slot-2` classes.
Animal ears (`ears/`) are drawn neutral, up, down and back, and tails (`tail/`) neutral, up,
down and puffed; Stanley picks one to go with the face. They're tagged `slot-hair`, so they
match the hair. A tail's layer says where it grows from (`data-stanley-pivot="x,y"`: the hip
from the front, the small of the back from the side), and its root goes on inside the body.
Prints (`print/`) are symbols for clothes: one Pin art part named `print` on the
chest, in `class="slot-print"`, clipped to the clothes underneath (`clip: clothes`);
leave details as holes rather than fixed colours, so they read in any colour.
Shapes (`shapes/<kind>/<category>/<name>.json`, kinds `head`, `torso`, `hand`, `foot`,
`piece`; categories `organic`, `geometric`, `abstract`) are the outlines characters are
built from (docs/shape-characters.md §8): each is one `ModuleShape` in the project
format, a closed ring of bezier anchors in a unit box (0,0)-(1,1), y down, with no
`source` (a copy gets `library:shapes/<key>` when it's taken). Heads, torsos and pieces
fill the box; hands and feet keep their proportions, their long side spanning it, hung
from the top centre (the wrist or ankle). Like everything here they are original and CC0.
