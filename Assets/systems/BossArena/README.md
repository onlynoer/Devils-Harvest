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
  - **The boss** is listed under **Immune**: it climbs straight back out, so it can't be killed by luring it into the lava.
- **Eruptions** (`ArenaEruptions`):
  - **Warning:** a glowing disc marks where a molten rock will land, 1.4 s ahead.
  - **Targeting:** one rock always aims near you.
  - **Damage:** blasts hurt the player and devils, never the boss.
  - **Tuning:** interval, rock count, damage, radius and knockback, each with normal and enraged values.

## Look & sound
- **Ground:** the terrain (`Assets/Environment/Terrain/Boss Arena Terrain.asset`) is a basin with a raised ritual platform, a lava moat crossed by 3 bridges, 3 lava cracks running out to vent pools, and cliff walls.
- **Lava surface:** one 96 m, 1 m-grid mesh under the whole floor (`Lava Surface`). Lava shows wherever the ground dips below it.
  - It uses the `Devils Harvest/Molten Lava` shader (`Shaders/MoltenLava.shader`, material `Molten Lava.mat`), which gives it:
    - slow swirling flow;
    - drifting dark crust plates with hot seams;
    - rolling waves;
    - a pulse.
  - Tune it on the material.
  - `LavaSurface` raises its glow with the arena rage.
  - **Lava Bubbles** prefabs (36 spots along the moat, cracks and pools) pop molten blobs, sparks and heat smoke.
- **Ground detail** (`Arena Fire & Cracks`):
  - 55 small glowing crack networks follow the terrain. They are 2 combined meshes, `Meshes/Arena Cracks` and `Arena Crack Heat`, with no colliders.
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
| `HellFire` | Fire flicker; grows with the arena rage. |
| `Shaders/MoltenLava.shader` | The flowing lava (also the crack glow). |

Prefabs are in `Prefabs/`: Hell Portal, Lava Vent, Molten Rock, Eruption Warning, Eruption Impact, Hell Fire, Fissure Flames and Lava Bubbles.

**If you edit the arena's layout:** re-bake the `NavMesh` object. Disable the Player, Arena Boss, Lava Damage Zone and Exit Portal first, so their colliders don't punch holes in the NavMesh.
