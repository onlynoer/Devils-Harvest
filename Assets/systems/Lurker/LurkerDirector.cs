using UnityEngine;
using UnityEngine.AI;

/// <summary>
/// Brings The Lurker into a scene. On the Island it follows the day clock (<see cref="FirstQuotaDay"/>): the Lurker
/// arrives a little before dusk, out of sight, and grows bolder as night falls (<see cref="LurkerStalker.Aggression"/>).
/// In scenes without a day clock (test scenes) it arrives after <see cref="spawnDelay"/> seconds instead.
///
/// One Lurker at a time. Put this on any scene object and assign the prefab.
/// </summary>
public sealed class LurkerDirector : MonoBehaviour
{
    [Tooltip("The Lurker prefab (mobs/bosses/Lurker/Prefab/The Lurker).")]
    public LurkerStalker lurkerPrefab;

    [Header("With a day clock (the Island)")]
    [Tooltip("Fraction of the day when it arrives. Dusk starts darkening at about 0.52, full night is at 0.93.")]
    [Range(0f, 1f)] public float arriveAtDayFraction = .44f;
    [Tooltip("Aggression at arrival (dusk) and at full night.")]
    public Vector2 aggressionDuskToNight = new Vector2(.15f, 1f);

    [Header("Without a day clock (test scenes)")]
    [Tooltip("Seconds after the scene starts before it arrives.")]
    [Min(0f)] public float spawnDelay = 5f;
    [Tooltip("Aggression to use when there's no day clock (0 dusk – 1 deep night).")]
    [Range(0f, 1f)] public float testAggression = .35f;

    [Header("Arrival")]
    [Tooltip("How far from the player it arrives, out of sight (m).")]
    public Vector2 arriveDistance = new Vector2(45f, 60f);
    [Tooltip("Once killed, it doesn't come back this session.")]
    public bool onceOnly = true;

    /// <summary>The Lurker in the scene, if it has arrived and isn't dead.</summary>
    public LurkerStalker Current => current != null && current.CurrentMode != LurkerStalker.Mode.Dead ? current : null;

    private LurkerStalker current;
    private FirstQuotaDay clock;
    private Player player;
    private bool killed;
    private float startedAt;

    private void Start()
    {
        clock = FindAnyObjectByType<FirstQuotaDay>();
        player = FindAnyObjectByType<Player>();
        startedAt = Time.time;
    }

    private void Update()
    {
        if (lurkerPrefab == null) return;
        if (player == null) player = FindAnyObjectByType<Player>();
        bool withClock = clock != null && clock.HasClock;

        if (current == null && !(onceOnly && killed))
        {
            bool due = withClock ? clock.DayFraction >= arriveAtDayFraction : Time.time - startedAt >= spawnDelay;
            if (due && player != null && !player.IsDead) Spawn();
        }
        if (current == null) return;
        if (current.CurrentMode == LurkerStalker.Mode.Dead) { killed = true; current = null; return; }

        current.Aggression = withClock
            ? Mathf.Lerp(aggressionDuskToNight.x, aggressionDuskToNight.y, clock.Night)
            : testAggression;
    }

    /// <summary>Brings the Lurker in now, if there isn't one already (for testing, or story events).</summary>
    public LurkerStalker Spawn()
    {
        if (current != null || lurkerPrefab == null || player == null) return current;
        Vector3 at = ArrivalPoint();
        current = Instantiate(lurkerPrefab, at, Quaternion.LookRotation(Flat(player.transform.position - at)));
        current.name = lurkerPrefab.name;
        current.Aggression = testAggression;
        return current;
    }

    private Vector3 ArrivalPoint()
    {
        Vector3 origin = player.transform.position;
        Vector3 back = -Flat(Camera.main != null ? Camera.main.transform.forward : player.transform.forward);
        if (back == Vector3.zero) back = Vector3.back;
        for (int i = 0; i < 40; i++)
        {
            Vector3 dir = Quaternion.Euler(0f, Random.Range(-100f, 100f) * (i < 20 ? 1f : 1.8f), 0f) * back.normalized;
            Vector3 probe = origin + dir * Random.Range(arriveDistance.x, arriveDistance.y) * (i < 30 ? 1f : .5f);
            if (NavMesh.SamplePosition(probe, out NavMeshHit hit, 6f, NavMesh.AllAreas)) return hit.position;
        }
        // No NavMesh near: drop it onto whatever ground is behind the player.
        Vector3 fallback = origin + back.normalized * arriveDistance.x;
        if (Physics.Raycast(fallback + Vector3.up * 50f, Vector3.down, out RaycastHit ground, 120f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
            return ground.point;
        return fallback;
    }

    private static Vector3 Flat(Vector3 v)
    {
        v.y = 0f;
        return v.sqrMagnitude < .0001f ? Vector3.forward : v;
    }
}
