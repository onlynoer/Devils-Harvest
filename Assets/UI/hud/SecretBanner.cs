using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// "SECRET FOUND" banner, shown for a few seconds near the top of the screen when a secret creature variant is
/// killed. Builds its own overlay canvas the first time it's needed.
/// </summary>
public sealed class SecretBanner : MonoBehaviour
{
    private const float Hold = 3.2f, Fade = .45f;
    private static SecretBanner instance;

    /// <summary>Resources path of the baked prefab (Tools ▸ Devils Harvest ▸ Bake Runtime Content).</summary>
    public const string PrefabPath = "UI Screens/Secret Banner";

    [SerializeField] private CanvasGroup group;
    [SerializeField] private TMP_Text title, detail;
    private float shownAt = -99f;

    /// <summary>Raised when a secret variant is announced (the music plays its sting).</summary>
    public static event System.Action SecretShown;

    public static void Show(string variantName, int coins)
    {
        ShowMessage(variantName, coins > 0 ? "SECRET FOUND  ·  its body sells for " + coins + " coins" : "SECRET FOUND");
        SecretShown?.Invoke();
    }

    /// <summary>Shows the banner with any title and line (events such as the Blood Moon use it too).</summary>
    public static void ShowMessage(string heading, string line)
    {
        if (instance == null) instance = Create();
        instance.title.text = heading;
        instance.detail.text = line;
        instance.FitToText();
        instance.shownAt = Time.unscaledTime;
        instance.gameObject.SetActive(true);
    }

    private const float MinWidth = 720f, MaxWidth = 1500f, Padding = 80f;

    /// <summary>
    /// Widens the banner to fit its lines (a long event line used to wrap out of the box), and shrinks the text a
    /// little if even the widest banner isn't enough.
    /// </summary>
    private void FitToText()
    {
        var rect = (RectTransform)transform;
        foreach (var text in new[] { title, detail })
        {
            text.textWrappingMode = TextWrappingModes.NoWrap;
            text.enableAutoSizing = true;
            text.fontSizeMax = text == title ? 52f : 22f;
            text.fontSizeMin = text.fontSizeMax * .6f;
        }
        float needed = Mathf.Max(title.GetPreferredValues(title.text, 9999f, 100f).x * title.fontSizeMax / Mathf.Max(1f, title.fontSize),
                                 detail.GetPreferredValues(detail.text, 9999f, 100f).x * detail.fontSizeMax / Mathf.Max(1f, detail.fontSize));
        rect.sizeDelta = new Vector2(Mathf.Clamp(needed + Padding, MinWidth, MaxWidth), rect.sizeDelta.y);
    }

    private void Update()
    {
        float t = Time.unscaledTime - shownAt;
        float alpha = t < Fade ? t / Fade : t < Fade + Hold ? 1f : 1f - (t - Fade - Hold) / Fade;
        group.alpha = Mathf.Clamp01(alpha);
        transform.localScale = Vector3.one * (1f + .06f * Mathf.Clamp01(1f - t / Fade));
        if (t > Hold + Fade * 2f) gameObject.SetActive(false);
    }

    private static SecretBanner Create()
    {
        var prefab = Resources.Load<GameObject>(PrefabPath);
        if (prefab == null) return Build();
        GameObject made = Instantiate(prefab);
        made.name = prefab.name;
        DontDestroyOnLoad(made);
        return made.GetComponentInChildren<SecretBanner>(true);
    }

    /// <summary>Builds the banner in code (its canvas is the root). The editor bake saves this as the prefab.</summary>
    public static SecretBanner Build()
    {
        var canvasObject = new GameObject("Secret Banner", typeof(Canvas), typeof(CanvasScaler));
        var canvas = canvasObject.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 80;
        var scaler = canvasObject.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = .5f;

        var panel = new GameObject("Banner", typeof(RectTransform), typeof(CanvasGroup), typeof(Image));
        var rect = (RectTransform)panel.transform;
        rect.SetParent(canvasObject.transform, false);
        rect.anchorMin = rect.anchorMax = new Vector2(.5f, 1f);
        rect.pivot = new Vector2(.5f, 1f);
        rect.anchoredPosition = new Vector2(0f, -150f);
        rect.sizeDelta = new Vector2(720f, 118f);
        var background = panel.GetComponent<Image>();
        background.color = new Color(.07f, .045f, .04f, .86f);
        background.raycastTarget = false;

        var font = Resources.Load<TMP_FontAsset>("Fonts & Materials/FontdinerSwanky-Regular SDF");
        var banner = panel.AddComponent<SecretBanner>();
        banner.group = panel.GetComponent<CanvasGroup>();
        banner.group.blocksRaycasts = false;
        banner.title = Label(rect, "Name", font, 52f, new Color(1f, .82f, .35f), new Vector2(0f, -10f), 64f);
        banner.detail = Label(rect, "Detail", null, 22f, new Color(.93f, .87f, .78f), new Vector2(0f, -76f), 30f);
        banner.detail.characterSpacing = 6f;
        if (Application.isPlaying) DontDestroyOnLoad(canvasObject);
        else panel.SetActive(false); // the prefab starts hidden
        return banner;
    }

    private static TMP_Text Label(RectTransform parent, string name, TMP_FontAsset font, float size, Color colour, Vector2 at, float height)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(TextMeshProUGUI));
        var rect = (RectTransform)go.transform;
        rect.SetParent(parent, false);
        rect.anchorMin = new Vector2(0f, 1f);
        rect.anchorMax = new Vector2(1f, 1f);
        rect.pivot = new Vector2(.5f, 1f);
        rect.anchoredPosition = at;
        rect.sizeDelta = new Vector2(-40f, height);
        var text = go.GetComponent<TextMeshProUGUI>();
        if (font != null) text.font = font;
        text.fontSize = size;
        text.color = colour;
        text.alignment = TextAlignmentOptions.Center;
        text.raycastTarget = false;
        return text;
    }
}
