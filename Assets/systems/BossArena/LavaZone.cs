using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Lava: a trigger volume (put it just under the glowing lava surface). The player burns while touching it — damage
/// every tick, a shove back up and out, and the screen shakes. Creatures that fall in die, and bodies sink and burn
/// away. Works with any number of lava volumes in a scene.
/// </summary>
[RequireComponent(typeof(Collider))]
public sealed class LavaZone : MonoBehaviour
{
    [Header("Player")]
    [Tooltip("Damage per burn tick.")]
    [Min(0f)] public float damagePerTick = 12f;
    [Tooltip("Seconds between burn ticks.")]
    [Min(.05f)] public float tickInterval = .35f;
    [Tooltip("Upward pop on each tick (m/s), so you can scramble out instead of being stuck in it.")]
    [Min(0f)] public float popUp = 8.5f;
    [Tooltip("Horizontal shove toward the nearest safe ground on each tick (m/s).")]
    [Min(0f)] public float shoveOut = 6f;

    [Header("Creatures & bodies")]
    [Tooltip("Creatures (enemies, animals) that touch the lava die.")]
    public bool killsCreatures = true;
    [Tooltip("Seconds a body takes to sink out of sight before it's removed.")]
    [Min(0f)] public float bodySinkTime = 2.5f;
    [Tooltip("Creatures the lava can't kill (e.g. the boss): they climb straight back out onto walkable ground.")]
    public Creature[] immune = new Creature[0];

    [Header("Feedback")]
    public SoundEffect sizzle = new SoundEffect();
    public ParticleSystem splash;

    private readonly Dictionary<Player, float> nextBurn = new Dictionary<Player, float>();
    private readonly HashSet<GameObject> sinking = new HashSet<GameObject>();
    private Collider volume;

    private void Awake()
    {
        volume = GetComponent<Collider>();
        volume.isTrigger = true;
    }

    private readonly Dictionary<Creature, float> overLavaSince = new Dictionary<Creature, float>();

    /// <summary>
    /// Safety net for immune creatures: a big body can wedge across a narrow lava channel, resting on both banks
    /// just above this trigger, and never touch it. If one stands over the lava for a second, lift it out.
    /// </summary>
    private void Update()
    {
        foreach (Creature creature in immune)
        {
            if (creature == null || !creature.IsAlive) continue;
            if (!OverLava(creature.transform.position)) { overLavaSince.Remove(creature); continue; }
            if (!overLavaSince.TryGetValue(creature, out float since)) { overLavaSince[creature] = Time.time; continue; }
            if (Time.time - since < 1f) continue;
            overLavaSince.Remove(creature);
            ClimbOut(creature);
        }
    }

    private bool OverLava(Vector3 position)
    {
        Bounds b = volume.bounds;
        if (position.x < b.min.x || position.x > b.max.x || position.z < b.min.z || position.z > b.max.z) return false;
        // Starts inside the creature's own capsule, so the ray doesn't hit the creature itself.
        return Physics.Raycast(position + Vector3.up * .5f, Vector3.down, out RaycastHit ground, 4f,
                   Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) && ground.point.y < b.max.y;
    }

    private void OnTriggerEnter(Collider other) => Touch(other);
    private void OnTriggerStay(Collider other) => Touch(other);

    private void Touch(Collider other)
    {
        if (other == null) return;

        var player = other.GetComponentInParent<Player>();
        if (player != null)
        {
            if (other is CharacterController) Burn(player);
            return;
        }

        var creature = other.GetComponentInParent<Creature>();
        if (creature == null) return;
        if (creature.IsAlive)
        {
            if (System.Array.IndexOf(immune, creature) >= 0) ClimbOut(creature);
            else if (killsCreatures) creature.TakeDamage(creature.MaxHealth * 10f, Vector3.up, gameObject);
            return;
        }
        if (creature.IsBody && sinking.Add(creature.gameObject))
            StartCoroutine(Sink(creature.gameObject));
    }

    private void ClimbOut(Creature creature)
    {
        Vector3 from = creature.transform.position;
        // Use the NavMesh this creature plans on (a big one gets the "Giant" mesh, already kept back from the edges).
        var filter = new UnityEngine.AI.NavMeshQueryFilter { agentTypeID = 0, areaMask = UnityEngine.AI.NavMesh.AllAreas };
        if (creature.TryGetComponent(out EnemyMotor motor)) filter = motor.NavFilter;
        // The lava itself isn't walkable on the NavMesh, so the nearest NavMesh point is solid ground.
        if (!UnityEngine.AI.NavMesh.SamplePosition(from, out UnityEngine.AI.NavMeshHit ground, 15f, filter)) return;
        if (ground.position.y < volume.bounds.max.y) return;
        var controller = creature.GetComponent<CharacterController>();
        // The nearest NavMesh point is right at the bank. A big body (the boss is ~3 m wide) placed there hangs
        // over the lava and slides straight back in, so step inward until the whole body is on solid ground.
        float radius = controller != null ? controller.radius * Mathf.Max(creature.transform.lossyScale.x, creature.transform.lossyScale.z) : .5f;
        for (int i = 0; i < 4 && UnityEngine.AI.NavMesh.FindClosestEdge(ground.position, out UnityEngine.AI.NavMeshHit edge, filter); i++)
        {
            if (edge.distance >= radius) break;
            Vector3 inward = Vector3.ProjectOnPlane(edge.normal, Vector3.up).normalized;
            if (inward == Vector3.zero) break;
            if (!UnityEngine.AI.NavMesh.SamplePosition(ground.position + inward * (radius - edge.distance + .3f), out UnityEngine.AI.NavMeshHit moved, 1f, filter)) break;
            ground = moved;
        }
        if (controller != null) controller.enabled = false;
        creature.transform.position = ground.position;
        if (controller != null) controller.enabled = true;
        if (splash != null) { splash.transform.position = from; splash.Play(); }
        CameraShake.Shake(ground.position, .4f, 20f);
    }

    private void Burn(Player player)
    {
        if (player.IsDead) return;
        if (nextBurn.TryGetValue(player, out float next) && Time.time < next) return;
        nextBurn[player] = Time.time + tickInterval;

        Vector3 position = player.transform.position;
        Vector3 outward = Vector3.ProjectOnPlane(SafeDirection(position), Vector3.up).normalized;
        player.TakeDamage(damagePerTick, -outward, gameObject);
        if (player.TryGetComponent(out PlayerMovement movement))
            movement.AddKnockback(outward * shoveOut + Vector3.up * popUp);
        CameraShake.Shake(position, .35f, 6f);
        if (sizzle != null && sizzle.HasClip) CombatFeedback.PlayAt(sizzle, position);
        if (splash != null)
        {
            splash.transform.position = new Vector3(position.x, volume.bounds.max.y, position.z);
            splash.Play();
        }
    }

    /// <summary>Points from the lava toward the nearest solid ground that sits above the lava (the way out).</summary>
    private Vector3 SafeDirection(Vector3 from)
    {
        float lavaTop = volume.bounds.max.y;
        for (float distance = 1f; distance <= 14f; distance += 1f)
            for (int i = 0; i < 12; i++)
            {
                Vector3 dir = Quaternion.Euler(0f, i * 30f, 0f) * Vector3.forward;
                Vector3 probe = from + dir * distance;
                if (Physics.Raycast(probe + Vector3.up * 6f, Vector3.down, out RaycastHit ground, 12f,
                        Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) &&
                    ground.point.y > lavaTop + .1f && ground.collider.GetComponentInParent<Player>() == null)
                    return dir;
            }
        return Vector3.up; // nowhere found: just pop straight up
    }

    private System.Collections.IEnumerator Sink(GameObject body)
    {
        foreach (var rb in body.GetComponentsInChildren<Rigidbody>()) { rb.isKinematic = true; }
        foreach (var c in body.GetComponentsInChildren<Collider>()) c.enabled = false;
        float start = Time.time;
        Vector3 from = body.transform.position;
        while (body != null && Time.time - start < bodySinkTime)
        {
            body.transform.position = from + Vector3.down * (2f * (Time.time - start) / bodySinkTime);
            yield return null;
        }
        if (body != null) Destroy(body);
        sinking.Remove(body);
    }
}
