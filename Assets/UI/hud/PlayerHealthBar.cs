using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// The player's health bar (bottom left, Assets/UI/hud/Prefabs/Player Health Bar.prefab):
///   - a heart icon on the left that jolts on a hit and beats when health is low;
///   - the fill drops instantly and flashes on a hit, while a pale "damage taken" trail drains after it;
///   - the fill glows softly while health is regenerating.
/// Finds the Player itself if <see cref="player"/> is empty.
/// </summary>
public class PlayerHealthBar : MonoBehaviour
{
    public Player player;
    public Image healthBarFill;

    [Header("Optional parts")]
    public Image trail;
    public RectTransform heart;
    [Tooltip("Moves with a small shake on hits.")]
    public RectTransform shakeRoot;

    [Header("Look")]
    public Color fillColor = new Color(.82f, .1f, .07f);
    public Color lowColor = new Color(1f, .22f, .12f);
    public Color regenColor = new Color(1f, .45f, .35f);
    public Color hitFlash = new Color(1f, .88f, .75f);
    [Tooltip("Below this fraction of max health the heart beats and the bar throbs.")]
    [Range(0f, 1f)] public float lowHealth = .3f;
    [Min(0f)] public float trailDelay = .45f;
    [Min(.01f)] public float trailSpeed = .5f;

    private float lastFraction = -1f, lastHit = -10f, trailFraction = 1f;
    private Vector2 shakeHome;
    private Vector3 heartScale = Vector3.one;

    private void Awake()
    {
        if (shakeRoot != null) shakeHome = shakeRoot.anchoredPosition;
        if (heart != null) heartScale = heart.localScale;
    }

    private void Update()
    {
        if (player == null) player = FindAnyObjectByType<Player>();
        if (player == null || healthBarFill == null) return;

        float fraction = player.MaxHealth > 0f ? Mathf.Clamp01(player.CurrentHealth / player.MaxHealth) : 0f;
        if (lastFraction < 0f) { lastFraction = trailFraction = fraction; }
        if (fraction < lastFraction - .0001f) lastHit = Time.time;
        lastFraction = fraction;

        if (Time.time - lastHit > trailDelay) trailFraction = Mathf.MoveTowards(trailFraction, fraction, trailSpeed * Time.deltaTime);
        trailFraction = Mathf.Max(trailFraction, fraction);
        if (trail != null) trail.fillAmount = trailFraction;
        healthBarFill.fillAmount = fraction;

        bool low = fraction < lowHealth && !player.IsDead;
        float beat = Mathf.Repeat(Time.time * 1.25f, 1f);
        float pulse = low ? Mathf.Exp(-beat * 14f) + .6f * Mathf.Exp(-Mathf.Abs(beat - .22f) * 18f) : 0f;

        Color color = fillColor;
        if (low) color = Color.Lerp(fillColor, lowColor, .5f + .5f * pulse);
        if (player.IsRegenerating) color = Color.Lerp(color, regenColor, .25f + .2f * Mathf.Sin(Time.time * 4f));
        float flash = Mathf.Clamp01(1f - (Time.time - lastHit) / .15f);
        healthBarFill.color = Color.Lerp(color, hitFlash, flash * .8f);

        float jolt = Mathf.Clamp01(1f - (Time.time - lastHit) / .25f);
        if (heart != null) heart.localScale = heartScale * (1f + pulse * .16f + jolt * .22f);
        if (shakeRoot != null) shakeRoot.anchoredPosition = shakeHome + (jolt > 0f ? Random.insideUnitCircle * jolt * 4f : Vector2.zero);
    }
}
