using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Keeps an enemy area (the wasteland) guarded day and night. Its keepers spawn inside the area at the start, and
/// each one killed is replaced after a delay, out of the player's sight. Enemies treat where they spawned as home
/// and are leashed to it, so the keepers stay in their area unless they're chasing someone.
/// The roaming enemies that come out at sunset are <see cref="NightSpawner"/>'s.
/// </summary>
public sealed class EnemyAreaSpawner : MonoBehaviour
{
    [System.Serializable]
    public class Keeper
    {
        public EnemyBrain prefab;
        [Min(0)] public int count = 3;

        [System.NonSerialized] public readonly List<EnemyBrain> alive = new List<EnemyBrain>();
        [System.NonSerialized] public readonly List<float> respawnAt = new List<float>();
    }

    public Keeper[] keepers = new Keeper[0];

    [Tooltip("The area's radius round this object (m).")]
    [Min(1f)] public float radius = 110f;
    [Tooltip("Seconds before a killed keeper is replaced.")]
    [Min(0f)] public float respawnDelay = 120f;
    [Tooltip("Replacements appear at least this far from the player (m), and out of view.")]
    [Min(0f)] public float minFromPlayer = 45f;
    [Min(.1f)] public float checkEvery = 2f;
    [Tooltip("By the last day (QuotaDays.Difficulty 1) each keeper count is multiplied by this and replacements come this much faster.")]
    public float lastDayCountScale = 2f, lastDayRespawnScale = 2f;

    private Player player;
    private Camera view;
    private float nextCheck;
    private bool restored;

    private void Start()
    {
        player = FindAnyObjectByType<Player>();
        if (restored) return; // a loaded game brought its own keepers back
        foreach (Keeper k in keepers)
            for (int i = 0; i < Cap(k); i++) Spawn(k, false);
    }

    private void Update()
    {
        if (Time.time < nextCheck) return;
        nextCheck = Time.time + checkEvery;
        if (player == null) player = FindAnyObjectByType<Player>();
        if (view == null || !view.isActiveAndEnabled) view = Camera.main;

        foreach (Keeper k in keepers)
        {
            float delay = respawnDelay / Mathf.Lerp(1f, lastDayRespawnScale, QuotaDays.Difficulty);
            for (int i = k.alive.Count - 1; i >= 0; i--)
            {
                EnemyBrain e = k.alive[i];
                if (e != null && e.CurrentState != EnemyBrain.State.Dead) continue;
                k.alive.RemoveAt(i);
                k.respawnAt.Add(Time.time + delay);
            }
            // a later day guards the area with more of them (they arrive the same way, out of sight)
            while (k.alive.Count + k.respawnAt.Count < Cap(k)) k.respawnAt.Add(Time.time);
            for (int i = k.respawnAt.Count - 1; i >= 0; i--)
                if (Time.time >= k.respawnAt[i] && Spawn(k, true)) k.respawnAt.RemoveAt(i);
        }
    }

    /// <summary>How many of this keeper guard the area today.</summary>
    /// <summary>Saves every living keeper (WorldSave). <paramref name="group"/> tells this spawner's apart.</summary>
    public void Capture(System.Collections.Generic.List<SavedCreature> into, int group)
    {
        for (int i = 0; i < keepers.Length; i++)
            foreach (EnemyBrain e in keepers[i].alive)
                if (e != null && SaveUtil.Record(e.GetComponent<Creature>(), group * 100 + i) is SavedCreature saved) into.Add(saved);
    }

    /// <summary>Puts saved keepers back instead of spawning a fresh set (call before Start); missing ones return later.</summary>
    public void Restore(System.Collections.Generic.List<SavedCreature> saved, int group)
    {
        restored = true;
        foreach (SavedCreature record in saved)
        {
            int index = record.group - group * 100;
            if (record.group / 100 != group || index < 0 || index >= keepers.Length || keepers[index].prefab == null) continue;
            Keeper k = keepers[index];
            EnemyBrain e = SaveUtil.Respawn(k.prefab, record, transform);
            e.name = k.prefab.name;
            k.alive.Add(e);
        }
        foreach (Keeper k in keepers)
            while (k.alive.Count + k.respawnAt.Count < Cap(k)) k.respawnAt.Add(Time.time + respawnDelay * .5f);
    }

    private int Cap(Keeper k) => Mathf.RoundToInt(k.count * Mathf.Lerp(1f, lastDayCountScale, QuotaDays.Difficulty));

    private bool Spawn(Keeper k, bool hidden)
    {
        if (k.prefab == null || k.alive.Count >= Cap(k)) return false;
        for (int i = 0; i < 30; i++)
        {
            if (!SpawnUtil.Ground(SpawnUtil.InCircle(transform.position, radius), 6f, out Vector3 point)) continue;
            if (hidden && player != null)
            {
                if (SpawnUtil.Flat(point - player.transform.position).sqrMagnitude < minFromPlayer * minFromPlayer) continue;
                if (SpawnUtil.InView(view, point + Vector3.up)) continue;
            }
            EnemyBrain e = Instantiate(k.prefab, point, Quaternion.Euler(0f, Random.Range(0f, 360f), 0f), transform);
            e.name = k.prefab.name;
            k.alive.Add(e);
            return true;
        }
        return false;
    }

    private void OnDrawGizmosSelected()
    {
        Gizmos.color = new Color(1f, .2f, .1f, .5f);
        Gizmos.DrawWireSphere(transform.position, radius);
    }
}
