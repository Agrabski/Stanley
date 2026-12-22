# Asset packs — reusable, shareable content across comics

**Status: built.** All nine slices of §10 are implemented (grouping, the
storage core, keep and add, staying in step, packs, sharing files, double-click, stickers, patterns, backgrounds and poses, and the CLI); §11 has what's left for later. This supersedes `my-characters.md`, which
designed sharing for characters only. It came out of #99 ("save a group as an
asset you can move between comics"), which needs #86 ("group several objects
into one") first, and generalises the whole "My Characters" idea (still the
right model) to every kind of reusable content instead of characters alone.
Treat it as the current working plan unless the user says otherwise; nothing
here is final. See `CLAUDE.md` for the project's overall priorities.

Scope: grouping panel objects into one object (#86), saving anything reusable —
a group, a character, a sticker, a pattern, a background, a pose — under a
name so it can be reused across comics and shared with other people. It does
not change how any of these things are built, drawn or posed.

## 1. The problem, from the user's side

In their words:

- "I built a little rocket ship out of shapes and text. I want to drop it into
  every panel of this chapter without rebuilding it." (#86, #99)
- "Someone on the forum made a great prop / sticker pack / background. Can I
  use it?"
- "I made Alice. I want her in my new comic." (`my-characters.md` §1, unchanged)
- "I gave Alice a new haircut. Did my finished comic change?" Silent change is
  still the worst thing that can happen to this user.
- "I copied my comic to a USB stick and Alice — or my rocket ship — is gone."
- "My new Space Cats story needs the whole crew, their ship, and the nebula
  background again. Do I rebuild it all by hand?"

None of package, path, tag, commit, version, sync or manifest means anything
to this user. A feature that needs those words fails the project's first
priority. "Asset" is the one piece of jargon this plan keeps, because there's
no plainer word that covers a group, a character, a sticker and a background
at once — the UI calls it **My Assets**, matching what Stanley already calls
individual library items internally (`StickerAsset`).

## 2. Decisions

1. **Anything reusable lives in My Assets**: one place per user, every comic
   can see it, like My Characters but for every kind of content. There are no
   packages, paths or git references in the default UI.
2. **An asset pack can hold any mix of kinds.** A "Space Cats crew" pack can
   be four characters, their ship (an object group), and a nebula background,
   shared as one file. This is the generalisation `my-characters.md` §11 left
   for later ("groups inside a comic's own pane") plus the part #99 actually
   asks for (object groups) — done as one mechanism instead of two.
3. **Keeping is deliberate**: a star, or *Keep in My Assets*, on whatever's
   selected — a group on the page, a character, a sticker in the picker, a
   background, a saved pose. The relevant gallery also offers items from your
   recent comics, so first reuse needs no preparation.
4. **Every comic contains its own copy of everything it uses.** My Assets is
   a convenience, not a dependency: if it's lost, any comic still renders and
   any asset can be put back by re-adding it.
5. **Changing a kept asset asks one plain question**: just in this comic, or
   everywhere? *Just in this comic* is pre-selected, as a bar, never a modal.
6. **Other comics never change by themselves.** They show a before/after
   preview with **Update** and **Keep as is**.
7. **Sharing means sending a file.** Double-clicking it adds the assets.
   Sending a newer file updates the receiver's copy.
8. **Git compatibility comes from the file format**, never from a feature the
   user has to operate. Stanley doesn't run git.
9. **Copies keep ids.** *Duplicate* (new id) stays the way to fork anything.
10. **Packs sort My Assets like albums**, and can mix kinds freely — this is
    the "group" from `my-characters.md` §2.9, renamed so it stops colliding
    with the page-level *group* from #86 (§3): a **pack** lives in My Assets
    and can hold characters, object groups, stickers, patterns, backgrounds
    and poses in any combination; a **group** lives on a page and only holds
    panel elements. A pack can be added to a comic in one step and shared as
    one file. Deleting a pack never deletes what's in it. Packs exist only in
    My Assets — a comic's own folders don't change.
11. **Building a pack is deliberate and happens in the gallery.** The My
    Assets page lets the user multi-select across every kind at once (an
    object group here, two characters there, a background) and name the
    result — not just something that falls out of keeping items one at a
    time. §6.2 spells this out; it's the direct answer to "a gallery for
    creating a named pack of anything, in any combination."
12. **Grouping objects on a page (#86) is a separate, smaller feature that
    this depends on.** It ships first, on its own, because it's useful with
    no asset-pack machinery at all (a rocket ship you can drag as one object
    in *this* comic).

## 3. Object grouping (#86) — the prerequisite

Selecting several panel elements (shapes, free text, pictures, speed lines —
the "Panel elements" from `CLAUDE.md`, not bubbles or characters, which have
their own placement model and stay out of a `GroupElement`, see §3.1) and choosing **Group**
(ribbon, right-click, `Ctrl+G`) replaces them with one new panel element:

- **`GroupElement`**: an ordered list of child `PanelElement`s, each still
  holding its own absolute geometry — no separate position/rotation/scale
  field on the group itself, because no `PanelElement` stores one today
  (`TextElement`/`PictureElement` keep an absolute `Rect2D`, `ShapeElement`
  absolute anchors). A group is exactly today's transient multi-selection
  (`PageEditorViewModel`'s "drags as one, nudges as one, deletes as one undo
  step", `CLAUDE.md` Shift+click) made persistent: **Move** translates every
  child by the same delta (recursing for nested groups); **Resize** rescales
  every child from the group's old bounding box to the new one, the same
  rect-to-rect remap `ElementEditing.Refit` already does when a panel itself
  is resized. **Rotation is out of scope for v1** — nothing in Stanley
  rotates an element today, and inventing that primitive is a separate,
  larger piece of work this issue doesn't need to unblock #99.
- **Ungroup** (`Ctrl+Shift+G`) dissolves it back into loose elements at their
  current absolute positions — already true by construction, so this is
  just removing the wrapper, a lossless round trip.
- A group is one selectable, draggable and resizable object; double click
  (or a ribbon button) enters it to select/edit a child without ungrouping,
  the way entering a group works in vector editors.
- **To front / To back**, copy/cut/paste/duplicate, Alt-drag, and undo/redo
  all treat a group as one `PanelElement` — no special-casing needed beyond
  `GroupElement` itself implementing the same interfaces existing elements do.
- Nested groups (a group containing a group) are allowed, since it falls out
  of `GroupElement`'s children being `PanelElement`s — no extra code, but v1
  UI need not expose grouping a group beyond what "select the group + another
  element + Group" already does naturally.

This slice alone closes #86 and is useful with zero asset-pack UI.

### 3.1 Grouping characters and bubbles too (#125)

A shape and a character couldn't be grouped ("Group" stayed greyed out), which
is the "group a character with its prop" case open question 2 below said to
revisit. **A `GroupElement` still can't hold them** — a character's box comes
from its definition, rig and pose (`PageEditorViewModel.CharacterBounds`),
none of which `PanelElements.Bounds` in `Stanley.ProjectModel` can see, and
the group would have to draw between the two element passes. So the user still
just presses **Group** (Ctrl+G) and the editor picks the mechanism:

| The selection is… | Group makes… |
|---|---|
| elements only, all on one side of the characters | a `GroupElement` (§3, unchanged) |
| anything else: a character, a bubble, elements from both sides of the characters | a **link**: each member keeps its own list and z-order and gets the same `GroupLinkId` |

- `PanelElement.Link` (base record, `init`), `CharacterInstance.Link` and
  `Bubble.Link`, all `GroupLinkId?`, `WhenWritingNull` so an ungrouped page's
  JSON is unchanged. Scoped to one panel, like an `ElementId`. Pure functions:
  `Grouping.Link` / `Unlink` / `MembersOf`.
- **A link is only ever a selection.** `PageEditorViewModel.Select` (and
  `ToggleSelect`, for Shift+click) adds every member sharing a link of anything
  it selects (`AddGroupedSiblings`, `ToggleGroup`), and the existing
  multi-selection machinery does the rest — drag, nudge, Alt+drag and delete
  are already "one undo step for the whole selection". Rendering, hit-testing,
  bounds and the drawing order never look at `Link`. The canvas calls
  `SelectGroupOf` before a press or right-click so a press on an unselected
  member drags the whole group. The only way to reach one member is to Ungroup.
- **Grouping a group with something else makes one bigger group** (every
  selected member gets one new link; the old ones simply stop existing).
  **Ungroup** on a link removes it from everything selected (`Grouping.Unlink`);
  on a lone `GroupElement` it unwraps as before. If both are true of a
  selection, the link goes first.
- **Anything that copies must not copy the link into the original's group.**
  `Clippings.Copy` (bubble, element, character) sets `Link = null`;
  `Clippings.Copy(Panel)` keeps a panel's groups (they're all inside it);
  `BeginDuplicateSelection` (Alt+drag) and Copy/Cut/Paste/Duplicate of a
  multi-selection (`Clippings.Copy(SelectionClipping)`, `docs/clipboard.md`) give the
  copies a group of their own via `Clippings.Relinker`. `Grouping.Group` clears the link of what it wraps. New
  code that builds a copy of one of these three records needs the same care —
  `with { ... }` alone carries the link over.
- **Not for linked groups (yet):** resizing as one (a handle drags only the
  primary member, as in any multi-selection today), *Keep in My Assets*
  (`GroupElement` only — a character's own copy is kept via §6), and being one
  z-order slot (each member keeps its own place in the panel's stack, `docs/layers-panel.md`).

## 4. Vocabulary

| The user sees | Under the hood |
|---|---|
| My Assets | `Documents/Stanley/My Assets/`, one subfolder per kind, plus `packs/` |
| Group (on the page) | `GroupElement`, a `PanelElement` (§3) |
| *Keep in My Assets*, the star | Copy the asset's files there; record its fingerprint in the comic |
| *Just in this comic* / *Everywhere* | Whether saving the comic also writes My Assets |
| "Updated in My Assets", *Update* / *Keep as is* | Fingerprint comparison, replacing the comic's copy |
| A pack | `packs/<id>-slug.json`: a name and a list of `(kind, id)` refs, any mix of kinds |
| *New pack…*, *Add to pack ›* | Create/append a `packs/*.json` entry from whatever's multi-selected in the gallery, or from one kept item's menu |
| *Share…*, a `.stpack` file | A zip of the referenced assets, plus the pack definition when a named pack is shared |

Words the user never sees: package, path, tag, commit, version, sync,
fingerprint, manifest.

## 5. Kinds of asset and what "kept" means for each

| Kind | What's copied into My Assets | Kept from |
|---|---|---|
| Object group | The `GroupElement` and everything it references (art files it points at) | Right-click a group on the page |
| Character | Definition, wardrobe stickers, looks — exactly `my-characters.md`'s scope | Characters pane |
| Sticker | One sticker's `sticker.json` + art files, independent of any character | Sticker picker / wardrobe |
| Pattern | One fill pattern's tile art | Shape Fill picker |
| Background | A panel's background composition (colour/gradient/picture/props) | Background editor |
| Pose | Bone rotations + expression preset (angle-agnostic, per `character-and-project-plan.md`) | Pose gallery / "Save pose…" |
| Shape | One part's outline and hand-set sockets (`ShapeAsset`, docs/shape-characters.md §14.7) - **built** | Module tab / inspector / right-click a part › *Keep in My Assets* |

All six share one mechanism (§6–§9); only the fingerprinted file set and the
before/after preview renderer differ per kind, matching how `StickerAsset`,
`GroupElement`, `CharacterDefinition` etc. already differ as types today. All are
built; §10.5 says where stickers, patterns, backgrounds and poses differ from this table.

## 6. How it works for the user

This is `my-characters.md` §4 generalised; only what's different from that
design is spelled out here.

### 6.1 Keeping something

Wherever an asset of one of the six kinds is selected, its context menu gets
**Keep in My Assets** (a star). Once kept: **Save to My Assets** (when
changed), **Remove from My Assets** (with the same "comics that use it keep
their own copy" confirmation), and **Add to pack ›** (listing My Assets packs
plus *New pack…*). Writing happens immediately, with an **Undo** toast, same
as `my-characters.md` §4.1.

**Keep all in My Assets**, on the page and on the Characters pane, keeps
everything selected (or, on the Characters pane, every character) at once
into one named pack — a quick on-ramp for "save my whole scene as a kit", but
still just one instance of the general mechanism in §6.2.

### 6.2 Building a pack deliberately, in the gallery

Keeping things one at a time (§6.1) is how a pack usually *starts*, but the
My Assets page (the File-view page from §9) is where one is built on purpose:

- The page shows every kept asset in one grid, with kind filter chips (*All*,
  *Object groups*, *Characters*, *Stickers*, *Patterns*, *Backgrounds*,
  *Poses*) above it — chips narrow what's shown, they don't limit selection.
  (Built, the later kinds' chips showing only when there's one; §10.2 says where the rest of this section differs.)
- **Multi-select works across chips.** Switching from *Characters* to
  *Backgrounds* keeps whatever was already ticked, so picking two characters,
  an object group and a background for one pack means: tick two, switch
  chip, tick one, switch chip, tick one.
- **New pack…** (toolbar, or right-click on a selection) names the current
  selection and saves it to `packs/`, in any combination of kinds — this is
  the literal "gallery allows for deliberately creating a named pack
  containing groups of objects, character designs or individual assets, or
  any combination of these" behaviour this section exists to spell out.
- An existing pack is just a saved chip of its own (*My packs* in the filter
  row): opening one selects its members, so **Add to selection**, remove a
  member, and **Save as new pack…** / overwrite the open pack all fall out of
  the same multi-select, no separate "edit pack" UI needed.
- Dragging a tile onto a pack tile in the pack list adds it, matching
  `my-characters.md` §4.5's "drag characters onto a group on the My
  Characters page", generalised to any kind.

### 6.3 Adding an asset to a comic

Each kind's existing picker (Characters pane's *Add character*, the sticker
picker, Shape Fill, the background editor, the pose gallery) gains a **My
Assets** section alongside its built-in library, plus **From your other
comics** and **Add from file…** — same three sources as `my-characters.md`
§4.2, just present in six places instead of one. The page canvas additionally
gets an **Insert from My Assets…** command for object groups, since there's
no existing "picker" for arbitrary panel content to extend.

Picking a tile copies the asset in, keeping its id, and (for an object group)
drops it in placement mode the way pasting does.

### 6.4 Staying in step, and sharing

Unchanged from `my-characters.md` §4.3–§4.6: the Just-here/Everywhere bar,
the before/after badge with Update/Keep as is, and Share…/**Add from
file…**/drag-and-drop for `.stpack` files — all generalised to work over any
kind and over mixed-kind packs. A shared pack's before/after view shows a
strip of thumbnails (one per member) rather than one character figure when
it's mixed-kind.

## 7. Files and data

### 7.1 The comic: same layout, one new field per kind

Exactly `my-characters.md` §6.1's pattern, generalised: whatever file already
names an asset (`character.json`, a future `group.json` for a `GroupElement`
saved to disk — see below, `sticker.json`, a pattern's own JSON, a saved
background or pose file) gets one optional field, `myAssetsVersion`, holding
the fingerprint it last matched. `null` is omitted, so nothing existing
changes shape. A placed group records it too (`GroupElement.MyAssetsVersion`, built with
slice 4): each place a group is used is updated, or kept as is, on its own.

A `GroupElement` living only inline inside a panel's `page.json` has nothing
to attach a version to; keeping one in My Assets is what gives it its own
`group.json` under the comic's `objects/` folder (new — mirroring `stickers/`,
`patterns/`), which the panel then references by id the way it already
references stickers. This is the one real schema addition: **panels can
reference an out-of-line object-group definition**, not just inline elements.

### 7.2 The My Assets folder

```
Documents/Stanley/My Assets/
  characters/<id>-alice/...              # exactly my-characters.md §6.2
  objects/<id>-rocket-ship/
    group.json
    art/...                              # pictures the group's elements reference
  stickers/<id>-.../sticker.json + art
  patterns/<id>-.../pattern.json + tile.svg or .png
  backgrounds/<id>-.../background.json + art
  poses/<id>-....json                    # Pose { id, name, data, lift? }
  shapes/<id>-slug.json                  # ShapeAsset { id, name, shape }: one file, a shape has no art (built)
  packs/<id>-slug.json                   # { name, members: [{kind, id}, ...] }
```

Each kind's folder is read/written by the same store code a comic uses for
that kind — `objects/` by whatever `Stanley.ProjectModel` uses to persist a
panel's elements today, `characters/` by `CharacterStore` (`my-characters.md`
§9), and so on — so the format can never drift between "in a comic" and "in
My Assets". A pack file is the same shape as `my-characters.md`'s character
group, with a `kind` tag added to each member entry so it can mix kinds.

### 7.3 Fingerprints

One `AssetFingerprint(kind, files)` function replaces `CharacterFingerprint`,
built the same way (SHA-256 over canonical, id-keyed, sorted paths; SVG line
endings normalised; JSON already canonical per `ProjectJsonOptions`) but
parameterised over which files make up "the asset" for each kind. The states
table (`my-characters.md` §6.3: Not kept / Matches / Changed here / Changed in
My Assets / Changed in both / Unknown history) is unchanged and kind-agnostic.

**Shapes (built, #173).** A comic's copy of a kept shape is inline in
`character.json` - `ModuleShape.Source = "my-assets:shapes/<id>"` plus
`ModuleShape.MyAssetsVersion` - with no comic-side shapes folder. The fingerprint
(`ShapeFingerprint`) covers the outline and sockets only, not the name (the comic's copy
has none), so renaming in My Assets changes nothing for the characters using it. The
comic's anchors are refitted to the part's box, so "changed in My Assets" must compare
against the stored `MyAssetsVersion`, never a fingerprint recomputed from the comic's
anchors. Any edit to a part's points or sockets drops both `Source` and
`MyAssetsVersion`. `MyAssetsLibrary.Shapes()` is cached (galleries rebuild on every
slider step) and cleared on its own writes and `MoveTo`, so shapes added on disk outside
Stanley show only after that.

### 7.4 The share file

A `.stpack` file (short for "Stanley pack") is a zip, `stanley-assets.json` first for content-based
recognition, exactly `my-characters.md` §6.5's shape:

```
Space Cats crew.stpack
  stanley-assets.json         # { "format": 1, "stanley": "<version>" }
  characters/<id>-alice/...
  objects/<id>-rocket-ship/...
  backgrounds/<id>-nebula/...
  packs/<id>-space-cats-crew.json   # only when a named pack was shared
```

Import validation is unchanged from `my-characters.md` §6.5: relative paths
under the seven known top-level folders only, no `..`, a pack file lists only
members present in the file, a cap on entry count and unpacked size, art
restricted to the formats each kind already accepts, JSON through the normal
readers, and any failure refuses the whole file with one plain message.

Sharing a hand-picked gallery selection that was never saved as a named pack
(§6.2) still works and writes no `packs/*.json` entry, exactly as
`my-characters.md` §6.5 already allowed for a hand-picked set of characters —
*New pack…* is for reuse, plain multi-select-and-Share is for a one-off send.

## 8. Git

Unchanged from `my-characters.md` §7: a comic's folder layout doesn't change
beyond the additive `objects/` folder (§7.1) and the one new optional field;
every clone still renders standalone; My Assets and `.stpack` files are for
convenience and for moving content between people, never referenced by a
comic; for advanced users, *Keep My Assets in…* a git repo gives it history
Stanley doesn't need to know about.

## 9. Where code goes

| Project | What |
|---|---|
| `Stanley.ProjectModel` | `GroupElement` and the `objects/` folder (§7.1); generalise `CharacterStore`'s pattern into per-kind stores; `AssetFingerprint`, `AssetShareFile` (the `.stpack` zip), `AssetPack`/`AssetPackId`, `myAssetsVersion` on each kind's definition. Avalonia-free, as `my-characters.md` §9 already specifies for the character slice. |
| `Stanley.Editing` | Pure functions: `Grouping` (page-level group/ungroup, §3), the kept/changed state machine and `Update`'s keep-what's-used rule, generalised over kind. |
| `Stanley.Editors` | Group/ungroup ribbon + right-click + ‘enter group’ on the page canvas; each picker's My Assets section; the Just-here/Everywhere bar; the before/after view (thumbnail strip for mixed packs); `MyAssetsLibraryViewModel` (renamed/generalised from `CharacterLibraryViewModel`), including the gallery's cross-kind multi-select and *New pack…* (§6.2). |
| `Stanley.App` | `AppPaths.MyAssetsDirectory` + settings entry, the My Assets File-view page (kind filter chips alongside the pack list), `Program.Main` dispatch for a `.stpack` argument, file-type registration. |

## 10. Delivery slices (each a PR, each green on its own)

1. **Grouping (#86).** `GroupElement`, group/ungroup, selection/hit-testing/
   rendering/undo integration, ribbon + right-click + `Ctrl+G`/`Ctrl+Shift+G`.
   Ships and closes #86 with no My Assets code at all.
   - Tests: group/ungroup round-trips losslessly (positions match pre-group).
     A group drags, resizes, rotates, copies, Alt-drags and deletes as one
     undo step. To front/back on a group behaves like on any element. Nested
     grouping works.
2. **Storage core.** `objects/` folder + `GroupElement` persistence; extract
   `CharacterStore`'s pattern generically; `AssetFingerprint` for object
   groups and characters first (the two kinds #99 and `my-characters.md`
   actually need); `MyAssets` read/write for those two kinds plus generic
   `AssetPack`.
   - Tests: as `my-characters.md` §10 slice 1, plus: a group saved to
     `objects/` and referenced from a panel round-trips byte-for-byte; the
     fingerprint changes when a child element changes and not on an
     unrelated panel edit.
3. **Keep and add — object groups + characters.** *Keep in My Assets* on a
   page group and on a character; the two pickers' My Assets sections;
   `AppPaths`, settings, File-view page skeleton (grid + kind chips, no
   multi-select/pack creation yet).
   - Tests: as `my-characters.md` §10 slice 2, run for both kinds.
   - *As built:* the Characters pane keeps its **New character** button and
     gains **Reuse a character** beside it (the gallery: My Assets, then each
     recent comic's characters) rather than folding both into one *Add
     character* button - a new character stays one click. A kept page group is
     named "Group N" and renamed on File › My Assets. What's fingerprinted for
     a group is position-free (children stored relative to the group's
     top-left, numbers rounded to 0.1 µm, child ids derived from the group's
     id), so dragging a kept group around - or inserting a fresh copy - never
     reads as a change; resizing it does. Recent comics are read when the
     gallery opens (cached for the session), not in the background. The comic's
     own `objects/` copies only ever grow, like its pictures, since another
     issue may still use one. Undo toasts for My Assets writes come with
     slice 4.
4. **Staying in step.** The bar, Everywhere-on-save, before/after with
   Update/Keep as is, the open/focus check — generalised, tested against
   object groups and characters.
   - Tests: as `my-characters.md` §10 slice 3.
   - *As built:* see §10.1.
5. **Packs (My Assets albums), mixed-kind, built deliberately (§6.2).**
   Cross-chip multi-select on the gallery page, *New pack…*, *Add to pack ›*,
   *Keep all in My Assets*, rename/delete/drag-onto, and *Add all* on a pack
   from any other picker — a pack mixing an object group with characters
   throughout.
   - Tests: as `my-characters.md` §10 slice 4, plus: selecting across two
     kind chips and choosing *New pack…* saves both kinds into one pack file;
     *Add all* from a mixed-kind pack adds every member as one undo step and
     skips ones the comic already has.
   - *As built:* see §10.2.
6. **Sharing files (`.stpack`).** Share…/Add from file…/drop-onto-window/
   import view — generalised validation over every kind My Assets has.
   - Tests: as `my-characters.md` §10 slice 5.
   - *As built:* see §10.3.
7. **Double-click / file association.** Same as `my-characters.md` §10
   slice 6, extension renamed.
   - *As built:* see §10.4.
8. **Extend to stickers, patterns, backgrounds, poses.** One PR per kind,
   reusing every mechanism above — each is "plug a new `AssetFingerprint`
   file set and a picker section into what slices 2–6 already built."
   Lowest priority: object groups and characters are what #99 and the
   existing design actually ask for.
   - *As built:* see §10.5.
9. **CLI, optional.** `stanley assets list`, `export`, `import` (any kind or
   a pack), superseding `my-characters.md` §10 slice 7's narrower command.
   - *As built:* see §10.6.

### 10.1 Staying in step, as built (slice 4)

**What the user sees.** Nothing while the copies match. When a kept thing changes in My Assets, a
character's row in the Characters pane gets an **Updated** pill (in the star's place) and the
selected group's inspector shows the same card (`AssetUpdateCard`): this comic's version beside My
Assets', what differs, **Update** / **Keep as is**, and - changed in both - **Save this one to My
Assets**. A star with a number beside the comic's name (words in the ribbon's title bar) opens File ›
My Assets, which lists everything outdated in the open issue first. In the character editor a note in
the stage's corner asks once, on the first change to a matching character, **Just here** or
**Everywhere**; ignoring it means just here. The right-click menus of rows and groups offer all of it
in either layout. Every write to My Assets at the user's click brings up "... saved to My Assets" with
an **Undo**, since the comic's own undo can't reach there.

**Where it lives.**

- `AssetSync` (Stanley.Editing): `KeptState`, the state from which copies moved, `Update` (My Assets'
  character plus the looks, stickers and tiles this comic still shows), `Differences`.
- `KeptAssets` (Stanley.Editors/Assets): compares a character or a placed group with the kept one,
  and `InPlaceOf`, which updates a group where it stands (middle, turn, scale, layer, id).
- `MyAssetsLibrary`: `Kept(id)` is a cached read, empty rather than throwing when the folder is
  missing or unreadable. `CheckForChangesAsync` compares names, sizes and dates; the window calls it when it's
  activated. The `Keep...` overloads give an undo, `Written` announces it.
- `CharacterLibraryViewModel.MyAssets` works out each `CharacterItem`'s state;
  `PageEditorViewModel.MyAssets` the selected group's and `OutdatedGroups`; `MyAssetsUpdates` gathers
  both for the count and the File page. The app's part is `MainWindowViewModel.MyAssets`.

**Rules and gotchas.**

- **Never compare raw fingerprints of a character.** Saving a comic drops stickers and tiles that were
  only tried on, which would read as a change; `KeptAssets.Essentials` leaves them out on both sides.
- A group's position, turn, layer and **even resizing are not changes**; stretching it is. (Slice 3 counted
  every resize.) Its name isn't compared either, so renaming in My Assets updates nothing. A character's
  name is part of it.
- A placed group without its own version (made before slice 4) uses the one of the comic's `objects/` copy.
- **Different**: My Assets has the same id but the comic never recorded a match, and they differ. Nothing says which
  is newer, so only the menu (and a group's inspector) offers anything.
- **Everywhere** writes at once, then on every Save, Save As and AutoSave (`SaveEverywhere`), never in a recovery snapshot. It
  looks at the folder first and never writes over a change it hasn't seen: that shows as updated in both instead.
  It lasts until the comic is closed or another issue is opened. The versions it sent are kept beside the undo
  history (`_sentVersions`), or undoing an edit would undo the record of the write.
- A failed write during a save is a message after the save; it never stops the comic being saved.
- Taking a kept group apart is how to change what's in it, so grouping more than half of the same pieces
  again - in the same session - links it back (`AsBeforeTakenApart`).
- A generated plant or building keeps its `Recipe` in My Assets (docs/generators.md).

**Left out, on purpose or for later.** No Front/Side toggle or per-look figures on the card - a line says
what differs. No Everywhere for groups. Removing something on File › My Assets still asks first and has no Undo
note. A kept **shape** has no update side: it can't be edited in My Assets yet, and re-keeping makes a new one. Groups in
other issues are offered when that issue is open (characters are shared, so they update for all, keeping what the other issues use).

### 10.2 Packs, as built (slice 5)

**What the user sees.** On File › My Assets a click on a tile picks it (framed and ticked), and picks stay
while other chips are looked at. The row above the grid then has **New pack…** (asks for a name in place, then
opens the pack), **Add to pack** and **Clear**; with nothing picked, that row holds one line saying what picking is
for, so the grid never moves. Packs are chips in a row of their own, which isn't there until there's a pack: a
click shows what's in one, with **Rename** and **Delete pack**, and **Take out of this pack** for what's picked. Tiles can be
dragged onto a pack's chip (all the picked ones, if the dragged one is picked), and a tile's right-click menu has *Add to pack ›*.
Deleting asks in the same red-buttoned bar as removing, and says what's in the pack stays.

In a comic, each pack is a row with **Add all** at the top of Insert › My Assets (both layouts) and of
the Characters pane's Reuse a character - one control, `PackPicker`. *Add to pack ›* is in the right-click menu of a kept
character or group once there's a pack. *Keep all N characters in My Assets ›* is on every row of the Characters pane when there are
two or more, and with several characters and groups selected on the page *Keep 2 characters, 1 group ›*
is in the inspector's My Assets section and the right-click menu; both ask only which pack: a new one named after the comic, or one there is.

**Rules and gotchas.**

- **Packs hold shapes too.** They're tiles on the same page, so a tile that couldn't be picked would be the surprise, and sharing
  (slice 6) will want them. Add all has nothing to do for one - every shape gallery already lists
  the kept shapes - so shapes aren't counted in the pickers, and a pack of only shapes isn't offered there.
- **Add all is the same from every picker:** characters join the Characters pane, groups go side by side in the selected
  panel, one undo step. "Already in this comic" means, for a group, *on a page of the open issue*
  (`GroupElement.SourceId`), not in `objects/`: copies there outlive the groups on the page, so a deleted one could never be added back.
- **Keep all only writes what isn't in My Assets yet.** One kept before goes in the pack as it is there, even if changed here
  since: overwriting it is §10.1's question. Loose shapes and bubbles in the selection can't be kept by themselves, which is why
  the menu says what it keeps. If a write fails there's one message and no pack; what was kept before that stays kept.
- *Add to pack* lists packs ticked when the thing is in them, and a click on a ticked one takes it out.
- `MyAssetsLibrary.AddToPack` / `TakeOutOfPack` read the pack's file again first, so another window's additions survive, and leave
  listed things that aren't there (yet) alone; only what exists is counted. A new pack never gets a name another has; a rename may.
- Keeping several things goes through `MyAssetsLibrary.Batch`: each `Changed` re-reads the folder and has every comic compare again.
- A comic's part is `ComicPacks`, on the page and Characters view models as `Packs`. It doesn't listen to anything: pickers call
  `Refresh` as they open. The File page's part is `MyAssetsPageViewModel`; its writes give no Undo note, as the File view
  covers it and each can be reversed there by hand (all but deleting, which asks).
- A `MenuFlyout` keeps the items it first opened with, and a `ContextMenu` has no `DataContext` yet at `Opening`:
  use `PackMenus.Open` (a new flyout each time) and `Opened`.

**Differs from the plan, or left out.** Opening a pack shows its things rather than picking them (§6.2), so there's no
overwriting a pack by accident; "save as new pack" is picking them and New pack…. No Add all for another
comic's characters. No New pack without anything picked. A pack's order is by kind and name, never by hand.

### 10.3 Sharing files, as built (slice 6)

**For the user.** On File › My Assets: **Share…** for what's picked, the open pack, a tile (or all that are picked, if it's one
of them) or a pack's chip; it saves one `.stpack` file. **Add from file…**, or dropping a `.stpack` anywhere on the window (also
with no comic open), shows what's in it in the page's place. What's new is ticked; what My Assets has in another version is
shown side by side with **Keep both** (the default: nothing is lost by clicking on), **Replace mine** or **Skip**; what's there already
is only listed. Then *Add N to My Assets*, and *Add to this comic* in the note after it.

**Where it lives.** `Stanley.ProjectModel/Sharing`: `AssetShareFile` (`Pack`, `Unpack`, `WriteFile`), `ShareFileNames`, `ZipDirectory`,
`SharedSvg`, `SharedArt`, `SharedForm`; `MyAssets.SaveTogether`. `Stanley.Editors/Assets`: `AssetSharing` (the whole check, drawing
included - always go through its `Read` and `Write`), `AssetImport` + `AssetImportView`, `MyAssetsPageViewModel.Sharing.cs`.

**Checking a stranger's file.** All in memory, before anything is shown or written; the first thing wrong refuses it whole with
`ShareFileException.DamagedMessage`, and `Reason` goes to the log. Never loosen one of these without a hostile test beside it:

- *The zip:* entries are counted by `ZipDirectory` before `ZipArchive` makes objects of them; bytes are counted as they unpack,
  then compared with the header's size and checksum. Limits: 200 MB file, 5,000 entries, 300 MB unpacked. No folders, links, devices or encryption.
- *Names:* safe on every system, not just this one (separators, drives, `..`, device names, invisible characters, two that differ in case).
  Ids are `[a-z0-9_]` only - `EntityIdValue` itself lets through more, `..` included - and equal the id inside. No path
  from the file is ever used: things are saved from the objects, under names Stanley makes. Anything left over that belongs to nothing refuses the file.
- *JSON:* the normal readers, after a scan for nulls, over-long texts and numbers past ±1,000,000, and followed by `ProjectJson.ThrowIfAnythingIsMissing`:
  the readers leave a missing property null, and it would only throw later, on some page.
- *SVG:* `StickerSvg.Parse` (VectSharp) **hangs on a `<use>` that uses itself and overflows the stack - which nothing can catch - on a
  looping clip path or deep nesting.** So `SharedSvg.Problem` follows every reference first, for loops, depth and how much it unfolds
  into, and refuses scripts, DTDs and anything outside the drawing. Art a user imports by hand, or that lies in a
  comic's folder, doesn't go through it: a user's own file may hold all of that. `StickerSvg` itself stops what would hang or crash it, wherever
  it's from (`docs/sticker-system.md` §6.5), or take far too long to read or draw - a shared file's art too.
- *Pictures:* by their first bytes, not their extension; size from the header (100 megapixels each, 400 together) before decoding. A group's must be named after their
  content (`IssueArt.NameFor`), as a comic knows its pictures by that name.
- *Then everything is drawn once*, small, and whatever that throws refuses the file. This runs off the UI thread.

A newer `format`, says "made with a newer version"; so did, before slice 8, the folders planned for it. A folder nobody has heard of is a damaged file, so a new
kind raises `Format` (§10.5).

**What's in a file.** `SharedForm` of each thing: without My Assets' fingerprints, picture metadata (location, author, comments; a photo's
orientation is kept), or what SVG editors note about paths and authors. It's also how "the same" is decided, so the sender recognises their
own file coming back. The bytes depend only on the content and Stanley's version. `Write` opens the result as the receiver would before saving it, so a
file that couldn't be opened is never sent; it names the culprit.

**Writing to My Assets.** `SaveTogether` writes everything to `.adding-<token>` inside the folder, then moves it into place, putting back what it moved
if any step fails. `AssetImport.Add` compares with My Assets again first: if anything changed since the questions were asked, it asks them again.
A pack that's there already gains members, loses none and keeps its name. Keep both gives the newcomer a new id and "(2)".

**Gotchas.** In a `ContextMenu`, `$parent[ItemsControl]` finds the menu itself, and the command is silently null: bind through
`$parent[app:Backstage]`. The page canvas takes file drops, so it has to let `AssetSharing.DroppedFile` through. Dropping several files opens the first.

### 10.4 Double-click, as built (slice 7)

**For the user.** Double-clicking a `.stpack` opens Stanley with §10.3's view of what's in it; nothing is added until *Add N to My
Assets*. A damaged file, or one gone by then, gives the same message as any other way in. With Stanley running already, Linux and Windows
start **a second window** (there's no single-instance mechanism); both see the same My Assets, and each looks for changes when it
comes to the front.

**Where it lives.** `LaunchArguments.SharedFile` decides: exactly one argument, ending in `.stpack`, that is an existing file. Everything
else stays the CLI's, a missing `.stpack` included. `App` hands the path to `MainWindow.OpenShareFile`, which waits for the
window to be shown and then does what a drop does. Velopack restarting to apply a downloaded update passes the argument on.

- **Linux (what ships):** `install.sh` writes the `.desktop` entry (`Exec=… %f`, `MimeType=`) and the shared-mime-info file, so
  someone who installed before this has to run it once more: self-update replaces only the AppImage. The type is
  `application/x-stanley-assets`, by extension or by content: the first zip entry's name is at byte 30, which is why the
  manifest has to stay first. Any package built later needs the same two (docs/linux-packaging.md).
- **Windows (no build yet):** `FileTypes/`. `ShareFileAssociation` is what's written to `HKCU\Software\Classes`, tested on an in-memory
  `IClassKeys`; `WindowsFileTypes` puts it on the real registry from Velopack's hooks, which run only on Windows, are killed after 15
  seconds (30 for install and uninstall) and must not throw. Stanley always adds itself to *Open with*, but becomes the default only if
  neither the user's nor the machine's classes have another program there: a value under `HKCU` hides the one under `HKLM`.
  An uninstall takes back only values that are still Stanley's, and nothing if they point at a Stanley installed elsewhere.
- **macOS (no build yet):** the file comes as `FileActivatedEventArgs` from `IActivatableLifetime.Activated`
  (`Application.TryGetFeature`, Avalonia 12), launching included, to the running Stanley. A bundle's `Info.plist` will need the type
  under `CFBundleDocumentTypes` and `UTExportedTypeDeclarations`; nothing makes a bundle today.

### 10.5 Stickers, patterns, backgrounds and poses, as built (slice 8)

**For the user.** Someone who keeps nothing sees nothing new until they have something of their own to keep. Then:

| Kind | Kept from | Taken from |
|---|---|---|
| Sticker | *Keep in My Assets* in the chosen sticker's settings | My Assets part of that slot's gallery |
| Pattern, texture | *Keep pattern / texture in My Assets* in the colour's dropdown | My Assets row beside the ready-made ones (for hair, under More patterns) |
| Background | the background picker, or right-click › Background | the same two places |
| Pose | the Pose gallery, or right-click › Pose (ribbon: Character › My poses, there only when it has something in it) | the same places, drawn on the selected character |

Keeping is offered only for **the user's own**: not a library sticker or tile, a palette or library background, a standing figure or a
ready-made pose (either way round) with nothing added. Not offered twice either: once kept the button goes. File › My Assets has a chip
for a kind only when there is one of it.

**Plain copies, not in step.** None of the four gets `myAssetsVersion`, an Updated mark or Just here / Everywhere (§7.1 said they would): a
worn sticker is fitted to its character, the others are simple values, and "your crouch has changed, update eleven panels?" is a question
nobody wants. A kept character stays in step with all it wears, as before.

**Where it lives.** `AssetStore` (ProjectModel) is one kind's folder: list, find, save, remove; `MyAssets.Stickers/.Patterns/.Backgrounds/.Poses`.
`KeptKind` (Editors) is the same with a cache, names and undo; `MyAssetsLibrary` has one per kind and `Everything`, `ToShare` over them all.
Everything can be listed, kept, packed and shared through those without any UI (for §10 slice 9). `AssetPreview` draws any kind: the page,
packs and the import view use it. What keeping and using *do* is in `Stanley.Editing`: `KeptStickers`, `KeptPatterns`, `KeptPoses`. To add
a kind, follow `Pose` (or `AssetKind.Pose`) through the code.

- **Sticker:** kept in the colours it's worn in. A pattern on it that is the character's own tile isn't carried along.
- **Pattern:** `pattern.json` says `isTexture` for a texture; a tile whose name the character or the library has gets `-2`.
- **Background:** picture, colour or gradient. No props (§5): those are elements of the panel, and an object group keeps them.
- **Pose:** the whole `PoseData` as it is, view and `HeadView` included, copied with `with`, so a field added to it later is kept, shared and
  applied without a change here (**but give it a check in `AssetShareFile`**). The face comes along when it isn't neutral, else the character's stays.
  Angles fit any body; how far the hips came down doesn't, so `Pose.Lift` (absent = on the floor) says how far the lowest foot or knee was
  off the floor and `KeptPoses.Apply` moves the hips until it is again: in a leap, far up
  on somebody short-legged, whose legs draw up less (0.45 of the height at most, on the blob; `BodyRig.HipsShiftRange` lets a pose go to 0.6).
  Dragging the hips stops at tiptoe (`BodyRig.HipsDragRise`). A Stanley from before draws hips no higher than that, so such a leap is lower in it. A pose isn't mirrored by which way the character faces: it faces the way it did.

**Sharing.** `Format` stays 1. Every version that opens `.stpack` files has these four folders on its list and says "made with a newer
version" before reading any of them; no version misreads one, and files without the new kinds still open in older ones. A next kind has no
such place kept for it, so **it raises `Format`**. In the My Assets folder itself, an older Stanley ignores the new folders and leaves out a pack that has a new kind in it (the file is untouched).
Checked beyond §10.3, each with a hostile test (`SharedKindsTests`): a pattern's one tile and a background's one picture must be there, be of a
known format and be what the JSON names; a pose's view, head view and bones must be ones that exist (an enum in JSON can be any number), each
bone once, and its angles, shift, lift and number of face parts within bounds. A sticker is worn, a tile repeated, a background laid in a panel
and a pose taken by a mannequin in the trial drawing.

**Differs from the plan, or left out.** Patterns are kept from a colour's dropdown, not Shape Fill, which has no patterns. No "From your other
comics" for these kinds: one would have to open every character and page to find them. Add all in a comic still adds a pack's characters and
groups only; the rest has no place to go without somebody or a panel to go on, and is in its gallery already.

### 10.6 The CLI, as built (slice 9)

```
stanley assets list [--kind character]
stanley assets export "Space Cats" -o cats.stpack      # a pack, with everything in it
stanley assets export Alice 068azotfq4 -o two.stpack   # things, by name or id
stanley assets import cats.stpack --show               # what's in it, and what importing would do
stanley assets import cats.stpack [--replace | --skip]
```

- **`list`** prints kind, name, id and the packs it's in, a line each, separated by tabs (as `issue list` does); packs are lines of their own, of kind
  `pack`. Kinds are as `--kind` takes them: `object-group`, `character`, `shape`, `sticker`, `pattern` (textures too), `background`, `pose`, `pack`.
- **`export`** takes an id before a name, and a name as written before one in other capitals. A name that fits several is refused with their
  kinds and ids; `--kind` narrows it. One pack at most, as a file holds one; other things may come along without joining it. An existing file needs `--force`.
- **`import`** is all or nothing, and by default keeps both where My Assets has another version. Each line says what was done (`added`, `kept both`, `replaced`,
  `skipped`, `same`), then the kind, name and id it has now; `--show` (or `--dry-run`) says what would be, and what's different.
- **The folder** is `AppSettings.MyAssetsDirectoryInUse`, as for the window, or `--folder`. One that's missing or unreadable is a message and exit code 1, not an
  empty list. Only `import` may start without one, and only the default: a chosen folder that isn't there may be on a drive that isn't plugged in.
  An open window notices what was imported when it comes to the front.

**Where it lives.** `Stanley.App/Commands/AssetsCommand` finds things and prints; the rest is `MyAssetsLibrary`, `AssetSharing` and `AssetImport`, the same as in
the window, so anything added to those (a kind, a check) is in the CLI too. `MyAssetsLibrary.CheckReadable` is for whoever must
tell a folder that can't be read from an empty one: `Packs`, `Kept` and `ToShare` take both as empty.

**Gotchas.**

- No Avalonia application is ever set up, so nothing here may need one. The trial drawing is plain SkiaSharp; `LetteringFonts.Install` only reads
  the bundled font out of its assembly. `AssetPreview` makes its brush when it's drawn, not before.
- Names go through `AssetsCommand.Plain` before they're printed, errors included: `AssetShareFile` refuses control characters in names, but a
  folder may hold anything, and characters that turn text around are let in. `export` compares names in that form, so what's listed can be typed.
- The reason a file is refused is printed after the message, in brackets; the window only logs it.

**Left out.** No keeping from a comic, renaming, removing or making packs from the CLI: that's what the window is for, and the folder is plain files.

## 11. Later, and open questions

**Later** (unchanged from `my-characters.md` §11 unless noted):
- Groups inside a comic's own Characters/page panes for a large cast or a
  busy panel — the My Assets pack already covers the cross-comic case.
- A creator name and plain-language credit/licence in `.stpack` files.
  Matters more now that packs can carry drawn art and props, not just
  character sliders — worth revisiting sooner than "later" once sharing
  ships (§10 slice 6), see `CLAUDE.md`'s licensing constraint on bundled art.
- Sharing by link or a web gallery; dragging a My Assets tile straight onto
  a panel; watching My Assets for changes while a comic is open.

**Open questions:**
1. **The file extension.** *Answered:* `.stpack` (instead of
   `my-characters.md`'s `.chp`).
2. **Can a group (§3) contain a character or a bubble?** *Answered by #125
   (§3.1):* yes, by tying them together with a shared link rather than by
   nesting them in a `GroupElement`.
3. **Do stickers/patterns/backgrounds/poses (§10 slice 8) all ship, or does
   #99 only need object groups + characters?** *Recommended:* ship 1–7 first
   and treat slice 8 as separate follow-up work, reusing this same doc.
   *Answered by #106:* all four did, afterwards (§10.5).
