# Enemy System

AI for monsters and bosses: senses, pathfinding, data-driven attack movesets with telegraphs, combos, charges, projectiles, stagger, boss phases (enrage), death, camera shake and player knockback.

Enemies still use `Creature` + `CreatureData` (in `systems/CreatureSystem/`) for health, defense, sounds and loot. This folder is about **behaviour**.

## Overview

```
 EnemyProfile (asset, one per enemy type)          EnemyMove (asset, one per attack, shareable)
   senses, movement, phases, stagger, death  ──►     range, weight, cooldown, animation, wind-up,
   list of EnemyMoves                                hits[], lunge / charge / projectile, telegraph, follow-up
        │
        ▼
 EnemyBrain ── decides ──► EnemyMotor ── moves ──► CharacterController (+ NavMesh routes)
   │  hits ──► IDamageable (player, animals)     PlayerMovement.AddKnockback, CameraShake
   └─ shows ──► AttackTelegraph (ground warning)
```

| Script | What it does |
|---|---|
| `EnemyBrain.cs` | The AI. Needs `Creature` + `EnemyMotor` + an `EnemyProfile`. |
| `EnemyMotor.cs` | Movement: NavMesh routes (falls back to straight lines without a NavMesh), acceleration, gravity, turning, spacing between enemies, Animator `Speed`. |
| `EnemyProfile.cs` | Enemy type asset (+ `EnemyPhase`). **Create ▸ Creatures ▸ Enemy Profile**. |
| `EnemyMove.cs` | Attack asset (+ `EnemyHit`). **Create ▸ Creatures ▸ Enemy Move**. |
| `AttackTelegraph.cs` | Red ground outline (circle, cone or lane) with an inner ring that reaches the edge at the moment of impact. Created automatically. |
| `CameraShake.cs` | `CameraShake.Shake(position, amount)` (trembling) and `CameraShake.Kick(direction, strength)` (a snap that springs back). `CameraShake.GlobalIntensity` scales both. Adds itself to the player camera on first use. |
| `PlayerHitFeedback.cs` | Added to the player automatically when a scene loads. On every hit: camera kick away from the blow, plus shake. Heavy hits also get hit-stop. |
| `CombatFeedback.cs` | `PlayAt(sound, position, pitch)` one-shot SFX, and `HitStop(seconds)`: a short freeze that never fights the pause menu. |

Related: `PlayerMovement.AddKnockback(Vector3)` (`mobs/player/Player Movement Script.cs`), and death/bodies in the CreatureSystem README.

## How an enemy thinks

| State | What it does |
|---|---|
| **Idle / Wander** | Calm. Wanders within *Wander Radius* of its spawn point. |
| **Chase** | Engaged. Walks or runs into range, picks moves, strafes or keeps distance if it has a *Preferred Range*. |
| **Move** | Performing an attack (see the timeline below). |
| **Search** | Lost sight for longer than *Memory*: walks to the last place it saw the player, looks around, then gives up. |
| **Stagger** | Interrupted: by enough damage (*Poise*) or by charging into a wall. |
| **PhaseShift** | Entering a new phase, e.g. the enrage roar. Can't be staggered during it. |
| **Return** | Gave up (*Give Up Distance* / *Leash Radius*). Walks home and ignores the player for 4 s unless hurt. |
| **Dead** | Stops everything. `Creature` turns the body into a ragdoll the player can carry (see the CreatureSystem README). |

**Noticing the player:**
- It **sees** the player within *Sight Range*, inside its *Sight Angle* (only while calm), with line of sight.
- It **senses** the player within *Sense Range* in any direction, even without line of sight.
- **Getting hurt** always makes it fight. It turns on whoever hurt it only if that's something with health (the player, an animal); hazards such as arena eruptions or lava never become its target.
- When it starts fighting, other enemies within *Alert Allies Radius* join in.

**Picking a move:** after each move it waits *Time Between Moves*. Then it picks at random, weighted by **Weight**, among moves that are:
- off cooldown,
- unlocked for the current phase,
- in range (the gap between bodies is between Min and Max Range),
- and, if they need it, in line of sight.

**Moves with Weight 0 are never picked on their own**; they only play as another move's **Follow-up**. That's how combos are built.

### Move timeline
```
 start ──[ Wind-up ]──► active: Animator State plays ──[ hits at their Time ]──► Duration ends ──► recover
          stands, aims,          lunge window / charge / projectile at Fire Time
          telegraph shown        keeps aiming until Track Until, then commits
```
- **All times are real seconds.** Hit times are measured from the start of the active phase.
- **Animation Speed** changes how fast the clip plays, so adjust the hit Times to match. For example, a clip whose impact frame is at 0.51 s, played at speed 0.6, lands at 0.85 s.
- **Phase Animation Speed Multiplier** speeds up the clip *and* all of the move's timings together, so an enraged boss stays in sync.
- **Interruptible** off means damage can't stagger it mid-move (use it for big committed attacks). A phase change waits until the move ends.

### Hits
Each hit is a **Circle** (centred *Forward Offset* in front of the enemy) or a **Cone** (from the enemy, reaching *Forward Offset + Radius*, *Angle* wide).
- **Who it hits:** everything damageable inside the area, once per hit. That includes the player and animals, but never other enemies.
- **Knockback / Knock Up** shove the player.
- **Camera Shake** plays at the impact point even when the hit misses, so a slam you dodged still shakes the screen.

### Charges
- **Telegraph and aim:** a Lane telegraph shows the path during the wind-up, while the enemy keeps aiming.
- **The rush:** it then launches at full **Charge Speed** in a locked direction, for up to **Charge Time**.
- **Contact:** the first hit lands the moment something is in its area, and the enemy stops dead.
- **Walls:** running into a wall stuns the enemy for **Wall Stun** seconds. That's the player's reward for dodging so it hits a wall.
- **Missing:** if the rush ends without contact, the hit is checked once more at the end, as the closing strike.
- **Edges:** with a baked NavMesh, an enemy won't choose a charge whose lane crosses lava or a drop on the way to you, and a rush (or a lunge) stops at the edge of walkable ground instead of carrying on over it. Scenes without a NavMesh behave as before.

### Projectiles
- **Spawning:** **Projectile Prefab** spawns at the child named **Projectile Spawn** (or in front of the chest) at **Fire Time**, aimed at the target's body.
- **Spread:** with **Projectile Count** > 1, shots fan out evenly across **Spread Degrees**.
- **Damage:** prefabs with `ProjectileHit` (player bullets, arrows) get the enemy as their owner, so they hurt the player. Prefabs with `EnemyFireballHit` already do.
- **Cast Cue:** the child object named here is shown during the wind-up (e.g. a glowing ball in the hand).

### Hit feedback
**What the player feels when hit** (`PlayerHitFeedback`, any damage source). Strength = damage ÷ (*Full Strength Fraction* × max health). At the default 0.25, a hit for a quarter of your health is full strength.
- **Kick:** the camera snaps away from the blow. A hit from the front tips the head back; a hit from the side rolls it away.
- **Shake** on top of the kick.
- **Hit-stop:** hits at or above *Hit Stop Threshold* freeze the game for up to *Hit Stop* seconds (0.09 s at full strength).
- **Tuning:** add the component to the player yourself to tune these numbers. Otherwise it's added with the defaults.

**What the enemy plays** (`EnemyProfile ▸ Attack Sounds`):
- **Swing Sound** when each melee move swings.
- **Impact Sound** where a hit lands. Heavy ground hits (*Camera Shake* 0.3+) play it even when they miss.
- **Attack Sound Pitch** below 1 makes both sound bigger. The boss uses 0.6, monsters 0.85, with punch whooshes, sword swings and punch hits as the clips.

**Screen effects later:** `Player.Damaged` (amount, direction, source) is the hook for a damage overlay. See `KNOWN_ISSUES.md ▸ Planned work`.

## The Boss1 setup (`mobs/bosses/Boss1/`)

`Boss1Profile` and `Moves/`. The timings come from measuring each clip's impact frame.

| Move | Animation | What the player sees |
|---|---|---|
| Combo1 → Combo2 → Combo3 | `Combo_1-3` (1Hand_Up_Attack_A) | Three swings stepping forward. The third is a heavy finisher with a short **cone telegraph**, can't be interrupted, and knocks the player back. Each follow-up chains 60–70% of the time. |
| Slam | `Slam` (Enemy_Attack_1, slowed to 0.6) | Stops and winds up while a **red circle** fills in front of it, then an overhead smash: 34 damage, heavy knockback and knock-up, big shake. |
| Charge | `Charge` (Enemy_Attack_1_Run) | From 6–18 m away, a **lane telegraph** for 1 s, then a 15 m/s rush. Dodge sideways. Hitting a wall stuns it for 1.8 s. |
| Frenzy1 → 2 → 3 | `Frenzy_1-3` (1Hand_Up_Attack_B) | **Enraged only.** A faster chain ending in a telegraphed circle smash. |

- **Enrage at 50% health:** it roars (`Roar` state, with a big shake), then gets 1.3× faster, does 1.25× damage, recovers 40% sooner, and animates 1.15× faster. Frenzy unlocks.
- **Stagger:** it takes 70 damage within 4 s to stagger the boss, then it's immune for 10 s. The stagger uses the `Stagger` state.
- **Heavy footsteps:** small camera shake per stride while it runs near you.
- **Death:** ragdolls, and can be carried as a "Devil Boss" body worth 15 meat.

## The monsters (ready-to-drag prefabs)

| Prefab | Profile | Behaviour |
|---|---|---|
| `mobs/bosses/Boss1/Prefab/Monster39_Boss.prefab` | `Boss1Profile` | The boss described above. The `N_Testing` boss is linked to this prefab. |
| `mobs/enemies/Monster37/Prefab/Monster37_Melee.prefab` | `MonsterMeleeProfile` | **Passive until hit.** Wanders, and turns to watch a player within 8 m. Once hit, it and every devil of its kind within 14 m attack. **Moves:** Swipe, telegraphed Overhead, and **Pounce** (a 3–7 m lunge with a quick lane warning). Groups **spread around you** (55° apart) and **take turns**: at most 2 attack at once. |
| `mobs/enemies/Monster38/Prefab/Monster38_Shooter.prefab` | `MonsterShooterProfile` | **Attacks on sight.** Keeps 5–10 m away and strafes. Casts fireballs from `FireballSpawn`, with the "Ember forming" glow growing in its hand during the 0.5 s wind-up. **Leads moving targets** (60%). If you hide behind cover, it **circles to find a clear shot**. Casts are spaced 0.85 s apart across all shooters, its fireballs pass through other monsters, and it swipes if you rush it. |

- **Variants, not edits:** these are **variants** of `Monster37_01` / `Monster38_01`, which are left untouched. The scene copies of those originals in `DevilsHarvest_Island` and `K_Testing` add their own Animator, CharacterController and Creature. Putting those components on the originals would give those copies two of each.
- **What each variant contains:** Animator (`MonsterAnimator` + the model's avatar), CharacterController, Creature (`miniRedDevilData`), EnemyMotor and EnemyBrain.

### Island versions
`DevilsHarvest_Island` uses the same prefabs with island-tuned profiles (scene overrides on `EnemyBrain ▸ Profile`). The values are carried over from the old playtested AI:

| Island enemy | Prefab | Profile | Notes |
|---|---|---|---|
| `Monster39_01` (the giant) | `Monster39_Boss` at **4× scale** | `Boss1/IslandGiantProfile` | Sees you from 56 m, runs at 10.5 m/s, 1.4× damage, heavy footstep shake. Uses `Giant_Charge` instead of the normal charge; at 4× that's a 24 m/s rush down a 29 m lane. |
| `Monster37_01` | `Monster37_Melee` | `data/Island/IslandMeleeProfile` | **Attacks on sight** (17 m), as playtested. 2.2× damage, runs at 9 m/s, and `Monster_Pounce_Long` lunges from up to 9 m. |
| `Monster38_01` | `Monster38_Shooter` | `data/Island/IslandShooterProfile` | Keeps 8–17 m away, 2× damage. `Monster_Fireball_Long` reaches 19 m. |
| `Shelter sentinel` | `Monster38_Shooter` | `data/Island/IslandSentinelProfile` | Guards its post: 11 m leash, barely wanders. |

### Size and damage scaling
- **Scaled enemies:** an enemy's scale multiplies its move ranges, hit areas, telegraphs, and lunge and charge speeds. Moves are authored at scale 1, so a 4× giant reaches and smashes like a giant without separate moves. Movement speeds come from the profile and are **not** scaled; tune them there.
- **Damage Multiplier** (EnemyProfile) multiplies every move's damage, so a tougher variant can reuse the same moves.

### Group behaviour options (EnemyProfile)
- **Engage On Sight** off = passive until hurt. A passive enemy only answers alerts from enemies with the **same profile**, so hitting one devil brings its pack, but a shooter spotting you doesn't.
- **Surround Spacing**: melee groups take slots this many degrees apart around the target, and drift into them while waiting.
- **Max Attackers At Once**: melee enemies attacking the same target take turns.
- **Group Spacing** (on a move): no two enemies start that move within this many seconds. It spreads out volleys.
- **Lead Target** (on a move): projectiles aim ahead of a moving target.
- **Staying on solid ground:** strafing, backing off and repositioning only pick points on the NavMesh (or on solid ground without one), so ranged enemies don't back off ledges.

## Animator requirements
The enemy's controller needs:
- a **`Speed`** float (0 idle, 0.5 walk, 1 run), set by the motor;
- a locomotion state named in *Locomotion State* (default `Movement`);
- a state for every name used by moves, phases, stagger and death.

States are played by name with a crossfade, so **no transitions or parameters are needed** for them. `BossAnimator` and `MonsterAnimator` (`mobs/bosses/_Shared/Animations/`) now have: `Combo_1-3`, `Frenzy_1-3`, `Slam`, `Charge`, `Roar`, `Stagger`, `Flinch`. If a name is missing, the enemy logs a warning once and carries on.

## How to edit

### Turn a scene enemy into a new-style enemy
1. **The object needs:** Animator (with a controller as above), **CharacterController**, **Creature** (with CreatureData).
2. **Disable the old AI:** `BossAI`, `MonsterAI` or `FireShooterAI`. Disable it rather than removing it, so it's easy to undo.
3. **Add the new components:** **EnemyMotor** and **EnemyBrain**, then assign a **Profile**.
4. **Navigation:** add a **NavMesh Surface**, or use an existing one.
   - **Use Geometry = Render Meshes**, so CharacterControllers don't punch holes in the mesh.
   - Click **Bake**, and re-bake when the level changes.
   - Without a NavMesh, enemies walk straight at their target.
   - **Big enemies:** each enemy plans on the largest NavMesh agent type its body fits (**Navigation ▸ Agents**). A boss-sized body on a human-sized NavMesh routes through gaps it can't fit and wedges against rocks. So for a big enemy, add an agent type of about its radius (the Boss Arena has **Giant**, radius 1.3), add a second NavMesh Surface for that agent, and bake both. Where that mesh isn't baked, the enemy falls back to the default agent.

### Make a new attack
- **Create:** **Create ▸ Creatures ▸ Enemy Move**.
- **Animation:** set *Animator State*.
- **Find the impact frame:** scrub the clip in the Animation window. The fastest hand movement is the impact. Divide by *Animation Speed* to get the hit *Time*.
- **Add it:** put the move in a profile's **Moves**, or as another move's **Follow-up**.

### Tuning tips
- **Log Decisions** on EnemyBrain prints every move, hit, stagger and phase change to the Console.
- **Gizmos:** select an enemy to see its sight range, sense range, wander area and current route (cyan).
- **Live tuning:** profiles and moves are assets, so you can tune them in Play Mode and the changes are kept when you exit.

## Set up in the editor, not at runtime
Everything an enemy needs is **already on its prefab**. Nothing is created mid-fight, and you can see and tune all of it in the Inspector:
- **`CreatureAudio`** with an AudioSource assigned to *Voice*.
- A **`Telegraph`** child (an `AttackTelegraph` with two LineRenderers using `Materials/Telegraph.mat`), assigned to `EnemyBrain ▸ Telegraph`. It stays inactive until a telegraphed move starts.
- **On the player:** `PlayerHitFeedback` on the root and `CameraShake` on the camera.

**Fallbacks:** if any of these are missing, they're added at runtime so nothing breaks. That's a fallback for scenes that haven't been updated, not the intended setup.

**Deliberately runtime:**
- `ArmedCreature`, only on the rare animals that roll a weapon secret.
- The pooled one-shot sound voices (`CombatFeedback`, up to 16, reused).
- The hidden "Combat Feedback" helper object.

**Damage flash** uses a `MaterialPropertyBlock`, so no material copies are made per creature.

## Rules to keep it maintainable
- **Don't rename** these scripts, their classes or their serialized fields (scenes and assets reference them). Use `[FormerlySerializedAs]` if you must.
- **Profiles and moves are shared:** don't change them from code at runtime. Use phases for runtime changes.
- **Movement goes through `EnemyMotor`:** don't move an enemy's transform directly.
- **New attack styles** go in `EnemyMove` and `EnemyBrain.UpdateMove`, not in per-enemy scripts.

## Legacy scripts
`BossAI`, `MonsterAI` and `FireShooterAI` have been **removed**. Every enemy now uses `EnemyBrain`.

The playtest suite (`Assets/Tests`, compiled only with the `HARVEST_PLAYTEST` define) finds enemies by name and `EnemyBrain`. Its old-AI-only pressure checks (`HarvestReview.Pressure.cs`, routes `encounter-*` / `passing-*`) were deleted.

## Known gaps / TODO
- **Telegraph visibility:** it's drawn as outlines. From first person, a circle centred under you mostly shows its edge, so a filled ground decal would read better.
- **Jumping over slams:** hit areas are checked in 2D (within ±3.5 m height), so jumping doesn't dodge a slam.
