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
    private static readonly Collider[] Hits = new Collider[64];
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
        PlayBang(centre);
        CameraShake.Shake(centre, .9f, radius * 3.5f);

        // damage: once per target, falling off with distance, reduced through cover
        var damaged = new HashSet<IDamageable>();
        int count = Physics.OverlapSphereNonAlloc(centre, radius, Hits, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < count; i++)
        {
            var hit = Hits[i];
            if (hit == null || hit.transform.IsChildOf(transform)) continue;
            var target = hit.GetComponentInParent<IDamageable>();
            if (target == null || !target.IsAlive || !damaged.Add(target)) continue;
            var targetComponent = (Component)target;
            Vector3 point = hit.ClosestPoint(centre);
            float distance = Vector3.Distance(centre, point);
            float amount = Mathf.Lerp(damage, edgeDamage, Mathf.Clamp01(distance / radius));
            if (Blocked(centre, point, targetComponent.transform)) amount *= throughCover;
            if (target is Player) amount *= playerShare;
            Vector3 direction = (targetComponent.transform.position - centre).normalized;
            target.ApplyDamage(new DamageInfo(amount, direction, owner));
            Knock(targetComponent, centre, distance, amount / Mathf.Max(1f, target is Player ? damage * playerShare : damage));
        }

        // shove anything loose: dropped items, and the ragdolls of anything the blast just killed
        count = Physics.OverlapSphereNonAlloc(centre, radius, Hits, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
        var pushed = new HashSet<Rigidbody>();
        for (int i = 0; i < count; i++)
        {
            var body = Hits[i] != null ? Hits[i].attachedRigidbody : null;
            if (body == null || body.isKinematic || !pushed.Add(body) || body.transform.IsChildOf(transform)) continue;
            body.AddExplosionForce(force, centre, radius, .6f, ForceMode.VelocityChange);
        }

        // chain: other dynamite in range goes off a moment later, nearest first
        foreach (var other in All.ToArray())
        {
            if (other == null || other == this || other.exploded || !other.gameObject.activeInHierarchy) continue;
            float distance = Vector3.Distance(centre, other.transform.position);
            if (distance <= radius) other.Ignite(chainFuse + distance * .03f, owner);
        }

        Destroy(gameObject);
    }

    /// <summary>
    /// Throws a living target away from the blast. The player gets a shove and a hop; creatures are carried along
    /// by <see cref="ExplosionKnockback"/> (their AI keeps steering, so it looks like a stagger, not a teleport).
    /// <paramref name="strength"/> is the share of full damage dealt (less through cover).
    /// </summary>
    private void Knock(Component target, Vector3 centre, float distance, float strength)
    {
        if (target == null || knockback <= 0f) return;
        Vector3 away = target.transform.position - centre;
        away.y = 0f;
        if (away.sqrMagnitude < .0001f)
        {
            Vector2 random = Random.insideUnitCircle.normalized;
            away = new Vector3(random.x, 0f, random.y);
        }
        away.Normalize();
        float speed = knockback * Mathf.Lerp(1f, .5f, Mathf.Clamp01(distance / radius)) * Mathf.Clamp(strength, .5f, 1f);

        if (target is Player && target.TryGetComponent(out PlayerMovement movement))
        {
            float shove = speed * playerKnockback;
            movement.AddKnockback(away * shove * (1f - knockUp) + Vector3.up * Mathf.Min(shove * knockUp, 7f));
            return;
        }
        if (target is Creature creature && !creature.IsAlive) return; // killed: its ragdoll is thrown below
        if (!target.TryGetComponent(out CharacterController controller) || !controller.enabled) return;
        // a boss-sized creature barely budges; a chicken goes flying
        float size = Mathf.Max(1f, controller.height * Mathf.Max(target.transform.lossyScale.y, .01f));
        float heft = Mathf.Clamp(1.8f / size, .15f, 1.2f);
        ExplosionKnockback.Apply(controller, (away * (1f - knockUp) + Vector3.up * knockUp) * speed * heft);
    }

    private static bool Blocked(Vector3 from, Vector3 to, Transform target)
    {
        Vector3 delta = to - from;
        if (delta.sqrMagnitude < .01f) return false;
        if (!Physics.Raycast(from, delta.normalized, out RaycastHit blocker, delta.magnitude - .05f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
            return false;
        return !blocker.transform.IsChildOf(target) && blocker.rigidbody == null;
    }

    private void PlayBang(Vector3 at)
    {
        AudioClip clip = explosionSound?.PickClip();
        if (clip == null) return;
        var bang = new GameObject("Dynamite Bang");
        bang.transform.position = at;
        var source = bang.AddComponent<AudioSource>();
        SettingsManager.Route(source, AudioChannel.SFX);
        source.clip = clip;
        source.volume = explosionSound.volume;
        source.pitch = explosionSound.PickPitch();
        source.spatialBlend = 1f;
        source.rolloffMode = AudioRolloffMode.Linear;
        source.minDistance = 4f;
        source.maxDistance = 90f;
        source.Play();
        Destroy(bang, clip.length / Mathf.Max(.1f, source.pitch) + .2f);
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
