using System.Collections;
using UnityEngine;

/// <summary>
/// Volcanic eruptions during the boss fight: the ground glows where molten rocks are about to land, then they fall
/// from the sky and burst, hurting anyone close (the player and devils, not the boss). One rock always targets near
/// the player; the rest land around the arena. <see cref="Intensity"/> (set by <see cref="BossEncounter"/>):
/// 0 = off, 1 = fight, 2 = boss enraged (more rocks, more often).
/// </summary>
public sealed class ArenaEruptions : MonoBehaviour
{
    [Tooltip("Middle of the fight area; rocks land within Radius of it.")]
    public Transform center;
    [Min(1f)] public float radius = 32f;

    [Header("Timing")]
    [Tooltip("Seconds between eruptions during the fight (random in this range).")]
    public Vector2 interval = new Vector2(7f, 11f);
    [Tooltip("Seconds between eruptions once the boss is enraged.")]
    public Vector2 enragedInterval = new Vector2(3.5f, 6f);
    [Min(1)] public int rocksPerEruption = 3;
    [Min(1)] public int enragedRocks = 6;
    [Tooltip("Seconds the glowing warning shows before a rock hits. Long enough to step out of it.")]
    [Min(.2f)] public float warningTime = 1.4f;
    [Tooltip("Seconds a rock takes to fall.")]
    [Min(.1f)] public float fallTime = .6f;
    [Min(5f)] public float fallHeight = 35f;

    [Header("Impact")]
    [Min(0f)] public float damage = 22f;
    [Min(.5f)] public float blastRadius = 3.5f;
    [Tooltip("Upward/outward shove for the player at the centre of a blast (m/s).")]
    [Min(0f)] public float knockback = 9f;

    [Header("Prefabs & sounds")]
    [Tooltip("Flat glowing disc shown where a rock will land (scaled to Blast Radius).")]
    public GameObject warningPrefab;
    [Tooltip("The falling rock (needs a MoltenRock component).")]
    public MoltenRock rockPrefab;
    [Tooltip("Fire/smoke burst spawned at each impact.")]
    public ParticleSystem impactPrefab;
    public SoundEffect rumbleSound = new SoundEffect();
    public SoundEffect impactSound = new SoundEffect();

    /// <summary>0 = off, 1 = normal, 2 = enraged.</summary>
    public int Intensity { get; set; }

    /// <summary>How many rocks of each eruption land around the player (the rest fall across the arena).
    /// Raised by <see cref="BossPursuit"/> while the player keeps away from the boss.</summary>
    public int RocksAtPlayer { get; set; } = 1;

    private Transform player;
    private EnemyBrain[] spared = new EnemyBrain[0];
    private float nextEruption;

    /// <summary>Creatures whose own blasts can't hurt them (the boss).</summary>
    public void Spare(params EnemyBrain[] brains) => spared = brains ?? new EnemyBrain[0];

    private void Start()
    {
        var found = FindAnyObjectByType<Player>();
        if (found != null) player = found.transform;
        if (center == null) center = transform;
        nextEruption = Time.time + 4f;
    }

    private void Update()
    {
        if (Intensity <= 0) { nextEruption = Mathf.Max(nextEruption, Time.time + 2f); return; }
        if (Time.time < nextEruption) return;
        Vector2 range = Intensity >= 2 ? enragedInterval : interval;
        nextEruption = Time.time + Random.Range(range.x, range.y);
        Erupt(Intensity >= 2 ? enragedRocks : rocksPerEruption);
    }

    /// <summary>Drops <paramref name="count"/> rocks now (<see cref="RocksAtPlayer"/> of them near the player).
    /// Also usable from other scripts.</summary>
    public void Erupt(int count)
    {
        int atPlayer = Mathf.Max(1, RocksAtPlayer);
        count = Mathf.Max(count, atPlayer);
        CombatFeedback.PlayAt(rumbleSound, player != null ? player.position : center.position, 1f, 200f);
        CameraShake.Shake(player != null ? player.position : center.position, .25f, 200f);
        for (int i = 0; i < count; i++)
        {
            Vector3 aim;
            if (i < atPlayer && player != null)
                // the first lands right by them, the others ring the ground around: keep moving
                aim = player.position + (i == 0 ? Random.insideUnitSphere.Flat() * 2.5f
                                                : Quaternion.Euler(0f, i * 360f / atPlayer, 0f) * Vector3.forward * Random.Range(3.5f, 6f));
            else
                aim = center.position + Random.insideUnitSphere.Flat().normalized * Random.Range(0f, radius);
            if (TryGround(aim, out Vector3 ground)) StartCoroutine(Drop(ground, i * .18f));
        }
    }

    private static bool TryGround(Vector3 around, out Vector3 ground)
    {
        ground = default;
        if (!Physics.Raycast(around + Vector3.up * 40f, Vector3.down, out RaycastHit hit, 80f,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)) return false;
        if (hit.collider.GetComponentInParent<Player>() != null || hit.collider.GetComponentInParent<Creature>() != null)
        {
            // Landed on someone: aim at the ground under them instead.
            if (!Physics.Raycast(hit.point + Vector3.down * .05f, Vector3.down, out hit, 20f,
                    Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)) return false;
        }
        ground = hit.point;
        return true;
    }

    private IEnumerator Drop(Vector3 ground, float delay)
    {
        if (delay > 0f) yield return new WaitForSeconds(delay);

        GameObject warning = null;
        if (warningPrefab != null)
        {
            warning = Instantiate(warningPrefab, ground + Vector3.up * .06f, Quaternion.identity);
            warning.transform.localScale = new Vector3(blastRadius * 2f, 1f, blastRadius * 2f);
        }

        // Launch so the rock lands exactly when the warning ends.
        yield return new WaitForSeconds(Mathf.Max(0f, warningTime - fallTime));
        Vector3 sky = ground + Vector3.up * fallHeight + Random.insideUnitSphere.Flat() * 6f;
        if (rockPrefab != null) Instantiate(rockPrefab, sky, Random.rotation).Launch(sky, ground, fallTime);
        yield return new WaitForSeconds(Mathf.Min(fallTime, warningTime));

        if (warning != null) Destroy(warning);
        Impact(ground);
    }

    private void Impact(Vector3 point)
    {
        if (impactPrefab != null)
        {
            var burst = Instantiate(impactPrefab, point, Quaternion.identity);
            burst.Play();
            Destroy(burst.gameObject, 4f);
        }
        CombatFeedback.PlayAt(impactSound, point, Random.Range(.9f, 1.1f), 80f);
        CameraShake.Shake(point, .6f, 18f);

        foreach (var hit in Physics.OverlapSphere(point, blastRadius, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
        {
            var p = hit.GetComponentInParent<Player>();
            if (p != null && hit is CharacterController && !p.IsDead)
            {
                Vector3 away = p.transform.position - point; away.y = 0f;
                float closeness = 1f - Mathf.Clamp01(away.magnitude / blastRadius);
                Vector3 dir = away.sqrMagnitude > .01f ? away.normalized : Vector3.forward;
                p.TakeDamage(damage * Mathf.Lerp(.5f, 1f, closeness), dir, gameObject);
                if (p.TryGetComponent(out PlayerMovement movement))
                    movement.AddKnockback(dir * knockback * closeness + Vector3.up * knockback * .6f * closeness);
                continue;
            }
            // Living creatures are hit through their CharacterController (one per creature, so one hit each).
            if (!(hit is CharacterController)) continue;
            var creature = hit.GetComponentInParent<Creature>();
            if (creature == null || !creature.IsAlive) continue;
            if (System.Array.Exists(spared, b => b != null && b.gameObject == creature.gameObject)) continue;
            creature.TakeDamage(damage, (creature.transform.position - point).normalized, gameObject);
        }
    }
}

internal static class FlatVectorExtensions
{
    public static Vector3 Flat(this Vector3 v) => new Vector3(v.x, 0f, v.z);
}
