using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

/// <summary>
/// AI for monsters and bosses. Behaviour comes from an <see cref="EnemyProfile"/> (senses, movement, moves,
/// phases, stagger) and health/sounds/loot from the <see cref="Creature"/>'s CreatureData.
///
/// States: Idle / Wander (calm) → Chase (closing in, strafing or keeping range) → Move (performing an attack)
///         → back to Chase. Search (lost sight, checking the last known spot), Return (gave up, walking home),
///         Stagger (interrupted by damage or a wall), PhaseShift (e.g. enrage roar), Dead.
/// </summary>
[RequireComponent(typeof(Creature))]
[RequireComponent(typeof(EnemyMotor))]
[DisallowMultipleComponent]
public sealed class EnemyBrain : MonoBehaviour, ICombatBrain
{
    public enum State { Idle, Wander, Chase, Search, Move, Stagger, PhaseShift, Return, Dead }

    private static readonly List<EnemyBrain> Active = new List<EnemyBrain>();
    private static readonly List<EnemyMove> Candidates = new List<EnemyMove>();
    private static readonly Collider[] Overlap = new Collider[48];
    /// <summary>When each move may next be started by anyone (Group Spacing).</summary>
    private static readonly Dictionary<EnemyMove, float> GroupReady = new Dictionary<EnemyMove, float>();

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetRegistry()
    {
        Active.Clear();
        GroupReady.Clear();
    }

    public EnemyProfile profile;
    [Tooltip("Who to fight. Empty = the player.")]
    public Transform target;
    [Tooltip("Ground warning for telegraphed moves, usually a child of this enemy. Empty = created the first time it's needed.")]
    [SerializeField] private AttackTelegraph telegraph;
    [Tooltip("Print each move, hit, stagger and phase change to the Console (for tuning).")]
    public bool logDecisions;

    private Creature creature;
    private CreatureData data;
    private EnemyMotor motor;
    private Animator animator;
    private IDamageable targetHealth;
    private Collider[] ownColliders;
    private readonly Dictionary<string, Transform> children = new Dictionary<string, Transform>();
    private readonly HashSet<string> missingStates = new HashSet<string>();
    private readonly Dictionary<EnemyMove, float> readyAt = new Dictionary<EnemyMove, float>();
    private readonly HashSet<IDamageable> struck = new HashSet<IDamageable>();
    private readonly Dictionary<Transform, Vector3> cueScales = new Dictionary<Transform, Vector3>();
    private Transform activeCue;

    private Vector3 targetVelocity;
    private Vector3 lastTargetPosition;
    private bool trackingTarget;
    private Vector3 repositionPoint;
    private float repositionAt;

    private State state;
    private float stateTimer;
    private float perceptionTimer;
    private bool canSee;
    private Vector3 lastKnown;
    private float lastSeenTime = -999f;
    private float calmUntil;
    private Vector3 home;
    private Vector3 wanderPoint;
    private bool searchArrived;

    private int phase;
    private EnemyPhase phaseData;
    private int pendingPhase = -1;

    private EnemyMove move;
    private bool moveActive;
    private float moveTime;
    private int hitIndex;
    private bool fired;
    private bool chargeDone;
    private Vector3 chargeDirection;
    private float nextMoveAt;

    private float strafeSide = 1f;
    private float strafeSwitchAt;
    private float poiseDamage;
    private float poiseResetAt;
    private float staggerImmuneUntil;
    private float stepTravel;

    public State CurrentState => state;
    public int Phase => phase;
    public EnemyMove CurrentMove => move;
    public bool IsEngaged => state == State.Chase || state == State.Search || state == State.Move ||
                             state == State.Stagger || state == State.PhaseShift;
    public float AlertRange => profile != null ? profile.sightRange : 0f;

    private float Tempo => phaseData != null ? phaseData.animationSpeedMultiplier : 1f;
    private float DamageMultiplier => profile.damageMultiplier * (phaseData != null ? phaseData.damageMultiplier : 1f);
    /// <summary>
    /// The enemy's scale. Move ranges, hit areas, telegraphs and lunge/charge distances are authored for scale 1
    /// and grow with it, so a 4x giant reaches and smashes like a giant with the same moves.
    /// </summary>
    private float Size => Mathf.Max(.01f, transform.lossyScale.x);
    private float RecoveryMultiplier => phaseData != null ? phaseData.recoveryMultiplier : 1f;
    private bool TargetAlive => target != null && (targetHealth == null || targetHealth.IsAlive);

    // ------------------------------------------------------------------ Setup

    private void Awake()
    {
        creature = GetComponent<Creature>();
        motor = GetComponent<EnemyMotor>();
        animator = GetComponent<Animator>();
        ownColliders = GetComponentsInChildren<Collider>(true);
    }

    private void OnEnable()
    {
        Active.Add(this);
        creature.Damaged += OnDamaged;
        creature.Died += OnDied;
    }

    private void OnDisable()
    {
        Active.Remove(this);
        creature.Damaged -= OnDamaged;
        creature.Died -= OnDied;
        if (telegraph != null) telegraph.Hide();
    }

    private void OnDestroy()
    {
        // A runtime-created telegraph lives at the scene root; an embedded one goes with this object anyway.
        if (telegraph != null && !telegraph.transform.IsChildOf(transform)) Destroy(telegraph.gameObject);
    }

    /// <summary>Editor setup: assigns the embedded telegraph.</summary>
    public void SetTelegraph(AttackTelegraph embedded) => telegraph = embedded;

    private void Start()
    {
        if (profile == null)
        {
            Debug.LogWarning(name + ": EnemyBrain has no Enemy Profile and will do nothing.", this);
            enabled = false;
            return;
        }

        data = creature.creatureData;
        home = transform.position;

        motor.WalkSpeed = profile.walkSpeed;
        motor.RunSpeed = profile.runSpeed;
        motor.TurnSpeed = profile.turnSpeed;
        motor.Acceleration = profile.acceleration;
        motor.SetAnimatorSpeedParameter(profile.speedParameter);

        if (target == null)
        {
            var player = FindAnyObjectByType<Player>();
            if (player != null) target = player.transform;
        }
        SetTarget(target);

        perceptionTimer = Random.Range(0f, .15f);
        // Don't undo an alert that arrived before Start (e.g. spawned next to a fight and called in the same frame).
        if (state == State.Idle) StartIdle();
    }

    private void SetTarget(Transform newTarget)
    {
        target = newTarget;
        targetHealth = target != null ? target.GetComponentInParent<IDamageable>() : null;
    }

    // ------------------------------------------------------------------ Main loop

    private void Update()
    {
        if (state == State.Dead) return;
        float deltaTime = Time.deltaTime;
        TrackTargetVelocity(deltaTime);

        perceptionTimer -= deltaTime;
        if (perceptionTimer <= 0f)
        {
            perceptionTimer = .15f;
            Perceive();
        }

        switch (state)
        {
            case State.Idle: UpdateIdle(deltaTime); break;
            case State.Wander: UpdateWander(deltaTime); break;
            case State.Chase: UpdateChase(); break;
            case State.Search: UpdateSearch(deltaTime); break;
            case State.Move: UpdateMove(deltaTime); break;
            case State.Stagger: UpdateStagger(deltaTime); break;
            case State.PhaseShift: UpdatePhaseShift(deltaTime); break;
            case State.Return: UpdateReturn(); break;
        }

        motor.Step(deltaTime);
        FootstepShake(deltaTime);
    }

    // ------------------------------------------------------------------ Senses

    private void Perceive()
    {
        if (!TargetAlive) { canSee = false; return; }

        Vector3 toTarget = Vector3.ProjectOnPlane(target.position - transform.position, Vector3.up);
        float distance = toTarget.magnitude;
        bool engaged = IsEngaged;

        // A passive enemy notices a player close by from any direction and keeps an eye on them.
        watching = !profile.engageOnSight && !engaged && distance <= profile.senseRange * 2f &&
                   (!profile.requireLineOfSight || HasLineOfSight());

        bool sensed = distance <= profile.senseRange;
        bool inView = distance <= profile.sightRange &&
                      (engaged || profile.sightAngle >= 359f || Vector3.Angle(transform.forward, toTarget) <= profile.sightAngle * .5f) &&
                      (!profile.requireLineOfSight || HasLineOfSight());
        canSee = sensed || inView;
        if (!canSee) return;

        lastKnown = target.position;
        lastSeenTime = Time.time;
        if (!engaged && profile.engageOnSight && Time.time >= calmUntil) Engage(true);
    }

    /// <summary>A passive enemy keeps an eye on a player who comes close, as a warning not to push it.</summary>
    private bool watching;
    private bool Watching => watching && TargetAlive;

    private void TrackTargetVelocity(float deltaTime)
    {
        if (target == null || deltaTime <= 0f) { trackingTarget = false; return; }
        Vector3 position = target.position;
        if (trackingTarget)
            targetVelocity = Vector3.Lerp(targetVelocity, (position - lastTargetPosition) / deltaTime, .25f);
        lastTargetPosition = position;
        trackingTarget = true;
    }

    /// <summary>
    /// Never loses track of its target or gives up the chase (no memory limit, give-up distance or leash).
    /// Used in the Boss Arena, where there's nowhere to escape to.
    /// </summary>
    public bool Relentless { get; set; }

    /// <summary>
    /// Makes this enemy hunt <paramref name="newTarget"/> right now, even a passive one that would wait to be hit
    /// (used for arena waves and bosses woken by an encounter).
    /// </summary>
    public void ForceEngage(Transform newTarget, bool relentless = false)
    {
        if (state == State.Dead || newTarget == null) return;
        if (relentless) Relentless = true;
        SetTarget(newTarget);
        lastKnown = newTarget.position;
        lastSeenTime = Time.time;
        calmUntil = 0f;
        if (!IsEngaged) Engage(false);
    }

    /// <summary>
    /// Breaks off the fight at once: abandons any move in progress, hides the telegraph, forgets the hunt
    /// (including <see cref="Relentless"/>) and goes calm. Used by behaviours that take over between fights,
    /// such as the Lurker slipping away to stalk again.
    /// </summary>
    public void Disengage()
    {
        if (state == State.Dead || profile == null) return;
        if (move != null) EndMove(false);
        Relentless = false;
        canSee = false;
        if (telegraph != null) telegraph.Hide();
        motor.Halt();
        if (animator != null) animator.speed = 1f;
        StartIdle();
        PlayState(profile.locomotionState, .2f, 1f);
    }

    private void Engage(bool alertAllies)
    {
        if (state == State.Dead) return;
        state = State.Chase;
        nextMoveAt = Mathf.Max(nextMoveAt, Time.time + .25f);
        if (data != null && creature.Sounds != null) creature.Sounds.Signal(data.warning);
        if (!alertAllies || profile.alertAlliesRadius <= 0f) return;

        float radiusSquared = profile.alertAlliesRadius * profile.alertAlliesRadius;
        foreach (EnemyBrain other in Active)
        {
            if (other == this || other == null || other.IsEngaged || other.state == State.Dead) continue;
            if ((other.transform.position - transform.position).sqrMagnitude > radiusSquared) continue;
            // Passive enemies only answer their own kind: hitting one devil brings its pack, a shooter spotting you doesn't.
            if (other.profile != null && !other.profile.engageOnSight && other.profile != profile) continue;
            other.SetTarget(target);
            other.lastKnown = lastKnown;
            other.lastSeenTime = Time.time;
            other.Engage(false);
        }
    }

    // ------------------------------------------------------------------ Calm

    private void StartIdle()
    {
        state = State.Idle;
        stateTimer = Random.Range(profile.idleTime.x, Mathf.Max(profile.idleTime.x, profile.idleTime.y));
    }

    private void UpdateIdle(float deltaTime)
    {
        motor.Stop();
        if (Watching) { motor.Face(target.position); return; }
        stateTimer -= deltaTime;
        if (stateTimer > 0f || profile.wanderRadius <= 0f) return;

        Vector2 offset = Random.insideUnitCircle * profile.wanderRadius;
        wanderPoint = home + new Vector3(offset.x, 0f, offset.y);
        state = State.Wander;
        stateTimer = Random.Range(profile.wanderTime.x, Mathf.Max(profile.wanderTime.x, profile.wanderTime.y));
    }

    private void UpdateWander(float deltaTime)
    {
        stateTimer -= deltaTime;
        if (stateTimer <= 0f || FlatDistance(wanderPoint) < 1f || motor.IsStuck || Watching) { StartIdle(); return; }
        motor.MoveTo(wanderPoint, profile.walkSpeed);
    }

    private void StartReturn()
    {
        if (move != null) EndMove(false);
        state = State.Return;
    }

    private void UpdateReturn()
    {
        if (FlatDistance(home) < 2f) { StartIdle(); return; }
        motor.MoveTo(home, profile.walkSpeed);
    }

    // ------------------------------------------------------------------ Hunting

    private void UpdateChase()
    {
        if (!TargetAlive) { StartReturn(); return; }
        if (pendingPhase > phase) { StartPhaseShift(); return; }

        // Arena enemies always know where you are and never give up the hunt.
        if (Relentless) { lastKnown = target.position; lastSeenTime = Time.time; }

        if (Time.time - lastSeenTime > profile.memory)
        {
            state = State.Search;
            searchArrived = false;
            return;
        }

        float gap = GapTo(target);
        if (!Relentless && (gap > profile.giveUpDistance || FlatDistance(home) > profile.leashRadius))
        {
            calmUntil = Time.time + 4f;
            StartReturn();
            return;
        }

        if (Time.time >= nextMoveAt)
        {
            EnemyMove chosen = PickMove(gap);
            if (chosen != null) { StartMove(chosen); return; }
        }

        Vector3 goal = canSee ? target.position : lastKnown;
        float speed = gap > profile.runBeyond ? profile.runSpeed : profile.walkSpeed;
        Vector2 preferred = profile.preferredRange;

        if (preferred.y > 0f)
        {
            Vector3 toTarget = Flat(target.position - transform.position).normalized;
            if (gap > preferred.y) motor.MoveTo(goal, speed);
            else if (!canSee)
            {
                // In range but blocked (e.g. behind a rock): circle to a spot with a clear shot.
                MoveToPoint(RepositionPoint(Mathf.Clamp(gap, preferred.x, preferred.y)), profile.walkSpeed * 1.1f);
            }
            else if (gap < preferred.x)
            {
                MoveToPoint(transform.position - toTarget * 3f, profile.walkSpeed);
                motor.Face(target.position);
            }
            else if (profile.strafe)
            {
                if (Time.time >= strafeSwitchAt || motor.IsStuck)
                {
                    strafeSide = -strafeSide;
                    strafeSwitchAt = Time.time + Random.Range(1.5f, 3f);
                }
                MoveToPoint(transform.position + Vector3.Cross(Vector3.up, toTarget) * strafeSide * 2.5f, profile.walkSpeed * .8f);
                motor.Face(target.position);
            }
            else
            {
                motor.Stop();
                motor.Face(target.position);
            }
            return;
        }

        if (gap > EngageRange() || !canSee) motor.MoveTo(gap < 8f && canSee ? SurroundPoint() : goal, speed);
        else
        {
            // In reach: drift into this enemy's slot around the target while waiting for an attack (or a turn).
            Vector3 slot = SurroundPoint();
            if (profile.surroundSpacing > 0f && FlatDistance(slot) > .8f) motor.MoveTo(slot, profile.walkSpeed);
            else motor.Stop();
            motor.Face(target.position);
        }
    }

    /// <summary>Moves toward a point but stays on walkable ground (the NavMesh, or solid ground without one).</summary>
    private void MoveToPoint(Vector3 point, float speed)
    {
        if (NavMesh.SamplePosition(point, out NavMeshHit hit, 2f, motor.NavFilter)) motor.MoveTo(hit.position, speed);
        else if (HasGround(point)) motor.MoveTo(point, speed);
        else motor.Stop();
    }

    /// <summary>
    /// False when moving <paramref name="distance"/> along <paramref name="direction"/> would leave the NavMesh
    /// (into lava, off a cliff). Always true where there is no NavMesh, so scenes without one behave as before.
    /// </summary>
    private bool GroundAhead(Vector3 direction, float distance)
    {
        direction = Vector3.ProjectOnPlane(direction, Vector3.up);
        if (direction.sqrMagnitude < .0001f || distance <= 0f) return true;
        NavMeshQueryFilter filter = motor.NavFilter;
        if (!NavMesh.SamplePosition(transform.position, out NavMeshHit from, 1.5f * Size, filter)) return true;
        return !NavMesh.Raycast(from.position, from.position + direction.normalized * distance, out _, filter);
    }

    /// <summary>How far ahead to check for an edge at this speed: about a tenth of a second plus half the body.</summary>
    private float EdgeLookAhead(float speed) => speed * motor.SpeedMultiplier * .12f + motor.Body.radius * Size * .5f;

    private static bool HasGround(Vector3 point) =>
        Physics.Raycast(point + Vector3.up * 2f, Vector3.down, out RaycastHit ground, 5f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) &&
        ground.normal.y > .6f;

    /// <summary>
    /// Where this melee enemy should stand so a group spreads around the target instead of stacking on one side.
    /// Slots are spaced Surround Spacing degrees apart, centred on the side the group came from.
    /// </summary>
    private Vector3 SurroundPoint()
    {
        if (profile.surroundSpacing <= 0f) return target.position;

        int index = 0, count = 0;
        Vector3 centroid = Vector3.zero;
        foreach (EnemyBrain other in Active)
        {
            if (other == null || other.target != target || !other.IsEngaged || other.profile == null || other.profile.preferredRange.y > 0f) continue;
            if (other == this) index = count;
            centroid += other.transform.position;
            count++;
        }
        if (count <= 1) return target.position;

        Vector3 baseDirection = Flat(centroid / count - target.position);
        if (baseDirection.sqrMagnitude < .01f) baseDirection = Flat(transform.position - target.position);
        float offset = (index - (count - 1) * .5f) * profile.surroundSpacing;
        Vector3 slot = Quaternion.Euler(0f, offset, 0f) * baseDirection.normalized;
        float distance = EngageRange() * .8f + motor.Body.radius * Size + .4f;
        return target.position + slot * distance;
    }

    /// <summary>A nearby spot at about <paramref name="radius"/> from the target with a clear line of fire.</summary>
    private Vector3 RepositionPoint(float radius)
    {
        if (Time.time < repositionAt) return repositionPoint;
        repositionAt = Time.time + .6f;

        Vector3 from = Flat(transform.position - target.position);
        if (from.sqrMagnitude < .01f) from = -transform.forward;
        from.Normalize();
        float distance = radius + motor.Body.radius * Size + .4f;
        Vector3 aim = CreatureAI.AimPoint(target);

        for (int i = 0; i < 9; i++)
        {
            float angle = (i % 2 == 0 ? 1f : -1f) * ((i + 1) / 2) * 30f; // 0, -30, 30, -60, 60 ... ±120
            Vector3 candidate = target.position + Quaternion.Euler(0f, angle, 0f) * from * distance;
            if (NavMesh.SamplePosition(candidate, out NavMeshHit hit, 2f, motor.NavFilter)) candidate = hit.position;
            else if (!HasGround(candidate)) continue;

            Vector3 eye = candidate + Vector3.up * motor.Body.height * Size * .7f;
            if (Physics.Linecast(eye, aim, out RaycastHit block, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) &&
                block.transform != target && !block.transform.IsChildOf(target) && !block.transform.IsChildOf(transform)) continue;

            repositionPoint = candidate;
            return repositionPoint;
        }
        repositionPoint = target.position; // nowhere better: close in
        return repositionPoint;
    }

    /// <summary>False when too many melee enemies are already attacking this target (they take turns).</summary>
    private bool AttackSlotFree(EnemyMove candidate)
    {
        if (candidate.projectilePrefab != null || profile.maxAttackersAtOnce <= 0) return true;
        int attacking = 0;
        foreach (EnemyBrain other in Active)
            if (other != this && other.target == target && other.state == State.Move && other.move != null && other.move.projectilePrefab == null)
                attacking++;
        return attacking < profile.maxAttackersAtOnce;
    }

    private void UpdateSearch(float deltaTime)
    {
        if (Time.time - lastSeenTime < .2f || Relentless && TargetAlive) { state = State.Chase; return; }
        if (!searchArrived)
        {
            motor.MoveTo(lastKnown, profile.walkSpeed);
            if (FlatDistance(lastKnown) < 1.5f || motor.IsStuck)
            {
                searchArrived = true;
                stateTimer = 2.5f;
            }
            return;
        }

        // Look around for a moment, then give up.
        motor.Stop();
        motor.Face(transform.position + Quaternion.Euler(0f, Mathf.Sin(Time.time * 1.5f) * 90f, 0f) * transform.forward);
        stateTimer -= deltaTime;
        if (stateTimer <= 0f) StartReturn();
    }

    /// <summary>How close it walks before standing and waiting for a move: the reach of its closest-range move.</summary>
    private float EngageRange()
    {
        float best = float.MaxValue;
        foreach (EnemyMove candidate in profile.moves)
        {
            if (candidate == null || candidate.minPhase > phase || candidate.minRange > .5f) continue;
            best = Mathf.Min(best, candidate.maxRange);
        }
        return (best < float.MaxValue ? best * .85f : 2f) * Size;
    }

    private EnemyMove PickMove(float gap)
    {
        Candidates.Clear();
        float total = 0f;
        foreach (EnemyMove candidate in profile.moves)
        {
            if (candidate == null || candidate.weight <= 0f || candidate.minPhase > phase) continue;
            if (readyAt.TryGetValue(candidate, out float ready) && Time.time < ready) continue;
            if (GroupReady.TryGetValue(candidate, out float groupReady) && Time.time < groupReady) continue;
            if (!AttackSlotFree(candidate)) continue;
            if (gap < candidate.minRange * Size || gap > candidate.maxRange * Size) continue;
            if (candidate.requireLineOfSight && !canSee) continue;
            // Don't pick a straight-line rush that would cross lava or run off a drop to reach the target.
            if (candidate.isCharge && TargetAlive &&
                !GroundAhead(target.position - transform.position,
                    Mathf.Min(FlatDistance(target.position), candidate.chargeSpeed * Size * candidate.chargeTime)))
                continue;
            Candidates.Add(candidate);
            total += candidate.weight;
        }

        float roll = Random.value * total;
        foreach (EnemyMove candidate in Candidates)
        {
            roll -= candidate.weight;
            if (roll <= 0f) return candidate;
        }
        return Candidates.Count > 0 ? Candidates[Candidates.Count - 1] : null;
    }

    // ------------------------------------------------------------------ Moves

    private void StartMove(EnemyMove chosen)
    {
        move = chosen;
        state = State.Move;
        moveActive = false;
        moveTime = 0f;
        hitIndex = 0;
        fired = false;
        chargeDone = false;
        readyAt[chosen] = Time.time + chosen.cooldown * RecoveryMultiplier;
        if (chosen.groupSpacing > 0f) GroupReady[chosen] = Time.time + chosen.groupSpacing;

        motor.Stop();
        Trace("move " + chosen.name + (TargetAlive ? " at gap " + GapTo(target).ToString("F1") : ""));
        if (creature.Sounds != null) creature.Sounds.Signal(chosen.sound != null ? chosen.sound : data != null ? data.attack : null);
        SetCastCue(chosen, true);
        if (!string.IsNullOrEmpty(chosen.windupState)) PlayState(chosen.windupState, chosen.crossFade, 1f);
        ShowTelegraph(chosen);
        if (chosen.windup <= 0f) BeginActive();
    }

    private void BeginActive()
    {
        moveActive = true;
        moveTime = 0f;
        chargeDirection = Vector3.ProjectOnPlane(transform.forward, Vector3.up).normalized;
        PlayState(move.animatorState, move.crossFade, move.animationSpeed * Tempo);
        if (move.projectilePrefab == null) SetCastCue(move, false);
        if (!move.isCharge && move.projectilePrefab == null && move.hits.Length > 0)
            CombatFeedback.PlayAt(profile.swingSound, motor.Body.bounds.center, profile.attackSoundPitch);
    }

    private void UpdateMove(float deltaTime)
    {
        moveTime += deltaTime * Tempo;
        GrowCastCue();

        if (!moveActive)
        {
            motor.Stop();
            if (TargetAlive) motor.Face(target.position);
            UpdateTelegraphAim();
            if (moveTime >= move.windup) BeginActive();
            return;
        }

        if (moveTime < move.trackUntil && TargetAlive)
        {
            motor.Face(target.position);
            UpdateTelegraphAim();
        }

        if (move.isCharge) UpdateCharge();
        else
        {
            if (move.lungeSpeed > 0f && moveTime >= move.lungeStart && moveTime < move.lungeEnd &&
                GroundAhead(transform.forward, EdgeLookAhead(move.lungeSpeed * Size)))
                motor.MoveDirection(transform.forward, move.lungeSpeed * Size, keepFacing: true);
            else motor.Stop();

            while (move != null && hitIndex < move.hits.Length && moveTime >= move.hits[hitIndex].time)
            {
                ApplyHit(move.hits[hitIndex], true);
                hitIndex++;
            }
        }
        if (move == null) return; // a charge can end the move early (wall stun)

        if (move.projectilePrefab != null && !fired && moveTime >= move.fireTime)
        {
            Fire(move);
            fired = true;
            SetCastCue(move, false);
        }

        if (moveTime >= move.duration) EndMove(true);
    }

    private void UpdateCharge()
    {
        if (chargeDone || move.hits.Length == 0)
        {
            motor.Stop();
            return;
        }

        // Stop at the edge of walkable ground (lava, a drop) instead of rushing over it.
        if (!GroundAhead(chargeDirection, EdgeLookAhead(move.chargeSpeed * Size)))
        {
            chargeDone = true;
            motor.Halt();
            ApplyHit(move.hits[0], true); // the closing strike, as if the rush had ended normally
            return;
        }

        motor.Dash(chargeDirection, move.chargeSpeed * Size);
        motor.Face(transform.position + chargeDirection);

        if (ApplyHit(move.hits[0], false) > 0)
        {
            chargeDone = true;
            motor.Halt();
            return;
        }

        if (motor.HitWall && moveTime > .2f)
        {
            chargeDone = true;
            // Bumping into another creature (an ally, an animal) just stops the rush; only real walls stun.
            Collider bumped = motor.WallCollider;
            if (bumped != null && bumped.GetComponentInParent<Creature>() != null)
            {
                motor.Halt();
                return;
            }
            CameraShake.Shake(transform.position, .5f, 30f);
            float stun = move.wallStun;
            if (stun > 0f) StartStagger(stun);
            else motor.Halt();
            return;
        }

        if (moveTime >= move.chargeTime)
        {
            chargeDone = true;
            motor.Halt();
            ApplyHit(move.hits[0], true); // the closing strike at the end of the rush
        }
    }

    /// <param name="continueCombo">Allow the move's follow-up to chain.</param>
    private void EndMove(bool continueCombo)
    {
        EnemyMove finished = move;
        move = null;
        moveActive = false;
        if (finished != null) SetCastCue(finished, false);
        if (telegraph != null) telegraph.Hide();
        if (animator != null) animator.speed = 1f;

        if (continueCombo && finished != null && finished.followUp != null && TargetAlive &&
            finished.followUp.minPhase <= phase && Random.value < finished.followUpChance)
        {
            float gap = GapTo(target);
            if (gap >= finished.followUp.minRange * Size && gap <= (finished.followUp.maxRange + .5f) * Size)
            {
                StartMove(finished.followUp);
                return;
            }
        }

        Vector2 pause = profile.timeBetweenMoves;
        nextMoveAt = Time.time + Random.Range(pause.x, Mathf.Max(pause.x, pause.y)) * RecoveryMultiplier;
        PlayState(profile.locomotionState, .2f, 1f);
        if (state == State.Move) state = TargetAlive ? State.Chase : State.Return;
    }

    /// <returns>How many things were hit.</returns>
    private int ApplyHit(EnemyHit hit, bool shakeEvenOnMiss)
    {
        Vector3 forward = Vector3.ProjectOnPlane(transform.forward, Vector3.up).normalized;
        float hitOffset = hit.forwardOffset * Size, radius = hit.radius * Size;
        Vector3 center = transform.position + forward * hitOffset;
        bool circle = hit.shape == EnemyMove.HitShape.Circle;
        float reach = circle ? radius : hitOffset + radius;
        Vector3 query = (circle ? center : transform.position) + Vector3.up;

        struck.Clear();
        int count = Physics.OverlapSphereNonAlloc(query, reach + 1.5f, Overlap, Physics.AllLayers, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < count; i++)
        {
            Collider other = Overlap[i];
            if (other == null || other.transform.IsChildOf(transform)) continue;
            IDamageable victim = other.GetComponentInParent<IDamageable>();
            if (victim == null || !victim.IsAlive || struck.Contains(victim)) continue;
            if (other.GetComponentInParent<EnemyBrain>() != null) continue; // no friendly fire between enemies

            Bounds bounds = other.bounds;
            Vector3 point = bounds.center;
            if (Mathf.Abs(point.y - query.y) > 3.5f * Size) continue;
            float bodyRadius = Mathf.Min(bounds.extents.x, bounds.extents.z);

            if (circle)
            {
                if (Flat(point - center).magnitude - bodyRadius > radius) continue;
            }
            else
            {
                Vector3 offset = Flat(point - transform.position);
                if (offset.magnitude - bodyRadius > reach) continue;
                if (offset.magnitude > 1f && Vector3.Angle(forward, offset) > hit.angle * .5f) continue;
            }

            struck.Add(victim);
            Vector3 direction = Flat(point - transform.position).normalized;
            if (direction == Vector3.zero) direction = forward;
            victim.ApplyDamage(new DamageInfo(hit.damage * DamageMultiplier, direction, gameObject));

            var playerMovement = other.GetComponentInParent<PlayerMovement>();
            if (playerMovement != null && (hit.knockback > 0f || hit.knockUp > 0f))
                playerMovement.AddKnockback(direction * hit.knockback + Vector3.up * hit.knockUp);
        }

        if (struck.Count > 0 || shakeEvenOnMiss) CameraShake.Shake(center, hit.cameraShake);
        if (struck.Count > 0 || (shakeEvenOnMiss && hit.cameraShake >= .3f))
            CombatFeedback.PlayAt(profile.impactSound, center + Vector3.up, profile.attackSoundPitch);
        if (struck.Count > 0 || shakeEvenOnMiss) Trace("  hit (" + hit.shape + " r" + hit.radius + ") struck " + struck.Count);
        return struck.Count;
    }

    private void Fire(EnemyMove attack)
    {
        Transform spawn = FindChild(attack.projectileSpawn);
        CharacterController body = motor.Body;
        Vector3 origin = spawn != null
            ? spawn.position
            : body.bounds.center + transform.forward * (body.radius + .4f) + Vector3.up * body.height * .15f;
        Vector3 aim = TargetAlive ? CreatureAI.AimPoint(target) : origin + transform.forward;
        if (attack.leadTarget > 0f && TargetAlive && attack.projectileSpeed > .1f)
        {
            float travelTime = Vector3.Distance(origin, aim) / attack.projectileSpeed;
            aim += Flat(targetVelocity) * travelTime * attack.leadTarget;
        }
        Vector3 baseDirection = (aim - origin).normalized;

        for (int i = 0; i < attack.projectileCount; i++)
        {
            float yaw = attack.projectileCount > 1
                ? Mathf.Lerp(-attack.spreadDegrees * .5f, attack.spreadDegrees * .5f, i / (attack.projectileCount - 1f))
                : Random.Range(-attack.spreadDegrees * .5f, attack.spreadDegrees * .5f);
            Vector3 direction = Quaternion.AngleAxis(yaw, Vector3.up) * baseDirection;

            GameObject shot = Instantiate(attack.projectilePrefab, origin, Quaternion.LookRotation(direction));
            if (shot.TryGetComponent(out Projectile projectile)) projectile.SetDamage(attack.projectileDamage * DamageMultiplier);
            if (shot.TryGetComponent(out ProjectileHit projectileHit)) projectileHit.SetOwner(gameObject, ownColliders);
            else
                foreach (Collider mine in shot.GetComponentsInChildren<Collider>())
                foreach (Collider own in ownColliders)
                    if (own != null) Physics.IgnoreCollision(mine, own);
            // Shots fly through other enemies instead of being wasted on them.
            Collider[] shotColliders = shot.GetComponentsInChildren<Collider>();
            foreach (EnemyBrain ally in Active)
            {
                if (ally == this || ally == null || ally.ownColliders == null) continue;
                foreach (Collider mine in shotColliders)
                foreach (Collider theirs in ally.ownColliders)
                    if (mine != null && theirs != null) Physics.IgnoreCollision(mine, theirs);
            }
            if (shot.TryGetComponent(out Rigidbody rigidbody))
            {
                rigidbody.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
                rigidbody.linearVelocity = direction * attack.projectileSpeed;
            }
        }
    }

    // ------------------------------------------------------------------ Telegraphs

    private void ShowTelegraph(EnemyMove attack)
    {
        if (attack.telegraph == EnemyMove.TelegraphShape.None) return;
        if (telegraph == null) telegraph = AttackTelegraph.Create(name);

        EnemyHit hit = attack.hits.Length > 0 ? attack.hits[0] : new EnemyHit();
        float secondsToImpact = attack.isCharge ? attack.windup : attack.windup + hit.time;
        TelegraphGeometry(attack, hit, out Vector3 at, out float size, out float width);
        telegraph.Show(attack.telegraph, at, transform.forward, size, width, secondsToImpact / Tempo, profile.telegraphColor);
    }

    private void UpdateTelegraphAim()
    {
        if (telegraph == null || move == null || move.telegraph == EnemyMove.TelegraphShape.None) return;
        EnemyHit hit = move.hits.Length > 0 ? move.hits[0] : new EnemyHit();
        TelegraphGeometry(move, hit, out Vector3 at, out _, out _);
        telegraph.Move(at, transform.forward);
    }

    private void TelegraphGeometry(EnemyMove attack, EnemyHit hit, out Vector3 at, out float size, out float width)
    {
        Vector3 forward = Vector3.ProjectOnPlane(transform.forward, Vector3.up).normalized;
        switch (attack.telegraph)
        {
            case EnemyMove.TelegraphShape.Circle:
                at = transform.position + forward * hit.forwardOffset * Size;
                size = hit.radius * Size;
                width = 0f;
                break;
            case EnemyMove.TelegraphShape.Cone:
                at = transform.position;
                size = (hit.forwardOffset + hit.radius) * Size;
                width = hit.angle;
                break;
            default: // Lane
                at = transform.position;
                size = attack.chargeSpeed * Size * motor.SpeedMultiplier * attack.chargeTime / Tempo;
                width = hit.radius * 2f * Size;
                break;
        }
    }

    // ------------------------------------------------------------------ Being hurt

    private void OnDamaged(Creature _, DamageInfo info)
    {
        if (state == State.Dead || profile == null) return;

        // Turn on whoever hurt us, but only if it's something that can be fought back: hazards such as arena
        // eruptions or lava (no health of their own) must never become the target, or the enemy attacks thin air.
        GameObject source = info.Source;
        if (source != null && source.GetComponentInParent<EnemyBrain>() == null &&
            source.GetComponentInParent<IDamageable>() != null)
            SetTarget(source.transform);
        if (target != null)
        {
            lastKnown = target.position;
            lastSeenTime = Time.time;
        }
        if (!IsEngaged) Engage(true);

        int newPhase = PhaseFor(creature.HealthFraction);
        if (newPhase > phase && newPhase > pendingPhase) pendingPhase = newPhase;

        bool canInterrupt = state != State.PhaseShift && (move == null || move.interruptible);
        if (pendingPhase > phase && canInterrupt && state != State.Stagger)
        {
            StartPhaseShift();
            return;
        }

        if (profile.poise <= 0f) return;
        if (Time.time > poiseResetAt) poiseDamage = 0f;
        poiseDamage += info.Amount;
        poiseResetAt = Time.time + profile.poiseWindow;
        if (poiseDamage >= profile.poise && Time.time >= staggerImmuneUntil && canInterrupt && state != State.Stagger)
        {
            poiseDamage = 0f;
            StartStagger(profile.staggerDuration);
        }
    }

    private int PhaseFor(float healthFraction)
    {
        int result = 0;
        for (int i = 0; i < profile.phases.Length; i++)
            if (profile.phases[i] != null && healthFraction <= profile.phases[i].healthFraction) result = i + 1;
        return result;
    }

    private void StartStagger(float duration)
    {
        if (move != null) EndMove(false);
        Trace("staggered for " + duration.ToString("F1") + "s");
        state = State.Stagger;
        stateTimer = duration;
        staggerImmuneUntil = Time.time + duration + profile.staggerImmunity;
        motor.Halt();
        PlayState(profile.staggerState, .08f, 1f);
    }

    private void UpdateStagger(float deltaTime)
    {
        motor.Stop();
        stateTimer -= deltaTime;
        if (stateTimer > 0f) return;
        PlayState(profile.locomotionState, .2f, 1f);
        state = State.Chase;
        nextMoveAt = Time.time + .3f;
    }

    private void StartPhaseShift()
    {
        if (move != null) EndMove(false);
        phase = Mathf.Min(pendingPhase, profile.phases.Length);
        pendingPhase = -1;
        phaseData = profile.phases[phase - 1];
        motor.SpeedMultiplier = phaseData.speedMultiplier;

        state = State.PhaseShift;
        stateTimer = phaseData.transitionDuration;
        motor.Halt();
        PlayState(phaseData.transitionState, .15f, phaseData.transitionAnimationSpeed);
        CameraShake.Shake(transform.position, phaseData.cameraShake, 45f);
        if (creature.Sounds != null) creature.Sounds.Signal(phaseData.sound != null ? phaseData.sound : data != null ? data.warning : null);
        Debug.Log((data != null ? data.creatureName : name) + " entered phase " + phase + " (" + phaseData.label + ")");
    }

    private void UpdatePhaseShift(float deltaTime)
    {
        motor.Stop();
        if (TargetAlive) motor.Face(target.position);
        stateTimer -= deltaTime;
        if (stateTimer > 0f) return;
        PlayState(profile.locomotionState, .2f, 1f);
        state = State.Chase;
        nextMoveAt = Time.time + .2f;
    }

    private void OnDied(Creature _)
    {
        if (move != null) EndMove(false);
        state = State.Dead;
        if (telegraph != null) telegraph.Hide();
        motor.Halt();
        if (animator != null) animator.speed = 1f;
        // Creature turns the body into a ragdoll right after this.
    }

    // ------------------------------------------------------------------ Presence

    private void FootstepShake(float deltaTime)
    {
        if (profile.footstepShake <= 0f || motor.CurrentSpeed < profile.walkSpeed * 1.2f) { stepTravel = 0f; return; }
        stepTravel += motor.CurrentSpeed * deltaTime;
        if (stepTravel < profile.strideLength) return;
        stepTravel = 0f;
        CameraShake.Shake(transform.position, profile.footstepShake, 20f);
    }

    // ------------------------------------------------------------------ Helpers

    private void Trace(string message)
    {
        if (logDecisions) Debug.Log("[" + name + " " + Time.time.ToString("F1") + "s] " + message, this);
    }

    private void PlayState(string stateName, float fade, float speed)
    {
        if (animator == null || string.IsNullOrEmpty(stateName)) return;
        int hash = Animator.StringToHash(stateName);
        if (!animator.HasState(0, hash)) hash = Animator.StringToHash(animator.GetLayerName(0) + "." + stateName);
        if (!animator.HasState(0, hash))
        {
            if (missingStates.Add(stateName))
                Debug.LogWarning(name + ": Animator has no state '" + stateName + "' on its base layer.", this);
            return;
        }
        animator.speed = speed;
        animator.CrossFadeInFixedTime(hash, fade, 0);
    }

    private void SetCastCue(EnemyMove attack, bool visible)
    {
        Transform cue = FindChild(attack.castCue);
        if (cue == null) return;
        if (!cueScales.ContainsKey(cue)) cueScales[cue] = cue.localScale;
        cue.localScale = cueScales[cue] * (visible ? .3f : 1f);
        activeCue = visible ? cue : null;
        if (cue.gameObject.activeSelf != visible) cue.gameObject.SetActive(visible);
    }

    /// <summary>Grows the cast cue from small to full size as the shot approaches.</summary>
    private void GrowCastCue()
    {
        if (activeCue == null || move == null || !cueScales.TryGetValue(activeCue, out Vector3 full)) return;
        float total = move.windup + (move.projectilePrefab != null ? move.fireTime : 0f);
        float elapsed = moveActive ? move.windup + moveTime : moveTime;
        float progress = total > 0f ? Mathf.Clamp01(elapsed / total) : 1f;
        activeCue.localScale = full * Mathf.Lerp(.3f, 1f, progress);
    }

    private Transform FindChild(string childName)
    {
        if (string.IsNullOrEmpty(childName)) return null;
        if (children.TryGetValue(childName, out Transform cached)) return cached;
        Transform found = null;
        foreach (Transform child in GetComponentsInChildren<Transform>(true))
            if (child.name == childName) { found = child; break; }
        children[childName] = found;
        return found;
    }

    private bool HasLineOfSight()
    {
        Bounds bounds = motor.Body.bounds;
        Vector3 eye = bounds.center + Vector3.up * bounds.extents.y * .6f;
        if (!Physics.Linecast(eye, CreatureAI.AimPoint(target), out RaycastHit hit, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
            return true;
        return hit.transform == target || hit.transform.IsChildOf(target) || hit.transform.IsChildOf(transform);
    }

    /// <summary>Horizontal gap between the two bodies' edges.</summary>
    public float GapTo(Transform other)
    {
        float myRadius = motor.Body.radius * Mathf.Max(transform.lossyScale.x, transform.lossyScale.z);
        float theirRadius = other.TryGetComponent(out CharacterController controller)
            ? controller.radius * Mathf.Max(other.lossyScale.x, other.lossyScale.z)
            : .4f;
        return Mathf.Max(0f, FlatDistance(other.position) - myRadius - theirRadius);
    }

    private float FlatDistance(Vector3 point) => Flat(point - transform.position).magnitude;

    private static Vector3 Flat(Vector3 vector) => new Vector3(vector.x, 0f, vector.z);

    private void OnDrawGizmosSelected()
    {
        if (profile == null) return;
        Vector3 center = Application.isPlaying ? home : transform.position;
        Gizmos.color = new Color(.4f, .8f, 1f, .5f);
        Gizmos.DrawWireSphere(center, profile.wanderRadius);
        Gizmos.color = new Color(1f, 1f, 0f, .5f);
        Gizmos.DrawWireSphere(transform.position, profile.sightRange);
        Gizmos.color = new Color(1f, .3f, 0f, .6f);
        Gizmos.DrawWireSphere(transform.position, profile.senseRange);
    }
}
