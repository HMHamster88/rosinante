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

M0 scene (`scenes/Boot.tscn`) plays `assets/music/rosinante_test.mod` and prints
the instrument list, whole-track play counts and the first note events — the raw
data the weapon system consumes.

Headless smoke check:

```powershell
& $godot --headless --path . --quit-after 400
```

Expected output: the module report plus `evt row ...` lines, then exit code 0.
A single `ObjectDB instance was leaked at exit` warning on stderr is a known
headless-only artifact of the addon (see its README) and is not a failure.

## Layout

```
addons/sharpmod/   vendored SharpMod.Godot addon (MIT)
Engine/            vendored SharpMod engine (MIT) — compiled by its own csproj
src/               game code (C#)
scenes/            Godot scenes
assets/music/      tracker modules
tools/             build/dev scripts
```

## Licenses

See [THIRD_PARTY.md](THIRD_PARTY.md).
