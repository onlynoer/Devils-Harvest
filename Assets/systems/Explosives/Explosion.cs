using System;
using System.Collections.Generic;
using UnityEngine;
using Random = UnityEngine.Random;

/// <summary>How hard a blast hits (used by dynamite and RPG rockets).</summary>
[Serializable]
public sealed class BlastSettings
{
    [Min(.5f)] public float radius = 6f;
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
    [Tooltip("Rocket jumping: instead of a shove along the ground, the player is thrown straight away from the blast " +
             "at this speed (m/s; 0 = off), so a shot at your feet sends you up and one at a wall sends you off it.")]
    [Min(0f)] public float playerLaunch;
    [Tooltip("Within this distance of the blast the player gets the full launch.")]
    [Min(0f)] public float launchFullWithin = 1.8f;
    [Tooltip("Extra lift added to the launch direction (0 = straight away from the blast), so a shot near your feet " +
             "sends you mostly up rather than skidding along the ground.")]
    [Min(0f)] public float launchLift = .8f;
}

/// <summary>
/// One explosion: damage falling off with distance (less through cover), knockback for anything it hurts, a shove for
/// anything loose, a camera shake, and nearby dynamite set off. Effects (flash, bang) are the caller's.
/// </summary>
public static class Explosion
{
    private static readonly Collider[] Hits = new Collider[96];

    /// <param name="ignore">Something that shouldn't hit itself (e.g. the dynamite stick going off).</param>
    public static void Detonate(Vector3 centre, BlastSettings blast, GameObject owner, Transform ignore = null)
    {
        CameraShake.Shake(centre, .9f, blast.radius * 3.5f);

        var damaged = new HashSet<IDamageable>();
        int count = Physics.OverlapSphereNonAlloc(centre, blast.radius, Hits, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < count; i++)
        {
            var hit = Hits[i];
            if (hit == null || (ignore != null && hit.transform.IsChildOf(ignore))) continue;
            var target = hit.GetComponentInParent<IDamageable>();
            if (target == null || !target.IsAlive || !damaged.Add(target)) continue;
            var targetComponent = (Component)target;
            Vector3 point = hit.ClosestPoint(centre);
            float distance = Vector3.Distance(centre, point);
            float amount = Mathf.Lerp(blast.damage, blast.edgeDamage, Mathf.Clamp01(distance / blast.radius));
            if (Blocked(centre, point, targetComponent.transform)) amount *= blast.throughCover;
            if (target is Player) amount *= blast.playerShare;
            Vector3 direction = (targetComponent.transform.position - centre).normalized;
            target.ApplyDamage(new DamageInfo(amount, direction, owner));
            float full = target is Player ? blast.damage * blast.playerShare : blast.damage;
            Knock(targetComponent, centre, distance, amount / Mathf.Max(1f, full), blast);
        }

        // shove anything loose: dropped items, and the ragdolls of anything the blast just killed
        count = Physics.OverlapSphereNonAlloc(centre, blast.radius, Hits, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
        var pushed = new HashSet<Rigidbody>();
        for (int i = 0; i < count; i++)
        {
            var body = Hits[i] != null ? Hits[i].attachedRigidbody : null;
            if (body == null || body.isKinematic || !pushed.Add(body) || (ignore != null && body.transform.IsChildOf(ignore))) continue;
            body.AddExplosionForce(blast.force, centre, blast.radius, .6f, ForceMode.VelocityChange);
        }

        DynamiteCharge.SetOffAround(centre, blast.radius, owner, ignore);
    }

    /// <summary>
    /// Throws a living target away from the blast. The player gets a shove and a hop (or, with
    /// <see cref="BlastSettings.playerLaunch"/>, a rocket jump); creatures are carried along by
    /// <see cref="ExplosionKnockback"/>. <paramref name="strength"/> is the share of full damage dealt.
    /// </summary>
    private static void Knock(Component target, Vector3 centre, float distance, float strength, BlastSettings blast)
    {
        if (target == null) return;
        if (target is Player && target.TryGetComponent(out PlayerMovement movement))
        {
            if (blast.playerLaunch > 0f)
            {
                // away from the blast in 3D, from the player's middle: under your feet is straight up
                Vector3 middle = target.transform.position + Vector3.up * .9f;
                if (target.TryGetComponent(out CharacterController capsule)) middle = target.transform.TransformPoint(capsule.center);
                Vector3 off = middle - centre;
                float reach = off.magnitude;
                float falloff = reach <= blast.launchFullWithin ? 1f :
                    Mathf.Lerp(1f, .25f, Mathf.InverseLerp(blast.launchFullWithin, blast.radius, reach));
                Vector3 outward = reach > .01f ? off / reach : Vector3.up;
                Vector3 launch = (outward + Vector3.up * blast.launchLift).normalized * blast.playerLaunch * falloff;
                movement.AddKnockback(launch);
                return;
            }
            if (blast.knockback <= 0f) return;
            float shove = KnockSpeed(blast, distance, strength) * blast.playerKnockback;
            Vector3 flat = Away(target, centre);
            movement.AddKnockback(flat * shove * (1f - blast.knockUp) + Vector3.up * Mathf.Min(shove * blast.knockUp, 7f));
            return;
        }
        if (blast.knockback <= 0f) return;
        if (target is Creature creature && !creature.IsAlive) return; // killed: its ragdoll is thrown with the loose things
        if (!target.TryGetComponent(out CharacterController controller) || !controller.enabled) return;
        // a boss-sized creature barely budges; a chicken goes flying
        float size = Mathf.Max(1f, controller.height * Mathf.Max(target.transform.lossyScale.y, .01f));
        float heft = Mathf.Clamp(1.8f / size, .15f, 1.2f);
        Vector3 away = Away(target, centre);
        ExplosionKnockback.Apply(controller, (away * (1f - blast.knockUp) + Vector3.up * blast.knockUp) * KnockSpeed(blast, distance, strength) * heft);
    }

    private static float KnockSpeed(BlastSettings blast, float distance, float strength) =>
        blast.knockback * Mathf.Lerp(1f, .5f, Mathf.Clamp01(distance / blast.radius)) * Mathf.Clamp(strength, .5f, 1f);

    private static Vector3 Away(Component target, Vector3 centre)
    {
        Vector3 away = target.transform.position - centre;
        away.y = 0f;
        if (away.sqrMagnitude < .0001f)
        {
            Vector2 random = Random.insideUnitCircle.normalized;
            away = new Vector3(random.x, 0f, random.y);
        }
        return away.normalized;
    }

    private static bool Blocked(Vector3 from, Vector3 to, Transform target)
    {
        Vector3 delta = to - from;
        if (delta.sqrMagnitude < .01f) return false;
        if (!Physics.Raycast(from, delta.normalized, out RaycastHit blocker, delta.magnitude - .05f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
            return false;
        return !blocker.transform.IsChildOf(target) && blocker.rigidbody == null;
    }

    /// <summary>A one-off 3D bang at <paramref name="at"/> on the SFX channel.</summary>
    public static void PlayBang(Vector3 at, SoundEffect sound, string name = "Explosion Bang")
    {
        AudioClip clip = sound?.PickClip();
        if (clip == null) return;
        var bang = new GameObject(name);
        bang.transform.position = at;
        var source = bang.AddComponent<AudioSource>();
        SettingsManager.Route(source, AudioChannel.SFX);
        source.clip = clip;
        source.volume = sound.volume;
        source.pitch = sound.PickPitch();
        source.spatialBlend = 1f;
        source.rolloffMode = AudioRolloffMode.Linear;
        source.minDistance = 4f;
        source.maxDistance = 90f;
        source.Play();
        UnityEngine.Object.Destroy(bang, clip.length / Mathf.Max(.1f, source.pitch) + .2f);
    }
}
