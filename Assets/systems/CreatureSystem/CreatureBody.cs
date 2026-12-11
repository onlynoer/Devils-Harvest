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

    /// <summary>The ragdoll's rigidbodies.</summary>
    public IReadOnlyList<Rigidbody> Parts => parts;
    /// <summary>True once the ragdoll has stopped moving.</summary>
    public bool AtRest
    {
        get
        {
            if (parts == null) return true;
            foreach (var rb in parts)
                if (rb != null && !rb.isKinematic && rb.linearVelocity.sqrMagnitude > .09f) return false;
            return true;
        }
    }

    /// <summary>Every body in the world (may include destroyed ones: null-check).</summary>
    public static IEnumerable<CreatureBody> All => Bodies;
    /// <summary>Its worth multiplier (won at the roulette table); carried over to the hotbar and back.</summary>
    public int ValueMultiplier { get => Mathf.Max(1, valueMultiplier); set => valueMultiplier = Mathf.Max(1, value); }
    private int valueMultiplier = 1;
    public int MeatWorth => Item != null ? Item.MeatWorth(ValueMultiplier) : 0;
    public int CoinWorth => Item != null ? Item.CoinWorth(ValueMultiplier) : 0;
    /// <summary>Riding on a roulette spin: can't be picked up until it's settled.</summary>
    public bool Staked { get; set; }
    /// <summary>Lost (e.g. to the roulette house) and about to vanish: not saved.</summary>
    public bool Forfeit { get; set; }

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
        if (Item == null || Forfeit) return null;
        if (Staked) return DisplayName + " is riding on the wheel";
        if (!user.Inventory.HasFreeSlot) return "Hotbar full";
        string worth = Item.meat > 0 ? MeatWorth + " meat" : "";
        if (ValueMultiplier > 1) worth = "x" + ValueMultiplier + " · " + worth + " · " + CoinWorth + " coins";
        return "pick up " + DisplayName + (worth.Length > 0 ? " (" + worth + ")" : "");
    }

    public bool CanInteract(WeaponSystem user) => Item != null && !Staked && !Forfeit && user.Inventory.HasFreeSlot;

    public void Interact(WeaponSystem user)
    {
        if (!CanInteract(user) || !user.Inventory.TryAdd(Item)) return;
        user.Inventory.Selected.ValueMultiplier = ValueMultiplier; // TryAdd selects the slot it filled
        Destroy(gameObject);
    }

    /// <summary>Sinks the body down through whatever it's lying on and removes it (the roulette house taking it).</summary>
    public void SinkAway(float seconds)
    {
        Forfeit = true;
        StopAllCoroutines();
        StartCoroutine(Sink(seconds));
    }

    private IEnumerator Sink(float seconds)
    {
        foreach (var rb in GetComponentsInChildren<Rigidbody>())
            if (rb != null) rb.isKinematic = true;
        foreach (var piece in GetComponentsInChildren<Collider>()) piece.enabled = false;
        foreach (var skin in skins) if (skin != null) skin.updateWhenOffscreen = true;
        Vector3 from = transform.position;
        for (float t = 0f; t < seconds; t += Time.deltaTime)
        {
            float k = t / seconds;
            transform.position = from + Vector3.down * (.6f * k * k) + Random.insideUnitSphere * .01f * (1f - k);
            yield return null;
        }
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
