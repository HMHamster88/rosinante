# Visual style

Retrowave: deep indigo and black, neon magenta and cyan, orange and purple accents,
chrome type, a synthwave sun and grid, and light CRT scanlines. Keep gameplay
readable first: neon is for edges, labels and feedback, never for large fills
behind the ship.

## Palette

All colours live in `src/UI/RetrowaveTheme.cs`. Do not hard-code a new hex value in
a screen; add it to the palette or use an existing entry.

| Token | Use |
| --- | --- |
| `Void`, `Deep`, `Indigo` | backgrounds, gradients, dim panels |
| `Panel`, `PanelRaised` | panel and control fills |
| `Magenta`, `Pink` | player hull, danger-adjacent highlights, sun base |
| `Cyan`, `Teal` | primary accent, XP, buttons, focus, pickups |
| `Orange` | secondary accent, torpedo/cooldown, warm feedback |
| `Purple` | asteroids, tertiary accent |
| `Chrome`, `Muted`, `Dim` | primary / secondary / tertiary text |
| `Danger` | destructive actions only |

## Type

Bundled OFL fonts in `assets/fonts/`:

- **Russo One** (`DisplayFont`) — titles, the timer and level readout, big prompts.
  Use `RetrowaveTheme.StyleTitle` for the chrome look (chrome fill, magenta shadow,
  cyan outline).
- **Play Regular** (`BodyFont`) — body copy, lists, descriptions.
- **Play Bold** (`BodyBoldFont`) — buttons, option buttons, row names, labels.

`CreateControlTheme()` sets the default font, so a control added under a themed
root inherits it. Choose a font size per control; do not rely on the default.

## Surfaces

- `RetrowaveTheme.PanelStyle(border, fillAlpha, borderWidth, radius)` — panels,
  inputs, popups. Border alpha is roughly `0.35` for resting, `0.5` for active.
- `RetrowaveTheme.ButtonStyle(border, fill)` — buttons only.
- `RetrowaveBackdrop` — full-screen gradient, stars, sun, perspective grid and
  scanlines. Menus and the loadout use it; set `ShowSun = false` on dense screens
  such as the loadout so the sun does not sit behind content.
- `HudBackdrop` — the in-run top bar, rack/hull/status panels, corner brackets and
  scanlines. Its `WeaponRows` follows the live rack so the panel never leaves a
  large empty block.
- In-run panels use around `0.8` fill alpha so world objects do not bleed through
  the text.

## Controls

- Menus and the loadout set `RetrowaveTheme.CreateControlTheme()` on the root, so
  `Button`, `OptionButton`, `LineEdit`, `HSlider`, `PopupMenu`, `CheckButton` and
  `PanelContainer` are styled once.
- A standalone overlay (`ModalOverlay`, `SettingsOverlay`, `ControlsOverlay`) is a
  `CanvasLayer`; set the theme on its panel, because it has no themed parent.
- Toggles use `RetroSwitch`: a drawn pill (antialiased StyleBoxFlat plus a circle
  knob) with a static label. Do not use `CheckButton` icons — they are assets,
  scale with stair-stepped edges, and bring their own hover label styling.
- Sliders: cyan track, cyan grabber area, pink grabber highlight. Scrollbars
  use the same cyan thumb on a panel track.
- Do not add raw blue-gray hex values in a screen; add a token instead.
- Popups: raised panel, cyan border, cyan hover row with void text.
- Icons are drawn, not typed: `TransportIcon` for play/pause/stop/restart and
  `WeaponGlyph` for the HUD rack. Do not use symbol characters — font fallback
  makes their weight and alignment drift.

## Brand assets

- `assets/icon/icon.png` (512 px) is the project/window icon and the boot splash
  image; `assets/icon/icon.ico` is the Windows executable icon (16–256 px).
  Regenerate the `.ico` from the PNG if the mark changes.
- Tooltips use `TooltipPanel` / `TooltipLabel` in the shared control theme; do not
  style them per screen.

## Animation

Backdrops animate slowly (star twinkle, grid drift) and do not affect layout. Keep
motion under roughly one pixel per frame at 60 fps; no flashing behind gameplay
text. Set `Animate = false` on a backdrop if a screen needs a still frame.

## Gameplay

- The ship keeps the `ShipArt` silhouette. Restyle it through the palette, not by
  replacing the polygons.
- Keep the arena readable: grid lines at low alpha, stars dim, rims only near the
  barriers, and no large filled circles behind the play area.
- Projectiles get a soft wide pass plus a bright core. Machine-gun rounds are thin
  orange tracers; cannon rounds are chrome artillery shells with a cyan rim,
  magenta ogive and orange/cyan bands. Explosions are magenta with a pale core
  and orange sparks; pickups are teal with a glow.
- HUD accents follow slot order: cyan, orange, teal, purple, pink.
- Modal panels size to their action list; level-up cards use the first four
  palette accents in order.
