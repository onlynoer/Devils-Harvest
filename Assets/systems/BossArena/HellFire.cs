using UnityEngine;

/// <summary>
/// A fire in the arena: flickers its light and grows with the arena's <see cref="Rage"/> (0 = calm, 1 = boss
/// enraged): more flames and embers, a brighter light. Put it on a fire's root, with its particle systems as children.
/// </summary>
public sealed class HellFire : MonoBehaviour
{
    /// <summary>How fierce every fire and the lava are right now (0 calm – 1 enraged). Set by the boss encounter.</summary>
    /// Also published to shaders as the global <c>_ArenaRage</c> (the glowing cracks flare with it).
    public static float Rage
    {
        get => rage;
        set
        {
            if (Mathf.Approximately(rage, value)) return;
            rage = value;
            Shader.SetGlobalFloat(ArenaRageId, value);
        }
    }
    private static float rage;
    private static readonly int ArenaRageId = Shader.PropertyToID("_ArenaRage");

    public Light glow;
    [Tooltip("Flicker amount (0 = steady).")]
    [Range(0f, 1f)] public float flicker = .35f;
    [Tooltip("Particle emission multiplier at full rage.")]
    [Min(1f)] public float rageBoost = 1.8f;

    private ParticleSystem[] systems = new ParticleSystem[0];
    private float[] baseRates = new float[0];
    private float baseLight, seed, appliedRage = -1f;

    private void Awake()
    {
        systems = GetComponentsInChildren<ParticleSystem>();
        baseRates = new float[systems.Length];
        for (int i = 0; i < systems.Length; i++) baseRates[i] = systems[i].emission.rateOverTimeMultiplier;
        if (glow != null) baseLight = glow.intensity;
        seed = Random.value * 50f;
    }

    private void Update()
    {
        float rage = Rage;
        if (glow != null)
        {
            float n = Mathf.PerlinNoise(Time.time * 6f, seed) * .7f + Mathf.PerlinNoise(Time.time * 17f, seed + 3f) * .3f;
            glow.intensity = baseLight * (1f + rage * .6f) * (1f - flicker * .5f + flicker * n);
        }
        if (Mathf.Abs(rage - appliedRage) < .02f) return;
        appliedRage = rage;
        float boost = Mathf.Lerp(1f, rageBoost, rage);
        for (int i = 0; i < systems.Length; i++)
        {
            var emission = systems[i].emission;
            emission.rateOverTimeMultiplier = baseRates[i] * boost;
        }
    }

    private void OnDisable() => appliedRage = -1f;
}
