using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// Full-screen loading screen used for every scene change: <c>LoadingScreen.Load("DevilsHarvest_Island")</c>.
/// Fades in over the current scene, loads the next one in the background with a progress bar, then keeps covering it
/// (with time and sound paused) until the new scene has settled (a few smooth frames in a row, so terrain, shaders
/// and spawners are warmed up) before fading out. Shows the level's picture from Resources/Loading/&lt;scene&gt;
/// (rendered by LevelPreviewRenderer) and rotating tips. Builds its own UI, so no scene needs to contain it.
/// </summary>
public sealed class LoadingScreen : MonoBehaviour
{
    /// <summary>True from the moment a load starts until the screen has faded away.</summary>
    public static bool Busy { get; private set; }

    const float FadeIn = .3f, FadeOut = .6f, MinShown = 1.6f, MinSettle = 1.25f, SettleTimeout = 8f, TipSeconds = 4.5f;
    const int SmoothFramesNeeded = 12;

    static readonly Color Ember = new Color(.88f, .36f, .14f);
    static readonly Color Gold = new Color(.95f, .76f, .5f);
    static readonly Color Ivory = new Color(.93f, .89f, .82f);

    static readonly string[] Tips =
    {
        "Offer meat at the Devil's Altar before the day ends. The quota grows every day.",
        "The dealer pays coins for bodies, and coins buy better guns.",
        "Devils leave the wasteland when the sun sets. Be ready by dusk.",
        "Another Lurker joins the hunt every ten days.",
        "Animals roam the whole island. Hunt them for meat.",
        "Survive fifty days and the devil is satisfied.",
        "Carry what you kill to the altar. The devil only takes meat.",
    };

    /// <summary>Resources path of the baked prefab (Tools ▸ Devils Harvest ▸ Bake Runtime Content).</summary>
    public const string PrefabPath = "UI Screens/Loading Screen";

    [SerializeField] CanvasGroup group;
    [SerializeField] Image bar, art;
    [SerializeField] AspectRatioFitter artFit;
    [SerializeField] TMP_Text percent, tip, title;
    float shown;
    int tipIndex;
    float nextTip = TipSeconds;

    /// <summary>Loads <paramref name="sceneName"/> behind the loading screen. Ignored while a load is under way.</summary>
    public static void Load(string sceneName)
    {
        if (Busy || string.IsNullOrEmpty(sceneName)) return;
        Busy = true;
        var prefab = Resources.Load<LoadingScreen>(PrefabPath);
        LoadingScreen screen = prefab != null ? Instantiate(prefab) : new GameObject("Loading Screen").AddComponent<LoadingScreen>();
        screen.name = "Loading Screen";
        DontDestroyOnLoad(screen.gameObject);
        screen.StartCoroutine(screen.Run(sceneName));
    }

    IEnumerator Run(string sceneName)
    {
        if (group == null) Build();
        Show(sceneName);
        tipIndex = Random.Range(0, Tips.Length);
        tip.text = Tips[tipIndex];

        // fade in over whatever is on screen
        for (float t = 0f; t < FadeIn; t += Time.unscaledDeltaTime) { group.alpha = t / FadeIn; Tick(0f); yield return null; }
        group.alpha = 1f;

        var op = SceneManager.LoadSceneAsync(sceneName);
        if (op == null) { Debug.LogError("LoadingScreen: can't load scene '" + sceneName + "' (is it in Build Settings?)"); Finish(); yield break; }
        op.allowSceneActivation = false;
        float shownProgress = 0f;
        while (op.progress < .9f || shown < MinShown)
        {
            shownProgress = Mathf.MoveTowards(shownProgress, Mathf.Clamp01(op.progress / .9f) * .8f, Time.unscaledDeltaTime * .8f);
            Tick(shownProgress);
            yield return null;
        }
        op.allowSceneActivation = true;
        while (!op.isDone) { Tick(shownProgress); yield return null; }

        // the scene is in: hold it still and quiet until it runs smoothly
        Time.timeScale = 0f;
        AudioListener.pause = true;
        int smooth = 0;
        float waited = 0f;
        while ((smooth < SmoothFramesNeeded || waited < MinSettle) && waited < SettleTimeout)
        {
            float dt = Time.unscaledDeltaTime;
            waited += dt;
            smooth = dt < 1f / 40f ? smooth + 1 : 0;
            float settled = Mathf.Min((float)smooth / SmoothFramesNeeded, waited / MinSettle);
            shownProgress = Mathf.MoveTowards(shownProgress, .8f + .2f * Mathf.Clamp01(settled), dt);
            Tick(shownProgress);
            yield return null;
        }
        Tick(1f);
        yield return new WaitForSecondsRealtime(.15f);

        Time.timeScale = 1f;
        AudioListener.pause = false;
        for (float t = 0f; t < FadeOut; t += Time.unscaledDeltaTime) { group.alpha = 1f - t / FadeOut; yield return null; }
        Finish();
    }

    void Finish()
    {
        Time.timeScale = 1f;
        AudioListener.pause = false;
        Busy = false;
        Destroy(gameObject);
    }

    void Tick(float progress)
    {
        shown += Time.unscaledDeltaTime;
        bar.fillAmount = progress;
        percent.text = "LOADING  " + Mathf.RoundToInt(progress * 100f) + "%";
        if (shown > nextTip) { nextTip += TipSeconds; tipIndex++; tip.text = Tips[tipIndex % Tips.Length]; }
    }

    // ------------------------------------------------------------------ UI

    /// <summary>The scene's title and picture.</summary>
    void Show(string sceneName)
    {
        group.alpha = 0f;
        title.text = Title(sceneName);
        var picture = Resources.Load<Sprite>("Loading/" + sceneName);
        art.gameObject.SetActive(picture != null);
        if (picture == null) return;
        art.sprite = picture;
        artFit.aspectRatio = (float)picture.texture.width / picture.texture.height;
    }

    /// <summary>Builds the screen on a new object. The editor bake saves this as the prefab.</summary>
    public static LoadingScreen BuildForBake()
    {
        var screen = new GameObject("Loading Screen").AddComponent<LoadingScreen>();
        screen.Build();
        return screen;
    }

    void Build()
    {
        var canvas = gameObject.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 5000;
        var scaler = gameObject.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = .5f;
        gameObject.AddComponent<GraphicRaycaster>(); // swallows clicks while loading
        group = gameObject.AddComponent<CanvasGroup>();
        group.alpha = 0f;

        var display = Resources.Load<TMP_FontAsset>("Fonts & Materials/FontdinerSwanky-Regular SDF");
        var body = Resources.Load<TMP_FontAsset>("Fonts & Materials/LiberationSans SDF");

        Box("Black", transform, Vector2.zero, Vector2.one, Color.black);

        art = Box("Art", transform, Vector2.zero, Vector2.one, Color.white);
        artFit = art.gameObject.AddComponent<AspectRatioFitter>();
        artFit.aspectMode = AspectRatioFitter.AspectMode.EnvelopeParent;
        art.gameObject.AddComponent<LoadingArtDrift>();
        art.gameObject.SetActive(false);

        // darken toward the bottom so the text reads
        var shade = Box("Shade", transform, Vector2.zero, new Vector2(1f, .55f), Color.white);
        shade.sprite = Resources.Load<Sprite>("UI Screens/Loading Shade");
        if (shade.sprite == null) shade.sprite = VerticalFade();
        shade.color = new Color(0f, 0f, 0f, .92f);

        title = Label("Title", display, 92f, Color.white, new Vector2(120f, 230f), new Vector2(1400f, 120f));
        title.enableVertexGradient = true;
        title.colorGradient = new VertexGradient(new Color(1f, .62f, .3f), new Color(1f, .62f, .3f), new Color(.7f, .1f, .05f), new Color(.7f, .1f, .05f));

        tip = Label("Tip", body, 28f, Ivory, new Vector2(124f, 172f), new Vector2(1300f, 44f));
        tip.alpha = .85f;

        var track = Box("Bar Track", transform, Vector2.zero, Vector2.zero, new Color(1f, 1f, 1f, .12f));
        Place(track.rectTransform, new Vector2(124f, 110f), new Vector2(1000f, 6f));
        bar = Box("Bar", track.transform, Vector2.zero, Vector2.one, Ember);
        bar.sprite = Resources.Load<Sprite>("UI Screens/Solid");
        if (bar.sprite == null) bar.sprite = Solid();
        bar.type = Image.Type.Filled;
        bar.fillMethod = Image.FillMethod.Horizontal;
        bar.fillAmount = 0f;

        percent = Label("Percent", body, 20f, Gold, new Vector2(124f, 70f), new Vector2(600f, 30f));
        percent.characterSpacing = 8f;
        percent.fontStyle = FontStyles.Bold;
    }

    static string Title(string scene)
    {
        switch (scene)
        {
            case "DevilsHarvest_Island": return "The Island";
            case "BossArena": return "The Devil's Arena";
            case "MainMenu": return "Devil's Harvest";
            default: return scene;
        }
    }

    Image Box(string name, Transform parent, Vector2 min, Vector2 max, Color color)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(Image));
        var r = (RectTransform)go.transform;
        r.SetParent(parent, false);
        r.anchorMin = min; r.anchorMax = max; r.offsetMin = r.offsetMax = Vector2.zero;
        var img = go.GetComponent<Image>();
        img.color = color;
        img.raycastTarget = name == "Black";
        return img;
    }

    TMP_Text Label(string name, TMP_FontAsset font, float size, Color color, Vector2 pos, Vector2 box)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(TextMeshProUGUI));
        go.transform.SetParent(transform, false);
        Place((RectTransform)go.transform, pos, box);
        var text = go.GetComponent<TextMeshProUGUI>();
        if (font != null) text.font = font;
        text.fontSize = size; text.color = color; text.raycastTarget = false;
        text.alignment = TextAlignmentOptions.BottomLeft;
        text.textWrappingMode = TextWrappingModes.NoWrap;
        return text;
    }

    static void Place(RectTransform r, Vector2 pos, Vector2 size)
    {
        r.anchorMin = r.anchorMax = r.pivot = Vector2.zero;
        r.anchoredPosition = pos; r.sizeDelta = size;
    }

    static Sprite solid, fade;

    static Sprite Solid()
    {
        if (solid == null) solid = Sprite.Create(Texture2D.whiteTexture, new Rect(0, 0, 4, 4), new Vector2(.5f, .5f));
        return solid;
    }

    /// <summary>Opaque at the bottom, clear at the top.</summary>
    static Sprite VerticalFade()
    {
        if (fade != null) return fade;
        var tex = new Texture2D(4, 128, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
        for (int y = 0; y < 128; y++)
        {
            float t = y / 127f;
            float a = 1f - t * t * (3f - 2f * t);
            for (int x = 0; x < 4; x++) tex.SetPixel(x, y, new Color(1f, 1f, 1f, a));
        }
        tex.Apply();
        fade = Sprite.Create(tex, new Rect(0, 0, 4, 128), new Vector2(.5f, .5f));
        return fade;
    }
}
