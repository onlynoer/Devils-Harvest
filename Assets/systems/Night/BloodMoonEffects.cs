using UnityEngine;

/// <summary>
/// How a <see cref="BloodMoon"/> day looks and announces itself: a red haze over the day, then at dusk a blood-red
/// moon, crimson fog and sky. Shows a banner at dawn ("a blood moon tonight") and when it rises, and raises
/// <see cref="BloodMoon.Rose"/> (the music plays its sting). Runs after IslandDaylight and IslandNight, tinting
/// the lighting they set each frame (so nothing compounds).
/// </summary>
[DefaultExecutionOrder(110)]
[DisallowMultipleComponent]
public sealed class BloodMoonEffects : MonoBehaviour
{
    [Tooltip("The moon's colour at full blood moon.")]
    public Color moonColor = new Color(1f, .16f, .1f);
    [Tooltip("The sun's colour through the red haze of a blood day.")]
    public Color dayHaze = new Color(1f, .62f, .5f);
    [Tooltip("Fog colour at full blood moon.")]
    public Color nightFog = new Color(.2f, .02f, .025f);
    [Tooltip("Sky tint at full blood moon (the procedural sky's Sky Tint).")]
    public Color skyTint = new Color(.75f, .12f, .1f);
    [Tooltip("How much of the effect shows in daylight (1 = full, as at night).")]
    [Range(0f, 1f)] public float dayStrength = .35f;
    [Tooltip("Part of the day (0 sunrise, 1 nightfall) when the blood moon rises.")]
    [Range(0f, 1f)] public float riseAt = .72f;
    [Tooltip("The moon is this much brighter at full blood moon.")]
    [Min(1f)] public float moonBrightness = 1.8f;

    [Header("Testing")]
    [Tooltip("Makes today a blood day.")]
    public bool forceBloodMoon;

    private QuotaDays clock;
    private Light sun;
    private Material sky;
    private Color baseSkyTint;
    private float strength;
    private int roseDay = -1;

    private void Start()
    {
        clock = QuotaDays.Current != null ? QuotaDays.Current : FindAnyObjectByType<QuotaDays>();
        sun = RenderSettings.sun;
        if (clock == null || !clock.HasClock) return;
        clock.NewDay += OnNewDay;
        BloodMoon.Forced = forceBloodMoon;
        if (!BloodMoon.Today) return;
        if (clock.DayFraction >= riseAt) roseDay = clock.Day; // loaded into a night already red: no fanfare
        else Announce();
        strength = Target(); // a loaded game starts already tinted
    }

    private void OnDestroy()
    {
        if (clock != null) clock.NewDay -= OnNewDay;
        if (sky != null && sky.HasProperty(SkyTintId)) sky.SetColor(SkyTintId, baseSkyTint);
        BloodMoon.Strength = 0f;
    }

    private void OnNewDay(int day)
    {
        if (BloodMoon.Today) Announce();
    }

    private static void Announce() =>
        SecretBanner.ShowMessage("BLOOD MOON TONIGHT", "the devil's creatures will swarm  ·  bodies are worth 50% more");

    private float Target() => BloodMoon.Today ? Mathf.Lerp(dayStrength, 1f, IslandNight.Value) : 0f;

    private static readonly int SkyTintId = Shader.PropertyToID("_SkyTint");

    private void LateUpdate()
    {
        if (forceBloodMoon != BloodMoon.Forced) BloodMoon.Forced = forceBloodMoon;
        if (clock == null || !clock.HasClock) return;

        strength = Mathf.MoveTowards(strength, Target(), Time.deltaTime / 6f);
        BloodMoon.Strength = strength;

        if (BloodMoon.Today && clock.DayFraction >= riseAt && roseDay != clock.Day)
        {
            roseDay = clock.Day;
            SecretBanner.ShowMessage("THE BLOOD MOON RISES", "they're coming  ·  stay by the fire or keep moving");
            BloodMoon.RaiseRose();
        }

        // IslandDaylight swaps in its own copy of the sky: follow it, and remember its untinted colour
        if (RenderSettings.skybox != sky)
        {
            sky = RenderSettings.skybox;
            if (sky != null && sky.HasProperty(SkyTintId)) baseSkyTint = sky.GetColor(SkyTintId);
        }
        if (sky != null && sky.HasProperty(SkyTintId)) sky.SetColor(SkyTintId, Color.Lerp(baseSkyTint, skyTint, strength * .8f));
        if (strength <= 0f) return;

        float night = IslandNight.Value;
        if (sun != null)
        {
            sun.color = Color.Lerp(sun.color, Color.Lerp(dayHaze, moonColor, night), strength * .85f);
            sun.intensity *= Mathf.Lerp(1f, moonBrightness, strength * night);
        }
        Color fog = RenderSettings.fogColor;
        RenderSettings.fogColor = Color.Lerp(fog, Color.Lerp(fog * dayHaze, nightFog, night), strength * .8f);
        var tint = Color.Lerp(Color.white, new Color(1f, .5f, .45f), strength * .7f);
        RenderSettings.ambientSkyColor *= tint;
        RenderSettings.ambientEquatorColor *= tint;
        RenderSettings.ambientGroundColor *= tint;
    }
}
