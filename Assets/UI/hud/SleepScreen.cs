using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// The fade to black when the player sleeps: eyes close, "Day N" shows while the night passes, the
/// <c>whileAsleep</c> callback runs in the dark (the new day starts), then the eyes open on the sunrise.
/// Gameplay input is off for the whole sleep. Builds its own overlay canvas the first time.
/// </summary>
public sealed class SleepScreen : MonoBehaviour
{
    private const float CloseTime = 1.1f, DarkTime = 2.2f, OpenTime = 1.4f;
    private static SleepScreen instance;

    public static bool IsSleeping => instance != null && instance.asleep;

    /// <summary>Resources path of the baked prefab (Tools ▸ Devils Harvest ▸ Bake Runtime Content).</summary>
    public const string PrefabPath = "UI Screens/Sleep Screen";

    [SerializeField] private CanvasGroup group;
    [SerializeField] private TMP_Text title, detail;
    private Action whileAsleep;
    private float t;
    private bool asleep, woke;

    public static void Sleep(int nextDay, Action whileAsleep)
    {
        if (IsSleeping) return;
        if (instance == null) instance = Create();
        instance.title.text = "Day " + nextDay;
        instance.detail.text = BloodMoon.IsBloodDay(nextDay) ? "you wake to a red sky  ·  a blood moon will rise" : "you sleep through the night";
        instance.whileAsleep = whileAsleep;
        instance.t = 0f;
        instance.woke = false;
        instance.asleep = true;
        instance.group.alpha = 0f;
        instance.gameObject.SetActive(true);
        GameInput.GameplayEnabled = false;
    }

    private void Update()
    {
        if (!asleep) return;
        if (GamePause.IsPaused) return;
        t += Mathf.Min(Time.unscaledDeltaTime, .1f); // a hitch never skips the fade

        float black = t < CloseTime ? Mathf.SmoothStep(0f, 1f, t / CloseTime)
            : t < CloseTime + DarkTime ? 1f
            : 1f - Mathf.SmoothStep(0f, 1f, (t - CloseTime - DarkTime) / OpenTime);
        group.alpha = black;
        // the words come up once the eyes are shut and leave before they open
        float words = Mathf.Clamp01((t - CloseTime) / .5f) * Mathf.Clamp01((CloseTime + DarkTime - t) / .4f);
        title.alpha = detail.alpha = words;

        if (!woke && t >= CloseTime + DarkTime * .4f)
        {
            woke = true;
            try { whileAsleep?.Invoke(); }
            catch (Exception e) { Debug.LogException(e); }
            whileAsleep = null;
        }
        if (t >= CloseTime + DarkTime + OpenTime)
        {
            asleep = false;
            group.alpha = 0f;
            GameInput.GameplayEnabled = true;
            gameObject.SetActive(false);
        }
    }

    private void OnDisable()
    {
        if (!asleep) return;
        asleep = false; // scene unloaded mid-sleep: never leave input switched off
        GameInput.GameplayEnabled = true;
    }

    private static SleepScreen Create()
    {
        var prefab = Resources.Load<SleepScreen>(PrefabPath);
        if (prefab == null) return Build();
        SleepScreen made = Instantiate(prefab);
        made.name = prefab.name;
        made.gameObject.SetActive(false);
        DontDestroyOnLoad(made.gameObject);
        return made;
    }

    /// <summary>Builds the screen in code. The editor bake saves this as the prefab.</summary>
    public static SleepScreen Build()
    {
        var canvasObject = new GameObject("Sleep Screen", typeof(Canvas), typeof(CanvasScaler), typeof(CanvasGroup), typeof(Image));
        var canvas = canvasObject.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 90;
        var scaler = canvasObject.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = .5f;
        var black = canvasObject.GetComponent<Image>();
        black.color = new Color(.012f, .008f, .016f, 1f);
        black.raycastTarget = true;

        var screen = canvasObject.AddComponent<SleepScreen>();
        screen.group = canvasObject.GetComponent<CanvasGroup>();
        var font = QuotaDays.Current != null && QuotaDays.Current.displayFont != null
            ? QuotaDays.Current.displayFont
            : Resources.Load<TMP_FontAsset>("Fonts & Materials/FontdinerSwanky-Regular SDF");
        screen.title = Label(canvasObject.transform, "Day", font, 96f, new Color(1f, .86f, .55f), 40f, 120f);
        screen.detail = Label(canvasObject.transform, "Night passes", null, 26f, new Color(.85f, .8f, .74f), -50f, 40f);
        screen.detail.characterSpacing = 8f;
        if (Application.isPlaying) DontDestroyOnLoad(canvasObject);
        canvasObject.SetActive(false);
        return screen;
    }

    private static TMP_Text Label(Transform parent, string name, TMP_FontAsset font, float size, Color colour, float y, float height)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(TextMeshProUGUI));
        var rect = (RectTransform)go.transform;
        rect.SetParent(parent, false);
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
        return text;
    }
}
