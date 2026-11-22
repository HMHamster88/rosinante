# Loadout screen redesign — plan

Status: **proposed**. This document plans the next Loadout UI pass: searchable
track selection with transport controls, a per-instrument track ribbon, weapon
slot assignment from the instrument rows, and a weapon description panel.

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
3. **Assign slots from instruments.** Each instrument row carries slot badges
   (1–4); clicking a badge binds that instrument to the slot. Selecting a row
   or a slot keeps both views in sync.
4. **Explain every weapon.** A detail panel below the slot strip shows the
   selected weapon's role, behaviour, stats, bound instrument, trigger rate
   and validation warnings.

## Screen layout (1280×720 reference)

```
┌──────────────────────────────────────────────────────────────────────────────┐
│ ROSINANTE // LOADOUT                                  [Menu] [Auto] [LAUNCH] │ 48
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

### Finer ribbon buckets

`TrackerTimeline.BucketCount` is 64 today (≈3.9 s per cell on a 4-minute
track). Raise it to **512** (≈0.5 s per cell) for the tracker-like grid.

- `TrackerSong.InstrumentBuckets` grows to `(samples + 1) × 512` ints.
  Worst case (256 samples) is ~512 KB per track; the library is modest and the
  data lives in imported resources.
- Add `OrderStartSeconds` + `OrderPatterns` to `TrackerSong`, filled from
  `SongLength.Rows`/order transitions, so ribbons can draw order separators.
- Re-import all `assets/music` modules (`godot --headless --import`) after the
  change. Keep the UI working with the old bucket count as a fallback (clamp
  and scale by `TimelineBuckets`), so stale/odd resources do not crash.

No engine playback changes are required for the ribbon. A later optional
improvement is exact time→order/row seeking; the first pass can use the
existing approximate `SeekToSeconds`.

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
- Badge click assigns the selected instrument to that slot, selects the slot,
  and re-runs validation.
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
- Scrub/ribbon click calls `TrackerPlayer.SeekToSeconds`; show the current
  time and total. Keep the existing approximate seek first, then add exact
  order/row mapping if the coarse jump feels wrong in playtest.
- The playhead is drawn once across all ribbons and updates from
  `TrackerPlayer.PlaybackSeconds`.

### Instrument ribbons
- One row per instrument with `Plays > 0` by default; “audible only” toggle.
- Ribbon cells use a log-scaled density heat ramp; the assigned slot accent
  tints the row border and badge, not the data (density stays readable).
- First-play tick and order separators are drawn per row; hover shows a
  tooltip with time and note count.
- Clicking a ribbon seeks to that fraction; clicking the row outside the
  ribbon selects only.
- Wheel scrolls the list; the playhead stays fixed while the ribbon scrolls
  under it.

### Slot strip and weapon detail
- Four cards in a row; locked cards show level requirement and are not
  focusable for assignment.
- Each unlocked card has a weapon selector (MG/Laser/Torpedo) and shows the
  bound instrument (`← Name · plays`).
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

1. **Data + skeleton (S).**
   - Bump ribbon buckets to 512, store order boundaries, re-import.
   - Replace absolute layout with `MarginContainer`/`VBoxContainer`.
   - Add `TrackSearchBar` + `TransportBar`; keep current instrument list and
     slot cards as placeholders connected to the same state.
2. **Ribbons (M).**
   - Implement `InstrumentRibbonList` with scroll, badges, density grid,
     first-play/order markers, playhead, hover/seek.
   - Preserve the current flash-on-note behavior by feeding `OnPreviewNote`
     into the selected/bound row.
3. **Slot strip (M).**
   - Convert the four stacked cards into the compact strip, connect badges to
     assignment, select/scroll synchronization, lock states.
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
  - clicking a slot badge assigns the selected instrument and updates
    `RunConfig` on launch;
  - weapon detail is non-empty and changes for MG/Laser/Torpedo;
  - locked slots reject assignment.
- Localization key parity passes for EN/RU.
- Loadout smoke line kept/expanded:
  `Loadout smoke: 14 tracks, N ribbon rows, 4 slot cards, ...`.
- `--smoke-launch` still builds a valid loadout and starts `Playground`.

Manual checks:
- 14 tracks searchable; `Foregone.it` loads and previews.
- Ribbons are legible at 4 minutes and 14 tracks; playhead stays aligned.
- Assigning the same instrument to two slots is visible in both the ribbon
  badges and validation.
- Pausing/resuming does not lose the selected row/slot.
- No noticeable frame-time regression from ribbons (draw only visible rows).

## Out of scope (this pass)

- Drag-and-drop from instrument row to slot (click badges first; drag later).
- Waveform/sample preview or a real pattern grid with notes/channels.
- Per-channel mute/solo, BPM/row inspector, exact loop-range editing.
- Weapon balance changes or new weapon types.
- Persisting search/sort preferences between sessions.
