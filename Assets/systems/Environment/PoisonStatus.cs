using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// The player's poisoning (added to the player by the first <see cref="PoisonPool"/> that touches them).
/// While you stand in poison it hurts quickly; once you climb out it keeps hurting, more slowly, until it wears off
/// <see cref="PoisonPool.lingerSeconds"/> later. Every touch of poison restarts that timer. Health doesn't
/// regenerate while poisoned. Shows as a "Poisoned" timer with the powerups, a sickly green pulse at the screen
/// edges, and the heartbeat of each tick. Ends when you die.
/// </summary>
[DisallowMultipleComponent]
[RequireComponent(typeof(Player))]
public sealed class PoisonStatus : MonoBehaviour
{
    private Player player;
    private PlayerPowerups powerups;
    private PoisonPool source;
    private float poisonedUntil = -1f, inPoolUntil = -1f, nextTick, strength;

    private GameObject overlay;
    private RawImage tint;
    private static Texture2D edgeTexture;

    public bool IsPoisoned => player != null && !player.IsDead && Time.time < poisonedUntil;
    public bool InPoison => IsPoisoned && Time.time < inPoolUntil;
    /// <summary>Seconds until the poison wears off (0 when not poisoned).</summary>
    public float Remaining => IsPoisoned ? poisonedUntil - Time.time : 0f;

    public static PoisonStatus For(Player player)
    {
        if (player == null) return null;
        if (!player.TryGetComponent(out PoisonStatus status)) status = player.gameObject.AddComponent<PoisonStatus>();
        return status;
    }

    private void Awake()
    {
        player = GetComponent<Player>();
        powerups = PlayerPowerups.For(gameObject);
    }

    /// <summary>Called every physics step the player is in <paramref name="pool"/>.</summary>
    public void Expose(PoisonPool pool)
    {
        if (pool == null || player.IsDead) return;
        bool fresh = !IsPoisoned;
        source = pool;
        poisonedUntil = Time.time + pool.lingerSeconds;
        inPoolUntil = Time.time + .2f;
        if (fresh)
        {
            nextTick = Time.time + .35f; // the first sting comes quickly
            pool.PlayStingSound();
        }
        // the HUD timer: restart it now and then rather than every step (that would replay its sound)
        if (pool.statusEffect != null && powerups != null)
        {
            var shown = FindShown(pool.statusEffect);
            if (shown == null || pool.statusEffect.duration - shown.Remaining > .5f) powerups.Apply(pool.statusEffect);
        }
    }

    private PlayerPowerups.Active FindShown(PowerupData data)
    {
        foreach (var active in powerups.ActivePowerups) if (active.data == data) return active;
        return null;
    }

    private void Update()
    {
        bool poisoned = IsPoisoned;
        if (player.IsDead) poisonedUntil = -1f;
        strength = Mathf.MoveTowards(strength, poisoned ? (InPoison ? 1f : .55f) : 0f, Time.deltaTime * 2f);
        ShowTint();
        if (!poisoned || source == null) return;

        if (Time.time >= nextTick)
        {
            float interval = source.tickInterval;
            nextTick = Time.time + interval;
            float perSecond = InPoison ? source.damagePerSecond : source.lingerDamagePerSecond;
            player.TakeDamageIgnoringDefense(perSecond * interval, source.gameObject);
            pulse = 1f;
        }
    }

    private float pulse;

    private void ShowTint()
    {
        pulse = Mathf.MoveTowards(pulse, 0f, Time.deltaTime * 2.5f);
        if (strength <= .001f)
        {
            if (overlay != null && overlay.activeSelf) overlay.SetActive(false);
            return;
        }
        if (overlay == null) Build();
        if (!overlay.activeSelf) overlay.SetActive(true);
        float breathe = .5f + .5f * Mathf.Sin(Time.time * 2.2f);
        tint.color = new Color(.35f, .85f, .12f, strength * (.32f + .12f * breathe + .3f * pulse));
    }

    private void Build()
    {
        overlay = new GameObject("Poison Screen", typeof(RectTransform), typeof(Canvas));
        overlay.transform.SetParent(transform, false);
        var canvas = overlay.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = -9; // just above the blood, under the HUD
        var image = new GameObject("Tint", typeof(RectTransform), typeof(RawImage));
        var rect = (RectTransform)image.transform;
        rect.SetParent(overlay.transform, false);
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = rect.offsetMax = Vector2.zero;
        tint = image.GetComponent<RawImage>();
        tint.raycastTarget = false;
        if (edgeTexture == null) edgeTexture = MakeEdges();
        tint.texture = edgeTexture;
    }

    /// <summary>Clear in the middle, thick and blotchy toward the edges.</summary>
    private static Texture2D MakeEdges()
    {
        const int size = 128;
        var tex = new Texture2D(size, size, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, name = "Poison Edges" };
        var px = new Color32[size * size];
        for (int y = 0; y < size; y++)
        for (int x = 0; x < size; x++)
        {
            float u = (x + .5f) / size * 2f - 1f, v = (y + .5f) / size * 2f - 1f;
            float d = Mathf.Sqrt(u * u * .85f + v * v * 1.1f);
            float blotch = Mathf.PerlinNoise(x * .07f, y * .07f) * .35f;
            float a = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.5f, 1.2f, d + blotch - .12f));
            px[y * size + x] = new Color32(255, 255, 255, (byte)(a * 255f));
        }
        tex.SetPixels32(px);
        tex.Apply(false, true);
        return tex;
    }

    private void OnDisable()
    {
        if (overlay != null) overlay.SetActive(false);
    }
}
