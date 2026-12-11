using UnityEngine;

/// <summary>
/// Carries a CharacterController-driven creature along a knockback (sliding, and arcing if it was lifted) on top
/// of whatever its own AI does, until it lands and the shove dies away. Added and removed at runtime by
/// <see cref="Apply"/>.
/// </summary>
[DisallowMultipleComponent]
public sealed class ExplosionKnockback : MonoBehaviour
{
    private const float Drag = 9f;      // m/s lost per second along the ground
    private const float Gravity = 20f;

    private CharacterController body;
    private Vector3 velocity;
    private float airborne;

    public static void Apply(CharacterController controller, Vector3 impulse)
    {
        if (controller == null) return;
        if (!controller.TryGetComponent(out ExplosionKnockback knock)) knock = controller.gameObject.AddComponent<ExplosionKnockback>();
        knock.body = controller;
        knock.velocity += impulse;
        knock.airborne = 0f;
        knock.enabled = true;
    }

    // after the AI has moved it this frame
    private void LateUpdate()
    {
        if (body == null || !body.enabled || !body.gameObject.activeInHierarchy) { Destroy(this); return; }
        float dt = Time.deltaTime;
        if (dt <= 0f) return;

        CollisionFlags flags = body.Move(velocity * dt);
        airborne += dt;
        velocity.y -= Gravity * dt;
        bool grounded = (flags & CollisionFlags.Below) != 0;
        if (grounded && velocity.y < 0f) velocity.y = 0f;
        if ((flags & CollisionFlags.Sides) != 0) { velocity.x *= .3f; velocity.z *= .3f; } // hit a wall

        Vector3 flat = new Vector3(velocity.x, 0f, velocity.z);
        flat = Vector3.MoveTowards(flat, Vector3.zero, Drag * (grounded ? 1f : .35f) * dt);
        velocity = new Vector3(flat.x, velocity.y, flat.z);

        if ((grounded && flat.sqrMagnitude < .04f && airborne > .1f) || airborne > 3f) Destroy(this);
    }
}
