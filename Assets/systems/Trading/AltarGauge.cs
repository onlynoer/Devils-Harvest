using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// A bar floating over the altar that fills as today's quota is fed to it, with the count and the day under it.
/// Turns gold when the quota is paid. Always faces the camera. Added by <see cref="AltarOffering"/>.
/// </summary>
public sealed class AltarGauge : MonoBehaviour
{
    [Tooltip("Height of the bar above the top of the altar (m).")]
    public float height = 2.1f;
    [Tooltip("Width of the bar (m).")]
    public float width = 2.4f;

    private QuotaDays day;
    [Header("Built (Bake in the editor; made at runtime if empty)")]
    [SerializeField] private Transform board;
    [SerializeField] private RectTransform fill;
    [SerializeField] private Image fillImage, frame;
    [SerializeField] private TMP_Text count, caption;
    private Camera view;
    private float shown = -1f;
    private int lastOffered = -1, lastQuota = -1, lastDay = -1;
    private bool lastMet;

    private const float Pixels = 100f; // canvas units per metre

    private void Start()
    {
        if (board == null) Build();
    }

    /// <summary>Editor bake: builds the gauge now so the scene carries it.</summary>
    public void BakeInEditor()
    {
        if (board != null) DestroyImmediate(board.gameObject);
        Build();
    }

    private void Build()
    {
        Vector3 top = transform.position;
        var solid = GetComponentInChildren<Collider>();
        if (solid != null) top = new Vector3(solid.bounds.center.x, solid.bounds.max.y, solid.bounds.center.z);

        var canvasGo = new GameObject("Altar gauge", typeof(RectTransform));
        board = canvasGo.transform;
        // not parented to the altar: its stretched scale would squash and skew the bar as it turns to the camera
        board.position = top + Vector3.up * height;
        board.localScale = Vector3.one / Pixels;
        var canvas = canvasGo.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.WorldSpace;
        var root = (RectTransform)board;
        root.sizeDelta = new Vector2(width * Pixels, 70f);

        frame = Box("Frame", root, new Vector2(0f, 12f), new Vector2(width * Pixels, 26f), new Color(.05f, .02f, .02f, .92f));
        var trough = Box("Trough", (RectTransform)frame.transform, Vector2.zero, new Vector2(width * Pixels - 6f, 20f), new Color(.16f, .05f, .04f, 1f));
        fill = (RectTransform)new GameObject("Offered", typeof(RectTransform)).transform;
        fill.SetParent(trough.transform, false);
        fill.anchorMin = Vector2.zero;
        fill.anchorMax = new Vector2(0f, 1f);
        fill.offsetMin = fill.offsetMax = Vector2.zero;
        fillImage = fill.gameObject.AddComponent<Image>();
        fillImage.raycastTarget = false;

        count = Label("Count", root, new Vector2(0f, 12f), 17f, new Color(1f, .94f, .84f));
        caption = Label("Day", root, new Vector2(0f, -15f), 15f, new Color(.97f, .78f, .53f));
    }

    private void OnDestroy()
    {
        if (board != null) Destroy(board.gameObject);
    }

    private void OnDisable()
    {
        if (board != null) board.gameObject.SetActive(false);
    }

    private static Image Box(string name, RectTransform parent, Vector2 at, Vector2 size, Color color)
    {
        var rect = (RectTransform)new GameObject(name, typeof(RectTransform)).transform;
        rect.SetParent(parent, false);
        rect.anchoredPosition = at;
        rect.sizeDelta = size;
        var image = rect.gameObject.AddComponent<Image>();
        image.color = color;
        image.raycastTarget = false;
        return image;
    }

    private TMP_Text Label(string name, RectTransform parent, Vector2 at, float size, Color color)
    {
        var rect = (RectTransform)new GameObject(name, typeof(RectTransform)).transform;
        rect.SetParent(parent, false);
        rect.anchoredPosition = at;
        rect.sizeDelta = new Vector2(width * Pixels, 26f);
        var text = rect.gameObject.AddComponent<TextMeshProUGUI>();
        text.font = TMP_Settings.defaultFontAsset;
        text.fontSize = size;
        text.fontStyle = FontStyles.Bold;
        text.alignment = TextAlignmentOptions.Center;
        text.color = color;
        text.raycastTarget = false;
        return text;
    }

    private void LateUpdate()
    {
        if (board == null) return;
        if (day == null) day = QuotaDays.Current;
        bool visible = day != null && day.HasClock;
        if (board.gameObject.activeSelf != visible) board.gameObject.SetActive(visible);
        if (!visible) return;

        if (view == null || !view.isActiveAndEnabled) view = Camera.main;
        if (view != null) board.rotation = Quaternion.LookRotation(board.position - view.transform.position, Vector3.up);

        float target = day.OfferedFraction;
        shown = shown < 0f ? target : Mathf.MoveTowards(shown, target, Time.deltaTime * 1.2f);
        fill.anchorMax = new Vector2(shown, 1f);
        bool met = day.Met;
        float glow = met ? .5f + .5f * Mathf.Sin(Time.time * 2f) : 0f;
        fillImage.color = met ? Color.Lerp(new Color(.97f, .72f, .35f), new Color(1f, .9f, .6f), glow)
                              : Color.Lerp(new Color(.6f, .1f, .05f), new Color(1f, .42f, .14f), shown);
        frame.color = met ? new Color(.35f, .22f, .08f, .95f) : new Color(.05f, .02f, .02f, .92f);

        if (day.Offered == lastOffered && day.Quota == lastQuota && day.Day == lastDay && met == lastMet) return;
        lastOffered = day.Offered; lastQuota = day.Quota; lastDay = day.Day; lastMet = met;
        count.text = $"{day.Offered} / {day.Quota}";
        caption.text = day.Won ? "SATISFIED" : met ? $"DAY {day.Day}  PAID" : $"DAY {day.Day}  OFFERING";
        if (day.Offered == 0 && shown > target) shown = 0f; // a new day empties the bar at once
    }
}
