using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Makes taking damage felt: the camera snaps away from the blow and shakes, and heavy hits freeze the game for a
/// split second. Scales with how big the hit is compared to max health. Works for every damage source (boss,
/// monsters, armed animals, hazards). Added to the player automatically when a scene loads; you can also add it
/// yourself to tune the numbers.
/// </summary>
[DisallowMultipleComponent]
[RequireComponent(typeof(Player))]
public sealed class PlayerHitFeedback : MonoBehaviour
{
    [Tooltip("A hit of this fraction of max health counts as full strength (e.g. 0.25 = a quarter of your health).")]
    [Range(.05f, 1f)] public float fullStrengthFraction = .25f;
    [Tooltip("Shake added at full strength (0-1).")]
    [Range(0f, 1f)] public float shake = .55f;
    [Tooltip("Camera snap at full strength (0-1).")]
    [Range(0f, 1f)] public float kick = 1f;
    [Tooltip("Freeze in seconds for a full-strength hit. 0 = off.")]
    [Min(0f)] public float hitStop = .09f;
    [Tooltip("Hits weaker than this (0-1) don't freeze the game.")]
    [Range(0f, 1f)] public float hitStopThreshold = .45f;

    private Player player;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Install()
    {
        SceneManager.sceneLoaded -= OnSceneLoaded;
        SceneManager.sceneLoaded += OnSceneLoaded;
        AttachToPlayers();
    }

    private static void OnSceneLoaded(Scene scene, LoadSceneMode mode) => AttachToPlayers();

    private static void AttachToPlayers()
    {
        foreach (Player found in FindObjectsByType<Player>(FindObjectsInactive.Include))
            if (found.GetComponent<PlayerHitFeedback>() == null) found.gameObject.AddComponent<PlayerHitFeedback>();
    }

    private void Awake() => player = GetComponent<Player>();
    private void OnEnable() => player.Damaged += OnDamaged;
    private void OnDisable() => player.Damaged -= OnDamaged;

    private void OnDamaged(DamageInfo info)
    {
        if (PoisonPool.IsPoison(info.Source)) return; // poison burns slowly: no jolt every tick
        float maxHealth = Mathf.Max(1f, player.MaxHealth);
        float strength = Mathf.Clamp01(info.Amount / (maxHealth * fullStrengthFraction));

        Vector3 direction = info.Direction;
        if (direction.sqrMagnitude < .0001f && info.Source != null) direction = transform.position - info.Source.transform.position;
        if (direction.sqrMagnitude < .0001f) direction = -transform.forward;

        CameraShake.Kick(direction, kick * Mathf.Lerp(.35f, 1f, strength));
        CameraShake.Shake(transform.position, shake * Mathf.Lerp(.3f, 1f, strength));
        if (strength >= hitStopThreshold) CombatFeedback.HitStop(hitStop * strength);
    }
}
