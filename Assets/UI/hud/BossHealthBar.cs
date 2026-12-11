using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Boss health bar at the top centre of the screen, for a <see cref="BossEncounter"/>:
///   - fades in when the fight starts and out when it ends;
///   - the fill drops instantly on a hit, flashing, while a pale "damage taken" trail drains after it;
///   - a notch marks where the boss enrages; once it does, the bar burns brighter and pulses, the title shakes
///     and "ENRAGED" shows under it.
/// Everything visual is set up in the prefab (Assets/UI/hud/Prefabs/Boss Health Bar.prefab).
/// </summary>
public sealed class BossHealthBar : MonoBehaviour
{
    public BossEncounter encounter;
    [Tooltip("Name shown above the bar. Empty = the boss's creature name.")]
    public string title = "The Harvest Devil";

    [Header("Parts")]
    public CanvasGroup group;
    public TMP_Text titleText;
    public TMP_Text stateText;
    public Image fill;
    public Image trail;
    public RectTransform enrageNotch;
    public RectTransform shakeRoot;

    [Header("Look")]
    public Color fillColor = new Color(.85f, .16f, .05f);
    public Color enragedColor = new Color(1f, .42f, .08f);
    public Color hitFlash = new Color(1f, .9f, .7f);
    [Tooltip("Seconds the trail waits after a hit before draining.")]
    [Min(0f)] public float trailDelay = .5f;
    [Tooltip("Fraction of the bar the trail drains per second.")]
    [Min(.01f)] public float trailSpeed = .45f;
    [Min(.01f)] public float fadeTime = .6f;

    private Creature boss;
    private float shown, lastFraction = 1f, lastHit = -10f, trailFraction = 1f, enragedAt = -10f;
    private bool enraged;
    private Vector2 shakeHome;

    private void Awake()
    {
        if (group != null) group.alpha = 0f;
        if (shakeRoot != null) shakeHome = shakeRoot.anchoredPosition;
        if (stateText != null) stateText.text = "";
    }

    private void Start()
    {
        if (encounter == null) encounter = FindAnyObjectByType<BossEncounter>();
        boss = encounter != null ? encounter.BossCreature : null;
        if (titleText != null)
            titleText.text = !string.IsNullOrEmpty(title) ? title
                : boss != null && boss.creatureData != null ? boss.creatureData.creatureName : "Boss";
        if (enrageNotch != null)
        {
            var brain = encounter != null ? encounter.boss : null;
            bool hasPhase = brain != null && brain.profile != null && brain.profile.phases.Length > 0;
            enrageNotch.gameObject.SetActive(hasPhase);
            if (hasPhase)
            {
                float at = brain.profile.phases[0].healthFraction;
                enrageNotch.anchorMin = new Vector2(at, 0f);
                enrageNotch.anchorMax = new Vector2(at, 1f);
                enrageNotch.anchoredPosition = Vector2.zero;
            }
        }
    }

    private void Update()
    {
        if (encounter == null || boss == null) return;
        var stage = encounter.CurrentStage;
        bool visible = stage == BossEncounter.Stage.Fight || stage == BossEncounter.Stage.Enraged ||
                       stage == BossEncounter.Stage.Victory && Time.time - lastHit < 2.5f;
        shown = Mathf.MoveTowards(shown, visible ? 1f : 0f, Time.deltaTime / fadeTime);
        if (group != null) group.alpha = shown;
        if (shown <= 0f) return;

        float fraction = boss.IsBody ? 0f : boss.HealthFraction;
        if (fraction < lastFraction - .0001f) lastHit = Time.time;
        lastFraction = fraction;
        if (Time.time - lastHit > trailDelay) trailFraction = Mathf.MoveTowards(trailFraction, fraction, trailSpeed * Time.deltaTime);
        trailFraction = Mathf.Max(trailFraction, fraction);

        if (!enraged && stage == BossEncounter.Stage.Enraged) { enraged = true; enragedAt = Time.time; if (stateText != null) stateText.text = "ENRAGED"; }

        if (fill != null)
        {
            fill.fillAmount = fraction;
            Color baseColor = enraged ? Color.Lerp(fillColor, enragedColor, .6f + .4f * Mathf.Sin(Time.time * 7f)) : fillColor;
            float flash = Mathf.Clamp01(1f - (Time.time - lastHit) / .15f);
            fill.color = Color.Lerp(baseColor, hitFlash, flash * .8f);
        }
        if (trail != null) trail.fillAmount = trailFraction;

        if (shakeRoot != null)
        {
            float shake = Mathf.Clamp01(1f - (Time.time - lastHit) / .2f) * 3f + Mathf.Clamp01(1f - (Time.time - enragedAt) / 1.2f) * 9f;
            shakeRoot.anchoredPosition = shakeHome + (shake > 0f ? Random.insideUnitCircle * shake : Vector2.zero);
        }
        if (stateText != null && enraged)
            stateText.alpha = .65f + .35f * Mathf.Sin(Time.time * 5f);
    }
}
