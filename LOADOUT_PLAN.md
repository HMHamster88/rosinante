# Loadout screen redesign — plan

Status: **approved direction with mockup**. Decisions locked:
zoomable coarse/fine ribbon grid, drag-and-drop binding with badge/keyboard
fallbacks, and exact row-level seek from day one. The mockup lives in
`design/loadout-mockup.png` (source SVG beside it); this document plans the
next Loadout UI pass.

Current implementation: `src/UI/LoadoutScreen.cs` (fixed 1280×720 absolute
positions), `src/UI/TimelineBar.cs` (one whole-track summary bar),
`addons/tracker/TrackerTimeline.cs` (64-bucket per-instrument counts),
`src/Core/TrackTimeline.cs` (coverage queries), `src/Weapons/WeaponDef.cs`
(weapon data, no presentation text).

## Goals

1. **Track selection first.** A searchable track field, the selected track's
   title/format/length, and a complete preview transport (play/pause, stop,
   restart, loop, time, scrub).
2. **See the whole song.** One horizontal ribbon per audible instrument,
   visually close to a tracker pattern view but spanning the full track:
   note density over time, first-play marker, order boundaries, shared
   playhead, click/drag to seek.
3. **Assign slots from instruments.** Drag an instrument row onto a slot card
   (badges and `1`–`4` work too). Selecting a row or a slot keeps both views in
   sync.
4. **Explain every weapon.** A detail panel below the slot strip shows the
   selected weapon's role, behaviour, stats, bound instrument, trigger rate
   and validation warnings.

## Confirmed decisions

- **Zoomable coarse/fine grid.** The import stores a high-resolution base
  timeline; the ribbon aggregates it into coarse or fine columns. Default is
  chosen from the available width; the user can zoom in/out.
- **Drag-and-drop is the primary binding gesture.** Drag an instrument row
  onto a slot card. Clicking a slot badge and pressing `1`–`4` remain as
  keyboard/mouse fallbacks.
- **Exact seek from day one.** Store row/order start times in the song resource
  and seek to the row containing the requested time, not a proportional order
  jump.

## Mockup

![Loadout screen mockup](design/loadout-mockup.png)

Source: [`design/loadout-mockup.svg`](design/loadout-mockup.svg). The state shown
is: `Foregone Destruction`, 1:23 / 4:11, Hi-hat selected and bound to slot 1,
Foregone bass bound to slot 2, slot 1 selected, Machine gun detail, and two
locked slots. The playhead, order separators, first-play ticks and slot badges
are all visible.

## Design reasoning

- **Search and transport share the top strip.** The track is the difficulty
  dial; finding it and hearing it must be the first, cheapest actions. Keeping
  the search result, title/format/length and transport together means a player
  can audition a candidate without moving the pointer across the screen.
- **The information hierarchy follows the loadout decision order:** choose a
  track → see when its instruments play → assign an instrument to a slot →
  choose/understand the weapon. The vertical stack mirrors that sequence and
  keeps the full track width available at every step.
- **Ribbons, not a play-count table.** A count hides the two things that decide
  a loadout: when the instrument enters and whether it covers the gaps. A
  full-width ribbon makes intro silence, dead sections and dense passages
  visible at a glance, and the tracker-like density grid matches the game's
  mental model of “the pattern is the weapon”.
- **Coarse/fine zoom is a deliberate two-scale tool.** Coarse gives the
  four-minute shape; fine gives the local trigger rhythm. Auto picks a readable
  middle so the first view is useful without configuration.
- **Slot badges on every row make the mapping bidirectional.** The player can
  see “Hi-hat feeds slot 1” without reading the slot strip, and selecting a
  slot can highlight its row. Drag-and-drop is the fast path; badges and
  `1`–`4` are the precise/keyboard path.
- **A horizontal slot strip keeps all four hardpoints comparable.** Four
  compact cards fit at 1280×720 without scrolling, so the cost of moving a
  binding from slot 1 to slot 2 is immediately visible. Locked cards reserve
  space for progression without pretending to be interactive.
- **The weapon detail sits directly under the selected slot.** Prose, numbers
  and the trigger estimate explain the choice where it was made; pushing it to
  a side column would steal ribbon width and break the “track is the main
  object” hierarchy.
- **Colour is reserved for slot identity.** Ribbon density stays blue so two
  instruments on the same slot are still distinguishable by their data; only
  the frame, badge and slot card carry the cyan/amber accent.
- **The mockup demonstrates the cross-highlighting state.** Hi-hat, slot 1 and
  the detail panel are selected together, and the playhead crosses all ribbons,
  so the screen can be read as one system rather than three lists.

## Screen layout (1280×720 reference)

The mockup is the visual source of truth; the wireframe below stays as the
structural checklist for implementation.

```
┌──────────────────────────────────────────────────────────────────────────────┐
│ ROSINANTE // LOADOUT                              [Menu] [Auto-suggest]     │ 48
├──────────────────────────────────────────────────────────────────────────────┤
│ [/ Search tracks………………] [Foregone Destruction · IT · 4:11 ▾]  [▶/❚❚] [■] [↻] [loop]  1:23 / 4:11 │ 44
│ [──────────────────────────────────── scrub ────────────────────────────────] │ 14
├──────────────────────────────────────────────────────────────────────────────┤
│ INSTRUMENTS   22 audible / 31 samples    sort: [plays ▾]   [x] audible only  │ 22
│ 1 2 3 4  Foregone bass        128×  0:03  ▓▓░▓▓▓░░▓▓▓▓░▓▓▓▓░▓▓▓ ...  ▏      │ 30
│ 1 2 3 4  Hi-hat                96×  0:03  ▓░▓▓▓▓▓▓▓▓▓▓▓▓▓▓▓▓ ... ▏         │ 30
│ 1 2 3 4  Lead                  72×  0:18  ░░░░░▓▓▓▓▓▓▓▓▓▓▓ ...   ▏         │ 30
│ … (scroll, 30 px rows; playhead line crosses every ribbon)                    │
├──────────────────────────────────────────────────────────────────────────────┤
│ WEAPON SLOTS                                                                  │ 20
│ ┌ SLOT 1  Machine gun ───┐ ┌ SLOT 2  Torpedo ─────┐ ┌ SLOT 3 locked ┐ ┌ SLOT 4 locked ┐ │ 86
│ │ ← Hi-hat (96×)          │ │ ← Foregone bass (128×)│ │ level 5        │ │ level 8        │ │
│ └────────────────────────┘ └──────────────────────┘ └────────────────┘ └────────────────┘ │
├──────────────────────────────────────────────────────────────────────────────┤
│ WEAPON DETAIL    Machine gun · close-range suppression                       │ 104
│ Two bolts per shot, forgiving tempo, low per-shot damage. Best on busy       │
│ percussion.                                                                  │
│ Damage 4×2 · interval 0.05 s · range 900 · bank 2 · spread 2.5°             │
│ Trigger: Hi-hat · 96 notes · first 0:03 · ≈ 23 triggers/min                 │
│ ⚠ Slot 1 and 2 share this instrument, or “Ready.”                           │
├──────────────────────────────────────────────────────────────────────────────┤
│ validation line                                                   [LAUNCH]   │ 38
└──────────────────────────────────────────────────────────────────────────────┘
```

Use containers, not absolute positions, so the screen also fits 1920×1080 and
scales down to the 1280×720 minimum. The ribbon section takes the remaining
vertical space (`ExpandFill`); its inner list scrolls.

## Component breakdown

Extract focused controls from the 32 KB `LoadoutScreen.cs`; keep the screen as
the coordinator/state owner.

| Component | Responsibility |
| --- | --- |
| `TrackSearchBar` | search `LineEdit`, filtered result popup, selected title/format/duration, prev/next. |
| `TransportBar` | play/pause, stop, restart, loop toggle, time label, scrub slider, playhead polling. |
| `InstrumentRibbonList` | custom-drawn scrollable rows: label, slot badges, per-instrument ribbon, playhead, order separators. |
| `WeaponSlotStrip` | four compact slot cards, weapon chooser, bound instrument, lock state, selection. |
| `WeaponDetailPanel` | selected weapon description/stats, trigger estimate, validation warnings. |
| `LoadoutScreen` | track list, selection state, auto-suggest, validation, `RunConfig` save/launch, smoke hooks. |

`TimelineBar` can be retired after `TransportBar` + `InstrumentRibbonList` are
in place; `TrackTimeline` query methods stay for coverage, auto-suggest and
tests.

## Data additions

### Zoomable ribbon grid

`TrackerTimeline.BucketCount` is 64 today (≈3.9 s per cell on a 4-minute
track). The import will store a **high-resolution base** of **1024 buckets**
(≈0.25 s per cell on a 4-minute track); the ribbon aggregates that base into
the visible columns.

- `TrackerSong.InstrumentBuckets` grows to `(samples + 1) × 1024` ints.
  A 99-sample track is ~405 KB; the 256-sample worst case is ~1 MB. This is
  acceptable for imported resources and gives enough headroom for a fine view.
- The ribbon exposes **Coarse / Auto / Fine**:
  - Coarse: aggregate 8 base buckets per column (~2 s on a 4-minute track).
  - Auto: choose the aggregation from the ribbon width (target ~2–4 px per
    column), roughly 256–512 columns at 1280×720.
  - Fine: 1 base bucket per column; horizontal scrolling when the width is
    insufficient.
  - `+`/`-`, `Ctrl+wheel`, or a small segmented control changes the zoom.
- Density is summed over aggregated buckets and log-normalized per instrument,
  so coarse and fine views stay comparable.
- Add `OrderStartSeconds` + `OrderPatterns` to `TrackerSong`, filled from
  `SongLength.Rows`/order transitions, so ribbons can draw order separators at
  every zoom level.
- Re-import all `assets/music` modules (`godot --headless --import`) after the
  change. Keep the UI working with the old bucket count as a fallback (clamp
  and scale by `TimelineBuckets`), so stale/odd resources do not crash.

### Exact seek map

The transport and ribbon clicks must land on the row that contains the
requested time, not a proportional order estimate.

- At import, store first-pass row timings on `TrackerSong`:
  `RowStartSeconds` (`PackedFloat32Array`), `RowOrder` and `RowRow`
  (`PackedInt32Array`), plus `OrderStartSeconds`/`OrderPatterns`.
  `SongLength.Rows` already provides order, row and start time; this is a
  serialization of that existing walk.
- Extend `TrackerPlayer.SeekToSeconds(double)`:
  - binary-search `RowStartSeconds` for the target;
  - call `SeekToOrderRow(RowOrder[i], RowRow[i])`;
  - clamp to the song end;
  - fall back to the old approximate order jump when the arrays are empty
    (older resources).
- The transport time display and playhead use `PlaybackSeconds` after the
  seek; row-granularity is the intended precision.
- Add a smoke assertion that seeking to `2:00` lands within one row of 120 s.

### Weapon presentation

Add a small presentation catalog rather than putting prose on `WeaponDef`
(data stays about mechanics):

```csharp
public sealed record WeaponPresentation(
    WeaponKind Kind,
    string NameKey,
    string ShortKey,
    string RoleKey,
    string DescriptionKey);
```

Descriptions (localized keys `weapon.<kind>.role` / `.desc`):

- **Machine gun** — close-range suppression: twin bolts, short interval, low
  per-shot damage, forgiving on busy percussion.
- **Laser** — sustained single-target beam: highest DPS, no charge bank,
  recoil while firing; suits sustained leads/pads.
- **Torpedo** — slow homing area weapon: low rate, banks shots, best on
  kick/bass accents.

The detail panel derives stat lines from `WeaponLibrary` defs (`Damage`,
`DamagePerSecond`, `MinInterval`, `Range`, `Bank`, `RoundsPerShot`, `AoeRadius`,
`TurnRateDegrees`, `MaxInFlight`) so balancing changes need no UI edits.

### Selection state

```text
_trackIndex
_selectedInstrument
_selectedSlot (0..3 or -1)
_auditionInstrument
_showAudibleOnly
_sortMode (Plays | FirstPlay | Name)
```

Rules:
- Row click selects the instrument and updates the audition label.
- Dragging a row over a slot card highlights the card; dropping binds the
  dragged instrument to that slot. Badge click and `1`–`4` assign the same
  way for keyboard/mouse users.
- Slot click selects the slot, highlights/scrolls its instrument row into view.
- Track change resets selection, loads/plays preview from 0, refreshes ribbons
  and slots; `--track=N` keeps working.
- Auto-suggest and `TryRestoreLoadout` write the same state as manual edits.

## Interactions

### Track selection and transport
- `/` focuses the search field; typing filters by title, filename or format.
- `Up`/`Down` move through results, `Enter` selects, `Esc` closes.
- The selected title always shows format and duration.
- `Space` play/pause, `Left`/`Right` seek ±5 s, `L` loop, `R` restart.
- Scrub/ribbon click calls the exact `TrackerPlayer.SeekToSeconds` (row map),
  then shows the current time and total.
- The playhead is drawn once across all ribbons and updates from
  `TrackerPlayer.PlaybackSeconds`.

### Instrument ribbons
- One row per instrument with `Plays > 0` by default; “audible only” toggle.
- **Coarse / Auto / Fine** zoom; horizontal scrolling in Fine when needed.
- Ribbon cells use a log-scaled density heat ramp; the assigned slot accent
  tints the row border and badge, not the data (density stays readable).
- First-play tick and order separators are drawn per row; hover shows a
  tooltip with time and note count.
- Clicking a ribbon seeks to that fraction; clicking the row outside the
  ribbon selects only.
- Dragging a row starts the slot-binding drag; the drag preview shows the
  instrument name, plays and first-play clock.
- Wheel scrolls the list; `Ctrl+wheel` zooms; the playhead stays fixed while
  the ribbon scrolls under it.

### Slot strip and weapon detail
- Four cards in a row; locked cards show level requirement and are not
  focusable for assignment.
- Each unlocked card has a weapon selector (MG/Laser/Torpedo) and shows the
  bound instrument (`← Name · plays`). It is a drop target for instrument
  rows; locked cards reject drops with a tooltip.
- Selecting a card highlights its bound row and fills the detail panel.
- Changing the weapon updates the detail immediately; an unbound slot shows
  the weapon description plus “no instrument — this weapon will never fire.”
- Detail panel lines: role, prose, stat row, trigger estimate
  (`plays / length × 60` triggers/min), first play, and validation warnings.
  Bound shared instruments and late first plays reuse existing validation text.

## Layout and styling notes

- Keep the midnight background, cyan slot A (`#62fff0`) and amber slot B
  (`#ffb86b`); add two distinct accents for slots 3/4 that remain readable
  against `#0d1524`.
- Ribbons use a neutral blue density ramp; slot accent is only a frame/tint so
  two instruments sharing a slot do not become indistinguishable.
- Row height 30 px, label column ~230 px, ribbon remainder; 99 samples still
  scroll comfortably.
- Font sizes: title 26, section headings 13–15, ribbon labels 13, detail body
  12–13. Keep the current theme, no new font.
- Use `ClipContents` on the ribbon list and avoid per-frame node churn: the
  list is one custom `Control` that draws only visible rows.
- Only redraw the playhead when the position changes by at least a pixel.

## Localization

Add EN/RU keys to `localization/strings.json` (parity test already enforces the
same key set):

`loadout.search`, `loadout.searchPlaceholder`, `loadout.trackFormat`,
`loadout.play`, `loadout.pause`, `loadout.stop`, `loadout.restart`,
`loadout.loop`, `loadout.audibleOnly`, `loadout.sortPlays`,
`loadout.sortFirst`, `loadout.sortName`, `loadout.ribbonAria`,
`loadout.slotBind`, `loadout.triggerEstimate`, `loadout.unbound`,
`weapon.mg.role`, `weapon.mg.desc`, `weapon.laser.role`,
`weapon.laser.desc`, `weapon.torpedo.role`, `weapon.torpedo.desc`, and stat
labels (`weapon.stat.damage`, `.dps`, `.interval`, `.range`, `.bank`,
`.spread`, `.aoe`, `.turnRate`).

## Implementation phases

1. **Data + skeleton (S/M).**
   - Raise base ribbon buckets to 1024, store order boundaries and the exact
     row seek map, re-import all tracks.
   - Extend `TrackerPlayer.SeekToSeconds` to binary-search the row map.
   - Replace absolute layout with `MarginContainer`/`VBoxContainer`.
   - Add `TrackSearchBar` + `TransportBar`; keep current instrument list and
     slot cards as placeholders connected to the same state.
2. **Ribbons (M).**
   - Implement `InstrumentRibbonList` with scroll, badges, coarse/auto/fine
     aggregation, density grid, first-play/order markers, playhead, hover/seek.
   - Add the drag source (instrument row → slot card) with a preview label.
   - Preserve the current flash-on-note behavior by feeding `OnPreviewNote`
     into the selected/bound row.
3. **Slot strip (M).**
   - Convert the four stacked cards into the compact strip, make them drop
     targets, connect badges/keyboard assignment, select/scroll
     synchronization, lock states.
4. **Weapon detail (S/M).**
   - Presentation catalog, descriptions/stats/trigger estimate, warnings,
     localized strings.
5. **Polish + gates (S).**
   - Keyboard shortcuts, tooltips, layout at 1280×720 and 1920×1080, smoke
     assertions, docs.

## Tests and acceptance

Managed/Godot checks:
- Existing 442 tracker tests and 192 Godot checks stay green.
- New Godot `--smoke` assertions:
  - search `Foregone` returns exactly one result, selecting it updates
    title/length and reloads the ribbons;
  - ribbon row count equals the number of audible instruments;
  - transport toggles pause/play, restart resets time, loop changes
    `TrackerPlayer.Loop`;
  - exact seek to 2:00 lands within one row of 120 s;
  - dropping an instrument row on a slot card binds it and updates
    `RunConfig` on launch;
  - clicking a slot badge and pressing `1`–`4` produce the same binding;
  - coarse/fine zoom changes the visible column count and keeps the same
    density totals;
  - weapon detail is non-empty and changes for MG/Laser/Torpedo;
  - locked slots reject assignment.
- Localization key parity passes for EN/RU.
- Loadout smoke line kept/expanded:
  `Loadout smoke: 14 tracks, N ribbon rows, 4 slot cards, ...`.
- `--smoke-launch` still builds a valid loadout and starts `Playground`.

Manual checks:
- 14 tracks searchable; `Foregone.it` loads and previews.
- Ribbons are legible at 4 minutes and 14 tracks; playhead stays aligned.
- Coarse/fine zoom keeps order separators aligned and scrolling smooth at
  fine granularity.
- Dragging a row to a slot works with the mouse; dropping on a locked slot
  is rejected; Esc cancels a drag.
- Exact seek from the scrub bar and ribbons lands on the intended row.
- Assigning the same instrument to two slots is visible in both the ribbon
  badges and validation.
- Pausing/resuming does not lose the selected row/slot.
- No noticeable frame-time regression from ribbons (draw only visible rows).

## Out of scope (this pass)

- Waveform/sample preview or a real pattern grid with notes/channels.
- Per-channel mute/solo, BPM/row inspector, exact loop-range editing.
- Weapon balance changes or new weapon types.
- Persisting search/sort preferences between sessions.
