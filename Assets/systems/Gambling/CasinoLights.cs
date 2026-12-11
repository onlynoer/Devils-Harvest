using TMPro;
using UnityEngine;

/// <summary>
/// The Gambling Den's lights: strings of marquee bulbs between the lampposts and round the sign, chasing like a
/// casino front; a buzzing neon sign; coloured accent lights; a lamp over the roulette table.
///   - idle: a slow chase, accents breathing;
///   - the wheel spinning: the chase races, the table lamp brightens;
///   - a win: every bulb flashes gold; a loss: everything goes red and dims for a moment.
/// Bulbs switch between shared "on" and "off" materials (one pair per colour), so they batch.
/// Built by Tools ▸ Devils Harvest ▸ Build Casino Lights.
/// </summary>
public sealed class CasinoLights : MonoBehaviour
{
    public RouletteTable table;

    [Header("Bulbs")]
    public Renderer[] bulbs = new Renderer[0];
    [Tooltip("Colour index (into On / Off Materials) of each bulb.")]
    public int[] bulbColours = new int[0];
    public Material[] onMaterials = new Material[0];
    public Material[] offMaterials = new Material[0];
    [Tooltip("Index of the gold colour (wins) and the red colour (losses) in the materials.")]
    public int goldColour, redColour = 1;
    [Tooltip("Seconds per chase step while idle / while the wheel spins.")]
    public float idleStep = .16f, spinStep = .055f;

    [Tooltip("Soft glow round each bulb: one particle per bulb, made at start (the game runs without bloom).")]
    public ParticleSystem halos;
    [Min(0f)] public float haloSize = .55f;
    [Range(0f, 1f)] public float haloStrength = .55f;

    [Header("Lights")]
    public Light tableLamp;
    public Light[] accents = new Light[0];
    [Tooltip("Accent colours at rest (same order as Accents).")]
    public Color[] accentColours = new Color[0];

    [Header("Neon sign")]
    public TMP_Text neon;
    public Material neonOn, neonDim;
    public Light neonLight;

    private int step;
    private float nextStep, flashUntil = -1f, tableLampBase = -1f, neonLightBase = -1f;
    private bool flashWin;
    private float[] accentBase;
    private int[] shown;

    private void OnEnable()
    {
        if (table != null) table.Settled += OnSettled;
        if (tableLamp != null && tableLampBase < 0f) tableLampBase = tableLamp.intensity;
        if (neonLight != null && neonLightBase < 0f) neonLightBase = neonLight.intensity;
        if (accentBase == null)
        {
            accentBase = new float[accents.Length];
            for (int i = 0; i < accents.Length; i++) accentBase[i] = accents[i] != null ? accents[i].intensity : 0f;
        }
        shown = new int[bulbs.Length];
        for (int i = 0; i < shown.Length; i++) shown[i] = -1;
        MakeHalos();
    }

    private ParticleSystem.Particle[] glow;

    private void MakeHalos()
    {
        if (halos == null || bulbs.Length == 0) return;
        glow = new ParticleSystem.Particle[bulbs.Length];
        for (int i = 0; i < bulbs.Length; i++)
        {
            glow[i].position = bulbs[i] != null ? bulbs[i].transform.position : transform.position;
            glow[i].startSize = haloSize * (bulbs[i] != null ? Mathf.Clamp(bulbs[i].transform.lossyScale.x / .11f, .6f, 1.2f) : 1f);
            glow[i].startLifetime = glow[i].remainingLifetime = 1e6f;
            glow[i].startColor = Color.clear;
        }
        halos.Play();
        halos.SetParticles(glow, glow.Length);
    }

    /// <summary>The bulb colours as halo tints (from the "on" materials' emission).</summary>
    private Color HaloColour(int colour)
    {
        var m = onMaterials[colour];
        Color c = m != null && m.HasProperty("_BaseColor") ? m.GetColor("_BaseColor") : Color.white;
        c.a = haloStrength;
        return c;
    }

    private void OnDisable()
    {
        if (table != null) table.Settled -= OnSettled;
    }

    private void OnSettled(bool won)
    {
        flashWin = won;
        flashUntil = Time.time + (won ? 3.2f : 1.8f);
    }

    private void Update()
    {
        bool spinning = table != null && table.Spinning;
        bool flashing = Time.time < flashUntil;
        float left = flashUntil - Time.time;

        if (Time.time >= nextStep)
        {
            nextStep = Time.time + (spinning || (flashing && flashWin) ? spinStep : idleStep);
            step++;
            for (int i = 0; i < bulbs.Length; i++)
            {
                if (bulbs[i] == null) continue;
                int colour = i < bulbColours.Length ? bulbColours[i] : 0;
                bool lit;
                if (flashing && flashWin) { colour = goldColour; lit = (step & 1) == 0; }               // everything gold, blinking
                else if (flashing) { colour = redColour; lit = left > .9f || (step & 2) == 0; }           // red, then sputtering
                else lit = (i + step) % 3 != 0;                                                           // the classic chase
                Show(i, lit ? onMaterials[colour] : offMaterials[colour], colour * 2 + (lit ? 1 : 0));
                if (glow != null) glow[i].startColor = lit ? HaloColour(colour) : Color.clear;
            }
            if (glow != null) halos.SetParticles(glow, glow.Length);
        }

        // the lamp over the table: brighter while the ball runs
        if (tableLamp != null)
            tableLamp.intensity = Mathf.MoveTowards(tableLamp.intensity, tableLampBase * (spinning ? 1.6f : 1f), Time.deltaTime * tableLampBase * 2f);

        // accents: breathe at rest, gold strobe on a win, a red slump on a loss
        float breathe = .8f + .2f * Mathf.Sin(Time.time * 1.3f);
        for (int i = 0; i < accents.Length; i++)
        {
            var light = accents[i];
            if (light == null) continue;
            Color rest = i < accentColours.Length ? accentColours[i] : light.color;
            if (flashing && flashWin)
            {
                light.color = new Color(1f, .78f, .3f);
                light.intensity = accentBase[i] * ((step & 1) == 0 ? 1.8f : .6f);
            }
            else if (flashing)
            {
                light.color = new Color(1f, .12f, .08f);
                light.intensity = accentBase[i] * Mathf.Lerp(.35f, 1.2f, Mathf.Clamp01(left / 1.8f));
            }
            else
            {
                light.color = Color.Lerp(light.color, rest, Time.deltaTime * 3f);
                light.intensity = accentBase[i] * breathe * (spinning ? 1.25f : 1f);
            }
        }

        // the neon buzzes and now and then drops out for a blink
        if (neon != null && neonOn != null && neonDim != null)
        {
            float n = Mathf.PerlinNoise(Time.time * 7f, 3.3f);
            bool off = n < .16f;
            var want = off ? neonDim : neonOn;
            if (neon.fontSharedMaterial != want) neon.fontSharedMaterial = want;
            if (neonLight != null) neonLight.intensity = neonLightBase * (off ? .25f : .9f + .1f * Mathf.Sin(Time.time * 50f));
        }
    }

    private void Show(int i, Material material, int key)
    {
        if (shown[i] == key) return;
        shown[i] = key;
        bulbs[i].sharedMaterial = material;
    }
}
