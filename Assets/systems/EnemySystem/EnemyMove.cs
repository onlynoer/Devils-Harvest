using System;
using UnityEngine;

/// <summary>
/// One attack an enemy can perform: when it may be picked, which Animator state plays, when and where it hits,
/// how the enemy moves during it, and how it is telegraphed. Shared between enemies (one asset per move).
///
/// Timeline of a move (all times in real seconds):
///   [ wind-up ]  stands still, turns toward the target, telegraph shown
///   [ active  ]  Animator State plays; Hits land at their Time (measured from the start of this phase)
///   ends at Duration, then the enemy recovers for the profile's Time Between Moves.
/// </summary>
[CreateAssetMenu(fileName = "NewEnemyMove", menuName = "Creatures/Enemy Move")]
public class EnemyMove : ScriptableObject
{
    public enum HitShape { Circle, Cone }
    public enum TelegraphShape { None, Circle, Cone, Lane }

    [Header("When it's used")]
    [Tooltip("Gap to the target (body edge to body edge) at which this move can start.")]
    [Min(0f)] public float minRange = 0f;
    [Min(0f)] public float maxRange = 2.5f;
    [Tooltip("Relative chance against the other usable moves.")]
    [Min(0f)] public float weight = 1f;
    [Tooltip("Seconds before this move can be picked again.")]
    [Min(0f)] public float cooldown = 3f;
    [Tooltip("Only available from this phase on. 0 = always, 1 = after the first phase change (e.g. enraged).")]
    [Min(0)] public int minPhase = 0;
    public bool requireLineOfSight = true;

    [Header("Animation")]
    [Tooltip("Animator state played when the move becomes active (must exist on the enemy's controller).")]
    public string animatorState = "";
    [Tooltip("Optional state played during the wind-up. Empty = keep the current pose.")]
    public string windupState = "";
    [Min(.05f)] public float animationSpeed = 1f;
    [Min(0f)] public float crossFade = .12f;

    [Header("Timing")]
    [Tooltip("Seconds standing still and aiming before the animation starts. This is the player's warning.")]
    [Min(0f)] public float windup = 0f;
    [Tooltip("Seconds from the start of the active phase until the move is over.")]
    [Min(.05f)] public float duration = 1.5f;
    [Tooltip("Keeps turning toward the target until this many seconds into the active phase, then commits.")]
    [Min(0f)] public float trackUntil = .3f;
    [Tooltip("Can poise damage interrupt it? Turn off for big committed attacks.")]
    public bool interruptible = true;

    [Header("Hits")]
    public EnemyHit[] hits = { new EnemyHit() };

    [Header("Lunge (step forward during the active phase)")]
    [Min(0f)] public float lungeStart = 0f;
    [Min(0f)] public float lungeEnd = 0f;
    [Min(0f)] public float lungeSpeed = 0f;

    [Header("Charge (rush in a straight line; Hits land on contact)")]
    public bool isCharge = false;
    [Min(0f)] public float chargeSpeed = 14f;
    [Tooltip("Longest the charge lasts, in seconds. Lane telegraph length = speed x this.")]
    [Min(0f)] public float chargeTime = 1.2f;
    [Tooltip("Seconds the enemy is stunned if the charge slams into a wall. 0 = no stun.")]
    [Min(0f)] public float wallStun = 1.5f;

    [Header("Projectile")]
    public GameObject projectilePrefab;
    [Tooltip("Child transform the projectile leaves from. Empty = in front of the chest.")]
    public string projectileSpawn = "";
    [Tooltip("Seconds into the active phase when it fires.")]
    [Min(0f)] public float fireTime = 0f;
    [Min(1)] public int projectileCount = 1;
    [Range(0f, 45f)] public float spreadDegrees = 0f;
    [Min(0f)] public float projectileSpeed = 15f;
    [Min(0f)] public float projectileDamage = 10f;
    [Tooltip("Aims ahead of a moving target. 0 = at where it is now, 1 = exactly where it will be.")]
    [Range(0f, 1f)] public float leadTarget = 0f;

    [Header("Group")]
    [Tooltip("After any enemy uses this move, no other enemy can start it for this many seconds (spreads out volleys).")]
    [Min(0f)] public float groupSpacing = 0f;

    [Header("Telegraph")]
    [Tooltip("Ground warning shown from the start until the first hit. Uses the first Hit's size (Lane = the charge path).")]
    public TelegraphShape telegraph = TelegraphShape.None;
    [Tooltip("Child object shown during the wind-up, e.g. a glowing fireball in the hand.")]
    public string castCue = "";

    [Header("Follow-up (combos)")]
    [Tooltip("Move chained straight after this one, if the target is still in its range.")]
    public EnemyMove followUp;
    [Range(0f, 1f)] public float followUpChance = .6f;

    [Header("Sound")]
    [Tooltip("Played when the move starts. Empty = the creature's Attack sound.")]
    public AudioClip sound;
}

/// <summary>One damage moment within a move.</summary>
[Serializable]
public sealed class EnemyHit
{
    [Tooltip("Seconds into the active phase. Ignored for charges (they hit on contact).")]
    [Min(0f)] public float time = .5f;
    [Min(0f)] public float damage = 10f;
    public EnemyMove.HitShape shape = EnemyMove.HitShape.Cone;
    [Tooltip("Circle: radius of the hit area. Cone: how far it reaches past the offset point.")]
    [Min(.1f)] public float radius = 2.5f;
    [Tooltip("Cone only: width in degrees.")]
    [Range(10f, 360f)] public float angle = 120f;
    [Tooltip("How far in front of the enemy the hit area is centred.")]
    public float forwardOffset = 1f;
    [Tooltip("Horizontal shove applied to the player (m/s).")]
    [Min(0f)] public float knockback = 0f;
    [Tooltip("Upward pop applied to the player (m/s).")]
    [Min(0f)] public float knockUp = 0f;
    [Tooltip("Screen shake at the impact point (0-1), whether or not it hits.")]
    [Range(0f, 1f)] public float cameraShake = 0f;
}
