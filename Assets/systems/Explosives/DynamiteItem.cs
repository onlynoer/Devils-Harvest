using UnityEngine;

/// <summary>
/// A stick of dynamite in the hotbar. Select it and hold Interact (E) to light it: once lit it's thrown along your
/// view and goes off when its fuse runs out (see <see cref="DynamiteCharge"/>, on the model prefab).
/// Lives in <c>Assets/Resources/Consumables/</c> so saved games can find it again by name.
/// </summary>
[CreateAssetMenu(fileName = "NewDynamite", menuName = "Inventory/Dynamite Item")]
public sealed class DynamiteItem : InventoryItemData
{
    [Header("Lighting and throwing")]
    [Tooltip("Seconds Interact must be held to light the fuse. It's thrown the moment it catches.")]
    [Min(.1f)] public float lightTime = .7f;
    [Tooltip("Seconds from the throw until it goes off.")]
    [Min(.5f)] public float fuseSeconds = 2.6f;
    [Tooltip("Throw speed along the view (m/s).")]
    [Min(1f)] public float throwSpeed = 15f;
    [Tooltip("Extra upward speed so it arcs (m/s).")]
    [Min(0f)] public float throwLift = 3f;

    [Header("Held (when selected in the hotbar)")]
    public Vector3 heldPosition = new Vector3(-.12f, -.12f, .1f);
    public Vector3 heldRotation = new Vector3(-20f, 10f, 25f);
    [Min(.01f)] public float heldScale = 1f;
}
