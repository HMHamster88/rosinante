# Rosinante

2D top-down space survivors-like where tracker instruments trigger weapons.
Full design and milestones: [PLAN.md](PLAN.md).

## Requirements

- Godot **4.7.2 .NET (mono)** — the version matches the vendored SharpMod addon.
- .NET SDK 8 or newer.
- `Godot_v4.7.2-stable_mono_win64_console.exe` for the CLI commands below
  (adjust the path to your install).

## Run

```powershell
# 1. Test module (original, generated — see tools/make_test_mod.ps1)
pwsh ./tools/make_test_mod.ps1

# 2. Build the C# assembly
dotnet build

# 3. Import assets once (registers the SharpMod importer)
& "C:\Program Files\Godot_v4.7.2-stable_mono_win64\Godot_v4.7.2-stable_mono_win64_console.exe" --headless --import --path .

# 4. Play
& "C:\Program Files\Godot_v4.7.2-stable_mono_win64\Godot_v4.7.2-stable_mono_win64.exe" --path .
```

M0 scene (`scenes/Boot.tscn`, optional) plays `tests/music/rosinante_test.mod` and prints
the instrument list, whole-track play counts and the first note events.

## M1 playground

## Flow

Boot → **main menu** → **loadout** → run. **Esc** pauses a run; the loadout
returns to the menu. Language, music volume and sync offset live in Settings;
**F1** toggles the debug overlay in-game.

The run (`scenes/Playground.tscn`) is a full loop: four enemy types, a splitting
asteroid field, music-driven spawning, XP orbs, level-up cards, mid-run hardpoint
unlocks, pause and a death screen.

In the loadout, instruments are sorted by whole-track play count and colour-coded
by the slot they feed (`[1]` cyan, `[2]` amber, `[1+2]` when shared). Each row
flashes its **background** whenever that sample sounds in the preview — text stays
neutral — and shows when that instrument first plays (`0:34`). The ribbon under
the list is the track's note density, with the bound slots' coverage highlighted
and a tick at each first play. The matching slot card pulses in the same accent,
so the browser and the hardpoints read as one map.

## Music

The loadout library (`assets/music`) ships ten modules: `CRONOLOG.S3M`, `Godown.xm`
and eight project tracks (`2nd_pm.s3m`, `aryx.s3m`, `DEADLOCK.XM`, `elw-sick.xm`,
`ELYSIUM.MOD`, `external.xm`, `space_debris.mod`, `stardstm.mod`). The generated
Rosinante Test fixture lives in `tests/music` and is used by the pipeline tests,
not the loadout. Provenance and licensing: [THIRD_PARTY.md](THIRD_PARTY.md).

**In the run**

- **Drone** — chases; **Spitter** — keeps a firing ring; **Rammer** — telegraphs
  then dashes; **Elite** — three-shot spread, spawns every 60 s after 3:00.
- **Weapons** — machine gun, laser, torpedo, each bound to an instrument.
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
  **E/Space**, which pauses the music and opens three cards: weapon tiers or ship
  upgrades. Levels 5 and 12 offer a new hardpoint instead (choose its weapon; it
  binds to a free instrument).
- The arena edge is a soft force field with a hard reflective limit.
- **Death** ends the run with stats; retry, change loadout or quit.

| Control | Action |
| --- | --- |
| W / S | thrust forward / reverse |
| A / D | rotate the hull |
| RMB (hold) | manual weapon aim at cursor (the turret tracks independently otherwise) |
| 1 / 2 / 3 | loadout preset; during a level-up, pick that card |
| **E / Space** | open a pending level-up (pauses the music) |
| C | calibration mode (flash on each shot; ←/→ offset ±5 ms, saved) |
| V | toggle hitbox debug drawing |
| F1 | debug overlay |
| **R** | restart the run |
| **Esc** | pause (resume / restart / change loadout / quit) |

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

The second command boots the menu, picks the first library track, hands off to
the run and exits after 5 s. Track discovery in exports goes through
`assets/music/tracks.txt`; regenerate it with
`tools/update_track_manifest.ps1` after adding or removing modules (CI checks it).

## Dev flags

`--stress=N`, `--novsync`, `--autoquit=SECONDS`, `--autopick`, `--autopilot`,
`--startlevel=N`, `--xpmult=N`, `--play`, `--list-tracks`.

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

Headless loadout smoke (builds the UI, prints the auto-suggested bindings):

```powershell
& $godot --headless --path . res://scenes/Loadout.tscn -- --smoke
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

Expected: `M5`, then `[M5 ...]` stat lines and a
`hardpoint 3 unlocked — ...` line around level 5.

Expected: the loadout report plus `[M2 ...]` stat lines (hits/kills included),
exit code 0. A single `ObjectDB instance was leaked at exit` warning on stderr is
a known headless-only artifact of the addon (see its README) and is not a
failure. Headless runs also report `underruns` on the dummy audio driver —
windowed runs report 0.

## Layout

```
addons/sharpmod/   vendored SharpMod.Godot addon (MIT)
Engine/            vendored SharpMod engine (MIT) — compiled by its own csproj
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
