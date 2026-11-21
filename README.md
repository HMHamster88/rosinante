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

M0 scene (`scenes/Boot.tscn`, optional) plays `assets/music/rosinante_test.mod` and prints
the instrument list, whole-track play counts and the first note events.

## M1 playground

The main scene (`scenes/Playground.tscn`) wires the full firing pipeline:
row → `SharpModNoteSource` → chord dedupe → latency-compensated scheduler →
cooldown/bank cannon → pooled swept projectiles, with dummy targets to shoot.

| Control | Action |
| --- | --- |
| WASD / arrows | fly |
| RMB (hold) | manual aim at cursor (otherwise auto-aim) |
| 1–4 | select the instrument that triggers the cannon |
| C | calibration mode (flash on each shot; ←/→ offset ±5 ms, saved) |
| F3 | debug overlay |
| R | restart track |
| Esc | quit |

Headless pipeline tests (27 checks, no audio required):

```powershell
& $godot --headless --path . res://scenes/tests/M1Smoke.tscn
```

Headless playground run with a wall-clock limit:

```powershell
& $godot --headless --path . -- --autoquit=8
```

Expected: the module report plus `[M1 ...]` stat lines, exit code 0. A single
`ObjectDB instance was leaked at exit` warning on stderr is a known headless-only
artifact of the addon (see its README) and is not a failure. Headless runs also
report `underruns` on the dummy audio driver — windowed runs report 0.

## Layout

```
addons/sharpmod/   vendored SharpMod.Godot addon (MIT)
Engine/            vendored SharpMod engine (MIT) — compiled by its own csproj
src/               game code (C#)
  Core/Notes/      note sources, filter, latency probe, firing scheduler
  Core/Music/      measured row timing + intensity
  Core/Physics/    circle/segment collision primitives
  Player/ Weapons/ Enemies/ Fx/ UI/ Tests/
scenes/            Godot scenes (Playground, M1 smoke test)
assets/music/      tracker modules
tools/             build/dev scripts
```

## Licenses

See [THIRD_PARTY.md](THIRD_PARTY.md).
