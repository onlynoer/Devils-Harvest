using UnityEngine;

/// <summary>
/// Makes nightfall on the island feel dangerous. Works on top of <see cref="IslandDaylight"/> (which turns the sun and
/// sky): the fog closes in, the dark gets deeper than IslandDaylight's soft night, and camp lights swell so they read
/// as the safe place. <see cref="Night"/> is the shared 0 (day) – 1 (deep night) value the other night systems use.
///
/// Reads the day clock (<see cref="FirstQuotaDay"/>). Without one (test scenes) use <see cref="previewNight"/>.
/// </summary>
[DefaultExecutionOrder(100)] // after IslandDaylight's LateUpdate, so this darkens what it set
public sealed class IslandNight : MonoBehaviour
{
    /// <summary>The island night in the loaded scene (null when there isn't one).</summary>
    public static IslandNight Current { get; private set; }

    [Header("Fog")]
    [Tooltip("Linear fog start/end (m) in daylight.")]
    public Vector2 dayFog = new Vector2(70f, 560f);
    [Tooltip("Linear fog start/end (m) at full night: you can't see far.")]
    public Vector2 nightFog = new Vector2(6f, 62f);
    [Tooltip("Fog colour at full night (dusk keeps IslandDaylight's colour).")]
    public Color nightFogColor = new Color(.035f, .045f, .07f);

    [Header("Darkness")]
    [Tooltip("Sun intensity is multiplied by this at full night (on top of IslandDaylight's own dimming).")]
    [Range(0f, 1f)] public float nightSunScale = .32f;
    [Tooltip("Ambient light is multiplied by this at full night.")]
    [Range(0f, 1f)] public float nightAmbientScale = .38f;

    [Header("Safe lights")]
    [Tooltip("Camp fires, lanterns and torches: dim by day, full at night.")]
    public Light[] nightLights = new Light[0];
    [Range(0f, 1f)] public float dayLightScale = .25f;

    [Header("Performance")]
    [Tooltip("Terrain tree draw distance (m) at full night: nothing past the fog needs drawing.")]
    [Min(20f)] public float nightTreeDistance = 120f;
    [Tooltip("Terrain grass/detail draw distance (m) at full night.")]
    [Min(10f)] public float nightDetailDistance = 40f;

    [Header("Testing")]
    [Tooltip("0–1 forces the night value (for scenes without a day clock). Negative uses the clock.")]
    [Range(-1f, 1f)] public float previewNight = -1f;

    /// <summary>0 in daylight, rising through dusk to 1 at deep night.</summary>
    public float Night { get; private set; }

    private FirstQuotaDay clock;
    private Light sun;
    private float[] lightBase;
    private IslandDaylight daylight;
    private Color baseFog, baseSky, baseEquator, baseGround;
    private float baseSun;
    private Terrain[] terrains;
    private float[] baseTreeDistance, baseDetailDistance;

    private void OnEnable() => Current = this;
    private void OnDisable()
    {
        if (Current == this) Current = null;
        if (terrains == null) return;
        for (int i = 0; i < terrains.Length; i++)
        {
            if (terrains[i] == null) continue;
            terrains[i].treeDistance = baseTreeDistance[i];
            terrains[i].detailObjectDistance = baseDetailDistance[i];
        }
    }

    private void Start()
    {
        clock = FindAnyObjectByType<FirstQuotaDay>();
        sun = RenderSettings.sun;
        lightBase = new float[nightLights.Length];
        for (int i = 0; i < nightLights.Length; i++) if (nightLights[i] != null) lightBase[i] = nightLights[i].intensity;
        RenderSettings.fog = true;
        RenderSettings.fogMode = FogMode.Linear;
        baseFog = RenderSettings.fogColor;
        baseSky = RenderSettings.ambientSkyColor; baseEquator = RenderSettings.ambientEquatorColor; baseGround = RenderSettings.ambientGroundColor;
        if (sun != null) baseSun = sun.intensity;
        terrains = Terrain.activeTerrains;
        baseTreeDistance = new float[terrains.Length];
        baseDetailDistance = new float[terrains.Length];
        for (int i = 0; i < terrains.Length; i++)
        {
            baseTreeDistance[i] = terrains[i].treeDistance;
            baseDetailDistance[i] = terrains[i].detailObjectDistance;
        }
    }

    private void LateUpdate()
    {
        Night = previewNight >= 0f ? previewNight : clock != null && clock.HasClock ? clock.Night : 0f;
        float n = Night;
        // IslandDaylight rewrites the lighting every frame; without it, start from the scene's own values so the
        // darkening doesn't compound frame after frame
        if (daylight == null) daylight = FindAnyObjectByType<IslandDaylight>();
        if (daylight == null || !daylight.isActiveAndEnabled)
        {
            RenderSettings.fogColor = baseFog;
            RenderSettings.ambientSkyColor = baseSky; RenderSettings.ambientEquatorColor = baseEquator; RenderSettings.ambientGroundColor = baseGround;
            if (sun != null) sun.intensity = baseSun;
        }
        // the last stretch of dusk falls fast: the fog rolls in before full dark
        float closing = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.1f, .75f, n));
        RenderSettings.fogStartDistance = Mathf.Lerp(dayFog.x, nightFog.x, closing);
        RenderSettings.fogEndDistance = Mathf.Lerp(dayFog.y, nightFog.y, closing);
        RenderSettings.fogColor = Color.Lerp(RenderSettings.fogColor, nightFogColor, Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.35f, 1f, n)));

        for (int i = 0; i < terrains.Length; i++)
        {
            if (terrains[i] == null) continue;
            terrains[i].treeDistance = Mathf.Lerp(baseTreeDistance[i], Mathf.Min(baseTreeDistance[i], nightTreeDistance), closing);
            terrains[i].detailObjectDistance = Mathf.Lerp(baseDetailDistance[i], Mathf.Min(baseDetailDistance[i], nightDetailDistance), closing);
        }

        float ambient = Mathf.Lerp(1f, nightAmbientScale, n);
        RenderSettings.ambientSkyColor *= ambient;
        RenderSettings.ambientEquatorColor *= ambient;
        RenderSettings.ambientGroundColor *= ambient;
        if (sun != null) sun.intensity *= Mathf.Lerp(1f, nightSunScale, n);

        for (int i = 0; i < nightLights.Length; i++)
        {
            Light l = nightLights[i];
            if (l == null) continue;
            l.intensity = lightBase[i] * Mathf.Lerp(dayLightScale, 1f, Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0f, .5f, n)));
        }
    }

    /// <summary>The current night value, or 0 when there's no IslandNight in the scene.</summary>
    public static float Value => Current != null ? Current.Night : 0f;
}
