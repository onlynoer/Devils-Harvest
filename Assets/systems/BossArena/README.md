# Boss Arena

A volcanic hell arena (`Assets/Scenes/BossArena.unity`) reached through a portal on the Island.

## Getting there and back
- **Island portal:** `Boss Arena Portal ▸ Hell Portal (to Boss Arena)`, on the mountain summit behind the sanctuary altar (around 790, 135, 768). It's always open for now. To gate it (e.g. behind the quota), untick **Start Open** and call `ScenePortal.Open()` when it should appear.
- **Arrival:** you arrive at `Arena Points ▸ Player Arrival` on the south edge of the arena.
- **Win:** kill the boss and the exit portal opens on the central platform. It takes you to the Island's `Arena Return Point`.
- **Lose:** dying in the arena sends you to the same return point with full health, instead of respawning inside the arena.
- **Your hotbar travels with you** both ways: items, ammo, the selected slot and carried bodies (`SceneTravel`). The Island's save restore steps aside on these trips, so nothing is duplicated. A gun dropped in the arena stays there (dealer guns can be reclaimed at the counter).
- **Saving:** the arena is never saved as the current scene, so quitting mid-fight and pressing Continue puts you back on the Island.

## The fight (`Boss Encounter` object)
1. **Waiting:** the boss (Monster39 at 2× size) stands on the ritual platform until you come within **Wake Distance** (30 m).
2. **Fight:** the boss hunts you, eruptions start, and devil waves crawl out of the **5 lava vents** (3 crack pools plus 2 in the moat), always from vents away from you.
3. **Enraged** (the boss's phase 1): the waves, devil cap and eruptions all increase.
4. **Victory:**
   - the remaining devils burn up;
   - the eruptions stop and the lava dims;
   - the exit portal opens.

- **The boss and devils never give up the hunt** here (`EnemyBrain.Relentless`, set by `ForceEngage(..., relentless: true)`): they always know where you are, so running far away no longer makes the boss walk home.
- **Boss bar** (`Boss Health Bar` object, `Assets/UI/hud/BossHealthBar.cs`): sits at the top centre and fades in when the fight starts.
  - On a hit, the fill flashes and a pale damage trail drains after it.
  - A notch marks the enrage threshold.
  - When the boss enrages, the bar pulses, the bar shakes and "ENRAGED" shows under it.
  - It fades out after victory.
  - Change the name with **Title**.
- **Arena rage** (`HellFire.Rage`): 0 while waiting, 0.4 in the fight, 1 when enraged, dying back to 0 after victory. Every fire burns harder and the lava glows brighter with it.

Tune the waves on **BossEncounter**: interval, devils per wave, max alive (normal and enraged), and the devil prefabs.

## Hazards
- **Lava** (`Lava ▸ Lava Damage Zone`, `LavaZone`):
  - **Player:** 12 damage per 0.35 s, and you're thrown up and toward the nearest solid ground.
  - **Devils and animals:** die.
  - **Bodies:** sink and burn away.
  - **The boss** is listed under **Immune**: it climbs straight back out, so it can't be killed by luring it into the lava. It's set down far enough from the bank that its whole body is on solid ground. If it ever wedges across a narrow channel without touching the lava trigger, it's lifted out after 1 s.
- **Eruptions** (`ArenaEruptions`):
  - **Warning:** a glowing disc marks where a molten rock will land, 1.4 s ahead.
  - **Targeting:** one rock always aims near you.
  - **Damage:** blasts hurt the player and devils, never the boss.
  - **Tuning:** interval, rock count, damage, radius and knockback, each with normal and enraged values.

## Look & sound
- **Ground:** the terrain (`Assets/Environment/Terrain/Boss Arena Terrain.asset`) is a basin with a raised ritual platform, a lava moat crossed by 3 bridges, 3 lava cracks running out to vent pools, and cliff walls.
  - **Relief:** the floor rolls in low mounds and ridges (up to about 2.7 m) and rises gently toward the cliff walls. The ritual platform, bridges and the arrival spot stay flat. The floor stays above the lava, so there are no new pools.
  - **Banks:** every lava bank slopes at about 24°, gentle enough that the boss, devils and the player can always walk out. Before, many banks were steeper than 45°, and the boss could wedge itself across a channel.
  - **Room for the boss:** the cliff-side lips of the two vent pools by the walls (north, and south-west by the Jagged Volcanic Fin) were filled in, so the boss fits around them. A Twisted Sanctuary Snag that stood in the south-west gap now stands a few metres away, in that pool.
  - If you reshape the floor again, keep walkable ground above -0.5 (the lava trigger tops out at -0.6), then move the props, fires and cracks with it and re-bake the NavMesh (below).
- **Lava surface:** one 96 m, 1 m-grid mesh under the whole floor (`Lava Surface`). Lava shows wherever the ground dips below it.
  - It uses the `Devils Harvest/Molten Lava` shader (`Shaders/MoltenLava.shader`, material `Molten Lava.mat`), which gives it:
    - slow swirling flow that never visibly restarts. Two copies of the texture take turns; each is faded out at the moment it resets, and every cycle starts from a new spot of the texture. **Flow Cycle Speed** sets how often they swap (0.06 = every 8 s);
    - drifting dark crust plates with hot seams;
    - rolling waves;
    - a pulse.
  - Tune it on the material.
  - `LavaSurface` raises its glow with the arena rage.
  - **Lava Bubbles** prefabs (36 spots along the moat, cracks and pools) pop molten blobs, sparks and heat smoke.
- **Ground detail** (`Arena Fire & Cracks`):
  - 55 small glowing crack networks follow the terrain. They are 2 combined meshes, `Meshes/Arena Cracks` and `Arena Crack Heat`, with no colliders.
  - **Glow Cracks** (`Arena Fire & Cracks/Glow Cracks`): about 340 more branching crack networks on the floor (denser along the lava banks and the foot of the walls), 51 veins climbing the cliff walls and 137 on the big basalt rocks. Wall veins glow hottest at the base and fade as they climb.
    - 2 combined meshes, `Meshes/Arena Glow Cracks` (bright cores) and `Arena Glow Crack Halo` (soft glow around them), no colliders or shadows.
    - Shader `Devils Harvest/Glow Crack` (`Shaders/GlowCrack.shader`), materials `Glow Crack` and `Glow Crack Halo` in `Assets/Environment/Materials/`. Heat pulses creep along each crack and every crack breathes on its own rhythm. **Pulse Speed / Spacing / Amount**, **Flicker** and **Intensity** are on the materials.
    - They flare with the arena rage: brighter and faster when the boss is fighting or enraged (`HellFire.Rage` publishes the shader global `_ArenaRage`; **Extra brightness when enraged** sets how much).
    - The mesh UVs carry distance along the crack (x) and position across it (y); vertex colour red is brightness, green a random phase per crack. They were generated once by an editor snippet; to change their layout, regenerate them rather than editing the mesh.
  - Fires:
    - **Hell Fire** (with a flickering light): braziers on the ritual pillars, burning snags, fires by the cover rocks and along the moat bank.
    - **Fissure Flames** (no light): small flames on the cracks.
  - All the fires use `HellFire`.
- **Lighting:** a dark blood-moon night sky (`Hell Sky`), dark red fog, a dim red moon light (`Blood Moon Light`), 18 lava point lights, environment-only lighting data (`BossArena/Boss Arena Lighting`, no baked GI), and the `Hell Volume` post-processing (bloom, contrast, red vignette, grain). Post-processing is switched on only for the arena's player camera, as a scene override, so the Island's look is unchanged.
- **Particles:** rising embers and falling ash over the whole arena. Smoke and embers rise from each vent.
- **Sounds:** generated for the arena, in `Assets/Audio/Boss Arena/`: ambience loop, eruption rumble, molten impact, lava sizzle, vent burst and portal hum.

## Scripts (`Assets/systems/BossArena/`)
| Script | What it does |
|---|---|
| `SceneTravel` | Loads a scene, carrying the hotbar along and placing the player at a named spot. |
| `ScenePortal` | Walk-in portal: fades the screen and travels. Can start closed. |
| `BossEncounter` | Fight stages, devil waves, enrage, victory and defeat. |
| `ArenaEruptions` / `MoltenRock` | Falling molten rocks, their warnings and blasts. |
| `LavaZone` / `LavaSurface` | Lava damage and kills, and the lava's glow and lights. |
| `HellFire` | Fire flicker; grows with the arena rage. Holds `HellFire.Rage` and publishes it to shaders as `_ArenaRage`. |
| `Shaders/MoltenLava.shader` | The flowing lava (also the original crack glow). |
| `Shaders/GlowCrack.shader` | The glowing floor and wall cracks: pulses along each crack, flares with the rage. |

Prefabs are in `Prefabs/`: Hell Portal, Lava Vent, Molten Rock, Eruption Warning, Eruption Impact, Hell Fire, Fissure Flames and Lava Bubbles.

**If you edit the arena's layout:** re-bake the `NavMesh` object. It has two surfaces: **Humanoid** for the devils and the player, and **Giant** (radius 1.3) for the boss, so the boss only takes routes it fits through and stays clear of the lava edges. Disable the Player, Arena Boss, Lava Damage Zone and Exit Portal first, so their colliders don't punch holes in the NavMesh.
