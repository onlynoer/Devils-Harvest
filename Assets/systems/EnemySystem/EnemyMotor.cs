using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

/// <summary>
/// Moves an enemy with its CharacterController. Routes come from the baked NavMesh when there is one (so enemies
/// walk around rocks, walls and cliffs); without a NavMesh it steers straight at the destination. Also handles
/// gravity, turning, spacing between enemies, and the Animator's speed parameter.
///
/// <see cref="EnemyBrain"/> sets an intent each frame (MoveTo / MoveDirection / Stop / Face) and calls Step().
/// </summary>
[RequireComponent(typeof(CharacterController))]
[DisallowMultipleComponent]
public sealed class EnemyMotor : MonoBehaviour
{
    private static readonly List<EnemyMotor> Active = new List<EnemyMotor>();

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetRegistry() => Active.Clear();

    [Tooltip("Seconds between route recalculations while chasing.")]
    [Min(.05f)] public float repathInterval = .3f;
    [Tooltip("How far the enemy may be from the NavMesh and still use it (m).")]
    [Min(.1f)] public float navMeshSearchRadius = 3f;

    private CharacterController body;
    private Animator animator;
    private int speedHash;
    private bool hasSpeedParameter;

    private NavMeshPath path;
    private Vector3[] corners = new Vector3[0];
    private int cornerIndex;
    private bool pathValid;
    private Vector3 pathGoal;
    private float repathAt;

    private Vector3 velocity;
    private float verticalSpeed;
    private Vector3 wishDirection;
    private float wishSpeed;
    private Vector3? faceOverride;
    private float stuckTimer;

    public float WalkSpeed { get; set; } = 2f;
    public float RunSpeed { get; set; } = 5f;
    public float TurnSpeed { get; set; } = 360f;
    public float Acceleration { get; set; } = 20f;
    /// <summary>Multiplies every speed, e.g. from an enrage phase.</summary>
    public float SpeedMultiplier { get; set; } = 1f;

    public CharacterController Body => body;
    public float CurrentSpeed => new Vector3(velocity.x, 0f, velocity.z).magnitude;
    /// <summary>Hit a wall while moving this step.</summary>
    public bool HitWall { get; private set; }
    /// <summary>What the controller last bumped into sideways (a wall, rock, another creature...).</summary>
    public Collider WallCollider { get; private set; }
    /// <summary>Trying to move but barely moving for a while.</summary>
    public bool IsStuck => stuckTimer > .75f;
    /// <summary>True when the last route came from the NavMesh.</summary>
    public bool UsingNavMesh => pathValid;

    private NavMeshQueryFilter navFilter;
    private bool navFilterReady;

    /// <summary>
    /// The NavMesh this enemy plans on: the largest agent type (Navigation ▸ Agents) its body fits, e.g. a "Giant"
    /// mesh for the boss, so it never routes through gaps it can't squeeze through or along lava it would slip
    /// into. Falls back to the default agent where that mesh isn't baked (scenes with only the normal NavMesh).
    /// </summary>
    public NavMeshQueryFilter NavFilter
    {
        get
        {
            if (!navFilterReady) ChooseNavMesh();
            return navFilter;
        }
    }

    private void ChooseNavMesh()
    {
        navFilterReady = true;
        int fallback = NavMesh.GetSettingsCount() > 0 ? NavMesh.GetSettingsByIndex(0).agentTypeID : 0;
        navFilter = new NavMeshQueryFilter { agentTypeID = fallback, areaMask = NavMesh.AllAreas };
        if (body == null) return;

        float bodyRadius = body.radius * Mathf.Max(transform.lossyScale.x, transform.lossyScale.z);
        float best = -1f;
        for (int i = 0; i < NavMesh.GetSettingsCount(); i++)
        {
            NavMeshBuildSettings settings = NavMesh.GetSettingsByIndex(i);
            if (settings.agentRadius > bodyRadius + .1f || settings.agentRadius <= best) continue;
            var candidate = new NavMeshQueryFilter { agentTypeID = settings.agentTypeID, areaMask = NavMesh.AllAreas };
            // Only use an agent type that actually has a NavMesh baked around here.
            if (!NavMesh.SamplePosition(transform.position, out _, 60f, candidate)) continue;
            best = settings.agentRadius;
            navFilter = candidate;
        }
    }

    private void Awake()
    {
        body = GetComponent<CharacterController>();
        animator = GetComponent<Animator>();
        path = new NavMeshPath();
    }

    private void OnControllerColliderHit(ControllerColliderHit hit)
    {
        if (hit.normal.y < .5f) WallCollider = hit.collider;
    }

    private void OnEnable() => Active.Add(this);
    private void OnDisable() => Active.Remove(this);

    public void SetAnimatorSpeedParameter(string parameter)
    {
        hasSpeedParameter = false;
        if (animator == null || animator.runtimeAnimatorController == null || string.IsNullOrEmpty(parameter)) return;
        foreach (AnimatorControllerParameter p in animator.parameters)
            if (p.type == AnimatorControllerParameterType.Float && p.name == parameter)
            {
                speedHash = p.nameHash;
                hasSpeedParameter = true;
            }
    }

    // ------------------------------------------------------------------ Intents (call before Step)

    /// <summary>Walk or run along a route to <paramref name="destination"/>.</summary>
    public void MoveTo(Vector3 destination, float speed)
    {
        Vector3 waypoint = NextWaypoint(destination);
        Vector3 direction = Vector3.ProjectOnPlane(waypoint - transform.position, Vector3.up);
        wishDirection = direction.sqrMagnitude > .0001f ? direction.normalized : Vector3.zero;
        wishSpeed = speed;
        faceOverride = null;
    }

    /// <summary>Move in a fixed direction without pathing (charges, lunges, strafing).</summary>
    public void MoveDirection(Vector3 direction, float speed, bool keepFacing = false)
    {
        direction = Vector3.ProjectOnPlane(direction, Vector3.up);
        wishDirection = direction.sqrMagnitude > .0001f ? direction.normalized : Vector3.zero;
        wishSpeed = speed;
        if (!keepFacing) faceOverride = null;
    }

    /// <summary>Like MoveDirection but at full speed immediately, with no acceleration (charges).</summary>
    public void Dash(Vector3 direction, float speed)
    {
        MoveDirection(direction, speed, keepFacing: true);
        velocity = wishDirection * speed * SpeedMultiplier;
    }

    public void Stop()
    {
        wishDirection = Vector3.zero;
        wishSpeed = 0f;
    }

    /// <summary>Turn toward a point this step instead of toward the movement direction.</summary>
    public void Face(Vector3 point) => faceOverride = point;

    /// <summary>Snap the current horizontal velocity to zero (e.g. when a charge ends).</summary>
    public void Halt()
    {
        velocity = Vector3.zero;
        Stop();
    }

    // ------------------------------------------------------------------ Simulation

    public void Step(float deltaTime)
    {
        if (!body.enabled) return;

        Vector3 desired = wishDirection * wishSpeed * SpeedMultiplier;
        desired += Separation() * Mathf.Max(1f, wishSpeed * .5f);
        velocity = Vector3.MoveTowards(velocity, desired, Acceleration * SpeedMultiplier * deltaTime);

        verticalSpeed = body.isGrounded ? -2f : verticalSpeed + Physics.gravity.y * deltaTime;

        Vector3 before = transform.position;
        CollisionFlags flags = body.Move((velocity + Vector3.up * verticalSpeed) * deltaTime);
        HitWall = (flags & CollisionFlags.Sides) != 0 && velocity.sqrMagnitude > 1f;

        Vector3 moved = Vector3.ProjectOnPlane(transform.position - before, Vector3.up);
        bool tryingToMove = wishSpeed > .1f && wishDirection != Vector3.zero;
        if (tryingToMove && moved.magnitude < wishSpeed * SpeedMultiplier * deltaTime * .15f) stuckTimer += deltaTime;
        else stuckTimer = 0f;
        if (IsStuck) repathAt = 0f;

        Vector3 lookDirection = faceOverride.HasValue
            ? Vector3.ProjectOnPlane(faceOverride.Value - transform.position, Vector3.up)
            : (velocity.sqrMagnitude > .04f ? velocity : Vector3.zero);
        if (lookDirection.sqrMagnitude > .0001f)
            transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(lookDirection),
                TurnSpeed * SpeedMultiplier * deltaTime);
        faceOverride = null;

        if (hasSpeedParameter) animator.SetFloat(speedHash, AnimatorSpeedValue(CurrentSpeed / SpeedMultiplier), .1f, deltaTime);
    }

    /// <summary>0 = idle, 0.5 = walking, 1 = running (matches the existing Boss/Monster animators).</summary>
    private float AnimatorSpeedValue(float speed)
    {
        if (speed < .1f) return 0f;
        if (speed <= WalkSpeed || RunSpeed <= WalkSpeed) return Mathf.Lerp(.1f, .5f, Mathf.Clamp01(speed / Mathf.Max(WalkSpeed, .01f)));
        return Mathf.Lerp(.5f, 1f, Mathf.Clamp01((speed - WalkSpeed) / (RunSpeed - WalkSpeed)));
    }

    /// <summary>Pushes enemies apart so a group doesn't merge into one spot.</summary>
    private Vector3 Separation()
    {
        Vector3 push = Vector3.zero;
        foreach (EnemyMotor other in Active)
        {
            if (other == this || other == null) continue;
            Vector3 away = Vector3.ProjectOnPlane(transform.position - other.transform.position, Vector3.up);
            float spacing = body.radius + other.body.radius + .4f;
            float distance = away.magnitude;
            if (distance >= spacing || distance < .001f) continue;
            push += away / distance * (1f - distance / spacing);
        }
        return push;
    }

    // ------------------------------------------------------------------ Pathfinding

    private Vector3 NextWaypoint(Vector3 destination)
    {
        if (Time.time >= repathAt || (destination - pathGoal).sqrMagnitude > 1f) Repath(destination);
        if (!pathValid) return destination;

        while (cornerIndex < corners.Length - 1 && FlatDistance(corners[cornerIndex]) < Mathf.Max(.6f, body.radius))
            cornerIndex++;
        return cornerIndex < corners.Length ? corners[cornerIndex] : destination;
    }

    private void Repath(Vector3 destination)
    {
        repathAt = Time.time + repathInterval;
        pathGoal = destination;
        pathValid = false;

        NavMeshQueryFilter filter = NavFilter;
        if (!NavMesh.SamplePosition(transform.position, out NavMeshHit from, navMeshSearchRadius, filter)) return;
        if (!NavMesh.SamplePosition(destination, out NavMeshHit to, navMeshSearchRadius * 2f, filter)) return;
        if (!NavMesh.CalculatePath(from.position, to.position, filter, path)) return;
        if (path.status == NavMeshPathStatus.PathInvalid || path.corners.Length == 0) return;

        corners = path.corners;
        cornerIndex = corners.Length > 1 ? 1 : 0;
        pathValid = true;
    }

    private float FlatDistance(Vector3 point)
    {
        Vector3 offset = point - transform.position;
        offset.y = 0f;
        return offset.magnitude;
    }

    private void OnDrawGizmosSelected()
    {
        if (!pathValid || corners == null) return;
        Gizmos.color = Color.cyan;
        for (int i = 0; i < corners.Length - 1; i++) Gizmos.DrawLine(corners[i] + Vector3.up * .1f, corners[i + 1] + Vector3.up * .1f);
    }
}
