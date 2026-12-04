# Track playback verification (OpenMPT / libopenmpt)

Reference player: **openmpt123 0.8.10** (libopenmpt 0.8.10, OpenMPT 1.32.12.00),
Windows amd64 build from <https://lib.openmpt.org/libopenmpt/download/>:

```powershell
$exe = "$env:TEMP\openmpt123\openmpt123\amd64\openmpt123.exe"
& $exe --info --banner 0 --no-progress --no-meters assets\music\2nd_pm.s3m
```

Our side: the managed OpenMPT port (`tracker/`), measured two ways:
`--track-info` prints the imported `LengthSeconds` (the value the loadout
timeline normalises against), and `--render-one=FILE --render-limit=SECONDS`
renders through `LibOpenMPTEngine.Read` with repeat disabled, reporting `ENDAT` or
`LOOPAT` (the order where playback wraps).

```powershell
$godot = "C:\Program Files\Godot_v4.7.2-stable_mono_win64\Godot_v4.7.2-stable_mono_win64_console.exe"
& $godot --headless --path . -- --track-info
& $godot --headless --path . -- --render-one=elw-sick.xm --render-limit=300
```

## Results

| Track | Engine length | Playback | OpenMPT | Δ length | Verdict |
| --- | --- | --- | --- | --- | --- |
| 2nd_pm.s3m | 404.8 s | ends 404.8 s | 404.8 s | 0.0 % | match |
| aryx.s3m | 141.5 s | ends 142 s | 141.5 s | 0.0 % | match |
| CRONOLOG.S3M | 241.7 s | ends 242 s | 241.7 s | 0.0 % | match |
| DEADLOCK.XM | 259.3 s | ends 260 s | 259.2 s | +0.0 % | match |
| elw-sick.xm | 280.0 s | ends 281 s | 280.0 s | 0.0 % | match |
| ELYSIUM.MOD | 222.7 s | loops at 223 s (order 28→9) | 222.7 s | 0.0 % | match |
| external.xm | 140.3 s | ends 141 s | 140.3 s | 0.0 % | match |
| space_debris.mod | 305.9 s | ends 306 s | 305.9 s | 0.0 % | match |
| stardstm.mod | 240.0 s | ends 240 s | 240.0 s | 0.0 % | match |
| Foregone.it | 251.27 s | ends 251.27 s | 251.37 s | 0.0 % | match |

The openmpt123 duration is the length of its render, which keeps going for a
couple of seconds after the last audible note on some tracks (e.g. `CRONOLOG`
ends with ~3 s of silence); the order/row traversal matches exactly.

The one remaining loop point is the module's own design: OpenMPT's reported
duration is the first pass, and our engine wraps at the same order/pattern the
reference does.

## Unreal UMX packages

Unreal Engine 1 stores soundtrack modules inside `.umx` packages. `TrackerLoader`
unwraps them before the normal MOD/S3M/XM/IT loaders run: it walks the package
header, name and export tables (FCompactIndex encoded, with both pre-v64 and
v64+ name tables) and extracts the embedded module. The same loader handles
files that mislabel an IT payload as S3M, and falls back to a signature scan if
the package tables are damaged. Validated against a local Unreal Tournament
(1999) corpus of 29 packages — IT, S3M and XM payloads — through
`--track-info` and the full Godot smoke suite.

## Engine fixes found by this comparison

1. **S3M `0xFE` order entries mean "skip this slot"**, not end-of-song.
   `2nd_pm.s3m` previously stopped after 3 orders (15 s); it now walks all 99
   playable slots.
2. **Pattern break rows were ignored.** `Dxx` (MOD), `Cxx` (S3M/IT) and XM
   `Dxx` all jumped to the next pattern at row 0. Playback and the length
   simulator now carry the break row into the next order, with MOD BCD
   conversion (`D32` = row 32, not row 50).
3. **The length simulator ignored the header speed/tempo.** It hardcoded
   6 ticks / 125 BPM while playback seeds from the file (some modules start at
   3 ticks / 134 BPM). That alone made one XM track report 395 s and `elw-sick`
   344 s; they now report 181 s and 280 s.
4. **The length simulator started at row 0**, playing one extra partial pattern
   before order 0 — a systematic +3 % on every module. It now starts at row 63
   like playback does.
5. **Pattern loops and pattern delays were not implemented.** `E6x` (MOD/XM)
   and `SBx` (S3M/IT) loops are now followed per channel, and `EEx` / `SEx`
   repeat the row without retriggering effects. This also keeps the loop
   counters correct across orders.
6. **S3M `Sxx` effects were entirely unimplemented.** Added: pattern loop
   (`SB0`/`SBx`), pattern delay (`SEx`), note cut (`SCx`), set panning (`S8x`),
   vibrato/tremolo waveform (`S3x`/`S4x`). S3M `Txx` tempo is now applied in
   playback as well (it was handled in the simulator only).
7. **Tick time is accumulated in microseconds.** The old `5000 / (tempo * 2)`
   integer division truncated every tick and drifted several seconds over a
   long song.

## Historical: `2nd_pm.s3m`

The M4 port matches the OpenMPT reference duration within 0.5 s; the original
investigation is kept below for context.

Our engine then played 6:08; OpenMPT plays 6:44 (−9 %). This was not a crash or a
premature loop: both the imported length and the offline render agreed, the
module has no pattern loops or pattern delays (`--effect-stats` shows only
`D/G/O/H/E/F/K`, 30×`A03`, 23×`A06`), and both players traverse the same order
slots (15 of the 100 slots are `0xFE` skips). The difference is in how the
remaining speed sections are timed, so it needs a row-by-row diff against
OpenMPT's own order timing rather than another heuristic fix.

`--effect-stats` dumps a per-module effect histogram (effect name + parameter,
or high nibble) and is the starting point for that diff:

```powershell
& $godot --headless --path . -- --effect-stats
```

## Reference pack for the managed port

`tracker/reference/` carries the same comparison as committed data: duration,
metadata, a 25 ms loudness envelope for the whole song, and three 1-second PCM
excerpts per module, produced from this same openmpt123 build by`tracker/tools/ReferenceGen`. The managed C# engine is verified against that pack;
`tracker/TRACKER_PORT.md` documents the generator, the acceptance tiers and the port's
milestones. CI needs no native player.