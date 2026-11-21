# M8 — Impulse Tracker (`.it`)

Status: **planned (next milestone)**. The three sample modules are in
`assets/music/` but are deliberately **not** in `tracks.txt` or the importer
extension list until the loader can play them; the game ignores them today.

## Sample pack

| File | Title | Duration | Ch | Orders | Patterns | Samples | Mode |
| --- | --- | ---: | ---: | ---: | ---: | ---: | --- |
| `Run.it` (1.28 MB) | Run | 4:33.25 | 16 | 64 | 48 | 41 | sample |
| `Organic.it` (0.96 MB) | Organic | 3:03.20 | 21 | 51 | 33 | 32 | sample |
| `Uttitle.it` (1.67 MB) | Unreal Tournament Title | 1:26.84 | 26 | 14 | 16 | 99 | sample |

All three are **IT 2.14**, saved by OpenMPT 1.32, with:

- **sample mode** (`insnum = 0`) — no IT instruments, NNA, pitch envelopes;
- **linear slides** flag set;
- no old effects, no MIDI;
- global volume 128, pan separation 128, mix volume 62/48/48, speed 6/3/6,
  tempo 125/131/125;
- **compressed samples**: 28/41, **32/32**, 31/99;
- 16-bit samples: 19/14/8; stereo: 0; sustain loops: 3/5/15;
- song message + edit history present (`special = 0x0006`).

This makes M8.1 tractable: the hard IT instrument features (NNA/DCT/DNA,
virtual voices, pitch envelopes) are **not needed for these files**. IT
compression and linear slides are.

## M8.1 — loader, sample mode, core playback (first)

1. **Loader** (`ItLoader`): 192-byte header, orders, instrument/sample/pattern
   offset tables, packed patterns (channel/mask, note/instrument/volume/effect),
   sample headers, song flags.
2. **Sample data**: signed 8/16-bit, split stereo, forward/ping-pong and
   sustain loops, **IT 2.14/2.15 compression** (per-block `uint16` size,
   variable bit width, delta integrator; double delta for 2.15).
3. **Module mapping**: `TrackerStyle.ImpulseTracker`, `TrackerPitchMode.IT`,
   linear/old-effect flags, IT global volume (0..128, normalized to the
   engine's 0..64) and mix volume as `SamplePreAmp`, channel pan/volume.
4. **Playback**:
   - IT volume column (volume, pan, pitch slides, vibrato, …) separate from the
     XM encoding;
   - **linear period slides** for the `linear slides` flag (shared with XM's
     still-open linear unit work);
   - `Mxx`/`Nxx` channel volume + slide (also benefits S3M);
   - key-off (`0xFF` note) vs note cut (`0xFE`), sustain loops;
   - effects: `A B C D E F G H I J K L M N O P Q R S T U V W X Y`,
     `S1..SF` subset (`S6` fine delay, `S7` instrument-mode only, `S8` pan,
     `S9` surround, `SA` high offset, `SB` loop, `SC` cut, `SD` delay,
     `SE` delay, `SF` special);
   - `Zxx` filter macro and surround can be **ignored in M8.1** (documented).
5. **Game integration**: add `it` to the importer extensions, `TrackLibrary`
   extensions, the manifest script, and `tracks.txt`; update the loadout UI and
   third-party notes.
6. **Tests**: synthetic IT writer for structure, the three sample files for
   metadata/duration/envelope gates, IT compression unit tests, truncation
   robustness. Generate the committed reference pack with `ReferenceGen`
   (extend it to `.it`) only once the loader is stable.

## M8.2 — instrument mode

- IT instrument headers: 120-note map, volume/pan/**pitch** envelopes, fadeout,
  auto-vibrato.
- **NNA/DCT/DNA** with a virtual-voice pool (the current player has one voice
  per channel; this is the main architectural change).
- Instrument-mode effects (`S7x` NNA, `S6x` etc.) and per-instrument filtering.

## M8.3 — fidelity and hardening

- Resonant filter (`Zxx` macro, cutoff/resonance), surround (`S9x`).
- Exact linear-slide units and auto-vibrato for both IT and XM.
- Reference gates calibrated across a broader IT corpus stuck at 0.9x; close
  the remaining gaps.

## Out of scope

- MPTM (IT superset), IT MIDI macros, plugin instruments, external samples.
- Bit-exact PCM; the target remains envelope/duration fidelity plus
  waveform-correlation regression gates.

## Acceptance

- **M8.1**: the three sample files load with exact metadata, durations within
  0.5 s, envelope gates initially at the measured values (target ≥ 0.90),
  compressed-sample lengths/peaks match openmpt123, the game imports and plays
  them, and all existing MOD/S3M/XM gates stay green.
- **M8.2**: at least one instrument-mode IT plays with NNA; gates documented.
- **M8.3**: full library envelope gates and a clean export.

## Licensing

The three `.it` files were supplied by the project owner as development
fixtures. Their distribution rights must be confirmed before they are added to
the shipped `tracks.txt` / export; record the outcome in `THIRD_PARTY.md`.
