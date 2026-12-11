using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

/// <summary>
/// Brings The Lurker into a scene. On the Island it follows the day clock (<see cref="QuotaDays"/>): the Lurker
/// arrives a little before dusk, out of sight, and grows bolder as night falls (<see cref="LurkerStalker.Aggression"/>).
/// Later days bring more of them (one more every <see cref="extraLurkerEveryDays"/> days, up to <see cref="maxLurkers"/>),
/// arriving one after another, and bolder from the start. A Lurker killed stays dead until the next day.
/// In scenes without a day clock (test scenes) one arrives after <see cref="spawnDelay"/> seconds instead.
///
/// Put this on any scene object and assign the prefab.
/// </summary>
public sealed class LurkerDirector : MonoBehaviour
{
    [Tooltip("The Lurker prefab (mobs/bosses/Lurker/Prefab/The Lurker).")]
    public LurkerStalker lurkerPrefab;

    [Header("With a day clock (the Island)")]
    [Tooltip("Fraction of the day when the first one arrives. Dusk starts darkening at about 0.62, full night is at 0.96.")]
    [Range(0f, 1f)] public float arriveAtDayFraction = .44f;
    [Tooltip("Each further Lurker arrives this much later in the day than the one before.")]
    [Range(0f, .2f)] public float arrivalSpacing = .06f;
    [Tooltip("Aggression at arrival (dusk) and at full night.")]
    public Vector2 aggressionDuskToNight = new Vector2(.15f, 1f);
    [Tooltip("By the last day, dusk aggression is raised by this much.")]
    [Range(0f, 1f)] public float lastDayAggressionBonus = .35f;
    [Tooltip("One more Lurker a day every this many days (day 1–10: one, 11–20: two, ...).")]
    [Min(1)] public int extraLurkerEveryDays = 10;
    [Min(1)] public int maxLurkers = 5;

    [Header("Without a day clock (test scenes)")]
    [Tooltip("Seconds after the scene starts before it arrives.")]
    [Min(0f)] public float spawnDelay = 5f;
    [Tooltip("Aggression to use when there's no day clock (0 dusk – 1 deep night).")]
    [Range(0f, 1f)] public float testAggression = .35f;

    [Header("Arrival")]
    [Tooltip("How far from the player it arrives, out of sight (m).")]
    public Vector2 arriveDistance = new Vector2(45f, 60f);

    /// <summary>The first Lurker in the scene that is alive, if any.</summary>
    public LurkerStalker Current => active.Count > 0 ? active[0] : null;
    /// <summary>How many Lurkers hunt today.</summary>
    public int TodaysLurkers => clock != null && clock.HasClock
        ? Mathf.Min(maxLurkers, 1 + (clock.Day - 1) / extraLurkerEveryDays + BloodMoon.ExtraLurkers) : 1;

    private readonly List<LurkerStalker> active = new List<LurkerStalker>();
    private QuotaDays clock;
    private Player player;
    private int arrivedToday, dayCounted = -1;
    private float startedAt;

    private void Start()
    {
        clock = FindAnyObjectByType<QuotaDays>();
        player = FindAnyObjectByType<Player>();
        startedAt = Time.time;
    }

    private void Update()
    {
        if (lurkerPrefab == null) return;
        if (player == null) player = FindAnyObjectByType<Player>();
        bool withClock = clock != null && clock.HasClock;
        if (withClock && clock.Day != dayCounted)
        {
            // a new day: the Lurkers still out there count toward today's, the dead ones may come again
            dayCounted = clock.Day;
            arrivedToday = 0;
        }
        active.RemoveAll(l => l == null || l.CurrentMode == LurkerStalker.Mode.Dead);

        if (arrivedToday < TodaysLurkers && active.Count < TodaysLurkers)
        {
            bool due = withClock ? clock.DayFraction >= arriveAtDayFraction + arrivedToday * arrivalSpacing
                                 : Time.time - startedAt >= spawnDelay;
            if (due && player != null && !player.IsDead && Spawn() != null) arrivedToday++;
        }

        float aggression = withClock
            ? Mathf.Lerp(Mathf.Min(1f, aggressionDuskToNight.x + lastDayAggressionBonus * clock.DayDifficulty), aggressionDuskToNight.y, clock.Night)
            : testAggression;
        foreach (LurkerStalker l in active) l.Aggression = aggression;
    }

    /// <summary>Brings a Lurker in now (for testing, or story events).</summary>
    public LurkerStalker Spawn()
    {
        if (lurkerPrefab == null || player == null) return null;
        Vector3 at = ArrivalPoint();
        var lurker = Instantiate(lurkerPrefab, at, Quaternion.LookRotation(Flat(player.transform.position - at)));
        lurker.name = lurkerPrefab.name;
        lurker.Aggression = testAggression;
        active.Add(lurker);
        return lurker;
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
