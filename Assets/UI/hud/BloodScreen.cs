using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Bloody screen for the player's health, on the Player:
///   - any missing health leaves some blood in the corners until you're fully healed; the lower your health, the
///     more blood creeps in from the screen edges as random blotches and the darker the edges get, so you see less;
///   - every hit throws a fresh splatter that fades after a moment;
///   - at very low health it throbs with a heartbeat;
///   - as health regenerates the blood recedes; a new life gets a new blood pattern.
/// Builds its own overlay canvas under the HUD (sorting order <see cref="sortingOrder"/>), using
/// <see cref="material"/> ("Devils Harvest/UI/Blood Screen") and a tiling <see cref="noise"/> texture.
/// </summary>
[DisallowMultipleComponent]
[RequireComponent(typeof(Player))]
public sealed class BloodScreen : MonoBehaviour
{
    public Material material;
    public Texture noise;
    [Tooltip("Coverage as soon as any health is missing (a few blotches in the corners). It stays until you're fully healed.")]
    [Range(0f, 1f)] public float minCoverage = .2f;
    [Tooltip("Coverage reached at this fraction of max health (and below).")]
    [Range(0f, 1f)] public float fullAt = .1f;
    [Tooltip("Coverage at full (0-1). Keep under 1 so the centre of the screen stays usable.")]
    [Range(0f, 1f)] public float maxCoverage = .92f;
    [Tooltip("A hit of this fraction of max health gives a full splatter.")]
    [Range(.02f, 1f)] public float fullSplatterHit = .2f;
    [Tooltip("Seconds a splatter takes to fade.")]
    [Min(.05f)] public float splatterFade = 1.4f;
    [Tooltip("How fast the blood follows health (coverage per second).")]
    [Min(.05f)] public float followSpeed = 1.2f;
    [Tooltip("Below this fraction of max health the blood throbs with a heartbeat.")]
    [Range(0f, 1f)] public float heartbeatBelow = .3f;
    [Tooltip("Canvas sorting order. Below the HUD canvases (0+) so the HUD stays readable.")]
    public int sortingOrder = -10;

    private static readonly int CoverageId = Shader.PropertyToID("_Coverage"), HitId = Shader.PropertyToID("_Hit"),
        SeedId = Shader.PropertyToID("_Seed"), HitSeedId = Shader.PropertyToID("_HitSeed"), AspectId = Shader.PropertyToID("_Aspect");

    private Player player;
    [Header("Built (Bake in the editor; made at runtime if empty)")]
    [SerializeField] private RawImage image;
    [SerializeField] private GameObject overlay;
    private Material instance;
    private float coverage, hit;

    /// <summary>Current coverage (0-1), e.g. for other effects such as muffled audio.</summary>
    public float Coverage => coverage;

    private void Awake() => player = GetComponent<Player>();

    private void OnEnable()
    {
        player.Damaged += OnDamaged;
        if (image == null) Build();
        else if (instance == null) MakeMaterial();
        if (overlay != null) overlay.SetActive(true);
    }

    private void OnDisable()
    {
        player.Damaged -= OnDamaged;
        if (overlay != null) overlay.SetActive(false); // null when the scene is unloading
    }

    private void OnDestroy()
    {
        if (instance != null) Destroy(instance);
    }

    private void Build()
    {
        if (material == null) { Debug.LogWarning("BloodScreen: no material assigned.", this); return; }
        var root = new GameObject("Blood Screen", typeof(RectTransform), typeof(Canvas));
        overlay = root;
        root.transform.SetParent(transform, false);
        var canvas = root.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = sortingOrder;

        var go = new GameObject("Blood", typeof(RectTransform), typeof(RawImage));
        var rect = (RectTransform)go.transform;
        rect.SetParent(root.transform, false);
        rect.anchorMin = Vector2.zero; rect.anchorMax = Vector2.one; rect.offsetMin = rect.offsetMax = Vector2.zero;
        image = go.GetComponent<RawImage>();
        image.raycastTarget = false;
        image.texture = noise;
        image.enabled = false;
        if (Application.isPlaying) MakeMaterial();
    }

    /// <summary>Editor bake: makes the overlay now (on the Player prefab).</summary>
    public void BakeInEditor()
    {
        if (overlay != null) DestroyImmediate(overlay);
        image = null;
        Build();
        if (overlay != null) overlay.SetActive(false);
    }

    // the player's own copy, so the drips can change without touching the asset
    private void MakeMaterial()
    {
        instance = new Material(material) { name = material.name + " (Player)" };
        image.material = instance;
        NewPattern();
    }

    private void NewPattern() => instance.SetVector(SeedId, new Vector4(Random.value * 10f, Random.value * 10f, 0f, 0f));

    private void OnDamaged(DamageInfo info)
    {
        if (instance == null || PoisonPool.IsPoison(info.Source)) return; // poison ticks don't splatter
        float strength = Mathf.Clamp01(info.Amount / (Mathf.Max(1f, player.MaxHealth) * fullSplatterHit));
        // A big new hit gets its own splatter; a small one just tops up the current one.
        if (strength > hit * .6f) instance.SetVector(HitSeedId, new Vector4(Random.value * 10f, Random.value * 10f, 0f, 0f));
        hit = Mathf.Clamp01(Mathf.Max(hit, .35f + .65f * strength));
    }

    private void Update()
    {
        if (image == null) return;
        float max = Mathf.Max(1f, player.MaxHealth);
        float health = player.IsDead && !player.IsWaking ? 0f : player.CurrentHealth / max; // waking up: the blood drains away
        // Any missing health shows some blood; it grows as health drops and only clears once fully healed.
        float target = 0f;
        if (health < .999f)
            target = Mathf.Lerp(minCoverage, maxCoverage, Mathf.Pow(Mathf.Clamp01(Mathf.InverseLerp(1f, fullAt, health)), .9f));
        if (health < heartbeatBelow && !player.IsDead)
        {
            float beat = Mathf.Repeat(Time.time * 1.25f, 1f);   // ~75 bpm, lub-dub
            float pulse = Mathf.Exp(-beat * 18f) + .6f * Mathf.Exp(-Mathf.Abs(beat - .22f) * 22f);
            target = Mathf.Min(1f, target + pulse * .06f * Mathf.InverseLerp(heartbeatBelow, 0f, health) + .02f);
        }

        // Rise fast when hurt, recede slowly as health comes back.
        coverage = Mathf.MoveTowards(coverage, target, Time.deltaTime * (target > coverage ? followSpeed * 2f : followSpeed * .5f));
        hit = Mathf.MoveTowards(hit, 0f, Time.deltaTime / splatterFade);
        if (coverage <= .001f && hit <= .001f && image.enabled) NewPattern(); // fully healed: next time looks different

        bool show = coverage > .001f || hit > .001f;
        if (image.enabled != show) image.enabled = show;
        if (!show) return;
        instance.SetFloat(CoverageId, coverage);
        instance.SetFloat(HitId, hit);
        instance.SetFloat(AspectId, Screen.height > 0 ? (float)Screen.width / Screen.height : 1.78f);
    }
}
