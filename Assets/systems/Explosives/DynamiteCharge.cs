using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// A stick of dynamite in the world: lying about as a pickup (with <see cref="WeaponPickup"/>), or lit and thrown.
/// When its fuse runs out it explodes: damage falling off with distance (less through cover), a shove for anything
/// physical, a flash, a bang and a camera shake. Any other dynamite inside the blast is set off a moment later,
/// so a pile goes up in a chain. Sticks placed in a scene stay gone (picked up or blown up) in the save.
/// </summary>
[DisallowMultipleComponent]
public sealed class DynamiteCharge : MonoBehaviour
{
    [Header("Blast")]
    [Min(1f)] public float radius = 6f;
    [Tooltip("Damage at the centre; it falls to Edge Damage at the rim.")]
    [Min(0f)] public float damage = 120f;
    [Min(0f)] public float edgeDamage = 20f;
    [Tooltip("The player takes this share (you can blow yourself up, but it shouldn't one-shot you).")]
    [Range(0f, 1f)] public float playerShare = .55f;
    [Tooltip("Share of damage that gets through when something solid is between the blast and the target.")]
    [Range(0f, 1f)] public float throughCover = .35f;
    [Tooltip("Shove (m/s) for loose objects and bodies at the centre, falling off with distance.")]
    [Min(0f)] public float force = 9f;
    [Tooltip("Knockback (m/s) for anything it hurts, at the centre; half of it at the rim. Big creatures move less.")]
    [Min(0f)] public float knockback = 16f;
    [Tooltip("Share of the knockback that lifts the target off the ground.")]
    [Range(0f, 1f)] public float knockUp = .45f;
    [Tooltip("Extra knockback for the player, whose movement damps a shove quickly.")]
    [Min(0f)] public float playerKnockback = 2.2f;
    [Tooltip("Fuse given to other dynamite caught in the blast (plus a little per metre), for a rippling chain.")]
    [Min(.05f)] public float chainFuse = .2f;

    [Header("Effects")]
    public GameObject explosionFx;
    public SoundEffect explosionSound = new SoundEffect();
    [Tooltip("Sparks at the end of the fuse while it burns.")]
    public ParticleSystem fuseSparks;
    public Light fuseGlow;

    [Header("Scene placement")]
    [Tooltip("Set on sticks placed in a scene: once picked up or blown up they stay gone in the save.")]
    public bool placedInScene;

    private static readonly List<DynamiteCharge> All = new List<DynamiteCharge>();
    private static AudioClip hiss;

    private float explodeAt = -1f;
    private GameObject owner;
    private bool exploded;
    [Tooltip("Plays the fuse hiss (set up on the prefab).")]
    [SerializeField] private AudioSource fuseAudio;
    [Tooltip("The fuse hiss. Fuse Hiss.wav; synthesized at runtime only if empty.")]
    [SerializeField] private AudioClip hissClip;
    private string saveKey;

    public bool IsLit => explodeAt >= 0f;

    private void Awake()
    {
        All.Add(this);
        enabled = false; // only burns (Update) once lit
        if (!placedInScene) return;
        saveKey = WeaponPickup.SceneKey(transform);
        if (SaveGameService.ActiveSave?.progress.spentAmmoBoxes?.Contains(saveKey) == true) gameObject.SetActive(false);
    }

    private void OnDestroy() => All.Remove(this);

    /// <summary>Called by its pickup when the player takes it: a scene stick stays taken.</summary>
    public void MarkTaken() => MarkSpent();

    private void MarkSpent()
    {
        if (!placedInScene || string.IsNullOrEmpty(saveKey)) return;
        var progress = SaveGameService.ActiveSave?.progress;
        if (progress == null) return;
        if (progress.spentAmmoBoxes == null) progress.spentAmmoBoxes = new List<string>();
        if (!progress.spentAmmoBoxes.Contains(saveKey)) progress.spentAmmoBoxes.Add(saveKey);
    }

    /// <summary>Lights the fuse (or shortens a burning one). <paramref name="by"/> is credited with the damage.</summary>
    public void Ignite(float fuse, GameObject by = null)
    {
        if (exploded) return;
        if (by != null) owner = by;
        float at = Time.time + Mathf.Max(.02f, fuse);
        if (IsLit && at >= explodeAt) return;
        bool wasLit = IsLit;
        explodeAt = at;
        if (wasLit) return;

        // A lit stick can't be picked up, and it falls if it was resting.
        if (TryGetComponent(out WeaponPickup pickup)) pickup.enabled = false;
        if (TryGetComponent(out Rigidbody body)) body.isKinematic = false;
        if (fuseSparks != null) fuseSparks.Play(true);
        if (fuseGlow != null) fuseGlow.enabled = true;
        StartHiss();
        enabled = true;
    }

    private void Update()
    {
        if (!IsLit) return;
        if (fuseGlow != null) fuseGlow.intensity = 1.2f + Mathf.PerlinNoise(Time.time * 18f, 0f) * 1.4f;
        if (Time.time >= explodeAt) Explode();
    }

    public void Explode()
    {
        if (exploded) return;
        exploded = true;
        MarkSpent();
        Vector3 centre = transform.position;

        if (explosionFx != null) Destroy(Instantiate(explosionFx, centre, Quaternion.identity), 5f);
        Explosion.PlayBang(centre, explosionSound, "Dynamite Bang");
        Explosion.Detonate(centre, Blast, owner, transform); // damage, knockback, shove, and a chain to other sticks
        Destroy(gameObject);
    }

    /// <summary>This stick's blast, from its inspector values.</summary>
    public BlastSettings Blast => new BlastSettings
    {
        radius = radius, damage = damage, edgeDamage = edgeDamage, playerShare = playerShare, throughCover = throughCover,
        force = force, knockback = knockback, knockUp = knockUp, playerKnockback = playerKnockback,
    };

    /// <summary>Sets off every other stick within <paramref name="radius"/> a moment later, nearest first (a rippling chain).</summary>
    public static void SetOffAround(Vector3 centre, float radius, GameObject owner, Transform except = null)
    {
        foreach (var other in All.ToArray())
        {
            if (other == null || other.exploded || !other.gameObject.activeInHierarchy) continue;
            if (except != null && other.transform == except) continue;
            float distance = Vector3.Distance(centre, other.transform.position);
            if (distance <= radius) other.Ignite(other.chainFuse + distance * .03f, owner);
        }
    }

    // ---------------------------------------------------------------- the fuse's hiss (an asset; synthesized only as a fallback)

    private void StartHiss()
    {
        if (fuseAudio == null)
        {
            fuseAudio = gameObject.AddComponent<AudioSource>();
            SettingsManager.Route(fuseAudio, AudioChannel.SFX);
            fuseAudio.loop = true;
            fuseAudio.spatialBlend = 1f;
            fuseAudio.rolloffMode = AudioRolloffMode.Linear;
            fuseAudio.maxDistance = 20f;
            fuseAudio.volume = .35f;
        }
        SettingsManager.Route(fuseAudio, AudioChannel.SFX); // the prefab's source too (no-op once routed)
        fuseAudio.clip = hissClip != null ? hissClip : Hiss();
        fuseAudio.Play();
    }

    private static AudioClip Hiss()
    {
        if (hiss != null) return hiss;
        const int rate = 22050;
        var samples = new float[rate];
        var random = new System.Random(5);
        float low = 0f;
        for (int i = 0; i < samples.Length; i++)
        {
            float white = (float)random.NextDouble() * 2f - 1f;
            low += (white - low) * .35f;                                   // take the harsh top off
            float crackle = random.NextDouble() < .004 ? (float)random.NextDouble() * .8f : 0f;
            float wobble = .75f + .25f * Mathf.Sin(i * 2f * Mathf.PI * 7f / rate);
            samples[i] = (white - low) * .5f * wobble + crackle;
        }
        hiss = AudioClip.Create("Fuse Hiss", samples.Length, 1, rate, false);
        hiss.SetData(samples, 0);
        return hiss;
    }
}
