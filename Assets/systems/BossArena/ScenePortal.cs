using System.Collections;
using UnityEngine;

/// <summary>
/// A hell portal: walk into it to travel to another scene (Island ⇄ Boss Arena), keeping your hotbar.
/// The swirling look is its children (ring, particles, light); this script spins and pulses them, fades the screen
/// on entry, then hands over to <see cref="SceneTravel"/>.
/// It can start closed and be opened by a script (the arena opens its way home when the boss dies).
/// </summary>
[RequireComponent(typeof(Collider))]
public sealed class ScenePortal : MonoBehaviour
{
    [Tooltip("Scene to load (must be in File ▸ Build Profiles).")]
    public string scene = "BossArena";
    [Tooltip("Name of the object in that scene where the player appears.")]
    public string arrivalPoint = "Player Arrival";
    [Tooltip("Closed portals are hidden and can't be entered until Open() is called.")]
    public bool startOpen = true;

    [Header("Look")]
    [Tooltip("Spun around its forward axis (the swirl).")]
    public Transform swirl;
    public float spinSpeed = 90f;
    [Tooltip("Pulsed with the swirl.")]
    public Light glow;
    [Tooltip("Shown only while open.")]
    public GameObject visuals;
    public AudioSource hum;
    [Tooltip("Seconds the screen takes to fade to black before the trip.")]
    [Min(0f)] public float fadeTime = .6f;
    public Color fadeColor = new Color(.25f, 0f, 0f, 1f);

    public bool IsOpen { get; private set; }

    private float baseGlow;
    private float fade = -1f;

    private void Awake()
    {
        GetComponent<Collider>().isTrigger = true;
        if (glow != null) baseGlow = glow.intensity;
        SetOpen(startOpen);
    }

    /// <summary>Shows the portal and lets the player through.</summary>
    public void Open() => SetOpen(true);

    private void SetOpen(bool open)
    {
        IsOpen = open;
        if (visuals != null) visuals.SetActive(open);
        if (hum != null) { if (open && !hum.isPlaying) hum.Play(); else if (!open) hum.Stop(); }
    }

    private void Update()
    {
        if (!IsOpen) return;
        if (swirl != null) swirl.Rotate(0f, 0f, spinSpeed * Time.deltaTime, Space.Self);
        if (glow != null) glow.intensity = baseGlow * (1f + .25f * Mathf.Sin(Time.time * 3.1f) + .1f * Mathf.Sin(Time.time * 7.3f));
    }

    private void OnTriggerEnter(Collider other)
    {
        if (!IsOpen || fade >= 0f || SceneTravel.Traveling || !(other is CharacterController)) return;
        var player = other.GetComponentInParent<Player>();
        if (player == null || player.IsDead) return;
        StartCoroutine(Travel(player));
    }

    private IEnumerator Travel(Player player)
    {
        fade = 0f;
        // OnGUI lives on its own component, added only for the trip: an OnGUI method on the portal itself ran the
        // IMGUI pass every frame of play even with nothing to draw
        gameObject.AddComponent<PortalFade>().Bind(this);
        float start = Time.unscaledTime;
        while (fadeTime > 0f && Time.unscaledTime - start < fadeTime)
        {
            fade = (Time.unscaledTime - start) / fadeTime;
            yield return null;
        }
        fade = 1f;
        SceneTravel.Go(scene, arrivalPoint, player.GetComponent<WeaponSystem>());
    }

    /// <summary>The screen fade while the portal takes the player away.</summary>
    private sealed class PortalFade : MonoBehaviour
    {
        private ScenePortal portal;
        public void Bind(ScenePortal owner) => portal = owner;

        private void OnGUI()
        {
            if (portal == null || portal.fade < 0f) return;
            GUI.depth = -1000;
            GUI.color = new Color(portal.fadeColor.r, portal.fadeColor.g, portal.fadeColor.b, Mathf.Clamp01(portal.fade));
            GUI.DrawTexture(new Rect(0f, 0f, Screen.width, Screen.height), Texture2D.whiteTexture);
            GUI.color = Color.white;
        }
    }
}
