using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// A pool of poisoned water: a trigger volume just under the green surface. Wading in poisons the player
/// (see <see cref="PoisonStatus"/>): it hurts while you're in it and keeps hurting for a while after you climb out.
/// Animals and monsters that wander in are hurt too. Built by Devils Harvest ▸ Island ▸ Build Poison Pools and Mud.
/// </summary>
[RequireComponent(typeof(Collider))]
public sealed class PoisonPool : MonoBehaviour
{
    [Header("Player")]
    [Tooltip("Damage per second while standing in the pool.")]
    [Min(0f)] public float damagePerSecond = 7f;
    [Tooltip("Damage per second after climbing out, until the poison wears off.")]
    [Min(0f)] public float lingerDamagePerSecond = 2.5f;
    [Tooltip("Seconds the poison lasts after you last touched the pool.")]
    [Min(.5f)] public float lingerSeconds = 8f;
    [Tooltip("Seconds between damage ticks.")]
    [Min(.1f)] public float tickInterval = 1f;
    [Tooltip("Shown with the powerups while poisoned, as a timer. Its duration should match Linger Seconds.")]
    public PowerupData statusEffect;

    [Header("Creatures")]
    [Tooltip("Damage per second to animals and monsters standing in the pool (0 = they're unharmed).")]
    [Min(0f)] public float creatureDamagePerSecond = 6f;
    [Tooltip("Creatures the pool never hurts (e.g. a boss).")]
    public Creature[] immune = new Creature[0];

    [Header("Feedback")]
    [Tooltip("Played when the poison first gets you.")]
    public SoundEffect sting = new SoundEffect();
    [Tooltip("Played when something wades in.")]
    public SoundEffect splash = new SoundEffect();

    // where Devils Harvest ▸ Island ▸ Build Poison Pools and Mud put it (so a rebuild doesn't carve the terrain again)
    [HideInInspector] public Vector3 builtCentre;
    [HideInInspector] public float builtRadius;
    [HideInInspector] public int builtSeed;

    private float lastSplash = -1f;

    private void Awake()
    {
        GetComponent<Collider>().isTrigger = true;
        foreach (var source in GetComponentsInChildren<AudioSource>()) SettingsManager.Route(source, AudioChannel.SFX);
    }

    /// <summary>True if <paramref name="source"/> is a poison pool (its damage ticks are kept quiet: no camera kick).</summary>
    public static bool IsPoison(GameObject source) => source != null && source.GetComponent<PoisonPool>() != null;

    private void OnTriggerEnter(Collider other)
    {
        if (Time.time - lastSplash < .4f) return;
        if (other.GetComponentInParent<Player>() == null && other.GetComponentInParent<Creature>() == null) return;
        lastSplash = Time.time;
        CombatFeedback.PlayAt(splash, other.transform.position, 1f, 25f);
    }

    private void Update()
    {
        var inside = PlayerInside();
        if (inside != null) PoisonStatus.For(inside).Expose(this);
        HurtCreatures();
    }

    private Player player;
    private Collider area;
    private float nextLook;

    /// <summary>
    /// The player, if their feet are inside this area. Checked every frame against the collider's shape: a
    /// standing CharacterController doesn't get trigger "stay" messages reliably.
    /// </summary>
    private Player PlayerInside()
    {
        if (player == null)
        {
            if (Time.unscaledTime < nextLook) return null;
            nextLook = Time.unscaledTime + 1f;
            player = FindAnyObjectByType<Player>();
            if (player == null) return null;
        }
        if (area == null) area = GetComponent<Collider>();
        if (player.IsDead || area == null || !area.enabled) return null;
        Vector3 feet = player.transform.position + Vector3.up * .25f;
        if (!area.bounds.Contains(feet)) return null;
        return (area.ClosestPoint(feet) - feet).sqrMagnitude < .0001f ? player : null;
    }

    private float nextSweep;
    private static readonly Collider[] Found = new Collider[32];
    private readonly HashSet<Creature> hurtThisSweep = new HashSet<Creature>();

    /// <summary>Once per tick: hurts every creature standing in the pool (looked up by overlap, not trigger
    /// messages, which animals moved by a controller don't send reliably).</summary>
    private void HurtCreatures()
    {
        if (creatureDamagePerSecond <= 0f || Time.time < nextSweep) return;
        nextSweep = Time.time + tickInterval;
        if (area == null) area = GetComponent<Collider>();
        Bounds b = area.bounds;
        int count = Physics.OverlapBoxNonAlloc(b.center, b.extents, Found, Quaternion.identity, ~0, QueryTriggerInteraction.Ignore);
        hurtThisSweep.Clear();
        for (int i = 0; i < count; i++)
        {
            var creature = Found[i].GetComponentInParent<Creature>();
            if (creature == null || !creature.IsAlive || !hurtThisSweep.Add(creature) || System.Array.IndexOf(immune, creature) >= 0) continue;
            Vector3 feet = creature.transform.position + Vector3.up * .15f;
            if ((area.ClosestPoint(feet) - feet).sqrMagnitude > .0001f) continue;
            creature.TakeDamage(creatureDamagePerSecond * tickInterval, Vector3.up, gameObject);
        }
    }

    public void PlayStingSound() => CombatFeedback.PlayAt(sting, transform.position, 1f, 40f);
}
