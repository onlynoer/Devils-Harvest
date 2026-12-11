using UnityEngine;

/// <summary>
/// Makes nightfall on the island feel dangerous. Works on top of <see cref="IslandDaylight"/> (which turns the sun and
/// sky): the fog closes in, the dark gets deeper than IslandDaylight's soft night, and camp lights swell so they read
/// as the safe place. <see cref="Night"/> is the shared 0 (day) – 1 (deep night) value the other night systems use.
///
/// Reads the day clock (<see cref="QuotaDays"/>). Without one (test scenes) use <see cref="previewNight"/>.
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

    [Header("Deep night (after the day's 8 minutes)")]
    [Tooltip("Seconds over which the deep night closes in once the day is over.")]
    [Min(1f)] public float deepNightFadeSeconds = 45f;
    [Tooltip("Sun (moon) and ambient light are multiplied by these at full deep night, on top of the normal night.")]
    [Range(0f, 1f)] public float deepSunScale = .25f, deepAmbientScale = .4f;
    [Tooltip("Fog start/end (m) at full deep night.")]
    public Vector2 deepFog = new Vector2(3f, 34f);
    [Tooltip("Fog colour at full deep night: a dark blood-red murk.")]
    public Color deepFogColor = new Color(.07f, .015f, .02f);

    [Header("Testing")]
    [Tooltip("0–1 forces the night value (for scenes without a day clock). Negative uses the clock.")]
    [Range(-1f, 1f)] public float previewNight = -1f;

    /// <summary>0 in daylight, rising through dusk to 1 at night.</summary>
    public float Night { get; private set; }
    /// <summary>0 until the day's time is up, then rising to 1: the deep night (darker, closer fog, more danger).</summary>
    public float Deep { get; private set; }
    private float deepTime;

    private QuotaDays clock;
    private Light sun;
    private float[] lightBase;
    private IslandDaylight daylight;
    private float nextDaylightSearch;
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
        clock = FindAnyObjectByType<QuotaDays>();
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
        // once the day is over the dark keeps coming: the game doesn't end, it gets worse
        if (previewNight < 0f && clock != null && clock.DayOver) deepTime += Time.deltaTime;
        else if (clock != null && clock.HasClock && !clock.DayOver) deepTime = 0f; // a new day: the deep night lifts
        Deep = Mathf.SmoothStep(0f, 1f, deepTime / deepNightFadeSeconds);
        // IslandDaylight rewrites the lighting every frame; without it, start from the scene's own values so the
        // darkening doesn't compound frame after frame
        // scenes without a daylight cycle (the Boss Arena) would otherwise search the scene every frame
        if (daylight == null && Time.unscaledTime >= nextDaylightSearch)
        {
            nextDaylightSearch = Time.unscaledTime + 1f;
            daylight = FindAnyObjectByType<IslandDaylight>();
        }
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
        if (Deep > 0f)
        {
            RenderSettings.fogStartDistance = Mathf.Lerp(RenderSettings.fogStartDistance, deepFog.x, Deep);
            RenderSettings.fogEndDistance = Mathf.Lerp(RenderSettings.fogEndDistance, deepFog.y, Deep);
            RenderSettings.fogColor = Color.Lerp(RenderSettings.fogColor, deepFogColor, Deep);
        }

        for (int i = 0; i < terrains.Length; i++)
        {
            if (terrains[i] == null) continue;
            terrains[i].treeDistance = Mathf.Lerp(baseTreeDistance[i], Mathf.Min(baseTreeDistance[i], nightTreeDistance), closing);
            terrains[i].detailObjectDistance = Mathf.Lerp(baseDetailDistance[i], Mathf.Min(baseDetailDistance[i], nightDetailDistance), closing);
        }

        float ambient = Mathf.Lerp(1f, nightAmbientScale, n) * Mathf.Lerp(1f, deepAmbientScale, Deep);
        RenderSettings.ambientSkyColor *= ambient;
        RenderSettings.ambientEquatorColor *= ambient;
        RenderSettings.ambientGroundColor *= ambient;
        if (sun != null) sun.intensity *= Mathf.Lerp(1f, nightSunScale, n) * Mathf.Lerp(1f, deepSunScale, Deep);
        // the sky goes black too (IslandDaylight sets the exposure each frame, so this never compounds)
        var sky = RenderSettings.skybox;
        if (Deep > 0f && daylight != null && daylight.isActiveAndEnabled && sky != null && sky.HasProperty("_Exposure"))
            sky.SetFloat("_Exposure", sky.GetFloat("_Exposure") * Mathf.Lerp(1f, .3f, Deep));

        for (int i = 0; i < nightLights.Length; i++)
        {
            Light l = nightLights[i];
            if (l == null) continue;
            l.intensity = lightBase[i] * Mathf.Lerp(dayLightScale, 1f, Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0f, .5f, n)));
        }
    }

    /// <summary>The current night value, or 0 when there's no IslandNight in the scene.</summary>
    public static float Value => Current != null ? Current.Night : 0f;
    /// <summary>The deep-night value (0 before the day's time is up), or 0 when there's no IslandNight.</summary>
    public static float DeepValue => Current != null ? Current.Deep : 0f;
}
