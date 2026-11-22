# M8 — Impulse Tracker (`.it`)

> **Fixture note (current):** `Run.it`, `Organic.it`, `Uttitle.it` and
> `Godown.xm` were removed from the repository because their distribution rights
> were unclear. Scores and comparisons that mention them below are a historical
> record; current CI runs the remaining packaged tracks plus the synthetic IT
> fixtures. `Foregone.it` remains the real-world IT sample-mode validation track.

Status: **M8.7 real-world validation done** — a full-size external IT module
(`Foregone.it`, user-supplied, sample mode) was validated end-to-end; its
ping-pong loop intro exposed and fixed a real bug. Custom MIDI macros and a
real instrument-mode IT remain the only known gaps.

## M8.7 notes

- `Foregone.it` (1.44 MB, IT 2.14, 16 channels, 44 orders, 32 patterns,
  31 samples, **sample mode**, OpenMPT 1.32.12) loads with exact metadata and
  duration (ours **251.271 s** vs reference **251.369 s**, the 0.1 s render
  tail). Full-song envelope **0.99045**, level **−0.04 dB**, and full-song
  waveform **0.84–0.89** at zero lag. It is now in the loadout library
  (`assets/music/Foregone.it`, `tracks.txt`), with distribution rights still
  to confirm in `THIRD_PARTY.md`.
- The module is **not instrument mode** — `insnum = 0` and the IT header lacks
  the instrument-mode flag. It still exercises 16-bit IT compression, forward
  and ping-pong loops, `S8x` panning, `S9x` surround and sample offsets.
- **Ping-pong loop bug fixed**: pre-loop audio was being wrapped into the loop
  even while playing forwards, so samples with `loopStart > 0` skipped their
  intro. Positions below the loop start now only wrap when moving backwards,
  and the IT 2·length−1 endpoint rule is applied. New fixture
  `it-pingpong.it`: envelope **1.00000**, waveform **0.9643**.
- Library scores improved: `Run.it` **0.99009**, `Uttitle.it` **0.98728**,
  `Organic.it` **0.98868**; XM `elw-sick` **0.97301**, `Godown` **0.98923**,
  `DEADLOCK` **0.96330**.
- `Foregone.it` is in `assets/music` and `tracks.txt`; `ItLoaderTests` gates
  its metadata/duration/envelope (0.99) and `ReferencePackTests` covers its
  reference pack. The game smoke suite runs **176 checks** across 10 tracks
  and the packaged `--track-info` lists all ten.
- 442 managed tests green. Custom/embedded MIDI macros and a real
  instrument-mode IT remain untested.

## M8.6 notes

- **IT volume/pan swing**: per-note random offsets from the instrument's
  `rv`/`rp` using OpenMPT's formula (`nInsVol`, ±64 volume, ±64 pan units).
  OpenMPT seeds its PRNG from the global random device, so its own renders are
  not reproducible; the port uses a fixed-seed xorshift32 so playback is
  random-sounding but deterministic across restarts and seeks.
  `it-swing.it` verifies determinism and that swing changes the output.
- **XM extra-fine portamento** (`X1x`/`X2x`) is mapped and applied with the
  FT2 one-period-unit step and separate up/down memory.
- 442 managed tests green.
- Known limitations: custom/embedded MIDI macro configurations still use the
  default IT `Zxx` mapping; the external `Foregone.it` is sample mode, so the
  synthetic fixtures remain the only NNA corpus.

## M8.5 notes

- **`S7x` corrected**: `S70`/`S71`/`S72` now act on the channel's virtual
  voices (cut / note-off / note-fade), `S73`–`S76` set the NNA, and
  `S77`–`S7C` enable/disable the volume/pan/pitch envelopes. The previous
  implementation wrongly treated every `S7x` as an NNA override.
- **XM auto-vibrato** now applies the OpenMPT `period += n/64` delta in the
  period domain, so it also works for XM modules with Amiga (non-linear)
  periods instead of only linear ones.
- New fixture `it-s7x.it` combines NNA changes (`S73`) with a past-note
  note-off (`S71`): envelope **0.99960**, waveform **0.9972**.
- 442 managed tests green.
- M8.6 then added deterministic volume/pan swing and XM extra-fine porta;
  custom MIDI macros and a real-world corpus remain known limitations.

## M8.4 notes

- **Resonant filter**: per-voice 2-pole lowpass ported from `Snd_flt.cpp`
  (IT formula, cutoff 0..127 → 110 Hz · 2^(0.25 + x/24), damping from
  resonance, 4·44100 Hz coefficient computation). The filter is bypassed when
  cutoff is fully open and resonance is zero.
- **Instrument filter**: `ifc`/`ifr` are loaded with their enable bits and
  applied on note/instrument change; the IT extended filter range header flag
  is honoured.
- **`Zxx` macros**: default IT mapping (`Z00–Z7F` cutoff, `Z80–Z8F`
  resonance in steps of 8) is applied for IT; other macro shapes are left to
  M8.5.
- **Filter pitch envelope**: a pitch envelope with the filter flag drives the
  cutoff (`envmod = (value − 32) · 8`) instead of pitch, recomputing the
  coefficients per tick.
- New fixtures and gates:
  - `it-filter.it` envelope **0.99844**, waveform **0.9981**
    (instrument cutoff 64 / resonance 32)
  - `it-filter-zxx.it` envelope **0.96552**, waveform **0.9708**
    (`Z40` cutoff, `Z84` resonance)
  - `it-filter-env.it` envelope **0.99999**, waveform **0.9996**
    (filter envelope sweep)
- 442 managed tests green. Remaining: random volume/pan swing (needs IT's
  PRNG), exact XM linear-slide units, broader real-world IT corpus.

## M8.3 notes

- **Sample auto-vibrato** is applied for IT (Schism-derived sweep/depth/rate,
  the 256-entry IT sine, ramp and square shapes) and for linear XM instruments
  (FT2-style sweep). New fixture `it-autovibrato.it`: envelope **0.99946**,
  head waveform **0.9966**. XM library `Godown.xm` improved from 0.9856 to
  **0.98862**. The IT random auto-vibrato shape uses the deterministic MOD
  random table (not IT's PRNG); the real-world check waits for M8.4.
- **Envelope carry**: each voice now tracks separate volume/pan/pitch envelope
  positions, and an instrument's `Carry` flag resumes the previous position on
  retrigger. Fixture `it-carry.it`: envelope **0.99361**, waveform **0.9929**.
- **`S6x` fine pattern delay**: ticks are added to the row in playback and in
  `SongLength`/`Rows`, so timeline and duration stay exact. Fixture
  `it-delay.it` is 1.98 s in both engines: envelope **0.99917**, waveform
  **0.9897**.
- **`S9x` surround** sets the centre position and inverts the right channel;
  `S90`/`S9E`/`S9F` are handled too. `Organic.it` improved from 0.98312 to
  **0.98712**.
- Library gates after the pass: `Run.it` 0.98995, `Uttitle.it` 0.98339,
  `Organic.it` 0.98712; XM `DEADLOCK` 0.96244, `elw-sick` 0.97122,
  `external` 0.96917, `Godown` 0.98862. 394 managed tests green.
- M8.4 then added resonant filters, `Zxx` and filter envelopes; random swing,
  exact XM linear-slide units and a real-world corpus remain.

## M8.2 notes

- `ItLoader` now reads the 554-byte IT 2.00+ instrument header: the 120-note
  keymap and note map, NNA/DCT/DNA, fadeout, global volume, default panning,
  pitch/pan separation and the volume/panning/pitch envelopes. Instrument mode
  is no longer rejected; IT 1.x old-format instruments are reported as
  unsupported.
- The player now owns a **virtual-voice pool** (`4 × channels`, capped at 192)
  in addition to the pattern channels. New-note actions move the outgoing note
  into that pool (`continue`), release it (`note off`), fade it without
  releasing the envelope (`note fade`) or silence it (`note cut`); duplicate
  checks run before the move with note/sample/instrument comparisons and the
  cut/off/fade actions. `S7x` overrides the channel's NNA until the next
  instrument change.
- Instrument keymaps are indexed by OpenMPT note 1..120 for both XM and IT
  (XM notes 1..96 occupy slots 13..108); the note map transposes the played
  note, and an empty IT keymap slot ignores the note.
- Volume/pan/pitch envelopes evaluate with IT sustain ranges and loops. Pan
  envelopes use the IT centre-relative formula, pitch envelopes use the
  linear-slide range (±16 semitones at full scale), and the IT envelope
  clock now advances on every tick (including tick 0), which fixed a two-tick
  lag in fast pitch envelopes.
- Instrument global volume scales the sample volume; IT panning priority is
  sample then instrument then channel; pitch/pan separation is applied in the
  mixer.
- Reference fixtures (`tracker/Rosinante.Tracker.Tests/Fixtures/Modules`,
  generated by `ReferenceGen fixtures`) cover NNA continue/cut/note-off/
  note-fade, DCT/DNA and pan/pitch envelopes against openmpt123:
  - `it-instrument.it` envelope **0.99945**, head waveform **0.9968** (NNA)
  - `it-duplicate.it` envelope **0.99570**, head waveform **0.9555** (DCT/DNA)
  - `it-envelopes.it` / `it-pitch.it` envelope **0.99760** (pitch envelope)
  - `it-pan.it` envelope **0.99834**, head waveform **0.9966** (pan envelope)
- M8.3 then added sample auto-vibrato, envelope carry, `S6x` and `S9x`; the
  filter pitch-envelope mode, random swing and resonant filtering remain.

## M8.1 notes

- `ItLoader` ports the IT header, orders, packed patterns (including the
  channel-mask memory bits), sample headers, sample mode and the IT effect and
  volume-column sets. (M8.1 initially rejected instrument mode; M8.2 added it.)
- **IT compression** is ported from `ITCompression.cpp`. The decompressor's
  Mode B uses the `lowerB`/`upperB` constants (−4/+3 for 8-bit, −8/+7 for
  16-bit), **not** the compressor's squish tables; using the tables silently
  corrupted every compressed sample.
- **Linear slides** use 64 period units per semitone with C-5 at 3776 (shared
  with XM linear modules). The envelope gates render at **44100 Hz** because
  OpenMPT's classic tick is an integer sample count: at 22050 the truncation
  is twice as coarse and shows up as a slow drift against the 44100 reference.
- IT **out-of-range sample offsets** reset to the sample start (or clip to the
  end with old effects), not silence; this fixed missing notes in `Run.it`.
- Sustain loops, per-channel `SBx` pattern loops, `Mxx`/`Nxx` channel volume,
  `Pxy` panning slides, `S8x`/`S3x`/`S4x`/`SAx` (subset) and the IT volume
  column are implemented. `S6x` frame delay, `Yxy` panbrello, `Zxx` filters,
  `S9x` surround and IT instrument features remain M8.2/M8.3 work.
- Game integration: `it` is in the importer and track-library extension lists,
  the manifest now lists all thirteen tracks, and the importer produced
  resources for all three.
- Results at 44100 Hz: `Run.it` **0.98995**, `Organic.it` **0.98312**,
  `Uttitle.it` **0.98339**; absolute levels within 0.5 dB; durations within
  0.1 s of the reference (the reference carries a 0.1 s render tail).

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

## M8.2 — instrument mode (done)

- IT instrument headers: 120-note keymap/note map, volume/pan/**pitch**
  envelopes, fadeout, global volume, panning, PPS/PPC and auto-vibrato fields.
- **NNA/DCT/DNA** with a virtual-voice pool; `S7x` NNA override.
- Instrument-mode pitch/pan separation, instrument global volume and envelope
  clock. `S6x` frame delay and per-instrument filtering moved to M8.3.
- Reference fixtures cover NNA, DCT/DNA, pitch and pan envelopes; see the
  M8.2 notes above.

## M8.3 — fidelity pass (done)

- IT and XM sample auto-vibrato, envelope carry and per-envelope positions.
- `S6x` fine pattern delay in playback and `SongLength`; `S9x` surround.
- Expanded fixture set and library gates; see the M8.3 notes above.

## M8.4 — filtering (done)

- Per-voice resonant filter, instrument cutoff/resonance, `Zxx` macros and
  filter pitch envelopes; see the M8.4 notes above.

## M8.5 — control effects (done)

- `S7x` past-note actions and envelope enables, NNA changes.
- XM auto-vibrato in the period domain (linear and Amiga).
- See the M8.5 notes above.

## M8.6 — swing and XM corners (done)

- Deterministic IT volume/pan swing with OpenMPT's amplitude formula.
- XM `X1x`/`X2x` extra-fine portamento and separate memory.
- See the M8.6 notes above.

## M8.7 — real-world validation (done)

- Full-size external module `Foregone.it` validated without committing it:
  exact metadata, duration within the render tail, envelope 0.99045,
  full-song waveform 0.84–0.89 at zero lag.
- Fixed IT ping-pong pre-loop intro handling; `it-pingpong.it` gated at
  envelope 1.0 / waveform 0.9643.
- See the M8.7 notes above.

## Known limitations

- Custom/embedded MIDI macro configurations still use the default IT `Zxx`
  mapping; no MPTM/plugin/macro-language support.
- The external real-world module is sample mode; no real instrument-mode IT
  has been added, so NNA coverage is the synthetic fixture set.
- Random swing cannot be gated against openmpt123 because OpenMPT seeds its
  PRNG externally; the port's fixed seed is deterministic by design.

## Out of scope

- MPTM (IT superset), IT MIDI macros, plugin instruments, external samples.
- Bit-exact PCM; the target remains envelope/duration fidelity plus
  waveform-correlation regression gates.

## Acceptance

- **M8.1 (done)**: the three sample files load with exact metadata, durations
  within 0.1 s, envelope gates at **0.988 / 0.980 / 0.980**, compressed-sample
  lengths and levels match openmpt123, the game imports and plays them, and all
  existing MOD/S3M/XM/IT gates stay green (328 managed tests, 188 Godot checks).
- **M8.2 (done)**: five synthetic instrument-mode fixtures load and play with
  NNA/DCT/DNA, pan and pitch envelopes; envelope gates **0.994–0.999**, head
  waveform gates **0.85+** (pan 0.997, NNA 0.997, DNA 0.956). 369 managed
  tests green; the game library and export unchanged (the shipped IT tracks
  are sample mode).
- **M8.3 (done)**: auto-vibrato, envelope carry, `S6x` and `S9x` are gated by
  seven synthetic IT fixtures (`it-autovibrato` 0.9995/0.9966, `it-carry`
  0.9936/0.9929, `it-delay` 0.9992/0.9897), library scores improve or hold
  (`Organic.it` 0.98712, `Godown.xm` 0.98862), and the full 394-test suite,
  export and packaged smoke are green.
- **M8.4 (done)**: instrument cutoff/resonance, `Zxx` cutoff/resonance macros
  and filter pitch envelopes are gated by three fixtures
  (`it-filter` 0.9984/0.9981, `it-filter-zxx` 0.9655/0.9708,
  `it-filter-env` 0.99999/0.9996); 442 managed tests, export and packaged
  smoke green.
- **M8.5 (done)**: `S7x` control effects and XM auto-vibrato in the period
  domain; `it-s7x.it` gates at 0.99960/0.9972; 442 managed tests.
- **M8.6 (done)**: deterministic IT volume/pan swing and XM `X1x`/`X2x`
  extra-fine portamento; `it-swing.it` verifies deterministic, audible swing;
  442 managed tests green. Custom MIDI macros and a real-world IT corpus remain
  known limitations.
- **M8.7 (done)**: external `Foregone.it` metadata/duration exact, envelope
  **0.99045**, full waveform **0.84–0.89**; ping-pong intro bug fixed and gated
  by `it-pingpong.it` (1.00000/0.9643); 442 managed tests green.

## Licensing

The three `.it` files were supplied by the project owner and are now in the
loadout library. Their distribution rights must be confirmed before a public
release; `THIRD_PARTY.md` records them as rights-to-confirm.
