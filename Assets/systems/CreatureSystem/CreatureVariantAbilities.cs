using UnityEngine;
using UnityEngine.AI;

/// <summary>
/// Runs a secret variant's extras on a live creature: its aura particles and light, regeneration, blinking away
/// when hurt and exploding on death. Also announces the find when it dies. Added by <see cref="Creature"/> when
/// the rolled secret needs it; the aura stays on the body after death, the rest stops.
/// </summary>
[DisallowMultipleComponent]
public sealed class CreatureVariantAbilities : MonoBehaviour
{
    private const string MoteMaterial = "Creature Variants/Variant Mote";
    private const float RegenDelay = 3f;

    private Creature creature;
    private CreatureSecret variant;
    private CharacterController body;
    private ParticleSystem aura;
    private Light glowLight;
    private float lastHurtAt = -99f, lightBase;

    public void Setup(Creature owner, CreatureSecret rolled)
    {
        creature = owner;
        variant = rolled;
        body = GetComponent<CharacterController>();
        creature.Damaged += OnDamaged;
        creature.Died += OnDied;
        if (variant.aura != CreatureAura.None) aura = BuildAura(transform, variant);
        if (variant.glowLight) BuildLight();
    }

    private void OnDestroy()
    {
        if (creature == null) return;
        creature.Damaged -= OnDamaged;
        creature.Died -= OnDied;
    }

    private void Update()
    {
        if (glowLight != null) glowLight.intensity = lightBase * (.8f + .2f * Mathf.Sin(Time.time * 2.3f));
        if (creature == null || !creature.IsAlive) return;
        if (variant.regeneration > 0f && Time.time - lastHurtAt > RegenDelay && creature.CurrentHealth < creature.MaxHealth)
            creature.Heal(creature.MaxHealth * variant.regeneration * Time.deltaTime);
    }

    private void OnDamaged(Creature hurt, DamageInfo info)
    {
        lastHurtAt = Time.time;
        if (variant.blinkChance > 0f && hurt.IsAlive && hurt.CurrentHealth > 0f && Random.value < variant.blinkChance) Blink();
    }

    private void OnDied(Creature dead)
    {
        if (glowLight != null) glowLight.enabled = false;
        if (aura != null) { var emission = aura.emission; emission.rateOverTimeMultiplier *= .35f; } // a fading shimmer on the body
        CreatureBodyItem bodyItem = dead.BodyItem;
        SecretBanner.Show(variant.label, bodyItem != null ? BloodMoon.Pay(bodyItem.coins) : 0);
        if (variant.explodesOnDeath) LightFuse();
        enabled = false;
    }

    // ---------------------------------------------------------------- blink

    private void Blink()
    {
        if (body == null || !body.enabled) return;
        Vector3 from = transform.position;
        for (int attempt = 0; attempt < 8; attempt++)
        {
            Vector2 offset = Random.insideUnitCircle.normalized * Random.Range(8f, 15f);
            Vector3 probe = from + new Vector3(offset.x, 0f, offset.y);
            if (!NavMesh.SamplePosition(probe, out NavMeshHit hit, 3f, NavMesh.AllAreas)) continue;
            if (Mathf.Abs(hit.position.y - from.y) > 6f) continue;
            Puff(from);
            body.enabled = false;
            transform.position = hit.position + Vector3.up * .05f;
            body.enabled = true;
            Puff(transform.position);
            return;
        }
    }

    private void Puff(Vector3 at)
    {
        var puff = new GameObject(variant.label + " Puff");
        puff.transform.position = at + Vector3.up * (body != null ? body.height * transform.lossyScale.y * .5f : .5f);
        var particles = puff.AddComponent<ParticleSystem>();
        particles.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        var main = particles.main;
        main.duration = .3f; main.loop = false; main.playOnAwake = false;
        main.startLifetime = new ParticleSystem.MinMaxCurve(.4f, .9f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(1.5f, 4f);
        main.startSize = new ParticleSystem.MinMaxCurve(.08f, .2f);
        main.startColor = variant.auraColor;
        main.stopAction = ParticleSystemStopAction.Destroy;
        var emission = particles.emission;
        emission.rateOverTime = 0f;
        emission.SetBursts(new[] { new ParticleSystem.Burst(0f, 40) });
        var shape = particles.shape; shape.shapeType = ParticleSystemShapeType.Sphere; shape.radius = .4f;
        var renderer = puff.GetComponent<ParticleSystemRenderer>();
        renderer.sharedMaterial = Resources.Load<Material>(MoteMaterial);
        particles.Play();
    }

    // ---------------------------------------------------------------- explode on death

    private void LightFuse()
    {
        var dynamite = Resources.Load<DynamiteItem>("Consumables/Dynamite");
        if (dynamite == null || dynamite.ModelPrefab == null) return;
        Bounds bounds = BodyBounds();
        GameObject charge = Instantiate(dynamite.ModelPrefab, bounds.center, Quaternion.identity);
        charge.name = variant.label + " (Fuse)";
        // only the burning fuse shows; the blast comes from the body itself
        foreach (var renderer in charge.GetComponentsInChildren<MeshRenderer>()) renderer.enabled = false;
        foreach (var collider in charge.GetComponentsInChildren<Collider>()) collider.enabled = false;
        if (charge.TryGetComponent(out WeaponPickup pickup)) pickup.enabled = false;
        var fuse = charge.GetComponent<DynamiteCharge>();
        fuse.Ignite(1.3f);
        if (charge.TryGetComponent(out Rigidbody rigidbody)) rigidbody.isKinematic = true; // Ignite drops it; keep it on the body
    }

    private Bounds BodyBounds()
    {
        var renderers = GetComponentsInChildren<SkinnedMeshRenderer>();
        if (renderers.Length == 0) return new Bounds(transform.position + Vector3.up * .5f, Vector3.one);
        Bounds bounds = renderers[0].bounds;
        for (int i = 1; i < renderers.Length; i++) bounds.Encapsulate(renderers[i].bounds);
        return bounds;
    }

    // ---------------------------------------------------------------- aura and light

    private void BuildLight()
    {
        var holder = new GameObject("Variant Glow");
        holder.transform.SetParent(transform, false);
        Bounds bounds = BodyBounds();
        holder.transform.position = bounds.center + Vector3.up * bounds.extents.y * .6f;
        glowLight = holder.AddComponent<Light>();
        glowLight.type = LightType.Point;
        glowLight.color = variant.auraColor.maxColorComponent > 1f ? variant.auraColor / variant.auraColor.maxColorComponent : variant.auraColor;
        glowLight.range = Mathf.Clamp(bounds.size.magnitude * 2.5f, 3f, 9f);
        glowLight.intensity = lightBase = 2.2f;
        glowLight.shadows = LightShadows.None;
    }

    /// <summary>Particles over the creature's body, following it. Public so dropped variant bodies get it too.</summary>
    public static ParticleSystem BuildAura(Transform creature, CreatureSecret variant)
    {
        var skinned = creature.GetComponentInChildren<SkinnedMeshRenderer>();
        var holder = new GameObject("Variant Aura");
        holder.transform.SetParent(skinned != null ? skinned.rootBone != null ? skinned.rootBone : skinned.transform : creature, false);

        var particles = holder.AddComponent<ParticleSystem>();
        particles.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        var main = particles.main;
        main.loop = true;
        main.playOnAwake = true;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.scalingMode = ParticleSystemScalingMode.Shape;
        main.startColor = variant.auraColor;
        main.maxParticles = 120;
        var emission = particles.emission;
        var shape = particles.shape;
        float size = Mathf.Max(.3f, variant.sizeMultiplier);
        switch (variant.aura)
        {
            case CreatureAura.Glitter:
                main.startLifetime = new ParticleSystem.MinMaxCurve(.5f, 1.1f);
                main.startSpeed = new ParticleSystem.MinMaxCurve(.05f, .3f);
                main.startSize = new ParticleSystem.MinMaxCurve(.025f, .06f);
                main.gravityModifier = .15f;
                emission.rateOverTime = 22f * size;
                break;
            case CreatureAura.Embers:
                main.startLifetime = new ParticleSystem.MinMaxCurve(.6f, 1.4f);
                main.startSpeed = new ParticleSystem.MinMaxCurve(.2f, .7f);
                main.startSize = new ParticleSystem.MinMaxCurve(.03f, .08f);
                main.gravityModifier = -.25f;
                emission.rateOverTime = 26f * size;
                break;
            default: // wisps
                main.startLifetime = new ParticleSystem.MinMaxCurve(1.5f, 3f);
                main.startSpeed = new ParticleSystem.MinMaxCurve(.05f, .2f);
                main.startSize = new ParticleSystem.MinMaxCurve(.06f, .16f);
                main.gravityModifier = -.03f;
                emission.rateOverTime = 10f * size;
                break;
        }
        if (skinned != null)
        {
            shape.shapeType = ParticleSystemShapeType.SkinnedMeshRenderer;
            shape.skinnedMeshRenderer = skinned;
            holder.transform.SetParent(skinned.transform, false);
        }
        else
        {
            shape.shapeType = ParticleSystemShapeType.Sphere;
            shape.radius = .5f * size;
        }
        var colour = particles.colorOverLifetime;
        colour.enabled = true;
        var fade = new Gradient();
        fade.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                     new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, .2f), new GradientAlphaKey(0f, 1f) });
        colour.color = fade;
        var renderer = holder.GetComponent<ParticleSystemRenderer>();
        renderer.sharedMaterial = Resources.Load<Material>(MoteMaterial);
        renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        particles.Play();
        return particles;
    }
}
