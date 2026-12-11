using System.Collections;
using UnityEngine;
using UnityEngine.AI;

/// <summary>
/// Stops the boss fight being won by keeping away and shooting. While the player stays far from the boss
/// (or somewhere it can't reach), "wrath" builds; when it's full the boss roars, sinks into the lava and bursts out
/// of the ground under the player with a heavy slam (a glowing warning circle follows the player first, then locks:
/// keep moving to dodge it). While the player is out of reach, the arena's eruptions also aim more rocks at them.
/// Sits on the Boss Encounter object and takes the boss and eruptions from <see cref="BossEncounter"/>.
/// </summary>
[RequireComponent(typeof(BossEncounter))]
public sealed class BossPursuit : MonoBehaviour
{
    [Header("When it leaps")]
    [Tooltip("Gap to the boss (m) beyond which the player counts as keeping away.")]
    [Min(4f)] public float farGap = 14f;
    [Tooltip("Seconds of keeping away before the boss leaps (fight / enraged).")]
    public Vector2 wrathSeconds = new Vector2(6f, 4f);
    [Tooltip("Also leaps if the boss hasn't got within reach of the player for this long (e.g. they're on a ledge).")]
    [Min(1f)] public float unreachableSeconds = 12f;
    [Tooltip("Gap (m) that counts as within reach.")]
    [Min(.5f)] public float reachGap = 4f;
    [Tooltip("Shortest time between two leaps (s).")]
    [Min(1f)] public float leapCooldown = 9f;

    [Header("The leap")]
    [Tooltip("Animator state played as it dives (a roar).")]
    public string diveState = "Roar";
    [Tooltip("Animator state played as it lands.")]
    public string landState = "Slam";
    [Min(.1f)] public float diveTime = .9f;
    [Tooltip("Seconds the warning circle follows the player before it locks in place.")]
    [Min(0f)] public float trackTime = .7f;
    [Tooltip("Seconds between the circle locking and the boss bursting out. The player's window to dodge.")]
    [Min(.2f)] public float lockedTime = .75f;
    [Min(1f)] public float slamRadius = 5f;
    [Min(0f)] public float slamDamage = 32f;
    [Tooltip("Upward and outward shove at the centre of the slam (m/s).")]
    [Min(0f)] public float slamKnockback = 12f;
    [Tooltip("Played as the boss dives and as it bursts out.")]
    public SoundEffect diveSound = new SoundEffect();
    public SoundEffect burstSound = new SoundEffect();

    [Header("Arena")]
    [Tooltip("Eruption rocks aimed at the player while they keep away (normally 1).")]
    [Min(1)] public int rocksAtKiter = 3;

    /// <summary>0–1: how close the boss is to leaping (for UI or effects).</summary>
    public float Wrath => wrath;
    /// <summary>True while the boss is diving, underground or bursting out (its AI is paused).</summary>
    public bool Leaping => leaping;

    private BossEncounter encounter;
    private EnemyBrain boss;
    private ArenaEruptions eruptions;
    private Player player;
    private float wrath, lastInReach, nextLeapAllowed;
    private bool leaping;

    private void Start()
    {
        encounter = GetComponent<BossEncounter>();
        boss = encounter.boss;
        eruptions = encounter.eruptions;
        player = FindAnyObjectByType<Player>();
        lastInReach = Time.time;
    }

    private void Update()
    {
        var stage = encounter.CurrentStage;
        bool fighting = stage == BossEncounter.Stage.Fight || stage == BossEncounter.Stage.Enraged;
        if (!fighting || boss == null || player == null || player.IsDead || leaping)
        {
            if (eruptions != null && !fighting) eruptions.RocksAtPlayer = 1;
            lastInReach = Time.time;
            return;
        }

        float gap = boss.GapTo(player.transform);
        if (gap <= reachGap) lastInReach = Time.time;
        bool far = gap > farGap;
        bool unreachable = Time.time - lastInReach > unreachableSeconds;

        float fill = stage == BossEncounter.Stage.Enraged ? wrathSeconds.y : wrathSeconds.x;
        wrath = far || unreachable
            ? Mathf.Min(1f, wrath + Time.deltaTime / Mathf.Max(.1f, fill))
            : Mathf.Max(0f, wrath - Time.deltaTime / (fill * .5f));
        if (eruptions != null) eruptions.RocksAtPlayer = far || unreachable ? rocksAtKiter : 1;

        if (wrath >= 1f && Time.time >= nextLeapAllowed && CanInterrupt()) StartCoroutine(Leap());
    }

    /// <summary>Not in the middle of a swing, a stagger or its enrage roar.</summary>
    private bool CanInterrupt()
    {
        var s = boss.CurrentState;
        return s == EnemyBrain.State.Chase || s == EnemyBrain.State.Search || s == EnemyBrain.State.Return;
    }

    private IEnumerator Leap()
    {
        leaping = true;
        wrath = 0f;
        var body = boss.GetComponent<CharacterController>();
        var animator = boss.GetComponent<Animator>();
        var renderers = boss.GetComponentsInChildren<Renderer>();

        // 1. it roars and sinks into the ground; its AI is paused until it lands
        boss.Disengage();
        var motor = boss.GetComponent<EnemyMotor>();
        boss.enabled = false;
        if (motor != null) motor.enabled = false;
        Vector3 start = boss.transform.position;
        Vector3 look = player.transform.position - start; look.y = 0f;
        if (look.sqrMagnitude > .01f) boss.transform.rotation = Quaternion.LookRotation(look);
        if (animator != null && !string.IsNullOrEmpty(diveState)) animator.CrossFadeInFixedTime(diveState, .15f);
        CombatFeedback.PlayAt(diveSound, start, .8f, 200f);
        CameraShake.Shake(start, .5f, 80f);
        Burst(start);
        if (body != null) body.enabled = false; // nothing can hit it while it's under
        yield return new WaitForSeconds(diveTime * .5f);
        for (float t = 0f; t < 1f; t += Time.deltaTime / (diveTime * .5f))
        {
            boss.transform.position = start + Vector3.down * 8f * t * t;
            yield return null;
        }
        foreach (var r in renderers) if (r != null) r.enabled = false;
        Burst(start);

        // 2. the ground glows under the player and follows them, then locks
        GameObject warning = null;
        if (eruptions != null && eruptions.warningPrefab != null)
        {
            warning = Instantiate(eruptions.warningPrefab);
            warning.transform.localScale = new Vector3(slamRadius * 2f, 1f, slamRadius * 2f);
        }
        Vector3 spot = Ground(player.transform.position);
        for (float t = 0f; t < trackTime; t += Time.deltaTime)
        {
            if (player != null && !player.IsDead) spot = Ground(player.transform.position);
            if (warning != null) warning.transform.position = spot + Vector3.up * .06f;
            yield return null;
        }
        CombatFeedback.PlayAt(diveSound, spot, 1.2f, 120f);
        CameraShake.Shake(spot, .35f, 40f);
        yield return new WaitForSeconds(lockedTime);
        if (warning != null) Destroy(warning);

        // 3. it bursts out and slams
        Vector3 land = spot;
        if (NavMesh.SamplePosition(spot, out NavMeshHit hit, 6f, NavMesh.AllAreas)) land = hit.position;
        if (player != null)
        {
            Vector3 face = player.transform.position - land; face.y = 0f;
            if (face.sqrMagnitude > .01f) boss.transform.rotation = Quaternion.LookRotation(face);
        }
        foreach (var r in renderers) if (r != null) r.enabled = true;
        if (animator != null && !string.IsNullOrEmpty(landState)) animator.CrossFadeInFixedTime(landState, .05f, 0, .35f);
        for (float t = 0f; t < 1f; t += Time.deltaTime / .18f)
        {
            boss.transform.position = land + Vector3.down * 5f * (1f - t);
            yield return null;
        }
        boss.transform.position = land;
        if (body != null) body.enabled = true;
        Burst(land);
        CombatFeedback.PlayAt(burstSound, land, 1f, 200f);
        CameraShake.Shake(land, 1f, 40f);
        Slam(land);

        yield return new WaitForSeconds(.6f);
        if (motor != null) motor.enabled = true;
        boss.enabled = true;
        lastInReach = Time.time;
        nextLeapAllowed = Time.time + leapCooldown;
        leaping = false;
        if (player != null && !player.IsDead) boss.ForceEngage(player.transform, relentless: true);
    }

    private void Slam(Vector3 point)
    {
        if (player == null || player.IsDead) return;
        Vector3 away = player.transform.position - point; away.y = 0f;
        float distance = away.magnitude;
        if (distance > slamRadius) return;
        float closeness = 1f - Mathf.Clamp01(distance / slamRadius);
        Vector3 dir = away.sqrMagnitude > .01f ? away.normalized : -boss.transform.forward;
        player.TakeDamage(slamDamage * Mathf.Lerp(.55f, 1f, closeness), dir, boss.gameObject);
        if (player.TryGetComponent(out PlayerMovement movement))
            movement.AddKnockback(dir * slamKnockback * Mathf.Lerp(.5f, 1f, closeness) + Vector3.up * slamKnockback * .5f);
    }

    private void Burst(Vector3 at)
    {
        if (eruptions == null || eruptions.impactPrefab == null) return;
        var fx = Instantiate(eruptions.impactPrefab, at, Quaternion.identity);
        fx.transform.localScale *= 2f;
        fx.Play();
        Destroy(fx.gameObject, 4f);
    }

    private static Vector3 Ground(Vector3 around)
    {
        if (Physics.Raycast(around + Vector3.up * 2f, Vector3.down, out RaycastHit hit, 30f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)
            && hit.collider.GetComponentInParent<Player>() == null)
            return hit.point;
        return around;
    }

    private void OnDisable()
    {
        if (eruptions != null) eruptions.RocksAtPlayer = 1;
    }
}
