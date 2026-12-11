using System.Collections;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// A dead creature lying in the world as a ragdoll. Look at it and press Interact to carry it in a hotbar slot.
/// Added by <see cref="Creature"/> when it dies. Once the ragdoll settles its physics is frozen so a field of bodies
/// costs nothing, and only the newest <see cref="MaxBodies"/> bodies are kept.
/// </summary>
[DisallowMultipleComponent]
public sealed class CreatureBody : MonoBehaviour, IInteractable
{
    public const int MaxBodies = 40;
    private static readonly Queue<CreatureBody> Bodies = new Queue<CreatureBody>();

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics() => Bodies.Clear();

    private List<Rigidbody> parts;
    private SkinnedMeshRenderer[] skins = new SkinnedMeshRenderer[0];

    public CreatureBodyItem Item { get; private set; }
    /// <summary>Where the body actually lies (its ragdoll's first bone; the root stays where the creature stood).</summary>
    public Vector3 LyingAt => parts != null && parts.Count > 0 && parts[0] != null ? parts[0].position : transform.position;
    public string DisplayName => Item != null ? Item.DisplayName : name;

    public void Setup(CreatureBodyItem item, List<Rigidbody> ragdoll)
    {
        Item = item;
        parts = ragdoll;

        // The mesh is drawn based on bounds tied to where the creature stood. Once the ragdoll moves away from that
        // spot those bounds are wrong and the body vanishes when they leave the view, so recompute them while it
        // falls (they're locked in once it settles, see FreezeWhenSettled).
        skins = GetComponentsInChildren<SkinnedMeshRenderer>(true);
        foreach (var skin in skins) skin.updateWhenOffscreen = true;

        // The player walks through bodies instead of climbing onto them (which also pushed the camera inside the
        // mesh). Looking at a body to pick it up still works: that check uses rays, not the player's capsule.
        foreach (var player in FindObjectsByType<Player>(FindObjectsInactive.Exclude))
            if (player.TryGetComponent(out CharacterController capsule))
                foreach (var rb in parts)
                    if (rb != null && rb.TryGetComponent(out Collider piece)) Physics.IgnoreCollision(capsule, piece);

        Bodies.Enqueue(this);
        while (Bodies.Count > MaxBodies)
        {
            var oldest = Bodies.Dequeue();
            if (oldest != null && oldest != this) Destroy(oldest.gameObject);
        }
        StartCoroutine(FreezeWhenSettled());
    }

    public string GetPrompt(WeaponSystem user)
    {
        if (Item == null) return null;
        if (!user.Inventory.HasFreeSlot) return "Hotbar full";
        return "pick up " + DisplayName + (Item.meat > 0 ? " (" + Item.meat + " meat)" : "");
    }

    public bool CanInteract(WeaponSystem user) => Item != null && user.Inventory.HasFreeSlot;

    public void Interact(WeaponSystem user)
    {
        if (!CanInteract(user) || !user.Inventory.TryAdd(Item)) return;
        Destroy(gameObject);
    }

    private IEnumerator FreezeWhenSettled()
    {
        yield return new WaitForSeconds(3f);
        while (true)
        {
            bool still = true;
            if (parts != null)
                foreach (var rb in parts)
                    if (rb != null && !rb.isKinematic && rb.linearVelocity.sqrMagnitude > .01f) { still = false; break; }
            if (still) break;
            yield return new WaitForSeconds(1f);
        }
        // Keep the colliders (for looking at / picking up), drop the physics simulation.
        if (parts != null)
            foreach (var rb in parts)
                if (rb != null) rb.isKinematic = true;

        // The body won't move again: lock its draw bounds around where it actually lies and stop recomputing them.
        foreach (var skin in skins)
        {
            if (skin == null || skin.rootBone == null) continue;
            Bounds world = skin.bounds;
            Transform bone = skin.rootBone;
            float scale = Mathf.Max(1e-4f, Mathf.Abs(bone.lossyScale.x));
            skin.updateWhenOffscreen = false;
            // A cube around the body, in the root bone's space (works whatever way the bone ended up rotated).
            skin.localBounds = new Bounds(bone.InverseTransformPoint(world.center), Vector3.one * (world.size.magnitude / scale));
        }
    }
}
