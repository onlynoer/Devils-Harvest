using UnityEngine;

/// <summary>
/// Drives the lava's glow: flickers the lights along the lava and brightens everything when the arena's fire rises
/// (<see cref="HellFire.Rage"/>, e.g. when the boss enrages). The flowing itself is done by the
/// "Devils Harvest/Molten Lava" shader. Uses its own copy of the material, so the asset is untouched.
/// </summary>
[RequireComponent(typeof(Renderer))]
public sealed class LavaSurface : MonoBehaviour
{
    [Tooltip("How much brighter the lava gets at full rage.")]
    [Min(0f)] public float rageGlow = .45f;
    [Tooltip("Lights that flicker with the lava.")]
    public Light[] lights = new Light[0];

    private static readonly int Glow = Shader.PropertyToID("_Glow");
    private Material material;
    private float baseGlow = 1f;
    private float[] lightBase = new float[0];

    private void Awake()
    {
        material = GetComponent<Renderer>().material; // per-object copy
        if (material.HasProperty(Glow)) baseGlow = material.GetFloat(Glow);
        lightBase = new float[lights.Length];
        for (int i = 0; i < lights.Length; i++) if (lights[i] != null) lightBase[i] = lights[i].intensity;
    }

    private void Update()
    {
        float rage = 1f + HellFire.Rage * rageGlow;
        if (material.HasProperty(Glow)) material.SetFloat(Glow, baseGlow * rage);
        float t = Time.time;
        for (int i = 0; i < lights.Length; i++)
            if (lights[i] != null)
                lights[i].intensity = lightBase[i] * rage * (.85f + .3f * Mathf.PerlinNoise(t * 1.3f, i * 7.1f));
    }

    private void OnDestroy()
    {
        if (material != null) Destroy(material);
    }
}
