# Keyboard shortcuts

**Status: implemented** (issue #139). Which keys do what, and how people change them.

## 1. What the user gets

File › Options › Keyboard shortcuts lists every changeable shortcut by group. Click its keys,
press the new ones: they work at once, and every keycap (hold Ctrl) and menu shows them.
Keys in use move to the new owner and the row says what lost them; ↺ puts one back, *Reset
all* everything. Esc cancels, Backspace leaves a shortcut with no keys.

## 2. The pieces

- **`KeyboardShortcuts.Current`** (Stanley.Editors) is the only list: an entry per action with
  its id, name, group, scope, default keys and the keys it has now. One per process, because
  XAML has nowhere to be handed one from.
- **Showing them**: `local:Shortcut.For="Duplicate"` on any button or menu item. It fills in
  `Shortcut.Keys` (the keycap) or `MenuItem.InputGesture` and keeps it right as the keys change
  (weak references, so ribbon tabs and menus can go away). An unknown id throws as the XAML
  loads. `Shortcut.Keys="Enter"` with literal text is only for fixed keys. A status-bar hint
  naming keys uses `HintFor`, never a literal "Ctrl+G".
- **Doing them**: page and character scope in `PageCanvasControl.OnKeyDown`, after the fixed
  keys, through `OnPage` and `Run`; window scope as `KeyBindings` rebuilt by
  `MainWindow.BindShortcuts`. The Pages pane takes Duplicate's keys for the page.
- **Keeping them**: `AppSettings.Shortcuts`, one `Shortcut.<id>=Ctrl+J` line per *changed*
  shortcut (commas between several, nothing after `=` for none). Defaults aren't written, so
  they can improve later; ids this version doesn't know are left alone. The file is also the
  way to give one action several keys.

## 3. Adding a shortcut

Add a line to `KeyboardShortcuts.All`, a case to `PageCanvasControl.Run` (or
`MainWindow.BindShortcuts`), and `Shortcut.For` on its button and menu item in both layouts.
`KeyboardShortcutsTests.No_two_defaults_share_keys` catches a clash. A shortcut can start with
no keys (`""` for its defaults, as the two Distribute ones do): it's listed for the user to give
it some.

## 4. Rules worth knowing

- **Fixed keys** - Enter, Esc, Delete, Backspace, Space, Tab, F2, the arrows - mean different
  things by context and can't be given away or changed. Tab on the page selects the next thing
  on it; F6 / Shift+F6 (`NextArea`, `PreviousArea`, changeable) go round the window's areas and
  make its buttons take the keyboard (docs/accessibility.md §3).
- **Window shortcuts run before a text box sees the key** (Avalonia handles `KeyBindings`
  first), so `ProblemWith` refuses them plain letters, Ctrl+A/C/V/X, and Ctrl+Alt - which is
  AltGr, how Polish and many other keyboards type letters.
- For the same reason all of them are unbound while `IsRecording`, or pressing Ctrl+S to choose
  it would save.
- A selected character's shortcuts (F, Q, S) may share keys with a tool and win while a character
  is selected. Nothing else may share.
- Matching counts Cmd as Ctrl and the number pad as the main keys, and drops Shift when nothing
  uses it: Ctrl++ is typed Ctrl+Shift+= on many keyboards.
- `KeyboardShortcuts.Current` is shared by every window in a test run: a headless test that
  changes it resets it in a `finally`. Opening a main window loads its settings afresh.
