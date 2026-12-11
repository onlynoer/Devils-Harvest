using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>
/// The main and pause menus' text buttons: on hover (or keyboard/gamepad selection) the label warms from ivory to
/// ember and slides right, an ember bar grows at its left edge and a soft glow fades in behind it.
/// Runs on unscaled time, so it also animates in the pause menu.
/// </summary>
[RequireComponent(typeof(RectTransform))]
public sealed class MenuButtonStyle : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler, ISelectHandler, IDeselectHandler
{
    public TMP_Text label;
    [Tooltip("Thin bar at the left edge; grows in height on hover.")]
    public Graphic accent;
    [Tooltip("Soft fill behind the row; fades in on hover.")]
    public Graphic glow;
    public Color idleText = new Color(.93f, .89f, .82f);
    public Color hoverText = new Color(1f, .55f, .26f);
    [Tooltip("How far the label slides right on hover (canvas units).")]
    public float slide = 16f;
    [Tooltip("Glow opacity at full hover.")]
    [Range(0f, 1f)] public float glowAlpha = .32f;

    private RectTransform labelRect;
    private Vector2 labelHome;
    private float heat;
    private bool pointer, selected;

    private void Awake()
    {
        if (label == null) label = GetComponentInChildren<TMP_Text>(true);
        if (label != null)
        {
            labelRect = label.rectTransform;
            labelHome = labelRect.anchoredPosition;
        }
        Apply();
    }

    private void OnDisable()
    {
        pointer = selected = false;
        heat = 0f;
        Apply();
    }

    public void OnPointerEnter(PointerEventData eventData) => pointer = true;
    public void OnPointerExit(PointerEventData eventData) => pointer = false;
    public void OnSelect(BaseEventData eventData) => selected = true;
    public void OnDeselect(BaseEventData eventData) => selected = false;

    private void Update()
    {
        bool hot = (pointer || selected) && IsInteractable();
        float target = hot ? 1f : 0f;
        if (Mathf.Approximately(heat, target)) return;
        heat = Mathf.MoveTowards(heat, target, Time.unscaledDeltaTime * 7f);
        Apply();
    }

    private bool IsInteractable()
    {
        var button = GetComponent<Selectable>();
        return button == null || button.IsInteractable();
    }

    private void Apply()
    {
        float e = heat * heat * (3f - 2f * heat); // smoothstep
        if (label != null) label.color = Color.Lerp(idleText, hoverText, e);
        if (labelRect != null) labelRect.anchoredPosition = labelHome + Vector2.right * slide * e;
        if (accent != null)
        {
            accent.rectTransform.localScale = new Vector3(1f, Mathf.Lerp(.15f, 1f, e), 1f);
            var c = accent.color; c.a = e; accent.color = c;
        }
        if (glow != null)
        {
            var c = glow.color; c.a = glowAlpha * e; glow.color = c;
        }
    }
}
