using UnityEngine;

/// <summary>
/// On the RPG model: in the player's hands, the warhead sticking out of the tube shows only while a rocket is loaded
/// (it's gone after a shot until the reload). Lying in the world it's always shown.
/// </summary>
public sealed class RpgRocketVisual : MonoBehaviour
{
    [Tooltip("The warhead in the tube.")]
    public GameObject rocket;

    private WeaponSystem holder;

    private void Start()
    {
        holder = GetComponentInParent<WeaponSystem>();
        if (holder == null) enabled = false; // a pickup lying in the world
    }

    private void LateUpdate()
    {
        if (rocket == null || holder == null) return;
        bool loaded = holder.Inventory.Selected != null && holder.Inventory.Selected.LoadedAmmo > 0;
        if (rocket.activeSelf != loaded) rocket.SetActive(loaded);
    }
}
