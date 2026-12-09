using UnityEngine;

/// <summary>
/// An ammo crate carried in the hotbar (bought from the Devil Dealer). It can't be used from the hands: drop it
/// (it lands as a world ammo crate, an <see cref="AmmoPickup"/>), switch to a gun and use the crate to refill it.
/// Lives in <c>Assets/Resources/Consumables/</c> so saved games can find it again by name.
/// </summary>
[CreateAssetMenu(fileName = "NewAmmoCrate", menuName = "Inventory/Ammo Crate Item")]
public sealed class AmmoCrateItem : InventoryItemData
{
    [Header("Held (when selected in the hotbar)")]
    [Tooltip("Offset from the player's Hand (m). Updates live in Play Mode.")]
    public Vector3 heldPosition = new Vector3(-.3f, -.25f, .45f);
    [Tooltip("Rotation in degrees, relative to the Hand.")]
    public Vector3 heldRotation = new Vector3(-8f, 20f, 0f);
    [Min(.01f)] public float heldScale = .6f;

    [Header("Dropped")]
    [Tooltip("How hard it's tossed forward when dropped (m/s).")]
    [Min(0f)] public float dropSpeed = 2.5f;

    /// <summary>Spawns the crate in the world as a usable ammo crate (not saved: it's for using there and then).</summary>
    public AmmoPickup SpawnCrate(Vector3 position, Quaternion rotation, Vector3 velocity)
    {
        if (ModelPrefab == null) return null;
        var crate = Instantiate(ModelPrefab, position, rotation);
        crate.name = DisplayName;
        var pickup = crate.GetComponent<AmmoPickup>();
        if (pickup != null) pickup.MarkDropped();
        if (crate.TryGetComponent(out Rigidbody body))
        {
            body.isKinematic = false;
            body.linearVelocity = velocity;
        }
        return pickup;
    }
}
