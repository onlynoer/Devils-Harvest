using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Prey beds down at night: as it gets dark, most wild animals out of the player's sight quietly disappear (they've
/// gone to ground), so hunting after dark is scarce and risky. They come back at dawn. Animals the player is chasing,
/// can see, or that are already dead are left alone.
/// </summary>
public sealed class AnimalNightRest : MonoBehaviour
{
    [Tooltip("Night value (0–1) above which animals start bedding down.")]
    [Range(0f, 1f)] public float restAtNight = .5f;
    [Tooltip("Fraction of animals that stay out all night.")]
    [Range(0f, 1f)] public float stayOut = .2f;
    [Tooltip("Animals closer than this to the player are never hidden (m).")]
    [Min(0f)] public float keepWithin = 40f;
    [Tooltip("Seconds between checks.")]
    [Min(.1f)] public float checkEvery = 1.5f;

    private readonly List<Creature> resting = new List<Creature>();
    private readonly HashSet<Creature> nightOwls = new HashSet<Creature>();
    private readonly HashSet<Creature> decided = new HashSet<Creature>();
    private Player player;
    private Camera view;
    private float nextCheck;

    /// <summary>How many animals are bedded down right now.</summary>
    public int RestingCount => resting.Count;

    private void Update()
    {
        if (Time.time < nextCheck) return;
        nextCheck = Time.time + checkEvery;
        if (player == null) player = FindAnyObjectByType<Player>();
        if (view == null) view = Camera.main;
        if (player == null) return;
        float night = IslandNight.Value;

        if (night < restAtNight * .7f)
        {
            // dawn: everyone comes back (a few at a time, out of view)
            for (int i = resting.Count - 1; i >= 0; i--)
            {
                Creature c = resting[i];
                if (c == null) { resting.RemoveAt(i); continue; }
                if (InView(c.transform.position + Vector3.up)) continue;
                c.gameObject.SetActive(true);
                resting.RemoveAt(i);
            }
            decided.Clear();
            nightOwls.Clear();
            return;
        }
        if (night < restAtNight) return;

        foreach (CreatureAI ai in FindObjectsByType<CreatureAI>())
        {
            Creature c = ai.GetComponent<Creature>();
            if (c == null || !c.IsAlive || c.IsBody || ai.IsEngaged || ai.IsFleeing) continue;
            if (!decided.Contains(c))
            {
                decided.Add(c);
                if (Random.value < stayOut) nightOwls.Add(c);
            }
            if (nightOwls.Contains(c)) continue;
            if (Vector3.Distance(c.transform.position, player.transform.position) < keepWithin) continue;
            if (InView(c.transform.position + Vector3.up)) continue;
            c.gameObject.SetActive(false);
            resting.Add(c);
        }
    }

    private bool InView(Vector3 point)
    {
        if (view == null) return false;
        Vector3 vp = view.WorldToViewportPoint(point);
        bool onScreen = vp.z > 0f && vp.x > -.05f && vp.x < 1.05f && vp.y > -.05f && vp.y < 1.05f;
        return onScreen && vp.z < (RenderSettings.fog ? RenderSettings.fogEndDistance : 200f);
    }
}
