# Known Issues & Fix List

Things that need fixing or finishing, across the whole project. After any merge, go through this list: tick off what the merge already fixed and delete it.

Severity: 🔴 broken / visible to players · 🟠 wrong but works around it · 🟡 polish / tech debt

## Bugs

- [ ] 🔴 **Monster textures fail to import.**
  - **Problem:** `Assets/mobs/enemies/Monster37|38/ShaderTexture/Monster3x_01.png` and `Assets/mobs/bosses/Boss1/ShaderTexture/Monster39_01.png` are WebP images with a `.png` extension. Unity can't read them ("File could not be read"), so those monsters render without their texture.
  - **Fix:** convert them to real PNG/TGA. They're stored in Git LFS.
- [ ] 🟠 **Animals blame the player for all damage.** Player weapons don't pass a damage source, so an animal hit by a monster's fireball turns on the player. Pass `gameObject` as the source in `WeaponSystem`, `ProjectileHit` and `FistsController`.
- [ ] 🟠 **Melee goes through walls.** Melee and fist hits aren't blocked by cover (noted in the WeaponSystem README).
- [ ] 🟡 **`K_Testing` has 2 missing Synty prefabs** (`SM_Env_Bridge_Underside_01`, `SM_Bld_Shop_06`). Synty packs are git-ignored, so the scene breaks for anyone without them locally. Remove them or share the pack.
- [ ] 🟡 **Camera isn't tagged `MainCamera`** (the `Player` prefab's `MainCamera` is *Untagged*). `Camera.main` returns null. Nothing uses it today, but third-party scripts and future code will.
- [ ] 🟡 **Input Manager deprecation warning.** *Active Input Handling* is set to **Both**, but the game uses the Input System. Switch to *Input System Package (New)* after checking nothing reads the old `Input.*` API.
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

- [ ] 🟠 **Melee devil death.** `Monster38_Shooter` now plays `Monster38_Die01` on death. `Monster37_Melee` still uses the stagger-and-sink; give it a death clip if one fits its rig.
- [ ] 🟠 **Animals have no attack, hurt or death clips.** Their animators only have walk/run. An attacking bear or wolf just charges. Animals without a death clip tip over.
- [ ] 🟠 **No bear or wolf models yet.** Tiger can stand in. Get them from the same pack (ithappy), or build them in Blender from the Tiger.
- [ ] 🟡 **The animal palette texture is watermarked.** `Assets/mobs/animals/_Shared/Textures/Animal.png` has an "ithappy" watermark (free pack). It could show on large gradient areas of new models. The paid pack has a clean one.
- [ ] 🟡 **`Monster38_AC.controller` is an unused preview chain.** Monster38's other generic clips (Attack01-03, Idle, Run, Walk) are unused, but they can be played the same way as the death clip (on the model's own Animator).

## Enemy / creature system follow-ups

- [ ] 🟠 **Attack telegraphs are thin outlines.** From first person, a circle under you mostly shows its edge. A filled, fading ground decal would read better.
- [ ] 🟠 **Group balance.** Three melee devils took the player from 100 to 26 HP in about 5 s of standing still. On the Island, the devil (2.2× damage) followed by the giant's charge killed a full-health player. Tune after real playtests.
- [ ] 🟡 **Island NavMesh.**
  - **Settings:** baked with 0.4 m voxels, inside a box around the terrain, with the Water layer excluded.
  - **Size:** a full-detail bake picked up the far ocean and horizon meshes and produced a **181 MB** file. GitHub rejects files over 100 MB, so keep the box and voxel settings.
  - **Re-bake** when the terrain or paths change. Gaps narrower than about 1 m may be closed.
- [ ] 🟡 **The giant is placed 13 m above the ground.** It drops into place at play start, as it always has. Lower it to the ground in the scene if the drop is ever visible.
- [ ] 🟡 **`K_Testing` has no NavMesh.** Its enemies walk straight at the player. Bake one if that scene is still used.
- [ ] 🟡 **Jumping doesn't dodge slams.** Hit areas only check ±3.5 m of height (scaled with the enemy).
- [ ] 🟡 **Animals have no NavMesh pathing.** They steer with short probes and can get stuck in concave obstacles or dense forest.

## Weapons / player

- [ ] 🟡 **The interact key is hard-coded to E** in `WeaponSystem.HandleKeyboard`, and the prompt text says "E".
- [ ] 🟡 **Player body doesn't animate when attacking.**

## Planned work

- [ ] **Damage screen (red/bloody overlay when hurt), connected to the health bar.** The hook is ready:
  - subscribe to `Player.Damaged`, which carries the amount after defense, the hit direction and the attacker;
  - read `Player.CurrentHealth` / `MaxHealth` for a low-health pulse;
  - see `Assets/systems/EnemySystem/PlayerHitFeedback.cs` for an example subscriber;
  - scale it by `amount / MaxHealth` like the camera kick does, and optionally show a directional edge using the hit direction.
- [ ] **Camera shake setting:** expose `CameraShake.GlobalIntensity` (0-1) as a Settings slider for players sensitive to motion.
- [ ] **Bear / wolf / chicken species data** (suggested values are in `Assets/systems/CreatureSystem/README.md`).
- [ ] **Playtest suite** (`Assets/Tests`, `HARVEST_PLAYTEST` define): the old-AI pressure checks were removed, so new-AI pressure checks (wind-up, telegraph, cover) could be added if wanted.
