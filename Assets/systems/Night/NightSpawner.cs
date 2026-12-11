using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Night brings the devils out. From the moment the sun starts to set, enemies spawn around the player, out of
/// sight and beyond the fog, some hunting the player straight away (hunters track the player relentlessly until
/// they reach camp or dawn breaks). More come near corrupted ground (the wasteland).
/// The camp stays safe: nothing spawns near it. At dawn the stragglers slip away (despawn out of view).
/// </summary>
public sealed class NightSpawner : MonoBehaviour
{
    [System.Serializable]
    public class Spawn
    {
        public EnemyBrain prefab;
        [Min(0f)] public float weight = 1f;
    }

    public Spawn[] enemies = new Spawn[0];

    [Header("How many")]
    [Tooltip("Night value (0–1) where spawning starts: .1 is when the sun starts to set.")]
    [Range(0f, 1f)] public float startAtNight = .1f;
    [Tooltip("Most night enemies alive at once at the start of the night and at deep night.")]
    public Vector2Int maxAlive = new Vector2Int(2, 7);
    [Tooltip("Seconds between spawns at the start of the night and at deep night.")]
    public Vector2 spawnEvery = new Vector2(30f, 11f);
    [Tooltip("At full deep night (after the day's 8 minutes): the crowd cap and spawn rate are multiplied by these.")]
    public float deepCrowdScale = 1.6f, deepRateScale = 1.8f;
    [Tooltip("Chance a new spawn comes straight for the player instead of prowling.")]
    [Range(0f, 1f)] public float huntChance = .5f;
    [Tooltip("By the last day (QuotaDays.Difficulty 1): crowd cap and spawn rate multiplied by these, hunt chance raised by the last.")]
    public float lastDayCrowdScale = 2.2f, lastDayRateScale = 1.8f, lastDayHuntBonus = .3f;

    [Header("Where")]
    [Tooltip("Spawn distance from the player (m): beyond the night fog, out of view.")]
    public Vector2 spawnDistance = new Vector2(48f, 75f);
    [Tooltip("Nothing spawns within this distance of a safe zone (m).")]
    [Min(0f)] public float safeRadius = 70f;
    public Transform[] safeZones = new Transform[0];
    [Tooltip("Places that count as corrupted: spawning near them is twice as frequent and allows a bigger crowd.")]
    public Transform[] corruptedZones = new Transform[0];
    [Min(0f)] public float corruptedRadius = 180f;
    [Tooltip("Night enemies further than this from the player (and not fighting) are recycled (m).")]
    [Min(20f)] public float despawnDistance = 150f;

    [Header("Debug")]
    public bool logSpawns;

    /// <summary>The night enemies alive now.</summary>
    public IReadOnlyList<EnemyBrain> Alive => alive;

    private readonly List<EnemyBrain> alive = new List<EnemyBrain>();
    private readonly HashSet<EnemyBrain> hunters = new HashSet<EnemyBrain>();
    private float nextScentAt;
    private Player player;
    private Camera view;
    private float nextSpawnAt;

    private void Start()
    {
        player = FindAnyObjectByType<Player>();
        nextSpawnAt = Time.time + 5f;
    }

    private void Update()
    {
        if (player == null) { player = FindAnyObjectByType<Player>(); if (player == null) return; }
        if (view == null) view = Camera.main;
        alive.RemoveAll(b => b == null || !b.isActiveAndEnabled && b.CurrentState == EnemyBrain.State.Dead);
        float night = IslandNight.Value;
        Vector3 at = player.transform.position;

        // recycle the far-off and, at dawn, the unseen
        for (int i = alive.Count - 1; i >= 0; i--)
        {
            EnemyBrain b = alive[i];
            if (b.CurrentState == EnemyBrain.State.Dead) { alive.RemoveAt(i); continue; }
            float d = Vector3.Distance(b.transform.position, at);
            bool unseen = !InView(b.transform.position + Vector3.up);
            if ((d > despawnDistance && !b.IsEngaged) || (night < startAtNight * .5f && unseen && d > 25f))
            {
                alive.RemoveAt(i);
                Destroy(b.gameObject);
            }
        }

        // hunters keep the player's scent all night: whenever one loses track, it's pointed at them again
        hunters.RemoveWhere(b => b == null || b.CurrentState == EnemyBrain.State.Dead);
        if (Time.time >= nextScentAt)
        {
            nextScentAt = Time.time + 3f;
            bool hunting = night >= startAtNight && !player.IsDead && !Near(safeZones, at, safeRadius * .6f);
            foreach (EnemyBrain h in hunters)
            {
                if (hunting && (!h.IsEngaged || !h.Relentless)) h.ForceEngage(player.transform, true);
                else if (!hunting && h.Relentless) h.Disengage(); // the player made it to camp (or dawn came): they lose the trail
            }
        }

        if (night < startAtNight || player.IsDead || enemies.Length == 0) return;
        float depth = Mathf.InverseLerp(startAtNight, 1f, night);
        bool corrupted = Near(corruptedZones, at, corruptedRadius);
        float deep = IslandNight.DeepValue; // the day is over: more of them, coming faster, and every one hunting
        float hard = QuotaDays.Difficulty; // later days bring more of them, faster
        int cap = Mathf.RoundToInt(Mathf.Lerp(maxAlive.x, maxAlive.y, depth) * (corrupted ? 1.4f : 1f) * Mathf.Lerp(1f, deepCrowdScale, deep)
                                   * Mathf.Lerp(1f, lastDayCrowdScale, hard) * BloodMoon.NightCrowd);
        if (alive.Count >= cap || Time.time < nextSpawnAt) return;
        nextSpawnAt = Time.time + Mathf.Lerp(spawnEvery.x, spawnEvery.y, depth) * (corrupted ? .5f : 1f) * Random.Range(.75f, 1.25f) / Mathf.Lerp(1f, deepRateScale, deep)
                      / Mathf.Lerp(1f, lastDayRateScale, hard) / BloodMoon.NightRate;
        if (Near(safeZones, at, safeRadius * .6f)) return; // resting at camp: nothing crowds in

        if (!FindSpawnPoint(at, out Vector3 point)) return;
        EnemyBrain prefab = Pick();
        if (prefab == null) return;
        EnemyBrain e = Instantiate(prefab, point, Quaternion.LookRotation(Flat(at - point)));
        e.name = prefab.name + " (Night)";
        alive.Add(e);
        if (Random.value < huntChance * Mathf.Lerp(.6f, 1.2f, depth) + deep + lastDayHuntBonus * hard + BloodMoon.NightHunt)
            StartCoroutine(HuntSoon(e));
        if (logSpawns) Debug.Log("[Night] spawned " + e.name + " at " + point + " (" + alive.Count + "/" + cap + ")", e);
    }

    /// <summary>Saves the night enemies still about (WorldSave).</summary>
    public void Capture(List<SavedCreature> into)
    {
        foreach (EnemyBrain e in alive)
        {
            if (e == null) continue;
            int kind = System.Array.FindIndex(enemies, s => s.prefab != null && e.name == s.prefab.name + " (Night)");
            if (kind >= 0 && SaveUtil.Record(e.GetComponent<Creature>(), kind) is SavedCreature saved) into.Add(saved);
        }
    }

    /// <summary>Puts saved night enemies back where they were (they go back to prowling, not hunting).</summary>
    public void Restore(List<SavedCreature> saved)
    {
        foreach (SavedCreature record in saved)
        {
            if (record.group < 0 || record.group >= enemies.Length || enemies[record.group].prefab == null) continue;
            EnemyBrain prefab = enemies[record.group].prefab;
            EnemyBrain e = SaveUtil.Respawn(prefab, record, null);
            e.name = prefab.name + " (Night)";
            alive.Add(e);
        }
    }

    private System.Collections.IEnumerator HuntSoon(EnemyBrain e)
    {
        yield return null; // let it Start (sets up its motor) before giving it a target
        if (e == null) yield break;
        hunters.Add(e);
        if (player != null && !player.IsDead) e.ForceEngage(player.transform, true);
    }

    private bool FindSpawnPoint(Vector3 around, out Vector3 point)
    {
        for (int i = 0; i < 24; i++)
        {
            Vector2 dir = Random.insideUnitCircle.normalized;
            Vector3 probe = around + new Vector3(dir.x, 0f, dir.y) * Random.Range(spawnDistance.x, spawnDistance.y);
            // Humanoid walkable ground only: not lava, not ledges only a giant could stand on
            if (!SpawnUtil.Ground(probe, 6f, out Vector3 hit)) continue;
            if (Near(safeZones, hit, safeRadius)) continue;
            if (InView(hit + Vector3.up) && Vector3.Distance(hit, around) < (RenderSettings.fog ? RenderSettings.fogEndDistance : 999f)) continue;
            if (Mathf.Abs(hit.y - around.y) > 30f) continue;
            point = hit;
            return true;
        }
        point = default;
        return false;
    }

    private EnemyBrain Pick()
    {
        float total = 0f;
        foreach (Spawn s in enemies) if (s.prefab != null) total += s.weight;
        float r = Random.value * total;
        foreach (Spawn s in enemies)
        {
            if (s.prefab == null) continue;
            r -= s.weight;
            if (r <= 0f) return s.prefab;
        }
        return null;
    }

    private bool InView(Vector3 point) => SpawnUtil.InView(view, point);
    private static bool Near(Transform[] zones, Vector3 at, float radius) => SpawnUtil.Near(zones, at, radius);
    private static Vector3 Flat(Vector3 v) => SpawnUtil.Flat(v);
}
