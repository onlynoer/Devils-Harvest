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
        // The lava itself isn't walkable on the NavMesh, so the nearest NavMesh point is solid ground.
        if (!UnityEngine.AI.NavMesh.SamplePosition(from, out UnityEngine.AI.NavMeshHit ground, 15f, UnityEngine.AI.NavMesh.AllAreas)) return;
        if (ground.position.y < volume.bounds.max.y) return;
        var controller = creature.GetComponent<CharacterController>();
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
