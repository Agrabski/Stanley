# Accessibility

**Status: implemented for names, keyboard reach, the page's selection as words, contrast and
spoken messages; never yet tried with a real screen reader** (see §8). Linux first (AT-SPI,
Orca) - Avalonia 12 carries its AT-SPI backend - but everything here goes through Avalonia's
automation tree, which is also what UI Automation and macOS read.

## 1. What the user gets

- Every button, box, slider, list item, tab and menu item has a **name** a screen reader can say.
- **Every tool can be reached without a mouse**: F6 / Shift+F6 go round the window's areas, Tab
  and the arrows between an area's buttons, Enter or Space press, Esc goes back to the page.
- On the page, **Tab and Shift+Tab go round what's on it** - each panel, then what's in it from
  the front to the back - and the page says what's selected: "Page 2, Panel 1: Speech bubble
  “Hello there”, 1 of 3 things".
- **Messages are read out** when they appear; a problem is called "Problem:" and interrupts.
- Stanley's own colours meet **WCAG AA** in both themes, and nothing is told by colour alone.

## 2. Names: by mechanism, not by hand

`AccessibleNames.Register()` (Stanley.Editors/Accessibility, called from `App.Initialize`)
gives every control that speaks an `AutomationProperties.Name` as it loads, and again when what
it was worked out from changes. Nobody names a button; they write a tooltip or a label, which
sighted people need too. In order:

- **Something to type in or set** (TextBox, Slider, NumericUpDown, ComboBox, ToggleSwitch): the
  label beside it (the nearest TextBlock before it in its panel, one level up if its wrapper
  holds nothing else), else its tooltip's head, its placeholder, or what it's a part of.
- **Something to press**: an `IAccessibleName` item (list rows whose words are a picture:
  `PageItem`), else its own words if it has three letters of them, else the tooltip's head, else
  the name of its `Shortcut.For` entry. A menu item or tab is its header. A drop-down in a
  `propertyRow` is "Label: words".
- The **head** of a tooltip (`AccessibleNames.Head`) is its first line up to the first of
  `". "`, `": "`, `" - "`, `" ("` or three spaces; the rest becomes the help text.
- The chosen item of a gallery (class `worn`) has **", chosen"** added (`AccessibleNames.Chosen`).

Names are set at style priority, so a name written by hand (`AutomationProperties.Name` in XAML
or code) always wins. That's for the few whose tooltip changes with their state (the Layers
pane's four move buttons) or whose placeholder is no name (the inline text editor).

**Gotcha:** Avalonia's own peer names a button with a picture for content after the picture's
type - "Avalonia.Controls.PathIcon" - which is worse than nothing and passes a naive "has a
name" check. `AccessibilityAudit.IsName` refuses anything that reads like a type name.

**The rule when adding UI: give an icon-only button a tooltip that starts with what it does,
and a box or slider a label before it.** `AccessibilityNameTests.Every_control_has_a_name`
walks both layouts - every ribbon tab, inspector state, File view page, flyout and menu, the
character editor - and fails naming any control without one. Set `STANLEY_A11Y_DUMP` to a folder
to get the list of every name it found, to read them through.

## 3. Reaching everything from the keyboard

Almost every button is `Focusable="False"` by style, on purpose: a click on a tool must leave
the keys with the page. `KeyboardReach` (Stanley.Editors/Accessibility,
attached by `MainWindow`) squares that with keyboard use by a **keyboard mode**:

- It comes on with **F6 / Shift+F6** (`NextArea` / `PreviousArea` in `KeyboardShortcuts`, so
  they can be changed) or the first Tab, and goes off at the next pointer press. While on,
  buttons, switches, sliders, combo boxes and tabs take focus (an override at animation
  priority, thrown away when the mode ends - nothing is changed for mouse users).
- The areas, in order (`MainWindow.Areas`): the top bar (or title bar, then ribbon), the dock's
  panes left to right, the inspector, a toast if one is showing. The File view, open, is the
  only area. F6 lands on the page itself, the selected row of a list, or an area's first button.
- **Arrows** move between an area's buttons by where they are on screen; Tab does in order.
  Enter and Space press. **Esc** closes a flyout and returns to the button that opened it;
  elsewhere it goes to the page.
- A flyout opened from the keyboard puts focus on its first item, so a gallery is arrows and
  Enter straight away.
- **Layers pane**: the list is one tab stop. Up/Down/Home/End pick rows, Left/Right close and
  open a panel, Ctrl+Up/Down bring forward and send backward, Enter goes to the page.
- **On the page** (`PageEditorViewModel.SelectNext`, `PageCanvasControl.OnSelectionKey`): Tab
  and Shift+Tab step through `SelectionStops()` - each panel in reading order, then its things
  from the front to the back, a group as one stop - and wrap. Not during a drag, freeform
  drawing or point editing; an empty page lets Tab through. The inline text editor is a
  separate TextBox with focus of its own, so typing never meets any of this. Arrows nudge,
  Enter edits text, as before.
- The **focus ring** is Fluent's own, unchanged: checked by eye on rendered frames in both
  themes (a tool on the title bar, the Layers list, the page).

## 4. The page as words

`PageCanvasControl.Accessibility.cs` gives the canvas an automation peer: a pane whose name and
read-only value are `SelectionSpeech.Describe(editor)` - page, panel, what's selected (named by
`LayerLabels`, as the Layers pane does), and how many things the panel holds - followed by the
status bar's problem or notice, if any. It's a polite live region and raises a name change
whenever the selection, the document or the message changes (coalesced, one per burst).

The things on the page are **not** peers of their own: a screen reader hears the selection, it
can't browse the page's contents except through Tab or the Layers pane.

## 5. Colour

- `AccessibilityContrastTests` holds each pair of Stanley's own brushes used as words on a
  background to 4.5:1, and marks (the chosen item's frame) to 3:1, in the light theme and the
  dark, tints laid over the ribbon included. **A new brush that carries text gets a line in
  `Pairs()`.** Fluent's own brushes aren't checked; disabled text is exempt, as in WCAG.
- Nothing by colour alone: the chosen gallery item is framed, tinted **and ticked**
  (`ChoiceHighlightTests`) and says ", chosen"; a problem is red and said as "Problem: …"; a
  `danger` button is red and its words say what it does ("Delete", "Remove", "Discard").

## 6. Messages

`Announcements` (registered with the names) watches every `TextBlock.message`,
`TextBlock.titleMessage` and the words of every `Border.toast`, and says them through the
window's `LiveAnnouncer` when they change or show: an unseen control that's a live region
(status bar role) whose name is the last message - assertive for a problem (class `problem`),
polite otherwise. A text block can't be its own live region: its name is its text, with nowhere
to say "Problem". **A new message needs only one of those classes** - which `ShowNotice` /
`ShowProblem` lines have already.

Toasts go by themselves after 30 seconds (export, My Assets) and are the last F6 stop while
they show, so Open, Show in folder and Undo can be reached. Everything else stays until
replaced. There are no animations or transitions in Stanley's XAML, so there's nothing for a
reduced-motion setting to turn off (Avalonia exposes none anyway); keep it so, or add the
setting with the first animation.

## 7. Where code goes

| What | Where |
| --- | --- |
| Names | `Stanley.Editors/Accessibility/AccessibleNames.cs`, `IAccessibleName.cs` |
| Keyboard mode, F6, arrows | `Stanley.Editors/Accessibility/KeyboardReach.cs`, `MainWindow.Areas` |
| Selection as words | `SelectionSpeech.cs`, `PageCanvasControl.Accessibility.cs` |
| Tab round the page | `PageEditorViewModel.KeyboardSelection.cs` |
| Messages | `Announcements.cs`, `LiveAnnouncer.cs` |
| Tests | `AccessibilityNameTests`, `KeyboardReachTests`, `AnnouncementTests`, `AccessibilityContrastTests` (headless), `KeyboardSelectionTests` (Stanley.Editors.Tests) |

## 8. Known missing, and what hasn't been checked

- **No real screen reader has been run.** Everything above is verified through Avalonia's
  automation peers in headless tests: names, live settings, name-change events, focus moves. How
  Orca speaks a `Pane` with a changing name, or the announcer's status role over AT-SPI, is
  untested - the first thing to try on a real desktop.
- Drawing, moving a panel's edge, resizing and rotating need a pointer. Nudging with the arrows,
  and Align, work from the keyboard.
- No peers for single things on the page (§4), and the Layers pane's rows aren't list items to
  a screen reader: what's picked there is heard through the page's name.
- `KeyboardReach` is one per process, for the main window: a pane torn off into its own window
  has no F6.
- Derived names are English, like the tooltips they come from; when the tooltips are
  translated the names follow, but `SelectionSpeech`, ", chosen", "Problem: " and the few names
  set in code (§2) are literals to translate.
- High-contrast themes and text scaling are whatever Fluent does.
