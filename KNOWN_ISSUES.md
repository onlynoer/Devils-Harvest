# Known Issues & Fix List

Things that need fixing or finishing, across the whole project. After any merge, go through this list: tick off what the merge already fixed and delete it.

Severity: 🔴 broken / visible to players · 🟠 wrong but works around it · 🟡 polish / tech debt

## Bugs

- [ ] 🟠 **Animals blame the player for all damage.** Player weapons don't pass a damage source, so an animal hit by a monster's fireball turns on the player. Pass `gameObject` as the source in `WeaponSystem`, `ProjectileHit` and `FistsController`.
- [ ] 🟠 **Melee goes through walls.** Melee and fist hits aren't blocked by cover (noted in the WeaponSystem README).
- [ ] 🟡 **`K_Testing` has 2 missing Synty prefabs** (`SM_Env_Bridge_Underside_01`, `SM_Bld_Shop_06`). Synty packs are git-ignored, so the scene breaks for anyone without them locally. Remove them or share the pack.
- [ ] 🟡 **Animation pack demo uses the old input.** *Active Input Handling* is now *Input System Package (New)*, and none of the game's code reads the old `Input.*` API. The one exception is `mobs/Animations/DoubleL/Demo/DemoCameraController.cs`, used only by that pack's own `Demo.unity`, whose free-fly camera will now throw errors if you open and play it. Delete the `Demo` folder if nobody uses it.
- [ ] 🟡 **Rig warnings.** "Copied Avatar Rig Configuration mis-match" (about 1.15 mm on the upper legs) on one of the humanoid imports. Harmless.

## Prefabs & scenes

`N_Testing` is the reference setup, and everything in it is now a prefab except the level pieces (light, ground, NavMesh surface):

| Prefab | Notes |
|---|---|
| `mobs/player/prefabs/Player.prefab` | Variant of `Mercenary_Swordsman`, with every player component and the hit feedback. |
| `UI/hud/Prefabs/Player HUD.prefab`, `Inventory HUD.prefab` | Separate from the player. **In each scene, wire up these links:** `PlayerHealthBar.player`, `WeaponHud.weaponSystem` + `gameplayCamera`, `InteractPromptHud.weaponSystem`, `PowerupHud.player` (on the HUDs) and `InventoryHud.slotContainer` (on the player). |
| `mobs/animals/Deer_001/Prefabs/Deer.prefab` | Variant of `Deer_001` with the full creature setup. Force Secret Index is `-1`. |
| `weapons/pickups/Ammo Box.prefab`, `systems/Powerups/Prefabs/Powerup - *.prefab`, `UI/Prefabs/EventSystem.prefab` | Plain prefabs. |
| `Monster37_Melee`, `Monster38_Shooter`, `Monster39_Boss` | The enemies; see the EnemySystem README. |

- [ ] 🟡 **Island HUD isn't a prefab yet.** All three scenes now use `Player.prefab`. On the Island it carries 3 Island-only components (`HarvestTrade`, `FirstQuotaDay`, the footstep AudioSource) and keeps its 24,000 m camera far clip. `K_Testing` also uses the `Player HUD` + `Inventory HUD` prefabs. The Island's HUD is one big `UI` object with Island-only parts (the first-offering quota display, pause/settings), so it wasn't swapped for the simpler prefabs. Either prefab it as an "Island UI", or rebuild the shared HUD prefabs from it.
- [ ] 🟡 **Bare model prefabs.** `Monster37_01`, `Monster38_01`, `bosses/Boss1/Prefab/Monster39_01`, `Mercenary_Swordsman` and `Deer_001` are only models. Always drag in the variants above instead.
- [ ] 🟡 **Island deer.** The Island has 24 deer. With the deer's gun secret at 10%, a few spawn armed each run; 5 did in testing. Tune the chance in `DeerData ▸ Secrets` if that's too many.

## Content gaps

- [ ] 🟠 **Animals have no attack or hurt clips.** Their animators only have walk/run, so an attacking bear or wolf just charges. (Death is a ragdoll for everything now.)
- [ ] 🟡 **Dropped giant bodies come back normal-size.** The Island's boss is a 4× giant, but its body item re-spawns the normal-size boss prefab when dropped. Store the scale on the carried body if that matters.
- [ ] 🟡 **Bodies dropped in the world aren't saved.** Carried bodies are saved; ones lying on the ground are gone after a reload (as dropped meat was before).
- [ ] 🟡 **Old meat-drop leftovers.** `MeatPickup` and the `Venison` prefab are no longer spawned by creatures (bodies replaced them). `MeatPickup` is still used by the playtest suite; delete `Venison` if nothing else needs it.
- [ ] 🟠 **No bear or wolf models yet.** Tiger can stand in. Get them from the same pack (ithappy), or build them in Blender from the Tiger.
- [ ] 🟡 **The animal palette texture is watermarked.** `Assets/mobs/animals/_Shared/Textures/Animal.png` has an "ithappy" watermark (free pack). It could show on large gradient areas of new models. The paid pack has a clean one.
- [ ] 🟡 **`Monster38_AC.controller` is an unused preview chain.** Monster38's own generic clips (Attack01-03, Die01-03, Idle, Run, Walk) are unused.

## Enemy / creature system follow-ups

- [ ] 🟠 **Attack telegraphs are thin outlines.** From first person, a circle under you mostly shows its edge. A filled, fading ground decal would read better.
- [ ] 🟠 **Group balance.** Three melee devils took the player from 100 to 26 HP in about 5 s of standing still. On the Island, the devil (2.2× damage) followed by the giant's charge killed a full-health player. Tune after real playtests.

> **"The giant"** is the Island's boss: the same `Monster39_Boss` prefab as in `N_Testing`, placed at **4× scale** and using `IslandGiantProfile`. The name comes from the feedback branch's playtests.

- [ ] 🟡 **Island NavMesh.**
  - **Settings:** baked with 0.4 m voxels, inside a box around the terrain, with the Water layer excluded.
  - **Size:** a full-detail bake picked up the far ocean and horizon meshes and produced a **181 MB** file. GitHub rejects files over 100 MB, so keep the box and voxel settings.
  - **Re-bake** when the terrain or paths change. Gaps narrower than about 1 m may be closed.
- [ ] 🟡 **The giant (Island boss) is placed 13 m above the ground.** It drops into place at play start, as it always has. Lower it to the ground in the scene if the drop is ever visible.
- [ ] 🟡 **`K_Testing` has no NavMesh.** Its enemies walk straight at the player. Bake one if that scene is still used.
- [ ] 🟡 **Jumping doesn't dodge slams.** Hit areas only check ±3.5 m of height (scaled with the enemy).
- [ ] 🟡 **Animals have no NavMesh pathing.** They steer with short probes and can get stuck in concave obstacles or dense forest.

## Boss Arena

- [ ] 🟠 **The Island's hell portal is always open.** Decide what unlocks it (e.g. the first quota): untick *Start Open* on `Boss Arena Portal ▸ Hell Portal (to Boss Arena)` and call `ScenePortal.Open()` from that event.
- [ ] 🟠 **Arena balance is untested by a real player.** In testing, the boss's first slam took a quarter of the player's health, and one eruption plus one lava touch took another quarter. Tune the wave sizes, eruption damage and boss health after playing it for real.
- [ ] 🟡 **The arena boss is a 2× Monster39 using the normal `Boss1Profile` and `Boss1Data`.** It has the same health as the N_Testing boss. Give it its own profile/data if it should be tougher, given the devil waves helping it.
- [ ] 🟡 **The arena's ground cracks are generated meshes.** If you reshape the terrain, they won't follow it: delete `Arena Fire & Cracks ▸ Ground Cracks` and regenerate them, or move them by hand.
- [ ] 🟡 **The arena isn't connected to the day/quota timer.** Time spent in hell doesn't pause or affect the first-offering countdown. Decide whether it should.

## Weapons / player

- [ ] 🟡 **The old ornate health bar is only hidden, not deleted.** `HealthBarBackground` is inactive and the root `PlayerHealthBar` is disabled, in both the Island's `UI/General_UI` and `Player HUD.prefab`. Delete them once you're happy with the new bottom-left bar.
- [ ] 🟡 **Blood screen and regeneration balance is untested by a real player.** Tune `Player` ▸ Regeneration (7 s delay, 3 HP/s) and `BloodScreen` (a little blood as soon as any health is missing, full at 10%) after playing.

- [ ] 🟡 **Debug key T in `RockfallHazard`.** Drops the rockfall on demand when the hazard's *Allow Test Key* is ticked. Fine for testing; make sure it's unticked in builds. Escape stays hard-wired on purpose (pause/close), and every gameplay key goes through the rebindable `GameInput`.
- [ ] 🟡 **Player body doesn't animate when attacking.**

## Powerups

- [ ] 🟡 **Saving potions in the hotbar hasn't been tested with a real save.** Playing a scene straight from the editor has no active save. Load a save, pick up a potion, save and reload to check it comes back.
- [ ] 🟡 **The playtest suite still walks into the exploration caches.** `Assets/Tests/HarvestReview*.cs` (only built with `HARVEST_PLAYTEST`) expects the old walk-in orbs at the trapper, tidewatch and ridge-survey caches. They now need E and give a potion instead of an instant boost.
- [ ] 🟡 **There's no Damage drink yet.** The drinks are Speed Potion, Jump Brew and Healing Draught. The `Damage` stat has no drink; the other Synty bottles (`SM_Item_Potion_02/04-06`, `Wine_01/02`) are still in the uncommitted pack if you want more.
- [ ] 🟡 **Powerups have no HUD icons.** The powerup HUD shows a coloured box with a letter (S, H, R) for each, until each `PowerupData` gets an **Icon** sprite.

## Planned work

- [ ] **Camera shake setting:** expose `CameraShake.GlobalIntensity` (0-1) as a Settings slider for players sensitive to motion.
- [ ] **Bear / wolf / chicken species data** (suggested values are in `Assets/systems/CreatureSystem/README.md`).
- [ ] **Playtest suite** (`Assets/Tests`, `HARVEST_PLAYTEST` define): the old-AI pressure checks were removed, so new-AI pressure checks (wind-up, telegraph, cover) could be added if wanted.
