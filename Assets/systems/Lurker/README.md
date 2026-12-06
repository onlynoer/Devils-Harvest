# The Lurker

A night boss that **hunts** rather than fights. It arrives before dark, out of sight, and stalks the player:
watching from a distance, leaving sounds behind them, peeking from the edge of their view, and vanishing whenever
it's looked at. Every so often it ambushes from behind, lands a couple of brutal hits and melts away again.

| File | What it does |
|---|---|
| `LurkerStalker.cs` | The hunting behaviour, on the Lurker prefab next to `EnemyBrain`. |
| `LurkerDirector.cs` | Brings the Lurker into a scene (day clock on the Island, a delay in test scenes). |
| `mobs/bosses/Lurker/` | Prefab, data, profile, moves, animator, material. |
| `Audio/Lurker/` | Spook sounds (generated): twig snap, distant howl, stinger, vanish, close breath, dread drone, heartbeat. |
| `Resources/Creature Bodies/Lurker Body.asset` | Its carried body (25 meat). |

## How it behaves

`LurkerStalker` switches between these modes:

| Mode | What happens |
|---|---|
| **Hidden** | Gone: renderers and CharacterController off. Spooks keep playing. |
| **Stalking** | Visible, 26–42 m from the player (about a third closer at full night), behind or beside them and out of their view. It creeps to a new spot every 7–14 s. |
| **Peeking** | Appears just inside the edge of the screen, 22–34 m away, and stares. Turn to look and it vanishes with a stinger. |
| **Ambush** | Appears about 13 m behind the player, plays a stinger and a roar (sometimes skipped at night), and the camera shakes. |
| **Striking** | `EnemyBrain` takes over and fights relentlessly. |
| **Retreating** | Runs off and vanishes once out of view, or after 2–3.5 s anyway. |

**Vanishing.** When it vanishes, it flickers in and out, puffs dark smoke and plays a whoosh, then it's gone. Any of these makes it vanish:
- The player looks at it for about 0.7 s (less at night; dead centre of the screen counts more than the corner of the eye).
- The player comes within 12 m.
- The player hits it while it's stalking. Sometimes it charges instead (`provokeChance`).

**Spooks**, every 10–22 s (faster at night):
- a twig snapping behind the player;
- heavy footsteps circling closer, then stopping dead;
- breathing right behind their head (only while it's hidden);
- a howl from somewhere out there;
- a peek.

**Dread.** Two 2D loops play only for the player. A low drone is always faintly there and swells as the Lurker gets close. A heartbeat kicks in when it's near, and both peak during a strike.

**A strike ends** when the first of these happens:
- it lands `hitsBeforeRetreat` (2) hits;
- it takes `retreatAfterDamage` (15%) of its max health;
- `strikeTime` (14 s) runs out.

Strikes come every 50–80 s at dusk and every 22–40 s at full night.

## The fight

520 HP and defense 6. It's 2.8 m tall (MonsterMutant 7 skin 4 at a scale of 1.35), with glowing red eyes.

| Move | Animation | Damage | Notes |
|---|---|---|---|
| Rake | attack1 | 24 | Quick swipe; 45% chance to follow with Gore (28). |
| Maul | attack2 | 18 + 22 | Two hits, steps in. |
| Lash | attack5 | 32 | Wide 170° sweep, cone telegraph, heavy knockback. |
| Crush | attack4 | 45 | Overhead slam, circle telegraph, can't be interrupted. |
| Pounce | jump | 34 | Leaps 3.5–8.5 m onto you, lane telegraph. |

Below 40% health it roars and becomes **Frenzied**: 20% faster, 20% more damage and quicker recovery. A hit that breaks its poise (70 damage within 3 s) staggers it.

## Setting it up

- **Island:** add a `LurkerDirector` to the scene and assign `The Lurker` prefab.
  - It arrives at day fraction `arriveAtDayFraction` (0.44); dusk begins at about 0.52.
  - Its `Aggression` follows `FirstQuotaDay.Night`, from 0.15 at dusk to 1 at full night.
- **Test scenes** (no day clock): it arrives after `spawnDelay` and uses `testAggression`. N_Testing has a `Lurker Director` (3 s delay, aggression 0.5).
- **Forcing a strike:** right-click the `LurkerStalker` component and choose **Strike Now**, or call `StrikeNow()`.
- **Spawning from code:** `LurkerDirector.Spawn()` brings it in on demand.
- **Debugging:** turn on `logDecisions` to log its mode changes.

The animator (`LurkerAnimator.controller`) uses looping copies of the pack's idle, walk and run clips. The pack itself is untouched.
