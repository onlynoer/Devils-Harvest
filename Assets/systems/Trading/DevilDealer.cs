using System;
using UnityEngine;

public sealed class DevilDealer : MonoBehaviour, IInteractable
{
    [Serializable] public class Offer
    {
        public string id;
        public WeaponData weapon;
        [Tooltip("Instead of a weapon: a supply (e.g. an ammo crate) bought again every time, one per hotbar slot.")]
        public InventoryItemData supply;
        [Min(1)] public int price;
        [Tooltip("{drop} is replaced by the Drop key.")]
        public string description;
        [Tooltip("Instead of an item: one more hotbar slot (up to 9). Price is the first slot's; each after costs more.")]
        public bool hotbarSlot;
        [Tooltip("Model the shop renders as this offer's icon when it isn't an item (e.g. a pouch for hotbar slots).")]
        public GameObject iconModel;
        public bool IsSupply => supply != null;
        public bool IsHotbarSlot => hotbarSlot && supply == null && weapon == null;
        public InventoryItemData Item => supply != null ? supply : weapon;
    }

    public Offer[] stock;
    public string GetPrompt(WeaponSystem user) => "Trade with the Devil Dealer";
    public bool CanInteract(WeaponSystem user) => user.TryGetComponent(out HarvestTrade trade) && trade.dealer == this && !trade.IsOpen;
    public void Interact(WeaponSystem user) { if (CanInteract(user)) user.GetComponent<HarvestTrade>().Open(); }
}
