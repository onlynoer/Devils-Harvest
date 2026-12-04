using UnityEngine;

/// <summary>
/// Screen shake and hit kicks for the player camera. Call <see cref="Shake"/> or <see cref="Kick"/> from anywhere;
/// the component adds itself to the player's camera (the object with FirstPersonLook) the first time it's needed,
/// so no scene setup is required. It only adds an offset on top of whatever the look script set this frame.
///
/// Shake = random trembling that fades (slams, footsteps). Kick = one sharp snap in a direction that springs back
/// (getting hit).
/// </summary>
[DisallowMultipleComponent]
public sealed class CameraShake : MonoBehaviour
{
    private static CameraShake instance;

    /// <summary>Scales every shake and kick. Hook this to a settings slider (0 = off).</summary>
    public static float GlobalIntensity = 1f;

    [Header("Shake")]
    [Tooltip("Largest tilt in degrees at full shake.")]
    public float maxAngle = 8f;
    [Tooltip("Largest positional jolt in metres at full shake.")]
    public float maxOffset = .18f;
    [Tooltip("How fast the shake fades (per second).")]
    public float recovery = 1.3f;
    public float frequency = 24f;

    [Header("Kick")]
    [Tooltip("Degrees the camera snaps at a full-strength kick.")]
    public float kickAngle = 9f;
    [Tooltip("How fast a kick springs back (higher = snappier).")]
    public float kickRecovery = 9f;

    private float trauma;
    private Vector3 kick;          // pitch, yaw, roll in degrees
    private Quaternion baseRotation;
    private Quaternion appliedRotation;
    private Vector3 basePosition;
    private Vector3 appliedPosition;
    private bool applied;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics() => instance = null;

    /// <param name="amount">0-1. 0.2 = a thud, 0.5 = a slam, 1 = huge.</param>
    /// <param name="radius">Shake fades to nothing at this distance from the camera.</param>
    public static void Shake(Vector3 worldPosition, float amount, float radius = 25f)
    {
        if (amount <= 0f) return;
        CameraShake shake = Resolve();
        if (shake == null) return;
        float distance = Vector3.Distance(shake.transform.position, worldPosition);
        float falloff = 1f - Mathf.Clamp01(distance / Mathf.Max(radius, .01f));
        shake.trauma = Mathf.Clamp01(shake.trauma + amount * falloff);
    }

    /// <summary>
    /// Snaps the view away from a hit. <paramref name="hitDirection"/> is the direction the blow travels
    /// (attacker → player); the head tips back and rolls away from it.
    /// </summary>
    /// <param name="strength">0-1.</param>
    public static void Kick(Vector3 hitDirection, float strength)
    {
        if (strength <= 0f) return;
        CameraShake shake = Resolve();
        if (shake == null) return;

        Vector3 local = shake.transform.InverseTransformDirection(hitDirection);
        local.y = 0f;
        if (local.sqrMagnitude < .0001f) local = Vector3.forward;
        local.Normalize();

        float angle = shake.kickAngle * Mathf.Clamp01(strength);
        // Hit from the front tips the head up/back; hit from the side rolls and turns it away.
        shake.kick += new Vector3(-angle * Mathf.Max(.35f, local.z), angle * .5f * local.x, -angle * .8f * local.x);
    }

    private static CameraShake Resolve()
    {
        if (instance != null) return instance;
        var look = FindAnyObjectByType<FirstPersonLook>();
        if (look == null) return null;
        instance = look.GetComponent<CameraShake>();
        if (instance == null) instance = look.gameObject.AddComponent<CameraShake>();
        return instance;
    }

    private void OnDestroy()
    {
        if (instance == this) instance = null;
    }

    private void LateUpdate()
    {
        // If nothing else moved the camera since our last offset, remove ours before applying the next one.
        Quaternion currentRotation = transform.localRotation;
        Vector3 currentPosition = transform.localPosition;
        Quaternion rotationBasis = applied && currentRotation == appliedRotation ? baseRotation : currentRotation;
        Vector3 positionBasis = applied && currentPosition == appliedPosition ? basePosition : currentPosition;
        applied = false;

        bool active = (trauma > 0f || kick.sqrMagnitude > .0001f) && Time.timeScale > 0f && GlobalIntensity > 0f;
        if (!active)
        {
            transform.localRotation = rotationBasis;
            transform.localPosition = positionBasis;
            return;
        }

        float strength = trauma * trauma * GlobalIntensity;
        float t = Time.unscaledTime * frequency;
        Vector3 shakeAngles = new Vector3(
            (Mathf.PerlinNoise(t, 0f) * 2f - 1f) * maxAngle,
            (Mathf.PerlinNoise(0f, t) * 2f - 1f) * maxAngle,
            (Mathf.PerlinNoise(t, t) * 2f - 1f) * maxAngle * .6f) * strength;
        Vector3 shakeOffset = new Vector3(
            Mathf.PerlinNoise(t + 17f, 3f) * 2f - 1f,
            Mathf.PerlinNoise(5f, t + 29f) * 2f - 1f,
            0f) * maxOffset * strength;

        baseRotation = rotationBasis;
        basePosition = positionBasis;
        appliedRotation = rotationBasis * Quaternion.Euler(shakeAngles + kick * GlobalIntensity);
        appliedPosition = positionBasis + shakeOffset;
        transform.localRotation = appliedRotation;
        transform.localPosition = appliedPosition;
        applied = true;

        // Unscaled so a hit-stop freeze doesn't also freeze the shake.
        float deltaTime = Time.unscaledDeltaTime;
        trauma = Mathf.Max(0f, trauma - recovery * deltaTime);
        kick = Vector3.Lerp(kick, Vector3.zero, 1f - Mathf.Exp(-kickRecovery * deltaTime));
    }
}
