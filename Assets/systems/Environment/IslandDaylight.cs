using UnityEngine;

public sealed class IslandDaylight : MonoBehaviour
{
    private QuotaDays clock;
    private Light sun;
    private Material originalSky, sky;
    private Color sunColor, fog, ambientSky, equator, ground;
    private float strength, exposure, yaw;

    public void Bind(QuotaDays day)
    {
        clock = day;
        sun = RenderSettings.sun;
        if (sun == null) { enabled = false; return; }
        strength = sun.intensity;
        sunColor = sun.color;
        yaw = sun.transform.eulerAngles.y;
        fog = RenderSettings.fogColor;
        ambientSky = RenderSettings.ambientSkyColor;
        equator = RenderSettings.ambientEquatorColor;
        ground = RenderSettings.ambientGroundColor;
        originalSky = RenderSettings.skybox;
        if (originalSky != null && originalSky.HasProperty("_Exposure"))
        {
            sky = new Material(originalSky);
            exposure = sky.GetFloat("_Exposure");
            RenderSettings.skybox = sky;
        }
        Apply(day.DayFraction);
    }

    private void LateUpdate()
    {
        if (clock != null) Apply(clock.DayFraction);
    }

    private void Apply(float day)
    {
        // the day: sunrise (0) -> morning -> noon (.4) -> afternoon -> sunset (.8) -> night (1, the 8-minute mark)
        float night = QuotaDays.NightAt(day);
        float dusk = Mathf.Max(0f, 1f - Mathf.Abs(day - .74f) / .14f);
        float dawn = Mathf.Max(0f, 1f - day / .14f);
        // the sun climbs from morning, peaks, and sinks to the horizon at sunset (day .8); after that the same light
        // is the moon, risen high on the other side. Its brightness dips to almost nothing across the horizon, so
        // the swap from sun to moon is never seen.
        const float sunset = .8f;
        float arc = Mathf.Clamp01(day / sunset);
        float sunHeight = 60f * Mathf.Sin(Mathf.PI * arc);                          // 0° at sunrise, 60° at noon, 0° at sunset
        float moonHeight = Mathf.Lerp(4f, 40f, Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(sunset, 1f, day)));
        bool isMoon = day > sunset;
        float height = isMoon ? moonHeight : Mathf.Max(sunHeight, 1.5f);
        float y = isMoon ? yaw + 180f + 40f * (day - sunset) : yaw + 125f * arc;
        sun.transform.rotation = Quaternion.Euler(height, y, 0f);
        float horizon = 1f - .9f * Mathf.Max(0f, 1f - Mathf.Abs(day - sunset) / .04f); // dim across the swap
        float sunrise = Mathf.Lerp(.45f, 1f, Mathf.SmoothStep(0f, 1f, day / .1f));      // soft early light
        sun.intensity = strength * Mathf.Lerp(1f, .34f, night) * horizon * sunrise;
        var warm = new Color(1f, .59f, .35f);
        sun.color = Color.Lerp(Color.Lerp(sunColor, new Color(.58f,.70f,1f), night), warm, Mathf.Max(dusk * .8f, dawn * .7f));
        RenderSettings.fogColor = Color.Lerp(Color.Lerp(fog, new Color(.16f,.22f,.32f), night), new Color(.63f,.43f,.38f), Mathf.Max(dusk * .65f, dawn * .5f));
        RenderSettings.ambientSkyColor = Color.Lerp(ambientSky, new Color(.34f,.40f,.54f), night);
        RenderSettings.ambientEquatorColor = Color.Lerp(equator, new Color(.24f,.29f,.39f), night);
        RenderSettings.ambientGroundColor = Color.Lerp(ground, new Color(.16f,.19f,.25f), night);
        if (sky != null) sky.SetFloat("_Exposure", exposure * Mathf.Lerp(1f,.23f,night));
    }

    private void OnDestroy()
    {
        if (sky == null) return;
        if (RenderSettings.skybox == sky) RenderSettings.skybox = originalSky;
        Destroy(sky);
    }
}