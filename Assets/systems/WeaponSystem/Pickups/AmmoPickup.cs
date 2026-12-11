using UnityEngine;

/// <summary>
/// One-use ammo crate: refills the player's selected weapon to max ammo, then disappears.
/// Crates placed in the scene stay used up in the save; crates dropped from the hotbar (<see cref="AmmoCrateItem"/>)
/// are one-offs and aren't saved. Needs a Collider so the player's look raycast can hit it.
/// </summary>
public class AmmoPickup : MonoBehaviour, IInteractable
{
    [Tooltip("Prompt when the player isn't holding a weapon.")]
    [SerializeField] private string noWeaponPrompt = "Equip a weapon to reload";
    [Tooltip("Prompt when the selected weapon is already full.")]
    [SerializeField] private string fullPrompt = "Ammo full";

    private string saveId;
    private bool dropped;

    /// <summary>Called on a crate dropped from the hotbar, before Start: it isn't part of the saved scene.</summary>
    public void MarkDropped() => dropped = true;
    public bool Dropped => dropped;

    private void Start()
    {
        if (dropped) return;
        saveId = WeaponPickup.SceneKey(transform);
        if (SaveGameService.ActiveSave?.progress.spentAmmoBoxes?.Contains(saveId) == true)
            gameObject.SetActive(false);
    }

    private WeaponData cachedPromptWeapon;
    private string cachedPrompt;

    public string GetPrompt(WeaponSystem user)
    {
        WeaponInstance selected = user.Inventory.Selected;
        WeaponData weapon = selected != null ? selected.Definition : null;
        if (weapon == null) return noWeaponPrompt;
        if (!selected.NeedsAmmo) return fullPrompt;
        if (cachedPromptWeapon != weapon)
        {
            cachedPromptWeapon = weapon;
            cachedPrompt = "refill " + weapon.DisplayName;
        }
        return cachedPrompt;
    }

    public bool CanInteract(WeaponSystem user)
    {
        WeaponInstance selected = user.Inventory.Selected;
        return selected != null && selected.NeedsAmmo;
    }

    public void Interact(WeaponSystem user)
    {
        if (!CanInteract(user)) return;
        user.Inventory.Selected.Refill();
        var progress = dropped ? null : SaveGameService.ActiveSave?.progress;
        if (progress != null)
        {
            if (progress.spentAmmoBoxes == null) progress.spentAmmoBoxes = new System.Collections.Generic.List<string>();
            if (!progress.spentAmmoBoxes.Contains(saveId)) progress.spentAmmoBoxes.Add(saveId);
        }
        user.Audio.Play(user.Inventory.Selected.Definition.reloadSound);
        if (dropped) { Destroy(gameObject); return; }
        gameObject.SetActive(false);
        SaveGameService.SaveActive();
    }
}
