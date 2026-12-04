# Rosinante

2D top-down space survivors-like where tracker instruments trigger weapons.
Full design and milestones: [PLAN.md](PLAN.md).

## Requirements

- Godot **4.7.2 .NET (mono)** — the version the project targets.
- .NET SDK 8 or newer.
- `Godot_v4.7.2-stable_mono_win64_console.exe` for the CLI commands below
  (adjust the path to your install).

## Run

```powershell
# 1. Test module (original, generated — see tools/make_test_mod.ps1)
pwsh ./tools/make_test_mod.ps1

# 2. Build the standalone tracker, then the game
dotnet build tracker/Rosinante.Tracker.sln -c Release
dotnet build Rosinante.sln

# 3. Import assets once (registers the tracker importer)
& "C:\Program Files\Godot_v4.7.2-stable_mono_win64\Godot_v4.7.2-stable_mono_win64_console.exe" --headless --import --path .

# 4. Play
& "C:\Program Files\Godot_v4.7.2-stable_mono_win64\Godot_v4.7.2-stable_mono_win64.exe" --path .
```

## Build script

The manual steps are wrapped by `tools/build.ps1`:

```powershell
# Debug game + tracker artifact + Godot import
powershell -NoProfile -ExecutionPolicy Bypass -File .\tools\build.ps1

# Run both test suites after building
powershell -NoProfile -ExecutionPolicy Bypass -File .\tools\build.ps1 -Test

# Export the Windows build to build/windows/
powershell -NoProfile -ExecutionPolicy Bypass -File .\tools\build.ps1 -Windows

# Release game configuration
powershell -NoProfile -ExecutionPolicy Bypass -File .\tools\build.ps1 -Configuration Release
```

Options: `-GodotPath`, `-SkipTracker`, `-SkipImport`, `-Test`, `-Export`, `-Windows`.
`-Windows` and `-Export` are aliases; both refresh `build/windows/`.
The script always builds the tracker in **Release**, because only that
configuration refreshes `tracker/artifacts/Rosinante.Tracker.dll`.

## Tracker engines

`--engine=port` (default) uses the standalone `Rosinante.Tracker` player.
`--engine=libopenmpt` selects the LibOpenMPTSharp adapter when the sibling
`libopenmpt-sharp` checkout was present at tracker build time. The adapter keeps
the existing pattern/timeline metadata and only swaps the PCM producer, so the
loadout UI and instrument ribbons are unchanged.

The tracker build defines `LIBOPENMPT_AVAILABLE` and copies
`LibOpenMPTSharp.dll` next to `Rosinante.Tracker.dll` in `tracker/artifacts`.
If the sibling checkout is missing, the project still builds the classic engine
and `--engine=libopenmpt` warns before falling back.

Seeks pre-roll up to eight seconds of playback silently before the target row.
That rebuilds sustained notes, portamento slides and sample positions, so
seeking into the middle of a pattern matches continuous playback instead of
starting from an empty channel state. The pre-roll also passes the target row's
speed/tempo, avoiding the "double speed" seek that a reset to module defaults
would cause. Both engines can be
compared with the existing diagnostics:

```powershell
& $godot --headless --path . -- --engine=libopenmpt --render-one=ELYSIUM.MOD --render-limit=5
& $godot --headless --path . -- --engine=port --render-one=ELYSIUM.MOD --render-limit=5
```

M0 scene (`scenes/Boot.tscn`, optional) plays `tests/music/rosinante_test.mod` and prints
the instrument list, whole-track play counts and the first note events.

## M1 playground

## Flow

Boot → **main menu** → **loadout** → run. **Esc** pauses a run; **R** reopens
the loadout as an overlay without resetting the run (the HUD also has a
**LOADOUT** button). Language, music volume, sync offset and key bindings live
in Settings; **F1** toggles the debug overlay in-game.

The run (`scenes/Playground.tscn`) is a full loop: four enemy types, a splitting
asteroid field, music-driven spawning, XP orbs, level-up cards, mid-run hardpoint
unlocks, pause and a death screen. Each rack row shows the seconds until that
weapon's next trigger, taking its internal cooldown and the active instrument's
next note into account.

In the loadout, instruments are sorted by whole-track play count and colour-coded
by the slot they feed (`[1]` cyan, `[2]` amber, filled badge for the primary
binding, hollow badge for the backup). Search the
track picker at the top, then preview with play/pause, stop, restart, loop and a
seek slider. Each instrument gets a full-track ribbon (tracker-pattern style)
showing density, first play, order boundaries and a live playhead; **1–4** badges
bind it as A (`Shift`+`1–4` as B), drag the row onto the A or B chip of a slot
card, or click a chip to pick from a list. A weapon slot can hold two
instruments; in a run it uses one at a time and switches when the active
instrument has no notes in the next two seconds. Coarse / Auto / Fine zoom
(`+`/`−`, `Ctrl`+wheel) and `Shift`+wheel pan the grid. Click a ribbon to seek to
that point; the playhead follows the preview. The selected weapon's role,
description, stats and both trigger rates sit below the slot strip.

In a run, **R** (or the **LOADOUT** button in the HUD) opens the same panel as an
overlay: the track and transport are locked, only owned hardpoints appear, and
**APPLY** swaps bindings while the run, music position and enemies stay exactly
where they were.

## Music

The loadout library (`assets/music`) ships ten modules: `CRONOLOG.S3M`, eight
project tracks (`2nd_pm.s3m`, `aryx.s3m`, `DEADLOCK.XM`, `elw-sick.xm`,
`ELYSIUM.MOD`, `external.xm`, `space_debris.mod`, `stardstm.mod`) and the
Impulse Tracker track `Foregone.it`. The generated
Rosinante Test fixture lives in `tests/music` and is used by the pipeline tests,
not the loadout. Provenance and licensing: [THIRD_PARTY.md](THIRD_PARTY.md).

**External tracks.** The loadout can also read module files from folders at
runtime. **Add folder…** in the loadout scans a folder (and its subfolders) and
remembers the choice in `user://settings.cfg`; `user://tracks` is always scanned
(on Windows that is `%APPDATA%\Godot\app_userdata\Rosinante\tracks`), and
`--tracks-dir=PATH` adds more folders for a session. Supported extensions are
`.mod`, `.s3m`, `.xm`, `.it`, `.stm`, `.669` and Unreal's `.umx` music packages
(the embedded module is unwrapped automatically). External files are parsed at
runtime and don't need to be inside the project or an export.

**In the run**

- **Drone** — chases; **Spitter** — keeps a firing ring; **Rammer** — telegraphs
  then dashes; **Elite** — three-shot spread, spawns every 60 s after 3:00.
- **Weapons** — machine gun, laser, torpedo, each bound to an instrument.
- **Aiming** - without RMB, each mount tracks the nearest enemy (then asteroid)
  inside its own fan; a mount with no target holds its fan centre. RMB clamps
  manual aim to that mount's fan.
- **Laser charge:** each laser recovers charge while idle and drains while
  beaming. Damage scales 35 % → 100 %, the beam thins to 40 % width when drained
  and shifts blue → red, and the HUD shows a charge bar per laser; multiple lasers
  are independent. Torpedo launchers get a cooldown ring in the same rack.
- **Asteroids** — three sizes, split when destroyed, damage enemies too, denser
  when the music is quiet.
- **Spawn rate** follows measured note density; quiet sections breathe, dense
  ones escalate.
- **XP orbs** drop from kills and are pulled in by a magnet. A level-up queues a
  **LEVEL UP [E]** button in the HUD; play continues until you click it or press
  **E** (the binding is rebindable), which pauses the music and opens three
  cards: weapon tiers or ship upgrades. Levels 5, 8 and 12 offer a new hardpoint
  instead (choose its weapon; it binds to a free instrument).
- The arena edge is a soft force field with a hard reflective limit.
- **Death** ends the run with stats; retry, change loadout or quit.

## Debug bot

`--bot` flies the ship automatically for balance sweeps: it avoids enemies and
asteroids, collects XP, auto-targets enemies, and auto-picks level-up cards.
`--autopilot` enables flight only; `--autopick` enables card picks only.

```powershell
# Launch a bot run directly
& $godot --path . -- --bot

# Headless balance sweep
& $godot --headless --path . -- --bot --autoquit=300 --stress=60
```

Press **B** during a run to toggle the bot. The **F1** overlay shows `bot` and
`autopick` state.

| Control | Action |
| --- | --- |
| W / S | thrust forward / reverse |
| A / D | rotate the hull |
| RMB (hold) | manual weapon aim at cursor (the turret tracks independently otherwise) |
| 1 / 2 / 3 | loadout preset; during a level-up, pick that card |
| **E** | open a pending level-up (pauses the music) |
| C | calibration mode (flash on each shot; ←/→ offset ±5 ms, saved) |
| V | toggle hitbox debug drawing |
| F1 | debug overlay |
| **R** | open the in-run loadout overlay (pauses the run and resumes on close) |
| **B** | toggle the debug bot (auto-flight + auto-pick) |
| **Esc** | pause (resume / restart / quit) |

Every key in this table is rebindable from **Settings → Controls**. Click a
binding, press the new key, and it saves immediately; the HUD hints follow the
new bindings. Keys 1–3 and the right mouse button stay fixed.

## Export (Windows)

Requires Godot **4.7.2 .NET** export templates. The preset exports to
`build/windows/` (git-ignored); ship the whole folder (`Rosinante.exe`,
`Rosinante.pck`, `data_Rosinante_windows_x86_64/`).

```powershell
$godot = "C:\Program Files\Godot_v4.7.2-stable_mono_win64\Godot_v4.7.2-stable_mono_win64_console.exe"
dotnet build
& $godot --headless --path . --export-release "Windows Desktop" "$PWD\build\windows\Rosinante.exe"
```

Packaged smoke checks:

```powershell
& .\build\windows\Rosinante.exe --headless -- --list-tracks
& .\build\windows\Rosinante.exe --headless -- --smoke-launch --autoquit=5
```

The PCK should be roughly the size of the packaged tracks (about 6 MB with the
ten-track library). `export_presets.cfg` excludes `tests/*`, `build/*`,
`tracker/*`, `design/*` and `tools/*`; `build/.gdignore` stops Godot from
importing full-length render WAVs in the first place. If the PCK suddenly grows
to hundreds of MB, check `build/renders` and refresh the import cache
(`.godot/imported`).

The second command boots the menu, picks the first library track, hands off to
the run and exits after 5 s. Track discovery in exports goes through
`assets/music/tracks.txt`; regenerate it with
`tools/update_track_manifest.ps1` after adding or removing modules (CI checks it).

## Dev flags

`--stress=N`, `--novsync`, `--autoquit=SECONDS`, `--autopick`, `--autopilot`, `--bot`,
`--startlevel=N`, `--xpmult=N`, `--play`, `--list-tracks`, `--tracks-dir=PATH`.

## Performance

Measured at 1280×720 on an RTX 3070 (F1 overlay shows the same live numbers):

| Scenario | sim | draw | draw calls | fps |
| --- | --- | --- | --- | --- |
| normal play | 0.1 ms | 0.4–0.5 ms | ~75 | 60 (vsync) |
| stress (+120 enemies, +60 rocks, +256 orbs, ~100 bolts) | 0.3 ms | 1.1–1.5 ms | ~190 | 337–435 (uncapped) |

The first version of that stress test ran at 23 fps: ~45 ms of frame time was
drawing 2229 calls / 108k primitives, while the custom physics step was under
6 ms. Batching projectiles and orbs into single multiline calls, culling
off-screen bodies and removing per-frame allocations fixed it. Godot physics was
measured and rejected — at 0.3 ms of simulation time it cannot help, and switching
would cost the capsule/kinematic control the game is built around.

## Localization

English and Russian ship in `localization/strings.json`. Settings
→ Language offers System / English / Русский; the switch is immediate for new
screens. `Loc.T(key, args)` is the lookup, and the headless suite fails if the two
language tables diverge or contain empty strings.

Presets bind instruments by name (`hat`, `bass`, `lead`, `pad`), so a different
track skips slots it cannot fill rather than playing silently.

Headless test suite (no audio required):

```powershell
& $godot --headless --path . res://scenes/tests/SmokeTests.tscn
```

Headless loadout smoke (builds the UI, seeks to the middle, checks search, rows,
drag-drop and zoom):

```powershell
& $godot --headless --path . res://scenes/Loadout.tscn -- --smoke
```

In-run overlay smoke (opens/applies/closes the loadout and checks the run state
is preserved):

```powershell
& $godot --headless --path . res://scenes/Playground.tscn -- --smoke-loadout
```

End-to-end loadout → run hand-off:

```powershell
& $godot --headless --path . res://scenes/Loadout.tscn -- --smoke-launch --autoquit=6
```

Headless playground run with a wall-clock limit:

```powershell
& $godot --headless --path . res://scenes/Playground.tscn -- --autoquit=8
```

Progression smoke (auto-picks cards, starts at level 4, boosted XP):

```powershell
& $godot --headless --path . res://scenes/Playground.tscn -- --autopick --startlevel=4 --xpmult=6 --autoquit=20
```

Expected: `M6: '<track>' ...` and `[M6 ...]` stat lines, exit code 0.
Headless runs report `underruns` on the dummy audio driver — windowed runs report
0. RID allocation notices at exit are a Godot headless artifact.

## Layout

```
addons/tracker/    Godot resource, importer and audio player (project code)
tracker/           standalone pure-C# OpenMPT port (builds tracker/artifacts/)
src/               game code (C#)
  Core/Notes/      note sources, filter, latency probe, firing scheduler
  Core/Music/      measured row timing + intensity
  Core/Physics/    arcade bodies, spatial grid, capsule narrowphase, collision world
  Core/            note pipeline, music clock, run config, track library, localization
  Player/          capsule ship controller (tank steering, recoil)
  Weapons/         weapon defs + runtimes, pooled bolts/missiles/beams
  Enemies/         enemy roster, AI, music-driven spawn director
  Hazards/         splitting asteroid field
  Progression/     XP curve, orbs, upgrade pool
  Fx/ UI/ Tests/
scenes/            MainMenu, Loadout, Playground, tests
localization/      strings.json (en/ru)
assets/music/      tracker modules (loadout library)
tests/music/       generated test fixture (not in the library)
tools/             build/dev scripts
```

## Licenses

See [THIRD_PARTY.md](THIRD_PARTY.md).
