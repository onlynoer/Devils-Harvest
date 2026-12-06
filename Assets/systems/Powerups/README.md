# Powerups

Timed boosts that come as **drinks** (for example, faster movement for a few seconds).

How it plays:
1. **Pick it up.** A bottle floats and spins in the world. Look at it and press **E**, and it goes into the hotbar like any item.
2. **Hold it.** Select its slot and the bottle shows in your hand, instead of the fists.
3. **Drink it.** Hold **E**. The bottle is raised to your mouth, the cork pops, and it tips back while you gulp. The prompt's bar fills as you drink. Let go early and it's lowered again, and the drink starts over.
4. **Done.** The bottle is gone and the powerup starts.
- If you're looking at something you can pick up, E picks that up instead of drinking.
- Bottles can be dropped and picked up again like weapons.
- Potions in the hotbar are saved with the game.

| Item | Model | Effect |
|---|---|---|
| **Speed Potion** (`Resources/Consumables/Speed Potion`) | Test tube (`Art/Prefabs/SM_Icon_Potion_01`) | Speed Boost: move speed ×1.6 for 5 s |
| **Jump Brew** (`Resources/Consumables/Jump Brew`) | Green bottle (`Art/Prefabs/SM_Item_Potion_03`) | High Jump: jump height ×5 for 8 s |
| **Healing Draught** (`Resources/Consumables/Healing Draught`) | Red bottle (`Art/Prefabs/SM_Item_Potion_01`) | Regeneration: health regen ×6 (18 HP/s) for 6 s, starting at once |

| Script | What it does |
|---|---|
| `PowerupData.cs` | Powerup asset: name, icon, color, duration, stat modifiers, collect/expire sounds. Also the `PowerupStat` enum. |
| `ConsumableItem.cs` | Hotbar item for a drink: its powerup (**Effect**), **Drink Time**, held pose and size, mouth position and tilt, size when dropped, and cork/gulp sounds. |
| `ConsumableDrinker.cs` | On the player (added automatically by WeaponSystem). Shows the selected drink in the hand and plays the drinking animation while E is held. |
| `PlayerPowerups.cs` | On the player (added automatically). Tracks active powerups and timers; `GetMultiplier(stat)`. |
| `PowerupPickup.cs` | The bottle in the world: press E to take its item. Spins/bobs, optional respawn, optional exploration cache (`cacheId`, `cachedMeat`). |
| `Editor/PowerupExamplesMenu.cs` | **Tools ▸ Powerups ▸ Create Example Powerups** makes Speed Boost and High Jump in `Data/`. |

## Make a new drink
1. **Effect:** **Create ▸ Powerups ▸ Powerup Data**. Set its **Duration** and add **Modifiers**, for example Move Speed ×1.5. A multiplier of 1 means no change, and 2 means double. One powerup can boost several stats.
2. **Item:** **Create ▸ Powerups ▸ Consumable Item** in `Assets/Resources/Consumables/`. It must be in that folder, or saved games can't find it.
   - Set its **Item Name** and **Item Prefab** (the model; use one from `Art/Prefabs/`).
   - Set its **Effect** to the asset from step 1.
   - Copy the sounds from an existing drink.
   - **Held Height** sets the size in the hand, whatever the model's own size. **Held Position / Rotation** move it, and they update live in Play Mode.
3. **World pickup:** duplicate `Prefabs/Powerup - Speed Boost` and swap its **Item** and **Model** child. **Respawn Time** 0 means it can be taken once; any other value brings it back after that many seconds.

## Art
The bottle models, their materials and textures live in `Art/`. They were moved out of `AssetPacks/SyntyStudios` (which isn't committed), keeping their GUIDs, so the project keeps working without that pack.
- If you ever re-import those Synty packs, Unity may complain that these GUIDs already exist. Keep the copies in `Art/`.

## Rules
- **Same powerup again:** drinking a powerup that's already running restarts its timer. It doesn't stack.
- **Different powerups:** they stack by multiplying. Two ×1.5 speed boosts make ×2.25.
- **Pausing:** timers pause with the game.
- **Dying:** clears every active powerup.
- **Sounds:** they play through the **SFX** volume slider.

## Stats and where they're applied
| Stat | Applied in | Notes |
|---|---|---|
| `MoveSpeed` | `PlayerMovement` | Multiplies walk and sprint speed. |
| `JumpHeight` | `PlayerMovement` | Multiplies jump *height*: ×2 jumps twice as high. |
| `Damage` | `WeaponSystem` | Multiplies all weapon and fist damage, on top of the PlayerData damage amplifier. |
| `HealthRegen` | `Player` | Multiplies health regeneration (3 HP/s normally). While boosted, it also skips the 7 s wait after a hit. |

## Add a new stat
1. Add it to the `PowerupStat` enum in `PowerupData.cs`. Add it at the **end**: assets store stats as numbers, so inserting in the middle changes existing assets.
2. In the script that uses the stat, multiply by `PlayerPowerups.For(gameObject).GetMultiplier(PowerupStat.YourStat)`. Cache the `PlayerPowerups` reference in `Start`.

A non-stat effect (like a shield or healing) can watch `PlayerPowerups.Started` and `Ended` and check `data`. For a HUD timer, read `ActivePowerups`: each entry has `data`, `Remaining` and `Fraction`.

## HUD
Active powerups appear to the right of the hotbar: an icon with the time left under it, one box per powerup, side by side.
- **Where it lives:** `Inventory HUD Canvas ▸ Powerup HUD`, driven by `Assets/UI/hud/PowerupHud.cs` and `PowerupIndicator.cs`.
- **Restyling:** edit the `PowerupIndicatorTemplate` child; every indicator is a copy of it. It stays visible in the editor as a preview and hides when the game starts.
- **Icons:** set each powerup's **Icon** sprite. If a powerup has no icon, its box shows the powerup's **Color** with the first letter of its name.
- **Timer:** under 10 s the time shows tenths (4.2s), and under 2 s it turns red. Both thresholds are on the template's `PowerupIndicator`.
