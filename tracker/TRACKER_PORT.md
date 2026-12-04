# Managed OpenMPT port (`tracker/`)

> **Engine note (current):** the in-tree playback engine described below has
> been removed. `Rosinante.Tracker` now uses LibOpenMPTSharp for audio; the
> in-tree loaders still provide pattern/timeline metadata. Runtime engine
> selection (`--engine=...`) no longer exists.
>
> **Fixture note (current):** `Godown.xm`, `Run.it`, `Organic.it` and
> `Uttitle.it` were removed from the repository because their distribution rights
> were unclear. Comparison scores below that mention them are a historical
> record; current CI runs the remaining packaged tracks and the synthetic
> fixtures.

Goal: **replace the vendored SharpMod engine** with a **pure C#** translation of
OpenMPT's playback core, so playback and song lengths match OpenMPT exactly
instead of "close enough". No P/Invoke, no native libraries, no native test
dependencies. The replacement is complete since M6.

Upstream reference: **OpenMPT 1.32.12 / libopenmpt 0.8.10**, tag
`libopenmpt-0.8.10` (svn rev 25840). The C++ sources are read, cited and
translated; they are never vendored or compiled here.

## Status

| Milestone | Scope | Status |
| --- | --- | --- |
| **M0** | Engine-neutral model, engine selection, MOD fixture builder, committed reference pack, `dotnet test` harness | **done** |
| **M1** | MOD loader + sample headers, cell-exact against `tracker/corpus/test.mod` and the three library MODs | **done** |
| **M2** | Player tick engine, MOD pitch, mixer v1, first audio reference comparison | **done** |
| **M3** | Full ProTracker effect set, period-based channel state, library-track envelope gate | **done** |
| **M4** | S3M loader, S3M pitch tables, order skipping, S3M effect rules | **done** |
| **M5** | XM loader, instruments/envelopes/keymap, delta samples, ping-pong, key-off/fadeout | **done** |
| **M6** | Game integration: managed player, exact row timeline, SharpMod removed | **done** |
| **M7** | Hardening + fidelity pass: tick clock, pre-amp, panning, loader contract, perf | **done** |
| **M8.1** | IT loader, compression, sample mode, linear slides, IT effects, game integration | **done** |
| **M8.2** | IT instrument mode, envelopes, NNA/DCT/DNA, virtual voices, synthetic reference fixtures | **done** |
| **M8.3** | Auto-vibrato, envelope carry, `S6x` frame delay, `S9x` surround, fidelity gates | **done** |
| **M8.4** | Resonant filter, instrument cutoff/resonance, `Zxx`, filter envelopes | **done** |
| **M8.5** | `S7x` control effects, XM auto-vibrato on Amiga periods | **done** |
| **M8.6** | Deterministic IT swing, XM extra-fine portamento | **done** |
| **M8.7** | Real-world IT validation, ping-pong loop fix | **done** |

M8 is scoped in [`IT_PLAN.md`](IT_PLAN.md). The remaining IT module is in
`assets/music/` and `tracks.txt`; all ten library tracks play in the game.

MPTM and other module formats are explicitly out of scope for v1. Unreal `.umx`
packages are supported as a container: `Loaders/UmxUnpacker.cs` walks the
Unreal package tables and hands the embedded MOD/S3M/XM/IT payload to the normal
loaders, so `.umx` files work everywhere a module does.

## M1 notes

- Ported from `soundlib/Load_mod.cpp` and `soundlib/MODTools.cpp`: header layouts,
  the 15- and 31-instrument variants, `M.K.`/`M!K!`/`M&K!`/`N.T.`/`PATT`,
  `FLT4`, `CD81`, `OCTA`/`OKTA`, `xCHN` and `xxCH` channel counts.
- Period→note uses OpenMPT's `ReadMODPatternEntry` algorithm verbatim, including
  its nearest-entry tie-breaking; 428 maps to C-5 (note 61), 1712 to C-3 (37).
- Effects follow `ConvertModCommand`: `Fxx` is speed below 0x20 and tempo at or
  above it, and `Dxx` break rows are BCD-decoded at load time.
- Sample headers follow `MODSampleHeader::ConvertToMPT` plus the
  `ModSample::Sanitize` clamp: word lengths, the Soundtracker loop-start fix,
  the 4-channel tiny-loop fix, and loops that overrun the sample.
- `TrackerLoader` dispatches by container; S3M/XM are recognised and rejected
  with the milestone that adds them.
- Not ported yet: `FLT8` split patterns, Startrekker synthesized instruments,
  DTM byte-swapped files and OpenMPT's broken-order-list heuristics.
- `TrackerSongInfo.DurationSeconds` was 0 until the M2 length walk; the engine
  now reports the musical length.
- Robustness: truncated and randomly corrupted inputs may only throw
  `UnsupportedModuleException` or `BinaryFormatException` (tested).

## M2 notes

- `Player` ticks the row at `speed` ticks per row and derives tick length from
  the tempo, with ProTracker's "tempo applies after the first tick" rule. It
  implements note triggers, sample instrument changes, `Cxx` volume, speed,
  tempo, position jump, pattern break, pattern loop (`E6x`) and pattern delay
  (`EEx`). Effects that manipulate pitch/volume over time are M3.
- **MOD pitch is the PAL Amiga clock**, not the 8363 Hz C-5 tuning: period 428
  plays at `3546895/428 = 8287.14 Hz`. `ProTrackerTables.ModFrequency` ports
  OpenMPT's `GetPeriodFromNote` plus `ProTrackerTunedPeriods`, including sample
  finetune. Getting this wrong was an audible 0.9 % sharpness on every MOD.
- The mixer is scalar float with Catmull-Rom cubic interpolation, forward loops,
  pan law and 32-bit-equivalent accumulation. OpenMPT's default resampler is an
  8-tap windowed sinc; swapping it in is an M7 fidelity task.
- `SongLength` walks the same order/row/effect state and stops at the first
  backward jump, so the engine's duration is the musical length; openmpt123's
  render adds a standard five-tick (0.1 s) tail.
- Audio fixture `audio-notes` (four notes, looped sine) is the M2 gate. Measured
  against the committed openmpt123 render: envelope cosine **0.99999**,
  waveform correlation **0.9999**, null residual **−38.3 dB**. Absolute output
  gain is about 6 dB hotter than OpenMPT and will be calibrated in M7; all M2
  comparisons are scale-invariant.
- Mixer tests are reported at detailed verbosity; the gate is correlation
  > 0.95 and residual < −20 dB to leave room for the resampler swap.

## M3 notes

- The channel model is period-based again, in OpenMPT's internal units (4x the
  MOD file period), so slides and vibrato use the same arithmetic as the C++.
- Implemented: arpeggio, portamento up/down, tone portamento, vibrato, tremolo,
  volume slides (MOD nibble priority + memory), sample offset, retrigger, note
  cut/delay, fine portamento/volume, panning, pattern loop/delay.
- Tick split matches OpenMPT: row effects on tick 0; slides, vibrato, tremolo and
  arpeggio on ticks 1..speed-1. Vibrato/tremolo apply the current table value and
  then advance their position (`ProcessVibrato` / `ProcessTremolo`).
  Vibrato delta is `(-sin[pos&63] * depth) / 64` with `depth = low * 4`;
  tremolo delta is `(sin * depth) / 128` in 0..64 volume units.
- **Sample offset semantics matter more than they look.** `9xx` applies only on a
  row that has both a note and the command; `900` recalls the channel's offset
  memory, and a note without `9xx` must start at zero. Applying the memory to
  every note took `space_debris.mod` down to 0.942; fixing it raised the same
  track to **0.99977**.
- Periods are clamped to ProTracker's 113..1712 range.
- `TrackerEngine.TryGetChannelState` exposes note/instrument/period/volume/pan/
  position for deterministic effect tests without leaking internals into
  `ITrackerEngine`.
- Library gate (full-song 25 ms envelope vs openmpt123): `ELYSIUM.MOD` **0.9975**,
  `space_debris.mod` **0.9998**, `stardstm.mod` **0.9877**. The test gates at
  0.98; `stardstm`'s uniform ~1.2 % gap is left for M7 (volume ramping and the
  Amiga-limit heuristics), not a structural error.

## M4 notes

- `S3MLoader` ports `Load_s3m.cpp`/`S3MTools.cpp`: 96-byte header, order list,
  sample/pattern parapointers, the extended panning table (which lives **after**
  both pointer arrays — placing it before them shifts every pointer), packed
  patterns, and the S3M effect letters.
- Samples: 8-bit unsigned (format version 2) or signed (version 1), 16-bit
  little-endian, mono or split stereo (downmixed at load because the library has
  no stereo S3M samples), S3M loop/offset units, and the sample-data offset
  formula from `S3MSampleHeader::GetSampleOffset`.
- Pitch: `S3MTables.PeriodFromNote` uses `FreqS3MTable` and the sample C-5 speed;
  frequency is `8363 * 1712 / period`. S3M slides/fine slides operate on these
  periods (`F0x`/`Exx` fine, `FEx`/`EFx` extra fine).
- Playback rules: 0xFE order markers are skipped everywhere; S3M volume slides
  use low-nibble priority and `DxF`/`DFx` fine slides; `Sxx` selects note
  delay/cut, panning and channel-0 pattern loops; volume-column volume applies
  on note rows; `Oxx` offsets past the loop end wrap into the loop.
- Verification: metadata (orders/patterns/channels/samples) matches the
  openmpt123 reference for all three tracks; durations are within the render
  tail; sample bytes match the file exactly; ayx's effect counts match an
  independent decoder (292 D, 32 E, 5 F, 111 G, 143 O).
- Library envelope scores: `CRONOLOG.S3M` **0.9947**, `2nd_pm.s3m` **0.9106**,
  `aryx.s3m` **0.8886**. Tests gate at the current known values; closing the
  last ~9 % on `aryx`/`2nd_pm` is an M7 fidelity item (volume-column/fine-slide
  details and ramping, not structure — durations and pattern data are exact).

## M5 notes

- `XmLoader` ports the XM header, packed patterns (including per-pattern row
  counts), instruments with 96-entry keymaps and volume/panning envelopes,
  delta-encoded 8/16-bit samples, forward and ping-pong loops.
- The keymap is **0-based into the instrument's sample list**; an all-zero map is
  valid and means "sample 1". Treating it as 1-based produced silent instruments.
- Playback adds keymap sample resolution, volume/panning envelopes with sustain
  and loop, key-off (`97` and effect `Kxx`) with per-tick fadeout, the XM volume
  column (volume, slides, vibrato, panning, tone porta), and ping-pong loop
  direction in the mixer.
- Pitch reuses the S3M period model with the sample's transposed C-5 speed
  (`8363 * 2^((relativeNote + finetune/128)/12)`), which gives correct static
  pitch; FT2's linear-slide units and auto-vibrato are not yet emulated.
- Verification: metadata (orders/patterns/channels/samples/instruments) matches
  the openmpt123 reference for all four XM tracks; durations are within 0.5 s;
  `test.xm` loads; 231 managed tests overall.
- Library envelope scores: `DEADLOCK.XM` **0.9624**, `elw-sick.xm` **0.9681**,
  `external.xm` **0.9454**, `Godown.xm` **0.8798**. Gates are set at the current
  values. Remaining gaps are M7 fidelity items (linear frequency-slide units,
  auto-vibrato, volume ramping and the same volume-column details as S3M).

## M6 notes

- The game now runs entirely on the managed port. `addons/sharpmod/` and
  `Engine/SharpMod.Engine.csproj` are gone; the only tracker dependency is
  `tracker/artifacts/Rosinante.Tracker.dll` (copied into the export).
- `addons/tracker/` replaces the addon surface one-for-one:
  `TrackerSong` (resource/importer format v8), `TrackerPlayer`
  (`AudioStreamGenerator` + the same `RowChanged`/`PatternChanged` signals and
  `GetInstruments`/`GetPlayingInstruments`/`GetInstrumentPlayCounts`/seek API),
  `TrackerTimeline` and `TrackerNoteSource`.
- `Player.RowStarted` fires inside `ProcessRow`, so the game cannot miss a row
  even when rows are shorter than an audio chunk. The engine processes row 0
  during construction, so the player emits that pending row just before the
  first pushed chunk (and after each seek).
- The timeline is now exact: `SongLength.Rows` shares the duration walk and
  returns each visited row's start time. Tempo changes, pattern breaks, delays
  and loops therefore line up with playback; play counts and note/sample
  resolution use the same first-pass walk (XM keymaps included).
- Mute and per-channel sample state moved into the player (`ChannelState` now
  carries the 1-based sample slot and the mute flag), so the UI highlights what
  is actually audible without touching module data.
- Runtime selection: the port is the default and only engine. `--engine=port`
  is silent; `--engine=sharpmod` warns that the old engine was removed.
- Verification: 268 managed tests (the new suite covers row timings),
  176 Godot checks, menu/loadout/playground/loadout-to-run smokes, export and a
  packaged `--smoke-launch`. Windowed runs hold 0–2 underruns at 60 fps; the
  high counts headless are the dummy audio driver's bursty mix blocks.

## M7 notes

The fidelity pass found three systematic errors hidden by the M5 gates, all fixed
with reference-measured results:

1. **Classic tempo ticks are integer samples.** OpenMPT computes
   `muldiv(rate, 5, tempo * 2)` per tick, truncating (verified by rendering a
   synthetic 140 BPM MOD with `openmpt123` and measuring 787 samples/tick).
   The port had used an exact fractional tick *and* reset the frame counter each
   tick, which forced a whole extra frame per tick and drifted 100–850 ms over a
   song. `Player` and `SongLength` now use the same integer tick.
2. **Sample pre-amp.** OpenMPT attenuates the mix by the module's
   `m_nSamplePreAmp`: MOD uses `clamp(256 / channels, 32, 128)`, XM defaults to
   48, and S3M derives it from the header's master volume (with its mono and
   old-version cases). The port now carries `TrackerModule.SamplePreAmp` and
   scales the mix by `preamp / 128`; absolute levels moved from 0–10 dB hot to
   within ~±2.5 dB on the whole library.
3. **MOD panning is LRRL**: channels 0/3 at 0x40 and 1/2 at 0xC0, not centre.
   The mixer uses OpenMPT's linear pan law (its `Compatible` mix level, which is
   also what openmpt123 defaults to).

Also fixed:
- With repeat off, playback now stops at the first backward order jump, exactly
  like `SongLength`/OpenMPT's song length; previously it kept playing the order
  list past the loop point.
- **S3M volume-only cells now apply.** S3M stores its volume column in
  `TrackerCell.Volume`, and a volume cell is independent of notes. The player
  only applied it when the same cell had a note, so rows containing just a
  volume - notably volume 0 - were ignored and sustained samples kept playing.
  This was audible as notes that would not stop (and overlapping/echo-like
  layers) in `2nd_pm.s3m`'s intro. Applying the volume on every row raised its
  envelope from 0.972 to 0.986, `aryx` from 0.971 to 0.996 and `CRONOLOG` from
  0.995 to 0.998.
- `SongLength.Seconds`/`Rows` take a sample rate (default 44100) and share the
  integer tick clock, so durations and row times stay exact at the render rate.
- `TrackerLoader` now guarantees `UnsupportedModuleException` for every
  malformed file (wrapping raw index/stream errors). New truncation and
  bit-flip tests cover all three loaders; a no-allocation render test pins the
  hot path; row-event and mute tests cover the M6 integration APIs.

### Scores after M7

| Track | M5 | M7 | Gate |
| --- | --- | --- | --- |
| `CRONOLOG.S3M` | 0.9947 | **0.9979** | 0.997 |
| `2nd_pm.s3m` | 0.9106 | **0.9865** | 0.985 |
| `aryx.s3m` | 0.8886 | **0.9958** | 0.995 |
| `Godown.xm` | 0.8798 | **0.9856** | 0.98 |
| `elw-sick.xm` | 0.9681 | **0.9711** | 0.965 |
| `external.xm` | 0.9454 | **0.9692** | 0.96 |
| `DEADLOCK.XM` | 0.9624 | **0.9625** | 0.955 |
| `stardstm.mod` | 0.9868 | **0.9865** | 0.98 |

Absolute-level gates (±4 dB) now run alongside the envelope gates.

### Remaining M7 stretch items

- **8-tap Kaiser-sinc resampler.** The port still uses cubic; OpenMPT's default
  is a 12-bit-phase, 8-tap Kaiser-windowed sinc (cutoff 0.97). It is the most
  likely cause of `DEADLOCK.XM`'s residual ~-2.4 dB absolute level and the last
  few percent of waveform correlation.
- **XM linear-frequency slide units and auto-vibrato** (static pitch is already
  correct); **volume ramping** and the finer S3M volume-column details.
- The remaining ~1-4 % envelope error is in dense arpeggio passages (mostly
  XM), not timing: every track now has zero drift against the reference.
- `tests/music/rosinante_test.mod` is generated; the tracker corpus still has
  three upstream fixtures, so broader real-world coverage remains a long-term
  hardening task.

## M8.1 notes

- `ItLoader` ports the IT 2.14/2.15 header, orders, packed patterns with the
  channel-mask memory bits, sample headers, sample mode, the IT effect set and
  the IT volume column (instrument mode arrived in M8.2).
- IT sample **compression** is ported from `ITCompression.cpp`. Mode B uses the
  `lowerB`/`upperB` constants (-4/+3 for 8-bit, -8/+7 for 16-bit), not the
  compressor's squish tables; the wrong tables silently corrupted every
  compressed sample.
- **Linear period** math (`64` units per semitone, C-5 = `3776`) is shared by
  XM and IT. The IT gates render at **44100 Hz** because OpenMPT's classic tick
  is an integer sample count; at 22050 the truncation loses more and appears as
  a ~0.1 % drift against the 44100 reference.
- IT out-of-range sample offsets reset to the sample start (clip to the end
  with old effects), not silence. This fixed missing notes in `Run.it`.
- Added sustain loops, per-channel `SBx` loops, `Mxx`/`Nxx` channel volume,
  `Pxy` panning slides, `S8x`/`S3x`/`S4x` and `SAx` handling, and the IT
  volume-column pitch/volume/vibrato/offset commands.
- Results (44100 Hz): `Run.it` **0.98995**, `Organic.it` **0.98312**,
  `Uttitle.it` **0.98339**; levels within 0.5 dB; durations within 0.1 s.
- Game integration: importer/track-library extensions and the manifest now
  include `it`; 328 managed tests, 188 Godot checks, export and packaged
  `--smoke-launch` green.

## M8.2 notes

- `ItLoader` reads the 554-byte IT 2.00+ instrument header: 120-note keymap and
  note map, NNA/DCT/DNA, fadeout, global volume, default panning, pitch/pan
  separation and the volume/panning/pitch envelopes. Instrument mode now
  loads; IT 1.x old-format instruments report `UnsupportedModuleException`.
- The player owns a virtual-voice pool (`4 × channels`, capped at 192). The
  outgoing note is moved there (continue), released (note off), faded without
  releasing the envelope (note fade) or silenced (note cut). Duplicate checks
  compare note/sample/instrument and apply cut/off/fade before the move.
  `S7x` overrides the channel NNA until the next instrument change.
- Keymaps are indexed by OpenMPT note 1..120 for XM and IT (XM slots 13..108).
  The note map transposes the played note; an empty IT keymap slot ignores the
  note.
- IT envelope evaluation uses sustain ranges/loops, centre-relative panning and
  the linear-slide pitch range (±16 semitones at full scale). The IT envelope
  clock advances on every tick including tick 0, removing a two-tick lag.
- Instrument global volume, IT panning priority (sample → instrument →
  channel) and pitch/pan separation are applied in the mixer.
- Synthetic instrument fixtures and openmpt123 references:
  `it-instrument.it` envelope **0.99945** / waveform **0.9968** (NNA),
  `it-duplicate.it` **0.99570** / **0.9555** (DCT/DNA), `it-pan.it`
  **0.99834** / **0.9966**, `it-envelopes.it` and `it-pitch.it` **0.99760**
  (pitch envelope). 369 managed tests green.
- Deferred to M8.3: sample auto-vibrato application (fields are loaded),
  envelope carry, filter pitch-envelope mode, random volume/pan swing, `S6x`,
  resonant filtering and surround.

## M8.3 notes

- **Sample auto-vibrato** for IT (sweep/depth/rate with the 256-entry IT sine,
  ramp, square and random shapes) and linear XM instruments (FT2-style sweep).
  `it-autovibrato.it` gates at envelope **0.99946**, waveform **0.9966**;
  `Godown.xm` rises from 0.9856 to **0.98862**.
- **Envelope carry**: separate volume/pan/pitch envelope positions per voice;
  a carried envelope resumes on retrigger. `it-carry.it` gates at **0.99361**
  envelope / **0.9929** waveform.
- **`S6x` fine pattern delay** adds ticks in both playback and `SongLength`
  (`RowTiming` included). `it-delay.it` is 1.98 s in both engines, envelope
  **0.99917**, waveform **0.9897**.
- **`S9x` surround** centres the voice and inverts the right channel;
  `S90`/`S9E`/`S9F` are also handled. `Organic.it` rises from 0.98312 to
  **0.98712**.
- Scores after the pass: IT `Run` 0.98995, `Uttitle` 0.98339, `Organic`
  0.98712; XM `DEADLOCK` 0.96244, `elw-sick` 0.97122, `external` 0.96917,
  `Godown` 0.98862. 394 managed tests green.
- Remaining for M8.4: resonant filter (`Zxx`, cutoff/resonance), filter
  pitch-envelope mode, random volume/pan swing, exact XM linear-slide units and
  a broader real-world IT corpus.

## M8.4 notes

- Per-voice 2-pole resonant lowpass ported from `Snd_flt.cpp`: cutoff 0..127
  maps through `110 · 2^(0.25 + x/24)` (or `/20` with the IT extended filter
  range), resonance sets the damping, and the filter is bypassed at fully open
  cutoff with zero resonance.
- `ifc`/`ifr` are loaded with their enable bits and applied on
  note/instrument change; IT's extended-filter-range header flag is honoured.
- Default `Zxx` IT macros: `Z00–Z7F` cutoff, `Z80–Z8F` resonance in steps of
  8.
- Pitch envelopes with the filter flag drive the cutoff
  (`(value − 32) · 8`) and recompute coefficients each tick.
- Gates: `it-filter.it` envelope **0.99844** / waveform **0.9981**,
  `it-filter-zxx.it` **0.96552** / **0.9708**, `it-filter-env.it`
  **0.99999** / **0.9996**. 416 managed tests green.
- M8.6 then added deterministic swing and XM extra-fine porta; custom MIDI
  macros and a real-world corpus remain known limitations.

## M8.5 notes

- `S7x` now matches OpenMPT: `S70`/`S71`/`S72` cut/note-off/note-fade the
  channel's virtual voices, `S73`–`S76` set the NNA, and `S77`–`S7C`
  enable/disable the volume/pan/pitch envelopes.
- XM auto-vibrato applies the period-domain delta (`period += n/64`), so it
  works for Amiga-period XM modules as well as linear ones.
- `it-s7x.it` (NNA change plus a past-note note-off) gates at envelope
  **0.99960**, waveform **0.9972**. 442 managed tests green.
- M8.6 then added deterministic swing and XM extra-fine porta; custom MIDI
  macros and a real-world corpus remain known limitations.

## M8.6 notes

- IT volume/pan swing uses OpenMPT's amplitude formula (`nInsVol`, ±64 volume,
  ±64 pan units). OpenMPT seeds its PRNG externally, so reference renders are
  not reproducible; the port uses a fixed-seed xorshift32, making playback
  random-sounding but deterministic across restarts and seeks. `it-swing.it`
  checks determinism and that swing changes the output.
- XM `X1x`/`X2x` extra-fine portamento is mapped and applied with the FT2
  one-period-unit step and separate up/down memory.
- 442 managed tests green.
- Known limitations: custom/embedded MIDI macro configurations still use the
  default IT `Zxx` mapping, the external real-world module is sample mode, and
  swing cannot be gated against openmpt123 by design.

## M8.7 notes

- Validated the user-supplied `Foregone.it` (1.44 MB, IT 2.14, 16 channels,
  44 orders, 32 patterns, 31 samples, OpenMPT 1.32.12). It is **sample mode**
  (`insnum = 0`, no instrument-mode flag), so it is a real-world sample-mode
  corpus rather than an NNA test. It is now in `assets/music` and `tracks.txt`
  (rights to confirm).
- Metadata exact; duration **251.271 s** vs reference **251.369 s** (render
  tail); envelope **0.99045**, level **−0.04 dB**, full waveform **0.84–0.89**
  at zero lag.
- Fixed IT ping-pong loops with a non-zero loop start: the intro was being
  wrapped into the loop when playing forwards. IT now only wraps below the
  loop start when moving backwards and keeps the 2·length−1 endpoint rule.
  `it-pingpong.it` gates at envelope **1.00000**, waveform **0.9643**.
- Library scores after the fix: IT `Run` **0.99009**, `Uttitle` **0.98728**,
  `Organic` **0.98868**; XM `elw-sick` **0.97301**, `Godown` **0.98923**,
  `DEADLOCK` **0.96330**. 442 managed tests green.
- `Foregone.it` is imported and listed by `--track-info`; the manifest is 10
  tracks, the Godot smoke suite is **176 checks**, and the loadout validation
  sees 10 tracks. The remaining packaged tracks are confirmed free for use.

## Repository layout

| Path | Purpose | Ships |
| --- | --- | --- |
| `tracker/Rosinante.Tracker/` | The port: `ITrackerEngine`, cell model, loaders, player, mixer | as a DLL |
| `tracker/Rosinante.Tracker.Testing/` | Synthetic MOD/IT writers, fixture catalog, WAV/envelope helpers, reference schema | no |
| `tracker/Rosinante.Tracker.Tests/` | xUnit suite (`dotnet test`) | no |
| `tracker/tools/ReferenceGen/` | Dev-only driver that regenerates fixtures and the reference pack | no |
| `tracker/Rosinante.Tracker.Tests/Fixtures/Modules/` | 18 committed synthetic MODs + manifests and 14 IT fixtures | no |
| `tracker/reference/` | Committed ground truth for the shipped library | no |
| `tracker/corpus/` | Upstream OpenMPT fixtures (`test.mod`, `test.s3m`, `test.xm`) | no |
| `tracker/artifacts/` | Release build output consumed by the game (git-ignored) | DLL |

## Building and consuming

The tracker is a standalone solution; the game never builds its projects.

```powershell
dotnet build tracker/Rosinante.Tracker.sln -c Release    # writes tracker/artifacts/
dotnet test  tracker/Rosinante.Tracker.Tests/Rosinante.Tracker.Tests.csproj -c Debug
dotnet build Rosinante.sln -c Debug                      # consumes the DLL
```

`Rosinante.csproj` references `tracker/artifacts/Rosinante.Tracker.dll` with
`Private=true`, so the assembly is copied to the game output and into the
export. The artifact is git-ignored: a fresh clone builds the tracker solution
once, and the game build fails with that instruction if the DLL is missing.
CI builds the tracker in Release before the game.

To listen to a module or A/B it against openmpt123, see
[`RENDERING.md`](RENDERING.md) and `tracker/tools/WavRender`.

At runtime the port is the only engine (M6). `--engine=port` is a silent no-op;
`--engine=sharpmod` warns that the old engine was removed and keeps the port.

## How verification works without a native oracle

1. **Synthetic fixtures** (`ModFixtureCatalog`) state, in reviewable form, which
   order/row ranges play, at what speed and tempo, including ProTracker's
   "tempo applies after the first tick" rule. Expected milliseconds are derived
   arithmetically from those structural claims.
2. **Committed reference pack** (`tracker/reference/<module>.json`): duration,
   order/pattern/channel counts, a 25 ms RMS/peak envelope for the whole song,
   and three 1-second stereo excerpts. It was produced once by the dev script
   below from `openmpt123`, the same reference used for `TRACKS.md`.
3. **Structural tests** compare loader output against hand-verified dumps of the
   small upstream fixtures.

CI runs only `dotnet test`; it never invokes `openmpt123` and never needs a
native library.

### Acceptance tiers

| Tier | Check | Gate |
| --- | --- | --- |
| T1 | Synthetic effect fixtures (visit order, timing, state) | 100 % |
| T2 | Duration and loop point vs committed reference | ±1 ms, exact order |
| T3 | Full-song envelope correlation | ≥ 0.999 |
| T4 | 1 s excerpt null test | ≤ −40 dB RMS, offset ≤ 1 ms |
| T5 | Bit-exact PCM | stretch goal |

## Regenerating data

The generator is a dev tool; its output is committed. `openmpt123` is only
needed for the reference pack.

```powershell
# Synthetic fixtures + manifests (also writes the fourteen IT fixtures)
dotnet run --project tracker/tools/ReferenceGen -- fixtures `
  --out tracker/Rosinante.Tracker.Tests/Fixtures/Modules

# Reference pack (render settings must stay fixed: 44.1 kHz stereo, 16-bit,
# no dither, 8-tap interpolation, openmpt123 default ramping)
$openmpt = "$env:TEMP/openmpt123/openmpt123/amd64/openmpt123.exe"
dotnet run --project tracker/tools/ReferenceGen -- references `
  --openmpt $openmpt `
  --out tracker/reference `
  --music assets/music --music tests/music `
  --music tracker/Rosinante.Tracker.Tests/Fixtures/Modules

# One module only (replaces the scan for that run)
dotnet run --project tracker/tools/ReferenceGen -- references `
  --openmpt $openmpt --out tracker/reference `
  --file tracker/Rosinante.Tracker.Tests/Fixtures/Modules/it-instrument.it
```

`tracker/reference` is about 15.8 MB. Do not add rendered WAVs next to the
modules; `openmpt123 --render` writes beside its input, so the generator copies
each module into a temp directory first (a test enforces this).

## Porting rules

1. **Translate, don't redesign.** Keep names and control flow close to the C++
   file being ported, and cite it in a header comment: source file, function,
   upstream tag.
2. Match integer widths and rounding (`int32`/`uint32`/`int16`, explicit wrap).
   Where OpenMPT has a scalar fallback for SIMD code, port the scalar path.
3. One effect family per commit, each backed by a fixture.
4. No allocation in the render path; `unsafe` only in the mixer.
5. The game-facing surface stays `ITrackerEngine`; gameplay never sees a
   format-specific type.

## Licence

OpenMPT is BSD-3-Clause. A translation is a derivative work, so:

- `tracker/Rosinante.Tracker/LICENSE-OPENMPT` carries the upstream notice;
- every ported file starts with `Port of <path> (OpenMPT 1.32.12, rev 25840).
  BSD-3-Clause.`;
- the upstream test modules in `tracker/corpus/` keep their BSD terms.

SharpMod was removed from the runtime path in M6; the port is the only engine
that ships.
