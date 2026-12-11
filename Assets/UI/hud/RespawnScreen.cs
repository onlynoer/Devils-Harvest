using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// What the player sees and hears while dead and coming back (driven by <see cref="Player"/>):
///   1. collapse: the world goes red at the edges, the camera hits the ground (red flash, thud, ringing ears),
///      the sound of the world gets muffled;
///   2. dark: everything fades to near-black, "Slain" and how you died come up, a slowing heartbeat;
///   3. wake: eyelids flutter open (one false start), a gasp, the muffling lifts, the words leave.
/// Builds its own overlay canvas under the player the first time it's used; sounds are made in code.
/// </summary>
[DisallowMultipleComponent]
public sealed class RespawnScreen : MonoBehaviour
{
    private const int SortingOrder = 80; // over the HUD, under the sleep screen and menus

    private GameObject root;
    private CanvasGroup group;
    private Image flash, veil;
    private RawImage vignette, topLid, bottomLid;
    private RectTransform topRect, bottomRect;
    private TMP_Text title, detail, hint;
    private AudioSource voice, ringing;
    private AudioLowPassFilter muffle;

    private float start = -1f, impactAt = -1f, collapse, dark, wake;
    private float nextBeat;
    private bool gasped, playing;

    private static AudioClip thudClip, beatClip, gaspClip, ringClip;
    private static Texture2D vignetteTexture, lidTexture;

    /// <summary>Seconds into the wake-up (0 = eyes still shut, 1 = fully awake). Read by the camera animation.</summary>
    public float WakeProgress => playing ? Mathf.Clamp01((Time.time - start - collapse - dark) / Mathf.Max(.01f, wake)) : 1f;

    /// <summary>Starts the sequence. Times are the three phases in seconds.</summary>
    public void Play(string titleText, string detailText, float collapseTime, float darkTime, float wakeTime)
    {
        if (root == null) Build();
        collapse = collapseTime; dark = darkTime; wake = wakeTime;
        start = Time.time;
        impactAt = -1f;
        nextBeat = collapse + .25f;
        gasped = false;
        playing = true;
        title.text = titleText;
        detail.text = detailText;
        hint.text = "you come to...";
        root.SetActive(true);
        ApplyMuffle(true);
        if (ringing != null)
        {
            ringing.volume = 0f;
            ringing.Play();
        }
        Update();
    }

    /// <summary>The body hits the ground: red flash, thud and a jolt.</summary>
    public void Impact()
    {
        impactAt = Time.time;
        PlayOneShot(thudClip, .9f, 1f);
    }

    public void Stop()
    {
        playing = false;
        if (root != null) root.SetActive(false);
        if (ringing != null) ringing.Stop();
        ApplyMuffle(false);
    }

    private void OnDisable() => Stop();

    private void Update()
    {
        if (!playing) return;
        float t = Time.time - start;
        float wakeT = t - collapse - dark;

        // ---- darkness: edges first, then the whole screen; the eyelids take over on waking
        float edges = Mathf.SmoothStep(0f, 1f, t / (collapse * .8f));
        float black = wakeT < 0f ? Mathf.SmoothStep(0f, 1f, (t - collapse * .55f) / (collapse * .45f + .5f)) : 0f;
        float tint = wakeT < 0f ? 1f : 1f - Mathf.SmoothStep(0f, 1f, wakeT / (wake * .85f));
        vignette.color = new Color(.32f, .015f, .03f, Mathf.Max(edges * .95f, 0f) * tint);
        veil.color = new Color(.035f, .004f, .01f, black);

        float lid = wakeT < 0f ? 0f : Lids(wakeT);
        SetLids(lid);

        // ---- red flash on impact
        float sinceImpact = impactAt < 0f ? 99f : Time.time - impactAt;
        flash.color = new Color(.75f, .04f, .03f, Mathf.Exp(-sinceImpact * 5f) * .55f);

        // ---- words: come up once it's dark, leave as the eyes open
        float words = Mathf.Clamp01((t - collapse * .7f) / .6f) * (wakeT < 0f ? 1f : 1f - Mathf.Clamp01(wakeT / .5f));
        title.alpha = words;
        title.rectTransform.localScale = Vector3.one * Mathf.Lerp(1.08f, 1f, Mathf.Clamp01((t - collapse * .7f) / 1.4f));
        detail.alpha = words * Mathf.Clamp01((t - collapse * .7f - .35f) / .6f);
        hint.alpha = Mathf.Clamp01((t - collapse - dark * .45f) / .5f) * (wakeT < 0f ? 1f : 1f - Mathf.Clamp01(wakeT / .35f));

        // ---- sound: ringing after the fall, a slowing heartbeat in the dark, a gasp on waking
        if (ringing != null)
        {
            float ring = impactAt < 0f ? 0f : Mathf.Clamp01(sinceImpact / .1f) * Mathf.Exp(-sinceImpact * .7f);
            ringing.volume = ring * .1f;
        }
        if (t >= nextBeat && wakeT < wake * .4f)
        {
            float slowing = Mathf.Clamp01((t - collapse) / (dark + wake * .4f));
            PlayOneShot(beatClip, Mathf.Lerp(.8f, .5f, slowing), 1f);
            nextBeat = t + Mathf.Lerp(.62f, 1.05f, slowing);
        }
        if (!gasped && wakeT >= .3f)
        {
            gasped = true;
            PlayOneShot(gaspClip, .55f, Random.Range(.94f, 1.06f));
        }
        if (muffle != null)
            muffle.cutoffFrequency = wakeT < 0f
                ? Mathf.Lerp(22000f, 550f, Mathf.Sqrt(Mathf.Clamp01(t / collapse)))
                : Mathf.Lerp(550f, 22000f, Mathf.Pow(Mathf.Clamp01(wakeT / wake), 2f));

        if (wakeT >= wake) Stop();
    }

    /// <summary>How shut the eyes are while waking (1 = shut): a peek, they fall shut again, then open properly.</summary>
    private float Lids(float wakeT)
    {
        float k = wakeT / Mathf.Max(.01f, wake);
        if (k < .16f) return Mathf.Lerp(1f, .62f, Mathf.SmoothStep(0f, 1f, k / .16f));       // first peek
        if (k < .3f) return Mathf.Lerp(.62f, .95f, Mathf.SmoothStep(0f, 1f, (k - .16f) / .14f)); // too heavy, they close
        if (k < .62f) return Mathf.Lerp(.95f, .28f, Mathf.SmoothStep(0f, 1f, (k - .3f) / .32f)); // open again
        if (k < .7f) return Mathf.Lerp(.28f, .4f, Mathf.SmoothStep(0f, 1f, (k - .62f) / .08f));  // a blink
        return Mathf.Lerp(.4f, 0f, Mathf.SmoothStep(0f, 1f, (k - .7f) / .3f));                    // awake
    }

    private void SetLids(float shut)
    {
        // each lid covers half the screen when shut, plus its soft edge so no gap shows in the middle
        float h = Mathf.Lerp(-.12f, .62f, shut);
        topRect.anchorMin = new Vector2(-.1f, 1f - h);
        bottomRect.anchorMax = new Vector2(1.1f, h);
        var c = new Color(.02f, .004f, .008f, shut > .001f ? 1f : 0f);
        topLid.color = bottomLid.color = c;
    }

    private void PlayOneShot(AudioClip clip, float volume, float pitch)
    {
        if (voice == null || clip == null) return;
        voice.pitch = pitch;
        voice.PlayOneShot(clip, volume);
    }

    private void ApplyMuffle(bool on)
    {
        var listener = FindListener();
        if (listener == null) return;
        if (muffle == null || muffle.gameObject != listener.gameObject)
        {
            muffle = listener.GetComponent<AudioLowPassFilter>();
            if (muffle == null && on) muffle = listener.gameObject.AddComponent<AudioLowPassFilter>();
        }
        if (muffle == null) return;
        muffle.cutoffFrequency = 22000f;
        muffle.lowpassResonanceQ = 1f;
        muffle.enabled = on;
    }

    private static AudioListener FindListener()
    {
        var cam = Camera.main;
        if (cam != null && cam.TryGetComponent(out AudioListener onCamera)) return onCamera;
        return FindAnyObjectByType<AudioListener>();
    }

    // ------------------------------------------------------------------ building

    private void Build()
    {
        root = new GameObject("Respawn Screen", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(CanvasGroup));
        root.transform.SetParent(transform, false);
        var canvas = root.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = SortingOrder;
        var scaler = root.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = .5f;
        group = root.GetComponent<CanvasGroup>();
        group.blocksRaycasts = false;
        group.interactable = false;

        if (vignetteTexture == null) vignetteTexture = MakeVignette();
        if (lidTexture == null) lidTexture = MakeLid();

        vignette = Stretch<RawImage>("Vignette", Vector2.zero, Vector2.one);
        vignette.texture = vignetteTexture;
        veil = Stretch<Image>("Dark", Vector2.zero, Vector2.one);
        flash = Stretch<Image>("Flash", Vector2.zero, Vector2.one);

        topLid = Stretch<RawImage>("Top Eyelid", new Vector2(-.1f, .5f), new Vector2(1.1f, 1.1f));
        topLid.texture = lidTexture;
        topRect = topLid.rectTransform;
        bottomLid = Stretch<RawImage>("Bottom Eyelid", new Vector2(-.1f, -.1f), new Vector2(1.1f, .5f));
        bottomLid.texture = lidTexture;
        bottomLid.uvRect = new Rect(0f, 1f, 1f, -1f); // soft edge at the top
        bottomRect = bottomLid.rectTransform;

        var font = QuotaDays.Current != null && QuotaDays.Current.displayFont != null
            ? QuotaDays.Current.displayFont
            : Resources.Load<TMP_FontAsset>("Fonts & Materials/FontdinerSwanky-Regular SDF");
        title = Label("Title", font, 118f, new Color(.86f, .12f, .1f), 60f, 150f);
        title.characterSpacing = 6f;
        detail = Label("Cause", null, 34f, new Color(.9f, .82f, .74f), -40f, 44f);
        detail.characterSpacing = 6f;
        hint = Label("Waking", null, 24f, new Color(.7f, .62f, .58f), -170f, 36f);
        hint.fontStyle = FontStyles.Italic;
        hint.characterSpacing = 4f;

        voice = root.AddComponent<AudioSource>();
        voice.playOnAwake = false;
        voice.spatialBlend = 0f;
        voice.priority = 8;
        voice.bypassListenerEffects = true; // stays clear while the world is muffled
        SettingsManager.Route(voice, AudioChannel.SFX);
        ringing = root.AddComponent<AudioSource>();
        ringing.playOnAwake = false;
        ringing.loop = true;
        ringing.spatialBlend = 0f;
        ringing.bypassListenerEffects = true;
        SettingsManager.Route(ringing, AudioChannel.SFX);

        if (thudClip == null) MakeSounds();
        ringing.clip = ringClip;
        root.SetActive(false);
    }

    private T Stretch<T>(string name, Vector2 min, Vector2 max) where T : Graphic
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(T));
        var rect = (RectTransform)go.transform;
        rect.SetParent(root.transform, false);
        rect.anchorMin = min;
        rect.anchorMax = max;
        rect.offsetMin = rect.offsetMax = Vector2.zero;
        var graphic = go.GetComponent<T>();
        graphic.raycastTarget = false;
        graphic.color = Color.clear;
        return graphic;
    }

    private TMP_Text Label(string name, TMP_FontAsset font, float size, Color colour, float y, float height)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(TextMeshProUGUI));
        var rect = (RectTransform)go.transform;
        rect.SetParent(root.transform, false);
        rect.anchorMin = new Vector2(0f, .5f);
        rect.anchorMax = new Vector2(1f, .5f);
        rect.anchoredPosition = new Vector2(0f, y);
        rect.sizeDelta = new Vector2(0f, height);
        var text = go.GetComponent<TextMeshProUGUI>();
        if (font != null) text.font = font;
        text.fontSize = size;
        text.color = colour;
        text.alignment = TextAlignmentOptions.Center;
        text.raycastTarget = false;
        text.alpha = 0f;
        return text;
    }

    private static Texture2D MakeVignette()
    {
        const int size = 128;
        var tex = new Texture2D(size, size, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, name = "Respawn Vignette" };
        var px = new Color32[size * size];
        for (int y = 0; y < size; y++)
        for (int x = 0; x < size; x++)
        {
            float u = (x + .5f) / size * 2f - 1f, v = (y + .5f) / size * 2f - 1f;
            float d = Mathf.Sqrt(u * u * .8f + v * v * 1.15f);
            float a = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.45f, 1.25f, d));
            px[y * size + x] = new Color32(255, 255, 255, (byte)(a * 255f));
        }
        tex.SetPixels32(px);
        tex.Apply(false, true);
        return tex;
    }

    /// <summary>Solid, with a soft dark edge along the bottom (the lid's rim).</summary>
    private static Texture2D MakeLid()
    {
        const int h = 128;
        var tex = new Texture2D(1, h, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, name = "Respawn Eyelid" };
        var px = new Color32[h];
        for (int y = 0; y < h; y++)
        {
            float a = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0f, .22f, (y + .5f) / h));
            px[y] = new Color32(255, 255, 255, (byte)(a * 255f));
        }
        tex.SetPixels32(px);
        tex.Apply(false, true);
        return tex;
    }

    // ------------------------------------------------------------------ sounds (made once, in code)

    private const int Rate = 44100;

    private static void MakeSounds()
    {
        var rng = new System.Random(1337);
        float Noise() => (float)rng.NextDouble() * 2f - 1f;

        // thud: a falling low thump with a dull crunch on top
        thudClip = Make("Respawn Thud", .6f, (t, i) =>
        {
            float pitch = Mathf.Lerp(70f, 34f, Mathf.Clamp01(t / .25f));
            float body = Mathf.Sin(2f * Mathf.PI * pitch * t) * Mathf.Exp(-t * 7f);
            return body * .95f + Noise() * Mathf.Exp(-t * 38f) * .35f;
        }, lowpass: .12f);

        // heartbeat: lub ... dub
        beatClip = Make("Respawn Heartbeat", .55f, (t, i) =>
        {
            float lub = Beat(t, 0f, 52f), dub = Beat(t, .2f, 64f) * .7f;
            return lub + dub;
        }, lowpass: .08f);

        // gasp: a sharp breath in, brightening as it fills the lungs
        float filtered = 0f;
        gaspClip = Make("Respawn Gasp", .85f, (t, i) =>
        {
            float env = Mathf.SmoothStep(0f, 1f, t / .12f) * Mathf.Clamp01((.85f - t) / .3f);
            float bright = Mathf.Lerp(.08f, .35f, Mathf.Clamp01(t / .6f));
            filtered += (Noise() - filtered) * bright;
            return filtered * env * 1.6f;
        });

        // ringing ears: a thin high tone with a slow wobble (loops)
        ringClip = Make("Respawn Ringing", 2f, (t, i) =>
            Mathf.Sin(2f * Mathf.PI * 3150f * t) * (.8f + .2f * Mathf.Sin(2f * Mathf.PI * 1.5f * t)) * .5f
            + Mathf.Sin(2f * Mathf.PI * 4410f * t) * .15f);
    }

    private static float Beat(float t, float at, float freq)
    {
        float k = t - at;
        if (k < 0f) return 0f;
        return Mathf.Sin(2f * Mathf.PI * freq * k) * Mathf.Clamp01(k / .008f) * Mathf.Exp(-k * 22f);
    }

    private static AudioClip Make(string name, float seconds, System.Func<float, int, float> sample, float lowpass = 1f)
    {
        int n = Mathf.CeilToInt(seconds * Rate);
        var data = new float[n];
        float smooth = 0f, peak = .0001f;
        for (int i = 0; i < n; i++)
        {
            float s = sample(i / (float)Rate, i);
            smooth += (s - smooth) * lowpass;
            data[i] = smooth;
            peak = Mathf.Max(peak, Mathf.Abs(smooth));
        }
        float gain = .9f / peak;
        for (int i = 0; i < n; i++) data[i] *= gain;
        var clip = AudioClip.Create(name, n, 1, Rate, false);
        clip.SetData(data, 0);
        return clip;
    }
}
