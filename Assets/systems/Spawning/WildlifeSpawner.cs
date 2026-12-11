using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Keeps the island stocked with animals. At the start herds are scattered over the whole island, so there's game
/// to find wherever the player goes. Every animal killed is replaced after a while by a new herd, spawned out of the
/// player's sight and well away from them. Each species can be kept near a place (chickens round camp) or kept away
/// from camp (big cats); nothing spawns in the avoided zones (the wasteland) or in the sea.
/// At night <see cref="AnimalNightRest"/> beds most of them down; they still count, so none are spawned to replace them.
/// </summary>
public sealed class WildlifeSpawner : MonoBehaviour
{
    [System.Serializable]
    public class Species
    {
        public string name = "Animal";
        public GameObject prefab;
        [Min(0)] public int max = 8;
        [Tooltip("Animals per herd (min, max).")]
        public Vector2Int herd = new Vector2Int(1, 3);
        [Tooltip("If set, this species only lives within nearRadius of here.")]
        public Transform near;
        [Min(0f)] public float nearRadius = 30f;
        [Tooltip("Never spawns closer than this to camp (m).")]
        [Min(0f)] public float awayFromCamp = 60f;

        [System.NonSerialized] public readonly List<Creature> alive = new List<Creature>();
        [System.NonSerialized] public float nextSpawnAt;
    }

    public Species[] species = new Species[0];

    [Header("Where")]
    public Transform camp;
    [Tooltip("Zones where no wildlife spawns (the wasteland).")]
    public Transform[] avoidZones = new Transform[0];
    [Min(0f)] public float avoidRadius = 190f;
    [Tooltip("Spawns must be on ground at least this high (sea level + a margin).")]
    public float minHeight = 19.5f;
    [Tooltip("Keep this far in from the terrain's edges (m).")]
    [Min(0f)] public float edgeMargin = 30f;

    [Header("Replacing the hunted")]
    [Tooltip("Seconds after an animal dies before a replacement herd of its kind can appear.")]
    [Min(0f)] public float respawnDelay = 60f;
    [Tooltip("Replacements appear at least this far from the player (m), and out of view.")]
    [Min(0f)] public float minFromPlayer = 80f;
    [Min(.1f)] public float checkEvery = 2f;
    [Tooltip("By the last day (QuotaDays.Difficulty 1) every species' max is multiplied by this (bigger quotas need more game) and replacements come this much faster.")]
    public float lastDayPopulationScale = 1.8f, lastDayRespawnScale = 2f;

    private Player player;
    private Camera view;
    private Terrain terrain;
    private float nextCheck;
    private bool restored;

    /// <summary>Living animals of every species.</summary>
    public int AliveCount
    {
        get { int n = 0; foreach (Species s in species) n += s.alive.Count; return n; }
    }

    private void Start()
    {
        terrain = Terrain.activeTerrain;
        player = FindAnyObjectByType<Player>();
        if (restored) return; // a loaded game brought its own animals back
        foreach (Species s in species)
        {
            int guard = 0;
            while (s.prefab != null && s.alive.Count < Cap(s) && guard++ < 60) SpawnHerd(s, false);
        }
    }

    private void Update()
    {
        if (Time.time < nextCheck) return;
        nextCheck = Time.time + checkEvery;
        if (player == null) player = FindAnyObjectByType<Player>();
        if (view == null || !view.isActiveAndEnabled) view = Camera.main;

        foreach (Species s in species)
        {
            int before = s.alive.Count;
            s.alive.RemoveAll(c => c == null || !c.IsAlive);
            float delay = respawnDelay / Mathf.Lerp(1f, lastDayRespawnScale, QuotaDays.Difficulty);
            if (s.alive.Count < before) s.nextSpawnAt = Mathf.Max(s.nextSpawnAt, Time.time + delay);
            if (s.prefab != null && s.alive.Count < Cap(s) && Time.time >= s.nextSpawnAt)
            {
                SpawnHerd(s, true);
                s.nextSpawnAt = Time.time + delay * .5f;
            }
        }
    }

    /// <summary>Saves every living animal (WorldSave).</summary>
    public void Capture(System.Collections.Generic.List<SavedCreature> into)
    {
        for (int i = 0; i < species.Length; i++)
            foreach (Creature c in species[i].alive)
                if (SaveUtil.Record(c, i) is SavedCreature saved) into.Add(saved);
    }

    /// <summary>
    /// Puts saved animals back instead of stocking the island afresh (call before Start). Species short of their
    /// numbers refill later, out of sight, as if those animals had been hunted.
    /// </summary>
    public void Restore(System.Collections.Generic.List<SavedCreature> saved)
    {
        restored = true;
        foreach (SavedCreature record in saved)
        {
            if (record.group < 0 || record.group >= species.Length) continue;
            Species s = species[record.group];
            if (s.prefab == null) continue;
            GameObject go = SaveUtil.Respawn(s.prefab, record, transform);
            go.name = s.prefab.name;
            SpawnUtil.CullOffscreenAnimation(go);
            Creature c = go.GetComponentInChildren<Creature>();
            if (c != null) s.alive.Add(c);
        }
        foreach (Species s in species) s.nextSpawnAt = Time.time + respawnDelay * .5f;
    }

    /// <summary>How many of this species the island holds today.</summary>
    private int Cap(Species s) => Mathf.RoundToInt(s.max * Mathf.Lerp(1f, lastDayPopulationScale, QuotaDays.Difficulty));

    private void SpawnHerd(Species s, bool hidden)
    {
        if (!FindSpot(s, hidden, out Vector3 centre)) return;
        int size = Mathf.Min(Random.Range(s.herd.x, s.herd.y + 1), Cap(s) - s.alive.Count);
        for (int i = 0; i < size; i++)
        {
            Vector3 at = centre;
            if (i > 0 && !SpawnUtil.Ground(SpawnUtil.InCircle(centre, 7f), 4f, out at)) continue;
            GameObject go = Instantiate(s.prefab, at, Quaternion.Euler(0f, Random.Range(0f, 360f), 0f), transform);
            go.name = s.prefab.name;
            SpawnUtil.CullOffscreenAnimation(go);
            Creature c = go.GetComponentInChildren<Creature>();
            if (c != null) s.alive.Add(c);
        }
    }

    private bool FindSpot(Species s, bool hidden, out Vector3 point)
    {
        Vector3 playerAt = player != null ? player.transform.position : Vector3.positiveInfinity;
        for (int i = 0; i < 30; i++)
        {
            Vector3 probe = s.near != null ? SpawnUtil.InCircle(s.near.position, s.nearRadius) : RandomOnIsland();
            if (!SpawnUtil.Ground(probe, 8f, out point)) continue;
            if (point.y < minHeight) continue;
            if (SpawnUtil.Near(avoidZones, point, avoidRadius)) continue;
            if (camp != null && s.awayFromCamp > 0f && SpawnUtil.Flat(camp.position - point).sqrMagnitude < s.awayFromCamp * s.awayFromCamp) continue;
            if (hidden && player != null)
            {
                // camp animals may appear closer, but never in sight
                float min = s.near != null ? Mathf.Min(minFromPlayer, s.nearRadius * .5f) : minFromPlayer;
                if (SpawnUtil.Flat(point - playerAt).sqrMagnitude < min * min) continue;
                if (SpawnUtil.InView(view, point + Vector3.up)) continue;
            }
            return true;
        }
        point = default;
        return false;
    }

    private Vector3 RandomOnIsland()
    {
        if (terrain == null) return transform.position;
        Vector3 o = terrain.transform.position, size = terrain.terrainData.size;
        var p = new Vector3(Random.Range(o.x + edgeMargin, o.x + size.x - edgeMargin), 0f,
                            Random.Range(o.z + edgeMargin, o.z + size.z - edgeMargin));
        p.y = terrain.SampleHeight(p) + o.y;
        return p;
    }
}
