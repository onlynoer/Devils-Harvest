using UnityEngine;

/// <summary>
/// Deep, wet mud: a trigger volume over a patch of dark ground. The player wading through it is slowed and can
/// barely jump; the slow eases in as they sink in and wears off a moment after they step clear (see
/// <see cref="PlayerMovement.SlowOnSurface"/>). Built by Devils Harvest ▸ Island ▸ Build Poison Pools and Mud.
/// </summary>
[RequireComponent(typeof(Collider))]
public sealed class MudPatch : MonoBehaviour
{
    [Tooltip("Move speed in the mud (1 = normal, 0.5 = half speed).")]
    [Range(.1f, 1f)] public float speedMultiplier = .5f;
    [Tooltip("Jump height in the mud (1 = normal).")]
    [Range(0f, 1f)] public float jumpMultiplier = .45f;
    [Tooltip("Played when the player steps in.")]
    public SoundEffect squelch = new SoundEffect();

    // where Devils Harvest ▸ Island ▸ Build Poison Pools and Mud put it (so a rebuild doesn't repaint the terrain)
    [HideInInspector] public Vector3 builtCentre;
    [HideInInspector] public float builtRadius;
    [HideInInspector] public int builtSeed;

    private float lastSquelch = -1f;

    private void Awake() => GetComponent<Collider>().isTrigger = true;

    private void OnTriggerEnter(Collider other)
    {
        if (other.GetComponentInParent<Player>() == null || Time.time - lastSquelch < .6f) return;
        lastSquelch = Time.time;
        CombatFeedback.PlayAt(squelch, other.transform.position, 1f, 20f);
    }

    private PlayerMovement movement;

    private void Update()
    {
        var inside = PlayerInside();
        if (inside == null) return;
        if (movement == null || movement.gameObject != inside.gameObject) movement = inside.GetComponent<PlayerMovement>();
        if (movement != null) movement.SlowOnSurface(speedMultiplier, jumpMultiplier);
    }

    private Player player;
    private Collider area;
    private float nextLook;

    /// <summary>
    /// The player, if their feet are inside this area. Checked every frame against the collider's shape: a
    /// standing CharacterController doesn't get trigger "stay" messages reliably.
    /// </summary>
    private Player PlayerInside()
    {
        if (player == null)
        {
            if (Time.unscaledTime < nextLook) return null;
            nextLook = Time.unscaledTime + 1f;
            player = FindAnyObjectByType<Player>();
            if (player == null) return null;
        }
        if (area == null) area = GetComponent<Collider>();
        if (player.IsDead || area == null || !area.enabled) return null;
        Vector3 feet = player.transform.position + Vector3.up * .25f;
        if (!area.bounds.Contains(feet)) return null;
        return (area.ClosestPoint(feet) - feet).sqrMagnitude < .0001f ? player : null;
    }

}
