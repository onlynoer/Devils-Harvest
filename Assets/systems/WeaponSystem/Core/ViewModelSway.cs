using UnityEngine;

/// <summary>
/// Makes whatever the player holds feel alive instead of glued to the screen:
///   - walk / sprint bob: a figure-eight that follows your footsteps and grows with speed;
///   - idle breathing when standing still;
///   - look sway: the held item lags a little behind when you turn, then catches up;
///   - jump / land: the item lifts while airborne and dips on landing.
/// Everything is toned down while aiming down sights. Put it on the player camera and list the view-model roots
/// (the Hand that holds weapons/bodies and the Fists/arms) in <see cref="targets"/>; their scene pose is the rest pose.
/// </summary>
[DisallowMultipleComponent]
public sealed class ViewModelSway : MonoBehaviour
{
    [Tooltip("View-model roots to move (e.g. Hand and Fists). Their current local pose is the rest pose.")]
    public Transform[] targets = new Transform[0];
    [Tooltip("Reads speed, ground and sprint from here. Empty = found on the parent player.")]
    public CharacterController body;

    [Header("Walk bob")]
    [Tooltip("Side-to-side and up-down size of the bob at walking speed (m).")]
    public Vector2 bobAmount = new Vector2(.012f, .009f);
    [Tooltip("Bob cycles per second at walking speed (one cycle = two steps).")]
    [Min(0f)] public float bobFrequency = 1.8f;
    [Tooltip("Bob size multiplier while sprinting.")]
    [Min(1f)] public float sprintBob = 1.6f;
    [Tooltip("Bob speed multiplier while sprinting.")]
    [Min(1f)] public float sprintFrequency = 1.3f;
    [Tooltip("Roll in degrees at full bob.")]
    public float bobRoll = 1.2f;
    [Tooltip("Speed (m/s) that counts as full walking bob. 0 = the player's walk speed from PlayerData.")]
    [Min(0f)] public float walkSpeed = 0f;

    [Header("Idle breathing")]
    public float breatheAmount = .0035f;
    [Min(0f)] public float breatheSpeed = 1.4f;

    [Header("Look sway")]
    [Tooltip("How far the item trails behind when turning (m per degree turned).")]
    public float swayPerDegree = .0009f;
    [Tooltip("Tilt in degrees per degree turned.")]
    public float swayTilt = .12f;
    [Tooltip("Largest sway offset (m).")]
    public float maxSway = .045f;
    [Tooltip("How quickly the sway catches up (higher = snappier).")]
    [Min(.1f)] public float swayReturn = 9f;

    [Header("Jump & land")]
    public float airLift = .02f;
    public float landDip = .03f;

    [Header("Aiming")]
    [Tooltip("How much of all this remains while aiming down sights (0 = none).")]
    [Range(0f, 1f)] public float whileAiming = .15f;

    private Vector3[] restPositions = new Vector3[0];
    private Quaternion[] restRotations = new Quaternion[0];
    private PlayerMovement movement;
    private Player player;
    private WeaponSystem weapons;
    private Transform playerRoot;

    private float bobPhase;
    private float bobWeight;
    private Vector3 sway;
    private Vector3 swayTiltAngles;
    private float lastYaw, lastPitch;
    private Vector3 lastPosition;
    private float landing, air;
    private bool wasGrounded = true;

    private void Awake()
    {
        if (body == null) body = GetComponentInParent<CharacterController>();
        movement = GetComponentInParent<PlayerMovement>();
        player = GetComponentInParent<Player>();
        weapons = GetComponentInParent<WeaponSystem>();
        playerRoot = body != null ? body.transform : transform.root;
        CaptureRest();
        lastYaw = playerRoot.eulerAngles.y;
        lastPitch = transform.localEulerAngles.x;
        lastPosition = playerRoot.position;
    }

    /// <summary>Re-reads the targets' current local pose as their rest pose (call after editing them).</summary>
    public void CaptureRest()
    {
        restPositions = new Vector3[targets.Length];
        restRotations = new Quaternion[targets.Length];
        for (int i = 0; i < targets.Length; i++)
        {
            if (targets[i] == null) continue;
            restPositions[i] = targets[i].localPosition;
            restRotations[i] = targets[i].localRotation;
        }
    }

    private void OnDisable()
    {
        for (int i = 0; i < targets.Length && i < restPositions.Length; i++)
        {
            if (targets[i] == null) continue;
            targets[i].localPosition = restPositions[i];
            targets[i].localRotation = restRotations[i];
        }
    }

    private void LateUpdate()
    {
        float dt = Time.deltaTime;
        if (dt <= 0f) return;

        // ---- movement (measured from where the player actually went; capped so teleports/respawns don't spike it)
        Vector3 position = playerRoot.position;
        Vector3 moved = position - lastPosition;
        lastPosition = position;
        float speed = Mathf.Min(new Vector3(moved.x, 0f, moved.z).magnitude / dt, 12f);
        bool grounded = movement != null ? movement.IsGrounded : body == null || body.isGrounded;
        bool sprinting = movement != null && movement.IsSprinting;

        float fullSpeed = walkSpeed > 0f ? walkSpeed : player != null && player.playerData != null ? player.playerData.speed : 4f;
        float pace = Mathf.Clamp01(speed / Mathf.Max(.1f, fullSpeed * .9f));
        float targetWeight = grounded ? pace * (sprinting ? sprintBob : 1f) : 0f;
        bobWeight = Mathf.Lerp(bobWeight, targetWeight, 1f - Mathf.Exp(-8f * dt));
        if (grounded && pace > .05f) bobPhase += bobFrequency * (sprinting ? sprintFrequency : 1f) * Mathf.Lerp(.6f, 1f, pace) * dt * Mathf.PI * 2f;

        Vector3 bob = new Vector3(Mathf.Cos(bobPhase) * bobAmount.x, Mathf.Sin(bobPhase * 2f) * bobAmount.y, 0f) * bobWeight;
        float roll = Mathf.Cos(bobPhase) * bobRoll * bobWeight;
        bob.y += Mathf.Sin(Time.time * breatheSpeed) * breatheAmount * (1f - Mathf.Clamp01(bobWeight));

        // ---- look sway (from how much the view turned this frame)
        float yaw = playerRoot.eulerAngles.y, pitch = transform.localEulerAngles.x;
        float dYaw = Mathf.DeltaAngle(lastYaw, yaw), dPitch = Mathf.DeltaAngle(lastPitch, pitch);
        lastYaw = yaw; lastPitch = pitch;
        Vector3 swayTarget = Vector3.ClampMagnitude(new Vector3(-dYaw, dPitch, 0f) * swayPerDegree, maxSway);
        Vector3 tiltTarget = new Vector3(-dPitch, -dYaw, dYaw) * swayTilt;
        float follow = 1f - Mathf.Exp(-swayReturn * dt);
        sway = Vector3.Lerp(sway, swayTarget, follow);
        swayTiltAngles = Vector3.Lerp(swayTiltAngles, Vector3.ClampMagnitude(tiltTarget, 6f), follow);

        // ---- jump & land
        air = Mathf.Lerp(air, grounded ? 0f : 1f, 1f - Mathf.Exp(-6f * dt));
        if (grounded && !wasGrounded) landing = 1f;
        wasGrounded = grounded;
        landing = Mathf.MoveTowards(landing, 0f, dt * 3f);
        float vertical = air * airLift - Mathf.Sin(landing * Mathf.PI) * landDip;

        // ---- apply (much smaller while aiming down sights)
        float strength = weapons != null ? Mathf.Lerp(1f, whileAiming, weapons.AimBlend) : 1f;
        Vector3 offset = (bob + sway + Vector3.up * vertical) * strength;
        Quaternion tilt = Quaternion.Euler((swayTiltAngles.x) * strength, swayTiltAngles.y * strength, (swayTiltAngles.z + roll) * strength);

        for (int i = 0; i < targets.Length && i < restPositions.Length; i++)
        {
            if (targets[i] == null) continue;
            targets[i].localPosition = restPositions[i] + offset;
            targets[i].localRotation = restRotations[i] * tilt;
        }
    }
}
