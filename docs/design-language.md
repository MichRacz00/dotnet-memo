# Design language

The Memo front end (`src/MemoApp/wwwroot`) uses a small, token-driven design language: a **skeuomorphic whiteboard-office** look. Paper notes, aluminium frames, marker colours, taped toasts and physical-feeling buttons sit on a whiteboard.

## Principles

1. **Skeuomorphic whiteboard office.** Surfaces look like real objects: paper, sticky notes, aluminium trim. Drop shadows are part of the look and are kept.
2. **Everything at exactly 90 degrees by default.** No skew or tilt on notes, panels, or components. Tilt is only ever an intentional, user-introduced state of a single note. The one built-in exception is the transient crumple animation when a note is dropped on the recycle bin.
3. **Buttons are modern, solid and subtly raised.** Flat solid fill, a thin edge, a small highlight line and a soft shadow. **No gradients on buttons.** Pressed means inset shadow and 1px down; hover means 1px lift.
4. **Variables only.** Components never contain hard-coded colours, spacing, radii or shadows; they read CSS custom properties from `tokens.css`. (Illustrative neutral alpha shadows such as `rgba(0,0,0,.2)` inside shadow recipes are acceptable.)
5. **Accents:** blue `--accent` (#2c99bb) for primary actions and selection, green `--accent-2` (#4CAF50) for creating/confirming, `--danger` for destructive actions.
6. **Small reusable classes.** Compose `btn btn-primary`, `input`, `paper`; avoid ids and per-page overrides for styling.

## File structure

```
wwwroot/
  index.html                  Login page
  login-redirect.js
  css/
    app.css                   Single entry point: @imports everything in order
    tokens.css                All design tokens (the only file with raw colours)
    base.css                  Resets and element defaults
    layout.css                .app-shell, .board-tabs, .app-main, .center-stage, .chrome-corner
    components/
      button.css              .btn and variants
      input.css               .input, .field
      panel.css               .frame, .paper, .backdrop, .toast
    notes/
      note.css                Shared .note behaviour: drag, crumple
      sticky-note.css         One file per note type (class == server type name)
      big-sheet.css
      recycle-bin.css
    pages/
      dashboard.css           Page-specific (creation form sizing per note type)
  dashboard/                  Dashboard page, scripts, crumple-mask.svg
  images/
```

Pages link only `/css/app.css`. `app.css` order is tokens, base, layout, components, notes, pages.

## Design tokens

All in `css/tokens.css` under `:root`.

| Group | Variables |
|---|---|
| Accents | `--accent`, `--accent-2`, `--accent-ink`, `--accent-dark`, `--accent-2-dark`, `--danger`, `--danger-dark` |
| Paper and ink | `--paper`, `--paper-edge`, `--paper-shade`, `--paper-fold`, `--paper-rule`, `--ink`, `--ink-soft`, `--ink-faint` |
| Sticky colours | `--sticky-yellow`, `--sticky-pink`, `--sticky-blue`, `--sticky-green`, `--sticky-orange` |
| Desk and board | `--desk`, `--desk-dark`, `--board-bg` (default whiteboard image) |
| Aluminium | `--alu-light`, `--alu-mid`, `--alu-dark`, `--alu-gradient`, `--alu-gradient-v` |
| Markers | `--marker-black/-blue/-green/-red/-orange/-purple/-teal` |
| Controls | `--btn-fill`, `--btn-fill-hover`, `--btn-fill-press`, `--btn-edge`, `--btn-disabled-*`, `--focus-ring`, `--input-bg`, `--input-edge`, `--input-disabled-bg` |
| Surfaces | `--toast-bg`, `--overlay`, `--tape`, `--highlight`, `--note-line`, `--hole-radius-inner/-outer`, `--bin-glow`, `--bin-shadow` |
| Radii | `--r-sm` 4px, `--r-md` 8px, `--r-lg` 14px, `--r-pill` 999px |
| Shadows | `--sh-note`, `--sh-note-lift`, `--sh-raised`, `--sh-pressed`, `--sh-pop`, `--sh-board` |
| Spacing | `--s-1` 4px, `--s-2` 8, `--s-3` 12, `--s-4` 16, `--s-5` 24, `--s-6` 32, `--s-7` 48 |
| Fonts | `--font-ui` (UI text), `--font-hand` (notes, paper headings), `--font-mono` |
| Motion | `--ease`, `--t-fast` 120ms, `--t-med` 250ms |
| Layout | `--spine-w`, `--tab-w`, `--tabs-w`, `--frame`, `--tray-h`, `--content-max` |
| Stacking | `--z-notes`, `--z-dragging` 900, `--z-bin` 800, `--z-chrome` 1000, `--z-overlay` 2500, `--z-toast` 4000 |

### Overriding the palette

Override variables after `tokens.css`, or via a `data-palette` attribute on `<html>`:

```css
:root[data-palette="marker-red"] { --accent: #d64541; --accent-2: #f28c28; }
```

Derived values (`--accent-dark`, hover/pressed fills) use `color-mix`, so changing `--accent` / `--accent-2` / `--danger` re-themes every component. Built-in palettes: `marker-red`, `marker-purple`.

## Components

### Button: `.btn`

Variants: `.btn-primary` (accent), `.btn-secondary` (green), `.btn-danger`, `.btn-ghost`. State: `.is-active` (toggled on), `:disabled`. Group with `.btn-group`.

```html
<button class="btn btn-primary">Login</button>
<button class="btn btn-secondary">New note please!</button>
<div class="btn-group"><button class="btn is-active">Sticky Note</button><button class="btn">Notepad</button></div>
```

### Input: `.input`, `.field`

```html
<div class="field"><label for="t">Title</label><input id="t" class="input" /><span class="hint">Optional</span></div>
<textarea class="input"></textarea>   <!-- hand font, fixed size -->
```

`.input.invalid` marks an error.

### Frame: `.frame`

Aluminium bevelled panel for board-like containers.

### Paper dialog: `.paper`, `.backdrop`

```html
<div class="backdrop">
  <div class="paper-shadow"><div class="paper">
    <h3>Delete note?</h3><p>This cannot be undone.</p>
    <div class="actions"><button class="btn">Cancel</button><button class="btn btn-danger">Delete</button></div>
  </div></div>
</div>
```

### Toast: `.toast-host` > `.toast`

Variants `.success`, `.danger`. Add `.leaving` before removing.

```html
<div class="toast-host"><div class="toast success">Saved</div></div>
```

### Layout

`.app-shell` (row) contains `.app-main` (the `.board-tabs` overlay is fixed and shifts nothing); `.center-stage` centres content (`.is-bottom` anchors it low); `.chrome-corner` is the fixed top-right toolbar; `.stack` and `.row` are small flex helpers.

### Notes: `.note` + type class

Every note is `<div class="note StickyNote">`. `.note` provides positioning, dragging and the crumple effect (overlay `dashboard/crumple-mask.svg`); the type class provides size and look. Built-in types: `StickyNote`, `BigSheet`.

### Recycle bin: `.recycle-bin`

Fixed bottom-left drop target. States: `.active` (note hovering, glow) and `.full`. Behaviour in `dashboard/sticky-notes.js`.

### Clean up notes

The plain `.btn` first in the fixed top-right `.chrome-corner` cascades the active board's notes (`cleanUpNotes` in `dashboard/sticky-notes.js`). The server computes the coordinates (`POST /boards/{id}/cleanup`, viewport size in the body); the page then reloads the notes with `GET /memo/all?boardId=`. Sticky notes and big sheets form separate cascades: sticky notes start at 20% / 20% of the viewport and step +3.5% / +3.5%; big sheets ("Notepad") sit at the upper right, start 62% / 8%, step +1.5% / +4.5% (left edge capped to keep the sheet on screen). Constants live in `BoardEndpoints` (`StickyCascade`, `SheetCascade`). Stacking uses the `--stack` custom property (`.note { z-index: var(--stack, auto) }`, first of a type highest, stickies above sheets, capped below the bin); `.note.dragging` still wins while dragging. `.note.tidying` adds left/top transitions so notes glide to their new place.

### Board tabs

`<nav class="board-tabs" id="boardTabs">` (`components/board-tabs.css`) is a fixed overlay: a thin aluminium spine (only its background is aluminium: `--alu-gradient-v` like `.frame`, with an inner highlight; tabs sit on top with their own faces and the selected one is a flat `--tab-fill` face pressed in with inset shading; `--spine-w`) runs down the left edge and every board is a tab sticking `--tab-w` out of it. All tabs have the same width; the selected one (`.is-selected`) is one piece with the spine (same fill, the spine edge is interrupted, inside corners filleted via `::before/::after`) and has a coloured edge. Unselected tabs are recessed coloured slivers. Each tab shows only the first letter of the board name (full name in `title`); all tabs are green (`--accent-2`) except the default board's (`data-default`, blue `--accent`). The selected non-default tab has a small `.board-tab-close`; the dashed `.board-tab-add` tab ('+') is last. The overlay ignores pointer events except the tabs, so notes can be dragged anywhere, even under it; the recycle bin sits just right of it. Naming and delete confirmation use the shared `.backdrop` + `.paper` dialog. Behaviour in `dashboard/boards.js`; double-click the selected tab to rename; the last board is remembered in `localStorage` (`memo.activeBoard`). The default board (`board-default`) cannot be deleted in the UI or the API.

## Interaction and motion

- Hover lifts 1px, pressed sits 1px down with inset shadow, using `--t-fast` and `--ease`.
- Larger transitions (dialogs, toasts) use `--t-med`; dialogs fade in the backdrop and pop in the paper.
- Keyboard focus: `:focus-visible` shows a 3px `--focus-ring` outline on controls.
- Dragging a note raises it (`.dragging`, `z-index: var(--z-dragging)`); over the bin it gets `.crumbling` and the bin `.active`; on drop it gets `.crumbling-out`.
- No default tilt. If a feature lets a user tilt a note, set it as an explicit per-note state (e.g. a `--rot` custom property) and never apply it globally.

## Adding a note type

1. **Server:** add the value to the note type enum in `src/MemoApp/Memos/Memo.cs` and cover it in tests.
2. **Style:** create `css/notes/<TypeName>.css` (the class name must equal the type name) with size, `background-color: var(--...)`, border, `box-shadow: var(--sh-note)`. Use only tokens; add new tokens to `tokens.css` when needed. Add an `@import` to `css/app.css`.
3. **Creation form:** in `css/pages/dashboard.css` add `.input.size-<TypeName>` and `textarea.input.size-<TypeName>` sizes.
4. **Picker:** in `dashboard/dashboard.html` add `<button class="btn" id="choose..." data-type="<TypeName>">` and register it in the `selectorButtons` array in `dashboard/selection-controls.js`.
5. Crumple, dragging and deletion work automatically through `.note`.

## Adding a component

1. Create `css/components/<name>.css`, with a short header comment listing its classes.
2. Name base class `.name`, variants `.name-variant`, states `.is-state`. Variants should only set custom properties where possible.
3. Take every colour, radius, shadow and spacing from `tokens.css`; add a token if none fits.
4. `@import` it in `css/app.css` and document it in this file.

## Reference demo

A standalone demo of the design language lives outside this repository at `C:\Users\mzrw\Documents\memo-design-demo` (`tokens.css`, `styles.css`, `components.html`, `demo.html`). It is an external visual reference only; the app does not depend on it, and the source of truth is `wwwroot/css`.
