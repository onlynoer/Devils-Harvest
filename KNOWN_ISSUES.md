# Known Issues & Fix List

Things that need fixing or finishing, across the whole project. **After merging `victor-beta-playtest-feedback`** (or any other branch), go through this list: tick off what the merge already fixed and delete it.

Severity: 🔴 broken / visible to players · 🟠 wrong but works around it · 🟡 polish / tech debt

## Bugs

- [ ] 🔴 **Sprint does nothing.**
  - **Problem:** `PlayerMovement` (`Assets/mobs/player/Player Movement Script.cs`, around line 88) computes a local `isSprinting` but never assigns it to the `IsSprinting` property. Sprint never speeds the player up, and animals never use their larger *Sprint Notice Radius*.
  - **Fix:** add `IsSprinting = isSprinting;` after that line.
- [ ] 🔴 **Enemies in `DevilsHarvest_Island` probably don't react to the player.**
  - **Problem:** the **Player** field on its `BossAI`, `MonsterAI` and `FireShooterAI` is empty. `BossAI` and `FireShooterAI` stop entirely without it, and `MonsterAI` only wanders.
  - **Fix:** migrate them to `EnemyBrain`, which finds the player itself (see *Planned work*), or assign the field.
- [ ] 🔴 **Monster textures fail to import.**
  - **Problem:** `Assets/mobs/enemies/Monster37|38|39/ShaderTexture/Monster3x_01.png` are WebP images with a `.png` extension. Unity can't read them ("File could not be read"), so those monsters render without their texture.
  - **Fix:** convert them to real PNG/TGA. They're stored in Git LFS.
- [ ] 🟠 **Odd boss settings in the Island scene.**
  - **Problem:** its `BossAI` has *Detection Range* 80 but *Lose Target Range* 11, and *Run Speed* 20.
  - **Fix:** moot once the boss is migrated to `Boss1Profile`.
- [ ] 🟠 **Animals blame the player for all damage.** Player weapons don't pass a damage source, so an animal hit by a monster's fireball turns on the player. Pass `gameObject` as the source in `WeaponSystem`, `ProjectileHit` and `FistsController`.
- [ ] 🟠 **Melee goes through walls.** Melee and fist hits aren't blocked by cover (noted in the WeaponSystem README).
- [ ] 🟡 **Camera isn't tagged `MainCamera`** (`Mercenary_Swordsman/MainCamera` is *Untagged*). `Camera.main` returns null. Nothing uses it today, but third-party scripts and future code will.
- [ ] 🟡 **Input Manager deprecation warning.** *Active Input Handling* is set to **Both**, but the game uses the Input System. Switch to *Input System Package (New)* after checking nothing reads the old `Input.*` API.
- [ ] 🟡 **Rig warnings.** "Copied Avatar Rig Configuration mis-match" (about 1.15 mm on the upper legs) on one of the humanoid imports. Harmless.

## Content gaps

- [ ] 🟠 **No death animations.** Enemies use the `Stagger` pose and sink into the ground; animals vanish instantly.
- [ ] 🟠 **Animals have no attack, hurt or death clips.** Their animators only have walk/run. An attacking bear or wolf just charges.
- [ ] 🟠 **No bear or wolf models yet.** Tiger can stand in. Get them from the same pack (ithappy), or build them in Blender from the Tiger.
- [ ] 🟡 **The animal palette texture is watermarked.** `Assets/mobs/animals/_Shared/Textures/Animal.png` has an "ithappy" watermark (free pack). It could show on large gradient areas of new models. The paid pack has a clean one.
- [ ] 🟡 **`Monster38_AC.controller` is a preview chain,** not a game controller. It plays every clip in a row (attacks → idle → run → walk → die). Monster38's own clips (Attack01-03, Die01-03, Idle, Run, Walk) are unused and could give real monster animations and deaths. They're **generic**, not humanoid, so they can't go straight into the humanoid `MonsterAnimator`. Re-import them as Humanoid with Monster38's avatar, or give Monster38 its own generic controller.

## Enemy / creature system follow-ups

- [ ] 🟠 **Attack telegraphs are thin outlines.** From first person, a circle under you mostly shows its edge. A filled, fading ground decal would read better.
- [ ] 🟠 **Group balance.** Three melee devils took the player from 100 to 26 HP in about 5 s of standing still. Tune damage, *Max Attackers At Once* or *Time Between Moves* after real playtests.
- [ ] 🟡 **Bare monster prefabs.** `Monster37_01` / `Monster38_01` / `bosses/Boss1/Prefab/Monster39_01` have no AI or components. Drag in the variants **`Monster37_Melee` / `Monster38_Shooter` / `Monster39_Boss`** instead.
- [ ] 🟡 **Embed on other scenes' players.** `PlayerHitFeedback` and `CameraShake` are embedded on the `N_Testing` player. In other scenes they're still added at scene load by a fallback. Add them to those players during the post-merge scene pass.
- [ ] 🟡 **Jumping doesn't dodge slams.** Hit areas only check ±3.5 m of height.
- [ ] 🟠 **Delete the legacy enemy AI after the merge.** `BossAI`, `MonsterAI` and `FireShooterAI` are still used by 3 enemies each in `DevilsHarvest_Island` and `K_Testing`. Swap those for `Monster39_Boss` / `Monster37_Melee` / `Monster38_Shooter`, then delete the three scripts. `CreatureAudio` and `Creature` also lose their `BossAI` / `MonsterAI` references at that point.
- [ ] 🟡 **Most prefabs are just models.** The player (`Mercenary_Swordsman`), the deer and the original monster prefabs get all their components (Player, Creature, AI, audio...) added inside each scene, so every scene copy differs and fixes must be repeated per scene. Moving those components into the prefabs (or prefab variants) would make scenes consistent. Do it after the merge, since the scenes are likely to conflict.
- [ ] 🟡 **Animals have no NavMesh.** They steer with short probes and can get stuck in concave obstacles or dense forest.
- [ ] 🟡 **`K_Testing` still uses the legacy `BossAI`, `MonsterAI` and `FireShooterAI`.** Migrate it, or leave it to its owner.
- [ ] 🟡 **Test settings left on.** In `N_Testing`, the deer has **Force Secret Index = 0** (it always spawns armed). Set it to `-1` when done.

## Weapons / player

- [ ] 🟡 **The interact key is hard-coded to E** in `WeaponSystem.HandleKeyboard`, and the prompt text says "E".
- [ ] 🟡 **No reload key or spare ammo.** Weapons only refill from one-use ammo boxes.
- [ ] 🟡 **Player body doesn't animate when attacking.**

## Planned work

- [ ] **Damage screen (red/bloody overlay when hurt), connected to the health bar.** Do it after the merge, since the health bar may change there. The hook is ready:
  - subscribe to `Player.Damaged`, which carries the amount after defense, the hit direction and the attacker;
  - read `Player.CurrentHealth` / `MaxHealth` for a low-health pulse;
  - see `Assets/systems/EnemySystem/PlayerHitFeedback.cs` for an example subscriber;
  - scale it by `amount / MaxHealth` like the camera kick does, and optionally show a directional edge using the hit direction.
- [ ] **Migrate `DevilsHarvest_Island` enemies** to `EnemyBrain`: the boss → `Boss1Profile`, Monster37 (melee) → swap in `Monster37_Melee`, Monster38 (fireball) → swap in `Monster38_Shooter`. Also add a NavMesh Surface (*Render Meshes*) and bake it for the terrain.
- [ ] **Camera shake setting:** expose `CameraShake.GlobalIntensity` (0-1) as a Settings slider for players sensitive to motion.
- [ ] **Bear / wolf / chicken species data** (suggested values are in `Assets/systems/CreatureSystem/README.md`).
