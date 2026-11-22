# Rosinante — Game Plan

2D top-down space survivors-like where **tracker music is the trigger system**: every weapon fires when the instrument assigned to it plays.

Status: draft v11 · M0–M6 **done** · M7: tracker playback audited against libopenmpt 0.8.10 (library envelope cosine 0.96–0.99, exact durations), Windows export re-verified; balance report in `BALANCE.md`; external playtest pending; managed OpenMPT port M7 complete, M8.1 (IT sample mode), M8.2 (IT instrument mode, NNA), M8.3 (auto-vibrato, carry, `S6x`, `S9x`) and M8.4 (resonant filters, `Zxx`, filter envelopes), M8.5 (`S7x` control effects, Amiga XM auto-vibrato), M8.6 (deterministic swing, XM extra-fine porta) and M8.7 (real-world IT validation, ping-pong loop fix) **done**; custom MIDI macros and a real instrument-mode IT remain known limitations (`tracker/TRACKER_PORT.md`, `tracker/IT_PLAN.md`)

---

## 1. Vision

You fly the **Rosinante**, a near-future gunship, through an asteroid field swarming with drones. You do not press fire. You build a *loadout* — pick a module, pick weapons, then wire tracker *instruments* to weapon slots — and the music becomes your trigger finger. A hi-hat becomes a machine-gun burst, a sustained lead becomes a cutting laser, a kick drum launches torpedoes.

**Design pillars**

1. **The music is the gun.** The loadout screen is the real weapon-select, and the track is the real difficulty dial.
2. **Readable chaos.** Hundreds of things on screen, but every shot traces back to a sound you can point at.
3. **Arcade first.** Predictable, hand-tuned kinematics — no solver parameters, no gravity, no ragdolls. Impulses big enough to feel, capped enough to stay controllable.
4. **Short runs, loud build-up.** 8-12 minute runs, level-up choices, ship visibly grows from 2 to 5 hardpoints.

**Vertical slice target:** pick track → assign 2 weapons to 2 instruments → survive 5 minutes → die or extract, with EN/RU UI.

---

## 2. Tech baseline

| Item | Choice | Notes |
| --- | --- | --- |
| Engine | **Godot 4.7.2 .NET (mono)** — verified installed | `Godot.NET.Sdk 4.7.2`, `net8.0` |
| Language | **C#** only | The tracker port is C#; mixing GDScript would double the interop noise |
| Runtime | .NET SDK 8+ | Machine has SDK 9.0.318 / 10.0.402 — fine, `net8.0` targeting works |
| Music | **Managed OpenMPT port** (`tracker/`) | `MOD/S3M/XM/IT` plus Unreal `.umx` containers, pure C#, BSD-3-Clause translation |
| Physics | **Custom arcade physics** (§7) | Circles + one oriented ship capsule, fixed 60 Hz, deterministic |
| Tooling | **Godot MCP** (`godot` server) | Version check, scene create/edit, headless project runs, debug output |
| VCS | git + GitHub Actions (Windows) | repo is not initialized yet |

**Prerequisites:** Godot 4.7.2 mono is already available through MCP (verified `4.7.2.stable.mono`), so M0 only needs export templates for M7 plus `git init`.

**Tracker integration:**

1. `tracker/` is a standalone solution; build it in Release once.
2. `Rosinante.csproj` references `tracker/artifacts/Rosinante.Tracker.dll` with `Private=true`.
3. Enable the **Rosinante Tracker** editor plugin (`addons/tracker/`), which registers the module importer.
4. Create `Rosinante.sln` (Godot's .NET export requires it).

**Why this matters for design:** the port exposes exactly the hooks the game needs —
`RowChanged(row, notes)` with per-note `channel / instrument / instrument_name / note / note_number / frequency / duration / looping / volume`,
`PatternChanged(order, pattern)`, `GetInstruments()`, `GetPlayingInstruments()`, `GetInstrumentPlayCounts()`, `SeekToOrderRow()`, `PlaybackSeconds`.
It is **desktop-only** (no Web export) and **mono-build-only**, like the rest of the C# stack.

---

## 3. Core loop & flow

```
Boot → MainMenu ─┬─ Play → LoadoutScreen → Run ⇄ Loadout overlay → Results → MainMenu
                 ├─ Settings (language, audio, sync offset, bindings)
                 └─ Quit
```

**LoadoutScreen (the heart of the game)**
1. Search and pick a module from the library (`TrackerSong` resources in `assets/music/`).
2. Preview it: transport (play/pause, stop, restart, loop, seek), then one full-track ribbon per instrument with a live playhead; click a ribbon to seek.
3. For each unlocked slot (2–5): pick a weapon, then bind an **instrument** by dragging its row onto the card, clicking the instrument line to open a picker, or via the 1–5 badge / number key. Weapon description and stats show under the slot strip.
4. Validation: a slot with no instrument never fires → warn, allow anyway.
5. "Auto-suggest" fills empty slots from instrument-name heuristics (`hat`→MG, `bass`/`kick`→torpedo, `lead`/`pad`→laser) so a new player can hit Play in one click.
6. Launch.
7. Reopen the loadout during a run (`L` or the pause menu) as an overlay; the track is locked, only owned slots/bindings change, and `APPLY` preserves the run state.

The UI pass is implemented: searchable transport, 1024-bucket coarse/fine ribbons, drag-and-drop slot badges, weapon detail, and the in-run overlay are recorded in [`LOADOUT_PLAN.md`](LOADOUT_PLAN.md).

**Run**
- Move, dodge, collect XP, level up (pause + pick 1 of 3), survive.
- Timer-based escalation, but the *curve* is driven by musical intensity (§9).
- Death → Results (time, kills, notes fired, favourite weapon, XP) → Retry / Change loadout / Menu.

**Session shape:** 8–12 min. Boss at 8:00 (post-slice, see M7).

---

## 4. The music-to-weapon system (core tech)

### 4.1 Signal source

`TrackerPlayer.RowChanged` fires on the main thread as the engine *generates* the row. That means it arrives **early** relative to what the player hears (the player buffers ahead, default `BufferLength = 0.15 s`, `ChunkFrames = 512` ≈ 11.6 ms at 44.1 kHz).

```
TrackerPlayer.RowChanged(row, notes)
  → INoteSource emits NoteEvent[]            // normalize row dictionaries
  → NoteFilter                                // unassigned instruments, muted channels
  → NoteDeduper                               // same instrument twice in one row = 1 trigger
  → FiringScheduler.Enqueue(NoteEvent)        // due = now + latencyOffset
  → per physics tick: pop due events → WeaponSlotRuntime.TryTrigger(event)
```

Everything downstream of `INoteSource` is audio-agnostic, which is what makes the system testable (§16).

**Draining in the fixed tick** keeps the sim deterministic; quantization error is ≤16.7 ms against a ~150 ms audio pipeline, so it is not perceptible.

### 4.2 Latency compensation — do this in M1, not later

Measured/estimated pipeline delay:

```
d = BufferLength + ChunkFrames/MixRate + AudioServer output latency + userCalibrationOffset
  ≈ 0.150 + 0.012 + 0.010..0.030 + offset
```

Implementation rules:
- Schedule by **absolute due time** (`Time.GetTicksUsec()` + `d_us`), not chained timers — avoids drift.
- Never `await`/`Timer` per note; one sorted queue drained in `_PhysicsProcess`.
- Expose a **Calibration screen** (rhythm-game style): metronome pulse every 500 ms + visual flash, user nudges offset until they line up. Persist per-machine in settings (not in save).
- Recommend `BufferLength = 0.06–0.08` for shipping builds (engine renders ~366× realtime, so headroom is ample) — this alone removes ~90 ms of perceived lag and makes the calibration slider fine-tuning rather than rescue.
- On track re-trigger or seek, flush the scheduler queue.

Acceptance: with offset 0, a 120 BPM click track and a muzzle flash read as simultaneous to a human tester; offset slider visibly shifts it ±200 ms.

### 4.3 Instrument → slot mapping

- One instrument per slot, 1:1 at v1 (documented limitation; multi-instrument feeds later).
- Map by **instrument index** (stable per module), store the name for UI/debug.
- Multiple channels may use the same instrument, and chords hit the same instrument on one row → **one trigger per slot per row** (dedupe). Cooldowns still apply.
- Track change invalidates bindings → re-validate, keep any binding whose instrument name still exists, otherwise auto-suggest.

### 4.4 Trigger policy & cooldown model

Three knobs per weapon, independent of the track's density:

| Knob | Meaning |
| --- | --- |
| `MinInterval` | hard floor, seconds between shots (this is what stops a 32nd-note hi-hat from melting the GPU) |
| `Bank` | how many triggers can be stored while cooling down (0 = drop, 1 = one queued, 2 = short burst memory) |
| `Overflow` | `Drop` (default), `Bank`, `MergeIntoCharge` |

Per tick: `if (charge > 0 && cooldownTimer <= 0) { Fire(consume 1); cooldownTimer = MinInterval; }`

Behaviour per archetype:
- **Machine gun** — `MinInterval 0.05`, `Bank 2`. Dense notes → continuous stream, sparse notes → still instant.
- **Laser** — `Sustain`. Beam is on while the instrument is *audible*, not merely retriggered: gate on `GetPlayingInstruments()` (or note `duration`/`looping`) with 80 ms release hysteresis, `MinInterval 0.20` between re-ignitions. Damage is a per-second tick, so note density changes *uptime*, not tick rate.
  - **Charge:** each laser owns a 0–1 charge. It recovers at 0.25/s while idle and drains at 0.45/s while beaming. Damage scales 35 % → 100 % with charge, beam width scales 40 % → 100 % (hit reach follows the rendered width), and the beam hue walks 0.6 → 0 (blue → red). Two or more lasers charge and deal damage independently, and the HUD shows a per-laser charge bar.
- **Torpedo** — `MinInterval 1.4`, `Bank 1`, `MaxInFlight 3`. Fast passages don't get free missiles.

Optional musical expressiveness (toggleable):
- `damage *= 0.75 + 0.25 * (volume / 64)` — accents hit harder.
- Note pitch tints laser colour / torpedo trail. Cosmetic only.
- `MusicInfluencedDamage` default **on, mild**.

### 4.5 Aiming

- Default **auto-aim**, per weapon:
  - MG: nearest enemy inside a 120° forward cone, predicts target position (`t = dist / bulletSpeed`).
  - Torpedo: locks highest-value target (elite > nearest), keeps lock after launch.
  - Laser: nearest along the ship's facing cone, pierces everything on the line.
- `AimMode` per weapon: `Auto`, `AutoForward` (always ship-forward), `Manual` (mouse/right-stick, hold RMB).
- Target scoring lives in one place (`AimSolver`) so weapon behaviours contain no selection logic.
- HUD: thin reticle line to the current auto-target — makes the "why didn't it shoot" case obvious (no target = no shot).

---

## 5. Weapons (v1)

All numbers are starting points for the M7 balance pass, stored in `.tres` resources, not code.

| | Machine gun | Laser | Torpedo launcher |
| --- | --- | --- | --- |
| Id | `machine_gun` | `laser` | `torpedo_launcher` |
| Delivery | Projectile (fast) | Instant raycast beam | Homing projectile + AoE |
| Damage | 4 × 2 rounds | 45 / s × charge (35–100 %) | 70 direct + 40 in 70 px |
| Interval | 0.05 s, bank 2 | 0.20 s re-ignition | 1.4 s, bank 1, max 3 in flight |
| Speed | 1600 px/s | — | 260 px/s, turn 200°/s |
| Range | 900 px | 850 px | lock range 1100 px |
| Pierce | 0 | all on line | 0 (+AoE) |
| Recoil | 22 px/s per round, cap 90 | 8 px/s² while beaming | 90 px/s kick + 1.5° |
| Feel | alternating muzzles, 2.5° spread, 60 ms flash, tracer | 6 px core + 14 px glow, shake 0.5, sparks, heat haze | launch puff, smoke trail, proximity fuse, 0.08 s hit-stop |
| Upgrade tiers (1→5) | +dmg, +1 round at T3/T5, interval floor 0.035 | +dps, +width, +range, burn dot at T4 | +dmg, +AoE, +1 in flight at T4, interval 1.1 |
| Manual aim | yes | yes | yes (lock-on cursor) |

**Future slots (design now, build later):** flak/PD turret, railgun, mine layer, drone bay, shield/harpoon. Keep `WeaponDef` + `WeaponBehaviour` abstract so adding one is a `.tres` + one class.

---

## 6. Player ship — Rosinante

- **Body:** a plain `Node2D` driven by `ArcadeBody` (§7) — *not* `CharacterBody2D`/`RigidBody2D`. Shape is an **oriented capsule**: radius 9, half-segment 9 → 36 × 18 px hitbox under a 48 × 24 px sprite (1:2 silhouette, deliberately forgiving hitbox), mass 1.0. The capsule rotates with the hull.
- **Movement:** Asteroids-style tank controls — **W/S thrust along the hull** (reverse at 55% acceleration, capped at 140 px/s), **A/D rotate the hull** at ~195°/s. Lateral grip 4/s makes velocity follow the nose (no strafing), drag 1.8/s leaves a short coast. Weapons aim independently, so the turret keeps firing while the hull turns.
- **Hull heading:** player-driven by A/D. **Weapons aim independently as turrets**, so auto-aim never spins the ship. The capsule and hardpoints follow the hull; recoil is applied along the shot line, so off-axis turret fire visibly nudges you sideways.
- **Movement:** WASD/arrows/left stick, 8-directional with acceleration 2200 px/s², max 300 px/s, drag 6/s. Visual bank is a non-uniform `Scale.X` shift (±6%) plus thrust-trail stretch on the sprite child only — it never touches the collider (2D has no roll to show).
- **Hull:** 100 HP, 1.0 s i-frames after hit with blink, 0.15 s hit-stop, red vignette.
- **Hardpoints:** two front slots at start; aft port unlocks at level 5, aft starboard at level 8, and the central spinal mount at level 12. The five mounts are `(+12, -6.5)`, `(+12, +6.5)`, `(-13, -6.5)`, `(-13, +6.5)` and `(+2, 0)` in local space. Front/rear mounts fire into 160° port/starboard fans (20° overlap at bow and stern); the spinal mount tracks 360°. Each shot starts at its own muzzle, so recoil and projectile trails match the hull.
- **Recoil (§7.5):** pushes the hull opposite the aim direction, never opposite the movement vector. Movement authority stays with the player: recoil is an *additional* velocity term with its own cap, so holding W still produces net forward motion while the MG screams.
- **Pickup magnet:** 90 px base radius, grows with level; XP orbs accelerate toward the ship.
- **Dodge:** none at v1 (movement is the only skill expression, and the loadout is the star). Revisit after playtest.
- **Controls:** move (WASD/arrows/left stick), pause (Esc), manual aim (RMB/right stick), mute music (M), debug overlay (F1).

---

## 7. Arcade physics

### 7.1 Philosophy

No `RigidBody2D`, no gravity, no stacking, no solver tuning. We own the integrator so the game feels the same at all times and can be unit-tested headlessly. **Circles for everything, plus one oriented capsule for the Rosinante.** Asteroid polygons and the ship's 1:2 silhouette are visual; only their circle/capsule proxies collide.

Budget: ~220 enemies, ~180 player projectiles, ~60 asteroids, ~80 pickups → ~550 bodies. Custom grid handles this in well under a millisecond per tick in C#.

**Why not `RigidBody2D`** (fair comparison, not dogma):

- **Our bodies are kinematic, not physical.** Enemies are AI-driven. With `RigidBody2D` we would overwrite `linear_velocity`/`position` every tick — the documented anti-pattern that fights the solver and produces jitter and penetration. Only asteroids are remotely physical, and "drift + bounce" is ~20 lines.
- **We need bespoke responses anyway.** Bullets must not push, asteroids must damage enemies, damage is speed-gated. A solver delivers generic impulse resolution that we'd immediately override.
- **Feel is a number, not an emergent property.** `recoil 22 px/s, cap 90` is exact with an accumulator; with mass + damping + contact bias it is approximate and shifts with contact count and tick order.
- **Determinism and testability.** Fixed tick + our integrator = same result from the same seed and inputs; physics can be unit-tested with no scene tree; bugs replay. Godot's solver makes no cross-run stability promise.
- **Callback shape.** `body_entered` is signal-based and commonly deferred a frame; a bullet arriving at 1600 px/s needs the hit resolved *this* tick.
- **Honest caveat:** ~550 bodies is comfortably inside GodotPhysics2D's limits. This is a **control + testability** decision, not a performance one.

**When we would switch:** tumbling/stacking debris, joints/ropes, destructible structures, or wanting free CCD and editor-authored shapes. The seam is deliberately small — AI and weapons talk to `ArcadeBody`, never to physics nodes — so `CollisionWorld` can be reimplemented over Godot physics without touching gameplay code.

**Rejected middle path:** `Area2D` for detection + manual response. It saves writing the grid (~80 lines) but adds a node per hitbox, signal indirection, deferred callbacks and manual `monitoring` juggling — while we still write all the response logic. Not worth it; we do use plain `Area2D` for the non-physical XP magnet.

### 7.2 Simulation

- Fixed **60 Hz** in `_PhysicsProcess`; `Engine.PhysicsTicksPerSecond = 60`, physics interpolation **on** for smooth rendering at 144 Hz+.
- Determinism: fixed tick + seeded RNG + no frame-rate-dependent randomness in the sim. Spawns and drops are seeded so a run is reproducible from `--seed=`.
- Tick order (must stay in this order):
  1. poll input → thrust/turn, desired acceleration **and hull heading** (A/D)
  2. apply acceleration, drag, recoil decay, boundary force
  3. integrate position
  4. rebuild spatial grid
  5. broadphase pairs → narrowphase circle/capsule tests (swept for projectiles)
  6. resolve: damage, impulses, despawns
  7. cull, spawn, drain note scheduler queue

### 7.3 Bodies

```csharp
public enum BodyShape { Circle, Capsule }

public sealed class ArcadeBody {
    public Vector2 Position, Velocity;
    public BodyShape Shape = BodyShape.Circle;
    public float Radius;                   // circle radius, or capsule radius
    public float HalfSegment;              // > 0 => capsule; axis is ±Heading
    public float Heading;                  // radians; ship heading, ignored by circles
    public float Mass = 1f, Restitution = 0.15f;
    public float Drag;                     // per-second damping
    public CollisionLayer Layer;           // bit flags
    public bool Sleeping;                  // asteroids far off-screen
}
```

| Body | Shape | Mass | Restitution | Notes |
| --- | --- | --- | --- | --- |
| Rosinante | capsule r 9, half-seg 9 | 1.0 | 0.10 | oriented; recoil + knockback receiver |
| Drone / Spitter | circle r 12 / 14 | 0.6 / 0.8 | 0.15 | pushed hard by impacts |
| Rammer | circle r 16 | 1.4 | 0.10 | |
| Elite orbiter | circle r 26 | 3.2 | 0.05 | barely moves |
| Asteroid S/M/L | circle r 14 / 26 / 48 | 0.4 / 1.2 / 3.0 | 0.35 | drifts, spins, splits |
| Player projectile | circle r 3–6 | 0.02 | — | no push, damage only |
| Enemy projectile | circle r 4 | 0.02 | — | no push |
| Pickup | circle r 5 | 0 | — | no collision response |

**Rotating capsules and the broadphase:** the grid stores an AABB per body. For a capsule that AABB is `|halfSeg| * (|cos θ|, |sin θ|)` on each axis plus the radius — computed once per tick when the heading changes, never per pair.

**Collision layers:** `Ship | Enemy | Asteroid | PlayerShot | EnemyShot | Pickup | Hazard`, plus a `mask` per body. Pair resolution is mask-driven, not `if`-chain-driven.

### 7.4 Collision response

Impulse along the contact normal, mass-weighted, with a restitution term:

```
j = (1 + e) * (-v_rel · n) / (1/mA + 1/mB)     // only when approaching
vA -= j/mA * n ;  vB += j/mB * n
```

Separate positions by penetration depth split by inverse mass so nothing sinks into an asteroid.

**Impact damage** is speed-gated, not contact-spam:

```
dmg = ImpactScale * max(0, approachSpeed - SafeSpeed)    // SafeSpeed ≈ 60 px/s
```

| Pair | Damage | Effect |
| --- | --- | --- |
| Ship × asteroid | 10 + 0.05·speed over threshold | knockback, 0.6 s i-frames, sparks, shake 3 |
| Ship × enemy | 8 | enemy knocked back, takes 6, shake 2 |
| Asteroid × enemy | 20 | enemies get shoved; **asteroids are a weapon you can kite into** |
| Asteroid × asteroid | — | bounce, both take 5 if fast (splits feel physical) |
| Torpedo blast | 40 + radial impulse | pushes rocks and drones outward, chains splits |
| MG/laser hit | weapon damage | 1–2 px hit-stun nudge on light enemies only |

**The ship capsule.** With heading θ and half-segment `h`: `A = pos − dir·h`, `B = pos + dir·h`, `dir = (cos θ, sin θ)`. The capsule is `segment(A,B) + radius r`.

| Pair | Test | Notes |
| --- | --- | --- |
| capsule × circle (ship vs rock/enemy) | `distance(point, segment(A,B)) ≤ r_capsule + r_circle` | one segment-distance, no allocation |
| circle × capsule (projectile vs ship) | same test, arguments swapped | per-tick point-in-capsule is enough |
| capsule × capsule | segment–segment distance | not needed in v1, kept for later large ships |

Contact normal is `normalize(closestOnSegment − circleCenter)` (guarded against coincident centres), so knockback and i-frame direction come off the **nose or flank**, not from the ship's centre. That is the whole point of the capsule: ramming a rock with the nose pushes you back along the hull, clipping a rock with your tail spins the contact to the rear.

No sweep is needed for the ship *as a target*: enemy projectiles top out at 220 px/s (3.7 px/tick) against a 36 px hull, so per-tick overlap cannot tunnel. Player bullets still sweep against enemy/asteroid circles.

**Projectiles use swept collision.** At 1600 px/s a bullet moves 26.7 px per tick — straight through a 14 px asteroid. Every projectile does a segment-vs-circle test from previous to current position (cheap, exact for circles), so no tunneling regardless of speed. This also removes the need for substepping.

**Asteroids damage enemies, and enemies push asteroids.** Deliberate: it turns the field into a moving hazard the player can exploit, which is the arcade/Asteroids DNA.

**Soft boundary** (6000×6000 arena): within 400 px of the edge apply inward force `k·(t)²`, at the hard limit reflect velocity with 0.3 restitution and flash the ion barrier. No invisible-wall slap.

### 7.5 Recoil (machine gun and friends)

Recoil is a **separate accumulator**, never a direct write to `Velocity`, so it composes with input instead of stealing it.

```
on fire:  recoilVelocity -= aimDir * weapon.RecoilImpulse / mass
          spriteKick += weapon.TorqueKick ; cameraShake += weapon.ShakeImpulse
each tick: recoilVelocity *= exp(-RecoilDecay * dt)
          clamp |recoilVelocity| <= weapon.RecoilCap
velocity = inputVelocity + recoilVelocity + knockbackVelocity
```

Per weapon:

| Weapon | Impulse | Cap | Decay | Torque | Shake |
| --- | --- | --- | --- | --- | --- |
| Machine gun | 22 px/s per round | 90 px/s | 5 /s | 0.4° alternating | 0.6 px |
| Laser | 320 px/s² while beaming | 40 px/s | 8 /s | 0 | 0.3 px (continuous) |
| Torpedo | 90 px/s | 120 px/s | 3 /s | 1.5° | 1.5 px + 0.1 s recovery |

Rules:
- Recoil applies **only when the shot actually fires** (cooldown/bank respected) — no recoil from dropped triggers.
- Direction is `-aimDirection`. With manual aim it becomes a strafe-kick; with auto-aim it's a readable "this thing is pushing back" cue.
- Recoil never causes self-damage or self-collision.
- Ship total speed soft-clamped to `maxSpeed + 120` so recoil can exceed the movement cap briefly, then decays.
- Visual kick is on a child sprite (`Sprite2D.Offset`) so the collider never lags behind the visuals.

### 7.6 What we deliberately do **not** simulate

- No rotation dynamics except asteroid spin (visual) — no torque solver.
- No stacking, no resting contacts, no friction.
- No projectile-vs-projectile collisions (they'd be noise).
- Enemy-vs-enemy only as a cheap soft separation force to stop clumping, no impulse exchange.
- No polygon collision, no raycast against shapes — everything is a circle or a capsule.

---

## 8. Enemies & asteroids

Lightweight AI: `Approach / Attack / Die`, no behaviour trees.

| Enemy | HP | Speed | Behaviour | Contact dmg | XP |
| --- | --- | --- | --- | --- | --- |
| Drone (chaser) | 18 | 130 | seek ship, no ranged | 8 | 1 |
| Spitter | 30 | 70 | keeps 260 px, fires 1 slow plasma every 2 s | 6 | 2 |
| Rammer | 55 | 190 | telegraph 0.6 s, then dash | 18 | 3 |
| Elite orbiter | 220 | 90 | orbits, 3-shot spread | 10 | 12 |

**Asteroids** (Asteroids-style, always present):
- Large (r 48, HP 90) → splits into 2 medium; Medium (r 26, HP 45) → 2 small; Small (r 14, HP 18).
- Constant drift + slow rotation, bounce off the soft boundary, damage 12 on contact (and take damage from ramming).
- Torpedoes and lasers damage them; MG chips them. Destruction drops 1–2 XP and a short-lived dust cloud.
- **Asteroid field spawner** maintains a density band around the ship (never inside a 260 px safety radius), so the screen always reads as "space rocks" like the arcade original.

---

## 9. Spawning & difficulty (music-driven)

- **`MusicIntensity`** = smoothed `notes-per-row` over the last 8 rows, normalized 0..1, attack/release filtered. Also yields a **measured row duration** (from `RowChanged` timestamps) for HUD pulse and spawn pacing.
  - The engine exposes order/row and exact row timings, but the game still measures row arrivals: our generated test module came out at ~0.18 s per row against the classic 0.12 s assumption. So: **measure, never assume** 125 BPM / speed 6, and never convert row time to a BPM number (the formula needs the unknown speed).
- Spawn budget per second = `(1.2 + 0.15·minutes) * (0.55 + 0.9·intensity)`, clamped 0.5–8: quiet breakdowns breathe, drum fills escalate. Track choice is *meaningful* without a second difficulty slider.
- Intensity is `notes-per-row / 2.5`, smoothed — a sparse 4-channel module lands near 0.35, a dense track near 1.0.
- Caps: ~220 enemies / ~180 player projectiles / ~60 asteroids, all pooled.
- Spawn ring at 1.1× viewport diagonal; despawn beyond 1.6×.
- Asteroids spawn from 4:00 onward as a persistent hazard, denser in "quiet" sections — they are the pressure when the music is calm.

---

## 10. Progression

- **XP → level**, curve `xpToNext = 8 + 4*level + 0.6*level²`.
- **Level-up:** XP thresholds queue level-ups behind a HUD button instead of interrupting play; pressing **E/Space** or clicking it pauses the music and the sim, then shows 3 cards drawn from a weighted pool (weapon upgrades per owned weapon, ship upgrades), with slot 3/4/5 unlock cards at levels 5, 8 and 12. Multiple queued levels are resolved back-to-back, and the music resumes after the last pick.
- **Reroll:** 1 free reroll per run.
- **No meta-progression in the slice.** Keep `SaveStore` schema ready for it.
- **Death:** 3 s slow-mo explosion, HUD freeze, Results screen with "Music did X% of your damage" — reinforces the pillar.

---

## 11. Camera, world & feel

- Camera follows the ship: 0.12 s velocity lookahead capped at 70 px, 8/s exponential easing, instant snap beyond 1200 px (respawn/restart), zoom 1.0, shake clamped to 6 px. The starfield parallaxes per star and wraps around the camera focus, so motion reads everywhere in the arena.
- **World:** 6000×6000 soft-bounded arena with a visible ion barrier; see §7.4. Alternative under discussion: toroidal wrap (§19).
- **Starfield:** 3 parallax layers + 1 nebula sprite, drifting slowly; stars streak slightly when the ship is fast.
- **Readability budget:** max 3 projectile colours at once (player = cyan, enemy = magenta, hazard = amber), 2 px outline on all damage-dealing objects, damage numbers off by default.

---

## 12. UI / UX

- **HUD:** hull bar, XP bar + level, run timer, kills, and a hardpoint rack that shows each weapon with its Mk tier, flashes its row when it fires (matching the loadout), draws a charge bar for lasers and a cooldown ring for torpedo launchers. Bound instrument names stay in the loadout screen.
- **LoadoutScreen:** 3-pane — track picker + preview | instrument list sorted by whole-track play count, colour-coded by bound slot (`[1]` cyan, `[2]` amber, `[1+2]` shared), showing **first-play time**, click-to-listen (rows flash their background while the track loops; the addon exposes no pattern scanner at runtime, so the timeline is scanned at import) | five slot cards, two unlocked, the rest advertising their level gate. A density ribbon under the list highlights the bound slots' coverage. Slot cards pulse in their own accent when their bound instrument fires. Auto-suggest prefers instruments that start within the first 8 s, resolves by name (`hat`→MG, `bass`→torpedo), and falls back to play counts. Validation blocks launch only when a slot has no instrument; slow, late-starting or shared instruments warn, and sub-70 % coverage warns.
- **Accessibility:** UI scale 0.8–1.5, reduce flashes toggle, colour-blind-safe palette, pause on focus loss.
- **Input:** keyboard+mouse and gamepad; all UI navigation gamepad-friendly (`focus_neighbor` wired, no mouse-only steps).

---

## 13. Localization

- **Localization:** runtime table in `localization/strings.json` (`en` / `ru` objects), loaded by `Loc` with `Loc.T(key, args)`. This replaces the CSV + `TranslationServer` plan: a plain JSON file exports without depending on Godot's CSV importer, switches instantly, and is directly testable — the suite asserts key parity and non-empty values.
- `settings.language = System | en | ru`, default `System` (`OS.GetLocaleLanguage()`).
- **Font:** the default Godot font covers Cyrillic; any stylized font added later must ship a Cyrillic subset — add a build-time check.
- **Rules:** no string concatenation for sentences (format placeholders), no text baked into textures, plural keys per language, weapon names translated but module instrument names stay verbatim (they're data).
- **Test:** headless test asserting EN and RU key sets are identical and no value is empty.

---

## 14. Art & audio plan (placeholders first)

- **Art:** v1 is vector/neon placeholder — ship as a 3-layer silhouette, enemies as geometric shapes with one accent colour, asteroids as jittered polygons (procedural: 3 sizes × 6 outline seeds). Deliberate: the mechanic is the sell and it keeps M2–M6 unblocked by an artist. Real art is post-slice.
- **SFX:** layered *on top* of the tracker music, ducked 4 dB when music plays. 1 shot + 1 impact per weapon, 2 per enemy, 4 UI. Keep SFX short, high-passed, quieter as note density rises.
- **Music (ship 3 modules, licensing checked):** one calm (tutorial), one mid, one dense (hard mode). Modules embed whole into `.res` — keep each under ~1.5 MB. Credits in loadout screen + `CREDITS.md`.
- **Performance:** the managed mixer allocates nothing in the render path (buffers are reused per chunk); if hitches appear raise `BufferLength` and avoid per-note allocation on our side.

---

## 15. Architecture

### 15.1 Scene tree

```
Game (Node)
├─ MusicPlayer (TrackerPlayer)
├─ NoteRouter (NoteSource + Scheduler + Filter)
├─ World (Node2D)
│  ├─ Starfield
│  ├─ AsteroidField
│  ├─ Enemies, Projectiles, Pickups, Fx  (pool roots)
│  └─ PlayerShip (Rosinante)
│     ├─ Hull, Hardpoints/0..4, MagnetArea
├─ PhysicsWorld (CollisionWorld)          // plain object, no scene presence
├─ SpawnDirector
├─ RunState (Node)
└─ UI (CanvasLayer)
   ├─ Hud, PauseMenu, LevelUpOverlay, ResultsScreen, DebugOverlay
```

### 15.2 Folder layout

```
rosinante/
  project.godot · Rosinante.csproj · Rosinante.sln
  addons/tracker/ + tracker/ (standalone port)
  src/
    Core/           INoteSource, TrackerNoteSource, MetronomeNoteSource,
                    NoteEvent, FiringScheduler, NoteFilter, BeatClock,
                    MusicIntensity, ObjectPool, RunState
    Core/Physics/   ArcadeBody, CollisionWorld, SpatialGrid, CircleHit,
                    CapsuleHit, Impulse, CollisionLayer
    Player/         PlayerShip, ShipMovement, ShipRecoil, WeaponSlotRuntime,
                    LoadoutState
    Weapons/        WeaponDef, WeaponBehaviour, MachineGunWeapon,
                    LaserWeapon, TorpedoWeapon, AimSolver, WeaponLibrary
    Enemies/        EnemyBase, Drone, Spitter, Rammer, EliteOrbiter,
                    Asteroid, AsteroidField
    Spawning/       SpawnDirector, SpawnTable
    Progression/    XpOrb, LevelCurve, UpgradePool, UpgradeCard
    UI/             LoadoutScreen, InstrumentList, WeaponSlotCard,
                    Hud, PauseMenu, LevelUpOverlay, ResultsScreen,
                    CalibrationScreen, DebugOverlay
    Data/           TrackDef, EnemyDef, UpgradeDef, LoadoutValidator
    Fx/             ScreenShake, HitFlash, Starfield, Trail
    Save/           SettingsStore, SaveStore
  scenes/           Game.tscn, MainMenu.tscn, Loadout.tscn, tests/*
  data/             weapons/*.tres, enemies/*.tres, upgrades/*.tres
  assets/           art/, sfx/, music/ (modules + .res imports)
  localization/     strings.csv
  tests/            headless smoke scenes (see §16)
```

### 15.3 Key types & responsibilities

| Type | Responsibility |
| --- | --- |
| `INoteSource` | `event Action<NoteEvent> NoteOn`; implementations: `TrackerNoteSource` (wraps `RowChanged`), `MetronomeNoteSource` (tests), `RecordingNoteSource` (replay) |
| `NoteEvent` | `struct { int InstrumentIndex; string InstrumentName; int Channel; string Note; int NoteNumber; float Volume; bool Looping; float Duration; double ArrivalUsec; }` |
| `FiringScheduler` | sorted queue of `(dueUsec, NoteEvent)`; flush; latency offset; drains in the physics tick |
| `WeaponSlotRuntime` | owns `WeaponDef` + behaviour + `Bank`/cooldown; `TryTrigger(in NoteEvent)`; emits `Fired` |
| `AimSolver` | target scoring, prediction, cone/forward/manual modes — single source of target truth |
| `ArcadeBody` | position/velocity/shape (circle or capsule)/mass/layer; no Godot node dependency |
| `CollisionWorld` | owns the grid, runs the 6 collision phases, emits `Impact` records (pair, speed, normal) |
| `ShipRecoil` | recoil accumulator, cap, decay, torque/camera kick |
| `MusicIntensity` | notes-per-row smoothing, row-duration/BPM estimate, `Intensity01` |
| `SpawnDirector` | reads `MusicIntensity` + run time, drives pooled spawners |
| `LoadoutState` | track + `slot → (weapon, instrumentIndex)` + validation; immutable during a run |
| `SettingsStore` | language, volumes, sync offset, UI scale, toggles → `user://settings.cfg` |

### 15.4 Data schemas

```csharp
public partial class WeaponDef : Resource {
    [Export] public string Id, DisplayNameKey, DescriptionKey;
    [Export] public WeaponKind Kind;            // MachineGun, Laser, Torpedo
    [Export] public float MinInterval = 0.05f;
    [Export] public int Bank = 2;
    [Export] public OverflowPolicy Overflow = OverflowPolicy.Drop;
    [Export] public float Damage, Range, ProjectileSpeed, TurnRate;
    [Export] public int RoundsPerShot = 1, Pierce, MaxInFlight;
    [Export] public AimMode Aim = AimMode.Auto;
    [Export] public float DamagePerSecond;      // laser
    [Export] public float AoeRadius, AoeDamage; // torpedo
    // physics
    [Export] public float RecoilImpulse, RecoilCap, RecoilDecay;
    [Export] public float TorqueKick, ShakeImpulse;
    [Export] public float ProjectileRadius = 3f;
    [Export] public TrigerShape TriggerShape;   // Pulse, Sustain, Burst
    [Export] public UpgradeTrack Upgrades;
}

public sealed class ArcadeBody { /* §7.3 */ }

public sealed class LoadoutState {
    public TrackerSong Track;
    public WeaponSlot[] Slots;                  // length 2..4
    // WeaponSlot: WeaponDef Weapon; int InstrumentIndex; string InstrumentName; int Tier;
}
```

### 15.5 Determinism

- `RunState` autoload: time, level, XP, slots, seed. All random via seeded `RandomNumberGenerator` (`--seed=` for bug repro).
- Fixed physics tick means sim state depends only on seed + input ticks.
- No `GodotObject` allocation per shot where avoidable; projectiles/particles pooled.

---

## 16. Testing & tooling

1. **Headless note-source tests** — `MetronomeNoteSource` at 120/180 BPM drives the scheduler; assert fire timestamps land at BPM boundaries + offset, bank/overflow rules hold, dedupe collapses chords, shutdown flushes.
2. **Physics unit tests** — two circles: impulse maths, no penetration after resolution, restitution/mass behaviour; swept segment catches a 3 px projectile crossing a 14 px circle at 1600 px/s; **oriented capsule at 0°/45°/90°: nose hit registers, flank hit registers, the AABB corner gap does not, segment–segment parallel case is stable, contact normal points off the nose/flank rather than the centre**; recoil cap and decay; asteroid-vs-enemy damage; boundary reflection.
3. **Weapon behaviour tests** — dummy target + synthetic notes: DPS, cooldown floor, pierce, missile lock, max-in-flight, recoil applied per successful shot only.
4. **Module smoke tests** — for each shipped module: load, play, enumerate instruments, assert ≥1 instrument and metadata; catches bad imports before a build.
5. **Localization parity test** — EN/RU key sets equal, no empty values, no missing placeholders.
6. **Loadout validation tests** — duplicate weapons, missing track instruments, binding reuse.
7. **Debug overlay** — row/pattern/note, arrival vs. fire delta (ms), triggers/s per slot, dropped triggers, body/collision counts, grid stats, FPS, `UnderrunCount`; optional shape rendering for every body (circles, plus the ship capsule with its endpoints), hull heading and aim target. F1 toggle. This is how we tune latency and physics without dev builds.
8. **CI** — GitHub Actions (windows-latest): `dotnet build`, `godot --headless` smoke scenes, localization test. Mirror the addon's own CI.
9. **Godot MCP loop (local dev)** — `get_godot_version` (confirmed 4.7.2 mono), `create_scene`/`add_node` for scaffolding, `run_project` for quick/headless runs with captured output, `get_debug_output` for errors, `get_project_info`/`update_project_uids` after asset moves. Limits: it does not write `project.godot`/`.csproj`, does not build C#, and complex wiring still belongs in `.tscn`/C# files.

---

## 17. Milestones

| # | Milestone | Deliverable | Acceptance | Est. |
| --- | --- | --- | --- | --- |
| M0 ✅ | Bootstrap | Godot 4.7.2 .NET project, managed tracker port + addons/tracker/, csproj/sln, git init, main scene playing a module, CI stub | Editor opens, track plays, `dotnet build` clean, `run_project` headless starts without errors, CI green | 0.5 d |
| M1 ✅ | **Note pipeline** | `INoteSource` + scheduler + latency offset + **measured row-timing probe** + calibration screen + debug overlay + one placeholder cannon | Click track fires the cannon *visibly in time*; overlay shows delta ms; synthetic tests pass | 2 d |
| M2 ✅ | **Physics + ship + 3 weapons** | `ArcadeBody`/`CollisionWorld`/grid, swept projectiles, movement, hull, hardpoints, recoil, MG/Laser/Torpedo, pooling | All 3 fire from notes; laser sustains; torpedo locks/homes; recoil capped and never steals movement; 150 fast projectiles with zero tunneling; nose/flank impacts push along the hull normal | 3.5 d |
| M3 ✅ | Enemies & asteroids | 4 enemies, 3 asteroid sizes + field spawner, all collision pairs, damage/i-frames, XP orbs, magnet | 5-minute survivable run; asteroids split; asteroid-vs-enemy damage works; no bodies sink into rocks | 3.5 d |
| M4 ✅ | Loadout screen | Track library, instrument list + audition, slot cards, auto-suggest, validation | A player can build a valid loadout in <60 s without instructions | 2.5 d |
| M5 ✅ | Progression | XP curve, level-up cards, slot 3/4 unlock, HUD, pause, death → results | Full run loop start→death→retry | 2.5 d |
| M6 ✅ | Menus, i18n, polish | Main menu, settings, EN/RU CSV + runtime switch, gamepad nav | Language toggles at runtime; all keys translated; pad-only navigation works | 2 d |
| M7 ◐ | Balance, export, playtest | Numbers pass on the library, Windows export, external playtesters | Export runs from a clean folder; sync complaints ≈ 0; tracks feel distinct | 2 d |

Total ≈ **18–19 dev days** for the slice, plus art/music sourcing in parallel.

**M1 measured on this machine** (`BufferLength = 0.08`, 44.1 kHz, 512-frame chunks): row ≈ **179.5 ms**; latency estimate **67–87 ms**; **0 underruns** windowed (the headless dummy driver reports skips, ignore them); scheduler drains within one render frame at 60 Hz; the hi-hat pattern yields ~4 triggers/s; calibration offset persists in `user://settings.cfg`.

**M2 measured on this machine:** 48/48 headless checks (capsule nose/flank normals, AABB corner rejection, mass-weighted impulses, one impact per pair, grid queries, gun bank/cooldown, laser line damage + release, torpedo homing/AoE/in-flight cap); live run: 53 projectile hits and 8 dummy kills in 10 s, 0 underruns, no tunneling at 1400 px/s.

**Known M2 shortcuts (deliberate, closed later):** `WeaponDef` is a plain CLR object with code-defined presets — the `Resource`/`.tres` migration belongs with the loadout UI (M4). Per-weapon recoil caps are approximated by one global 120 px/s cap; M7 tunes the split. Enemy contact damage is wired, but enemies do not yet pursue (M3).

**M3 measured on this machine:** 74/74 headless checks (drone pursuit, spitter range-keeping + fire, rammer telegraph→dash, elite 3-shot spread, hostile-vs-friendly bolt filtering, asteroid splitting, director rate/radius, arena reflection, contact rules). Live 25 s run: 1.1 spawns/s at intensity 0.36, 22 kills, 7 rocks, ship took 8 damage, 0 underruns.

**Known M3 shortcuts:** no XP orbs or level-ups yet (M5), no run-end screen, enemies do not avoid asteroids, elite timer is time-based rather than wave-based, and the test module's 4 instruments mean some presets reuse the same binding.

**M4 measured on this machine:** 86/86 headless checks; six modules discovered, parsed and loaded through the player (205–395 s, 4–50 instruments each); loadout auto-suggest produces a valid, distinct pair on every track (name-matched where names are musical, play-count ranked where they are blank or credits); end-to-end smoke launches the run with the chosen loadout and returns to the screen with Esc.

**Real-module findings:** XM/S3M sample names are mostly blank or credit text, so name heuristics alone fail — the screen now ranks by whole-track play count, prefers blank-named samples over credit-looking ones, and displays `sample N` for unnamed slots. Threaded import crashed inside `ResourceSaver.Save` (0xC0000005); the vendored importer is patched to import on the main thread (see `THIRD_PARTY.md`).

**Known M4 shortcuts:** `WeaponDef` is still a CLR type — `.tres` authoring is deferred until weapon content actually needs designers; the screen offers two unlocked slots only (matching gameplay); audition cannot isolate a single sample, so it highlights where the instrument plays in the looping track; returning from a run restores the previous bindings but not unsaved edits.

**M5 measured on this machine:** 105/105 headless checks (XP curve, multi-level orbs, magnet collection, upgrade pool uniqueness/tier cap, hardpoint cap). Live run: XP orbs collected, level 5 reached, `hardpoint 3 unlocked — Machine gun ← lead`, 3 slots firing; a separate unattended run reached `state Dead` at 00:50 with stats frozen, no errors.

**Known M5 shortcuts:** no meta-progression (all upgrades are run-local); hardpoints unlocked mid-run exist only for that run; upgrade cards are code-defined; there is no health regen pickup; the HUD is fixed at 1280×720; results and pause are English-only until M6; debug hooks (`--autopick`, `--startlevel`, `--xpmult`) exist for CI only.

**M6 measured on this machine:** 111/111 headless checks, including EN/RU key parity (78 keys each), no empty strings, and a runtime language switch. Menu smoke reports `language ru` on a Russian system; the loadout validation renders in Russian; end-to-end `loadout → run` works with a real track and a localized HUD.

**Known M6 shortcuts:** UI scale (0.8–1.5) is deferred to polish — the layout is fixed 1280×720; settings are reachable from the main menu only (not from pause); gamepad focus works through Godot's default focus neighbours but has not been tested on a physical pad; debug overlay text stays English.

**Music library (curated):** `assets/music` now holds ten tracks — `CRONOLOG.S3M`, eight project tracks (`2nd_pm.s3m`, `aryx.s3m`, `DEADLOCK.XM`, `elw-sick.xm`, `ELYSIUM.MOD`, `external.xm`, `space_debris.mod`, `stardstm.mod`) and one IT track (`Foregone.it`). Tracks whose distribution rights were unclear were removed from the repository; the loadout can still load user-supplied modules from external folders. The generated `rosinante_test.mod` moved to `tests/music` and is no longer listed in the loadout. Auto-suggest gained a coverage fallback: if the name/play-count pair covers less than 60 % of the track, it searches candidate pairs and picks the best coverage. Direct runs (no loadout screen) fall back to the two busiest non-credit samples, since the old `hat`/`bass` presets do not exist in real modules. Credit/speech sample names are detected by a shared `InstrumentNaming` helper (markers, bylines, multi-word text, digit-only names).

**Performance findings (post-M6):** the reported late-run FPS drop was rendering, not simulation. Measured at +120 enemies / +60 rocks / +256 orbs / ~100 bolts: `sim 0.3 ms`, `draw 1.1–1.5 ms`, 194 draw calls, 8.6k primitives, 337–435 fps uncapped. Before the fix the same scene was 23 fps with 2229 draw calls and 108k primitives; physics never exceeded 5.5 ms. Fixes: multiline batching for bolts/orbs/stars, camera-bounds culling (the spawn ring is outside the viewport), no per-frame array allocations, skipped arena arcs when far away, cheaper antialiasing. Migrating to Godot physics was evaluated and rejected: 0.3 ms of sim time cannot be the bottleneck, and it would trade away the capsule/kinematic control model. The F1 overlay now reports `sim / draw / proc / draws / prims / objs`.

**Pattern timeline (Tier 3):** `TrackerTimeline` scans orders/patterns once at import (`TrackerSongImporter` format v8) or first load, storing `TimelineBuckets`/`TimelineRowSeconds`, `FirstPlaySeconds`, `MaxGapSeconds` and a 64-slice density array (`InstrumentBuckets`) on `TrackerSong`. Row times come from `SongLength.Rows`, the same walk that computes the duration, so tempo changes, pattern breaks and pattern loops line up with playback instead of assuming a constant row length. The loadout uses it for first-play clocks, a density/coverage ribbon, late-start and coverage warnings, and for auto-suggest's "prefer instruments that start within 8 s" rule. Play counts use the same first-pass walk and the format-correct sample resolution (XM keymaps included).

**S3M skip orders (fixed):** S3M uses `0xFE` in the order list as "skip this order". The vendored engine treated any out-of-range pattern index as end-of-song, so `2nd_pm.s3m` stopped after 3 orders (15 s) and looped. Playback, length simulation and the timeline scan now skip `0xFE`; the same file is 390 s / 5376 rows, and its loadout coverage warning disappeared because the scan sees the full order list.

**Critical order:** M1 before content, and M2's physics core before enemy count tuning. If latency is bolted on after weapons feel "wrong", or if recoil is added after the movement feel is locked, both get thrown away.

**M7 export + balance:** Windows release exported with the `Windows Desktop` preset (109 MB exe + 5.4 MB pck + managed data folder) and verified from the packaged build: `--list-tracks` reports the ten-track library, `--smoke-launch` boots the menu → run with the fallback loadout, exit 0. Track discovery in exports uses the generated manifest (`assets/music/tracks.txt`, explicit export include) because `DirAccess` cannot list imported modules inside a PCK. Balance findings and measured autopilot runs are in `BALANCE.md`; the main change was orb reachability (magnet 90→150, homing after 6 s), which moved a 2-minute probe from level 2/18 orbs to level 6/165 orbs and level 10 by 4:00. External playtesting remains open, as does a boss/run timer.

---

## 18. Risks & mitigations

| Risk | Impact | Mitigation |
| --- | --- | --- |
| **Perceived audio/gameplay desync** | Kills the core fantasy | Latency pipeline in M1, calibration screen, low `BufferLength`, debug delta readout, playtest in M7 |
| Note density makes DPS explode | Trivializes the game, tanks perf | Hard `MinInterval`, `Bank` caps, per-row dedupe, per-weapon DPS tests |
| Sparse track = weapon never fires | Feels broken, not "musical" | Loadout shows `×N` play counts; auto-suggest prefers ≥8 plays/min; warn under 4 |
| **Recoil fights the player** | Feels like input lag / drifting | Separate accumulator, aim-direction only, hard cap `maxSpeed+120`, recoil upgrade path, playtest tuning |
| **Elongated hull looks wrong when aiming** | Ship flies sideways or snaps between targets | Hull heading = aim with 5 s target stickiness and 10 rad/s turn cap; visual bank is sprite-only; fallback to movement heading with no target |
| **Custom collision bugs** | Overlaps, stuck bodies, missed hits | Circle/capsule only, swept projectiles, property tests, F1 body visualisation, deterministic seed replays |
| Tunneling at 1600 px/s | Shots pass through enemies | Segment-vs-circle sweep for every projectile (no substepping needed) |
| Managed mixer allocations + our per-shot allocs | Hitches in dense runs | Pool everything, `struct` note events, no LINQ in hot paths, reusable audio buffers, debug overlay counters |
| Instrument names are meaningless (`smpl_03`) | Players can't build loadouts | Mandatory audition (seek-to-row + 2 s preview) in M4; channel + play count; auto-suggest |
| Tracker limits (no Web, mono-only, embedded modules) | Platform ceiling | Desktop-only for slice; `INoteSource` abstraction leaves a Wasm path open |
| Track licensing | Can't ship | Generated test fixture is CC0; the ten development tracks need rights confirmed per track; license or replace before M7 |
| Export templates / version drift | M7 export fails late | Pin 4.7.2 mono to the project SDK; install templates before M7; CI on same version |

---

## 19. Decisions to confirm

1. **Arena:** soft-bounded 6000×6000 (assumed) vs. toroidal wrap-around (Asteroids-authentic, harder to read for survivors pacing).
2. **Manual aim at v1:** opt-in per weapon (assumed) vs. auto-aim only.
3. **Art direction:** neon vector placeholders now, art later (assumed) vs. pixel-art pipeline from day one.
4. **Music difficulty coupling:** intensity drives spawn rate (assumed) vs. time-based spawns with music as flavour.
5. **Damaged-by-music:** volume modifier on damage (mild, on) vs. purely trigger-based.
6. **Unassigned instruments:** silent (assumed) vs. firing a weak default hull cannon.
7. **Recoil strength:** feel-first starting numbers above, then a single global `RecoilScale` setting/slider (0 = off) for accessibility and fast tuning.
8. **Hull heading (decided):** tank controls — A/D rotate the hull, W/S thrust along it; weapons are independent turrets. Auto-aim must never rotate the ship.
