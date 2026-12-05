using UnityEngine;

/// <summary>
/// Makes a lava surface look molten: its texture slowly flows and its glow breathes. Put it on the lava mesh
/// (URP Lit material with a base map and emission). Uses its own copy of the material, so the asset is untouched.
/// </summary>
[RequireComponent(typeof(Renderer))]
public sealed class LavaSurface : MonoBehaviour
{
    [Tooltip("Texture flow direction and speed (UV units per second).")]
    public Vector2 flow = new Vector2(.004f, .0025f);
    [Tooltip("How much the glow brightens and dims (0 = steady).")]
    [Range(0f, 1f)] public float pulse = .25f;
    [Min(0f)] public float pulseSpeed = .6f;
    [Tooltip("Optional light(s) that flicker with the lava.")]
    public Light[] lights = new Light[0];

    private static readonly int BaseMap = Shader.PropertyToID("_BaseMap");
    private static readonly int EmissionColor = Shader.PropertyToID("_EmissionColor");
    private Material material;
    private Color emission;
    private Vector2 baseOffset;
    private float[] lightBase = new float[0];
    private float seed;

    private void Awake()
    {
        material = GetComponent<Renderer>().material; // per-object copy
        if (material.HasProperty(EmissionColor)) emission = material.GetColor(EmissionColor);
        if (material.HasProperty(BaseMap)) baseOffset = material.GetTextureOffset(BaseMap);
        lightBase = new float[lights.Length];
        for (int i = 0; i < lights.Length; i++) if (lights[i] != null) lightBase[i] = lights[i].intensity;
        seed = Random.value * 100f;
    }

    private void Update()
    {
        float t = Time.time;
        if (material.HasProperty(BaseMap)) material.SetTextureOffset(BaseMap, baseOffset + flow * t);
        float glow = 1f + pulse * (.65f * Mathf.Sin((t + seed) * pulseSpeed * Mathf.PI * 2f) + .35f * Mathf.Sin((t + seed) * pulseSpeed * 5.3f));
        if (material.HasProperty(EmissionColor)) material.SetColor(EmissionColor, emission * glow);
        for (int i = 0; i < lights.Length; i++)
            if (lights[i] != null) lights[i].intensity = lightBase[i] * (glow + .08f * Mathf.PerlinNoise(t * 3f, i * 7.1f + seed));
    }

    private void OnDestroy()
    {
        if (material != null) Destroy(material);
    }
}
