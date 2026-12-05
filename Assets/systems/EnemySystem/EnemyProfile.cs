using System;
using UnityEngine;

/// <summary>
/// Everything about how one kind of enemy senses, moves and fights. Health, defense, sounds and loot stay on the
/// enemy's <see cref="CreatureData"/>; this asset is the behaviour.
/// </summary>
[CreateAssetMenu(fileName = "NewEnemyProfile", menuName = "Creatures/Enemy Profile")]
public class EnemyProfile : ScriptableObject
{
    [Header("Temperament")]
    [Tooltip("On: attacks when it sees the player. Off: passive until hurt or called by an ally " +
             "(it still turns to watch a player who comes within Sense Range x 2).")]
    public bool engageOnSight = true;

    [Header("Senses")]
    [Tooltip("Sees the player within this distance (m).")]
    [Min(0f)] public float sightRange = 20f;
    [Tooltip("Field of view in degrees while not yet fighting. 360 = sees all around.")]
    [Range(10f, 360f)] public float sightAngle = 140f;
    [Tooltip("Always notices the player this close, even behind it or out of sight.")]
    [Min(0f)] public float senseRange = 5f;
    public bool requireLineOfSight = true;
    [Tooltip("Seconds it keeps hunting the last place it saw the player.")]
    [Min(0f)] public float memory = 5f;
    [Tooltip("Gives up when the player is this far away.")]
    [Min(1f)] public float giveUpDistance = 40f;
    [Tooltip("Gives up when this far from where it spawned.")]
    [Min(1f)] public float leashRadius = 60f;
    [Tooltip("When it starts fighting, other enemies this close join in. 0 = off.")]
    [Min(0f)] public float alertAlliesRadius = 0f;

    [Header("Movement")]
    [Min(0f)] public float walkSpeed = 2f;
    [Min(0f)] public float runSpeed = 5f;
    [Tooltip("Runs while the gap to the player is larger than this, walks when closer.")]
    [Min(0f)] public float runBeyond = 5f;
    [Tooltip("Degrees per second.")]
    [Min(1f)] public float turnSpeed = 360f;
    [Tooltip("How quickly it reaches full speed (m/s²).")]
    [Min(.1f)] public float acceleration = 20f;
    [Tooltip("Wanders within this distance of its spawn point while calm.")]
    [Min(0f)] public float wanderRadius = 10f;
    public Vector2 idleTime = new Vector2(2f, 5f);
    public Vector2 wanderTime = new Vector2(3f, 7f);

    [Header("Fighting")]
    [Tooltip("Multiplies the damage of every move (melee hits and projectiles), e.g. a tougher variant of the same monster.")]
    [Min(0f)] public float damageMultiplier = 1f;
    [Tooltip("Random pause after each move before picking the next one (seconds, min/max).")]
    public Vector2 timeBetweenMoves = new Vector2(.5f, 1.2f);
    [Tooltip("Gap it tries to keep (min/max). 0/0 = close in to the range of its moves (melee).")]
    public Vector2 preferredRange = Vector2.zero;
    [Tooltip("Circles sideways while waiting inside its preferred range.")]
    public bool strafe = false;
    [Tooltip("Melee groups spread around the target this many degrees apart instead of queuing up. 0 = off.")]
    [Range(0f, 120f)] public float surroundSpacing = 0f;
    [Tooltip("Most melee enemies (of any type) allowed to attack the same target at once; the rest wait their turn. 0 = no limit.")]
    [Min(0)] public int maxAttackersAtOnce = 0;
    public EnemyMove[] moves = new EnemyMove[0];

    [Header("Phases (e.g. enrage)")]
    [Tooltip("Entered when health drops to each threshold, highest first.")]
    public EnemyPhase[] phases = new EnemyPhase[0];

    [Header("Stagger")]
    [Tooltip("Damage within Poise Window that interrupts it. 0 = can't be staggered.")]
    [Min(0f)] public float poise = 30f;
    [Min(.1f)] public float poiseWindow = 3f;
    public string staggerState = "";
    [Min(0f)] public float staggerDuration = .8f;
    [Tooltip("Seconds after a stagger before it can be staggered again.")]
    [Min(0f)] public float staggerImmunity = 4f;

    [Header("Death")]
    [Tooltip("Animator state played on death. Empty = none.")]
    public string deathState = "";
    [Tooltip("Seconds the body stays before it is removed.")]
    [Min(0f)] public float corpseDuration = 0f;
    [Tooltip("Sinks into the ground while the body stays.")]
    public bool sinkCorpse = true;

    [Header("Animator")]
    [Tooltip("Float parameter for the walk/run blend (0 idle, 0.5 walk, 1 run).")]
    public string speedParameter = "Speed";
    [Tooltip("State to return to after a move, e.g. the movement blend tree.")]
    public string locomotionState = "Movement";

    [Header("Attack Sounds")]
    [Tooltip("Whoosh when a melee move swings (charges and casts don't use it).")]
    public SoundEffect swingSound = new SoundEffect();
    [Tooltip("Thud where a hit lands. Heavy ground hits (Camera Shake 0.3+) also play it when they miss.")]
    public SoundEffect impactSound = new SoundEffect();
    [Tooltip("Pitch multiplier for both. Below 1 makes them sound bigger and heavier.")]
    [Range(.3f, 2f)] public float attackSoundPitch = 1f;

    [Header("Presence")]
    [Tooltip("Screen shake per stride while running near the player (0-1). Makes big enemies feel heavy.")]
    [Range(0f, 1f)] public float footstepShake = 0f;
    [Min(.1f)] public float strideLength = 2f;
    [Tooltip("Colour of the ground warnings.")]
    public Color telegraphColor = new Color(1f, .15f, .05f, .85f);
}

/// <summary>A stage of the fight that starts when health falls to <see cref="healthFraction"/>.</summary>
[Serializable]
public sealed class EnemyPhase
{
    public string label = "Enraged";
    [Tooltip("Starts when health falls to this fraction.")]
    [Range(0f, 1f)] public float healthFraction = .5f;
    [Min(.1f)] public float speedMultiplier = 1.25f;
    [Min(0f)] public float damageMultiplier = 1.25f;
    [Tooltip("Multiplies Time Between Moves and move cooldowns. Lower = attacks more often.")]
    [Min(.1f)] public float recoveryMultiplier = .7f;
    [Tooltip("Multiplies every move's animation speed (and shortens its timings to match).")]
    [Min(.1f)] public float animationSpeedMultiplier = 1.1f;

    [Header("Transition")]
    [Tooltip("Animator state played when the phase starts, e.g. a roar. Empty = none.")]
    public string transitionState = "";
    [Min(.05f)] public float transitionAnimationSpeed = 1f;
    [Tooltip("Seconds the transition lasts (it can't be hurt-interrupted during it).")]
    [Min(0f)] public float transitionDuration = 2f;
    [Range(0f, 1f)] public float cameraShake = .5f;
    [Tooltip("Played when the phase starts. Empty = the creature's Warning sound.")]
    public AudioClip sound;
}
