
using UnityEngine;

public class PlayerMovement : MonoBehaviour
{
    public Player player;
    public float jumpForce = 7f;
    public float gravity = -20f;

    [Header("Sprint")]
    public float sprintMultiplier = 1.5f;

    public bool IsSprinting { get; private set; }
    /// <summary>Standing on ground this frame (from the player's own move, more reliable than CharacterController.isGrounded).</summary>
    public bool IsGrounded => isGrounded;
    private CharacterController controller;
    [SerializeField] private AudioSource footfall;
    private float stepTravel;
    private Animator animator;
    private WeaponSystem weapons;
    private PlayerPowerups powerups;
    private Vector3 velocity;

    private bool isGrounded;
    private Vector3 groundNormal = Vector3.up;

    [Header("Knockback")]
    [Tooltip("How fast a shove from a hit dies down (m/s per second).")]
    [SerializeField] private float knockbackDrag = 18f;
    private Vector3 knockback;

    /// <summary>
    /// Shoves the player, e.g. from a boss hit. Horizontal part slides them and fades out; a positive y pops them
    /// into the air.
    /// </summary>
    public void AddKnockback(Vector3 impulse)
    {
        knockback += new Vector3(impulse.x, 0f, impulse.z);
        if (impulse.y > 0f)
        {
            velocity.y = Mathf.Max(velocity.y, impulse.y);
            isGrounded = false;
        }
    }

    [Header("Sticky ground (mud)")]
    [Tooltip("How fast you sink into / pull out of a slowing surface (0-1 per second), so the slow eases in and out.")]
    [SerializeField] private float surfaceGrip = 5f;
    private float surfaceSpeed = 1f, surfaceJump = 1f, surfaceUntil = -1f, surfaceBlend;

    /// <summary>
    /// Bogs the player down while they stand on a slowing surface such as mud. Call every frame (or physics step)
    /// they're on it: <paramref name="speed"/> multiplies move speed, <paramref name="jump"/> jump height, and it
    /// wears off shortly after the calls stop.
    /// </summary>
    public void SlowOnSurface(float speed, float jump)
    {
        surfaceSpeed = Mathf.Clamp01(speed);
        surfaceJump = Mathf.Clamp01(jump);
        surfaceUntil = Time.time + .15f;
    }

    /// <summary>How deep in a slowing surface the player is (0 = free, 1 = fully bogged down).</summary>
    public float SurfaceSlow => surfaceBlend;

    public void ResetMotion()
    {
        surfaceBlend = 0f;
        surfaceUntil = -1f;
        stepTravel = 0f;
        IsSprinting = false;
        knockback = Vector3.zero;
        velocity = Vector3.zero;
        isGrounded = false;
        groundNormal = Vector3.up;
    }

    private void OnControllerColliderHit(ControllerColliderHit hit)
    {
        if (hit.normal.y > 0f && Vector3.Angle(Vector3.up, hit.normal) <= controller.slopeLimit)
            groundNormal = hit.normal;

        var rock = hit.collider.GetComponentInParent<DevilsHarvest.RockfallBoulder>();
        if (rock != null) rock.TryImpact(player);
    }

    void Start()
    {
        controller = GetComponent<CharacterController>();
        animator = GetComponentInChildren<Animator>();
        powerups = PlayerPowerups.For(gameObject);
        weapons = GetComponent<WeaponSystem>();
    }

    void Update()
    {
        // Movement input
        float x = 0f;
        float z = 0f;

        // Keys come from the Controls settings (GameInput), so players can rebind them.
        if (GameInput.IsHeld(GameAction.MoveLeft)) x = -1f;
        if (GameInput.IsHeld(GameAction.MoveRight)) x = 1f;
        if (GameInput.IsHeld(GameAction.MoveForward)) z = 1f;
        if (GameInput.IsHeld(GameAction.MoveBack)) z = -1f;

        bool isWalking = x != 0f || z != 0f;
        animator.SetBool("isWalking", isWalking);

        Vector3 movement = transform.right * x + transform.forward * z;
        movement = Vector3.ClampMagnitude(movement, 1f);

        // Sprint
        IsSprinting = isWalking && GameInput.IsHeld(GameAction.Sprint) && (weapons == null || !weapons.IsAiming);

        float currentSpeed = player.playerData.speed;

        if (IsSprinting)
        {
            currentSpeed *= sprintMultiplier;
        }

        currentSpeed *= powerups.GetMultiplier(PowerupStat.MoveSpeed);

        // Mud and other sticky ground: eases in as you wade in and out as you step clear.
        surfaceBlend = Mathf.MoveTowards(surfaceBlend, Time.time < surfaceUntil && isGrounded ? 1f : Time.time < surfaceUntil ? surfaceBlend : 0f,
            surfaceGrip * Time.deltaTime);
        currentSpeed *= Mathf.Lerp(1f, surfaceSpeed, surfaceBlend);

        // Gravity
        if (isGrounded && velocity.y < 0)
        {
            velocity.y = -2f;
        }

        velocity.y += gravity * Time.deltaTime;

        // Jump
        if (GameInput.WasPressed(GameAction.Jump) && isGrounded)
        {
            // Jump height grows with the square of take-off speed, so a x2 Jump Height powerup uses sqrt(2) here.
            velocity.y = jumpForce * Mathf.Sqrt(powerups.GetMultiplier(PowerupStat.JumpHeight) * Mathf.Lerp(1f, surfaceJump, surfaceBlend));
            animator.SetBool("isJumping", true);
        }

        // Move
        Vector3 finalMovement =
            movement * currentSpeed + Vector3.up * velocity.y;

        // Follow a walkable descent at the same horizontal speed instead of stepping into midair.
        if (isGrounded && velocity.y < 0f)
        {
            float slopeVelocity = -Vector3.Dot(movement * currentSpeed, groundNormal) / groundNormal.y;
            finalMovement.y += Mathf.Min(0f, slopeVelocity);
        }
        groundNormal = Vector3.up;
        finalMovement += knockback;
        knockback = Vector3.MoveTowards(knockback, Vector3.zero, knockbackDrag * Time.deltaTime);
        CollisionFlags flags =
            controller.Move(finalMovement * Time.deltaTime);

        // Ground detection
        isGrounded = (flags & CollisionFlags.Below) != 0;

        if (footfall != null && isWalking && isGrounded)
        {
            Vector3 groundVelocity = controller.velocity;
            groundVelocity.y = 0f;
            stepTravel += groundVelocity.magnitude * Time.deltaTime;
            if (stepTravel >= player.playerData.speed * .46f)
            {
                stepTravel = 0f;
                footfall.pitch = Random.Range(.90f, 1.10f) * Mathf.Lerp(1f, .7f, surfaceBlend); // a deep squelch in mud
                footfall.Play();
            }
        }
        else stepTravel = 0f;

        // Landing
        if (isGrounded && velocity.y < 0)
        {
            velocity.y = -2f;
            animator.SetBool("isJumping", false);
        }
    }
}
