# Balance — current pass

Targets for the vertical slice:

| Metric | Target |
| --- | --- |
| Run length | 8–12 min for a competent player |
| Level by 2 min | 5–7 |
| Level by end | 14–18 |
| Hardpoints | 2 → 3 at level 5, 4 at level 12 |
| Death cause | pressure accumulation, not one-shot spikes |

## Numbers

### Weapons

| | MG | Laser | Torpedo |
| --- | --- | --- | --- |
| Damage | 4 × 2 rounds | 45 dps × charge (35–100 %) | 70 + 40 AoE |
| Interval | 0.05 s, bank 2 | 0.20 s re-ignite | 1.4 s, bank 1 |
| Range | 900 | 850 | 1100 (lock) |
| Recoil | 22 / round, cap 90 | 320 / s | 90 |
| Notes | fastest, scales with note density | uptime + charge dependent | burst/AoE |

Laser charge: +0.25 / s idle, −0.45 / s beaming, starts 25 %, width 40–100 %.

### Enemies

| | HP | Speed | Contact | XP |
| --- | --- | --- | --- | --- |
| Drone | 18 | 130 | 8 | 1 |
| Spitter | 30 | 70 | 6 | 2 |
| Rammer | 55 | 190 | 18 | 3 |
| Elite | 220 | 90 | 10 | 12 |

### Spawning

`rate = (1.2 + 0.15·minutes) × (0.55 + 0.9·intensity)`, clamp 0.5–8 / s, cap 80 enemies.
Asteroid target `(6 + 2·minutes) × (1.25 − 0.6·intensity)`, 5–18 rocks.
Elite every 60 s after 3:00.

### XP

`xpToNext = 8 + 4·level + 0.6·level²` (13, 18, 25, 34, 45, 57, 71, 86, 103, 121…).
Orbs: 1–3 XP per enemy, 1–3 per asteroid size, magnet 150 px, homing after 6 s.

## Measured (headless autopilot, `--autopilot --autopick`)

Autopilot flees threats and detours for orbs when the nearest threat is beyond 380 px.
It does **not** dodge projectiles or kite rocks deliberately, so treat these as a floor.

| Change | 2 min | 4 min | Notes |
| --- | --- | --- | --- |
| Before orb reachability fix | level 2, 18/154 orbs collected, 163 kills, 59 enemies, HP 68 | — | XP stalled: kills happen at 300–900 px, orbs never reached |
| Magnet 90→150, +6 s homing | level 6, 165/187 collected, 187 kills, 28 enemies, HP 88 | level 10, 337/381 collected, 381 kills, 55 enemies, HP 35 | slot 3 at 1:24, slot 4 not reached by 4:00 |

Interpretation: progression is now gated by survival and card choices, not by orb logistics.

## Changes made in this pass

- Magnet radius 90 → 150.
- XP orbs home in after **6 s** regardless of magnet radius (`PickupSystem.HomingDelaySeconds`).
- Hardpoint unlock cards skip credit/text samples (`InstrumentNaming`).
- Auto-suggest searches for the best-coverage pair when the name/play-count pair covers < 60 % of the track.
- S2M `0xFE` skip orders fixed (2nd_pm went from a 15 s loop to 6:30).

## Levers, in order of safety

1. `SpawnDirector` base rate / intensity factor (global pressure).
2. `RunProgress` XP curve (pacing of cards).
3. `PickupSystem.HomingDelaySeconds` and magnet (orb economy).
4. Weapon damage/interval per `.Def` (note-density sensitivity).
5. Enemy HP/speed (tier difficulty).

## Open items for a human playtest

- Does the orbit of 2–3 lasers outclass MG/torpedo? Charge downtime is meant to offset this.
- Is the level-12 hardpoint reachable in an 8–12 minute run with average play?
- Are Rammer telegraphs readable in a crowded screen?
- Are 55–70 enemies at 4 minutes readable on 1280×720?
- Do any of the ten tracks produce unwinnable openings (late first play, low coverage)? The loadout warns, but a player may ignore it.
- Boss/run timer are not in the slice; death is currently the only ending.

## Track timing (see `TRACKS.md`)

Playback was audited against libopenmpt/OpenMPT 0.8.10. Nine of ten tracks match
the reference within ~1.5% in length, and both looping modules (`Godown.xm`,
`ELYSIUM.MOD`) wrap at the same order the reference reports. `2nd_pm.s3m`
plays 6:08 against the reference 6:44; the imported length and the offline render
agree with each other, so the loadout timeline is internally consistent, but that
track carries ~9% less music than the reference player gives. Treat cross-track
pacing comparisons involving `2nd_pm` as approximate until the row-level diff in
`TRACKS.md` is closed.