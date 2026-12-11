using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

public sealed class HarvestTrade : MonoBehaviour
{
    public DevilDealer dealer;
    public DealerShopView shop;
    private SaveProgress progress;
    private QuotaDays quota;
    private WeaponSystem weapons;
    private Player player;
    private PlayerMovement movement;
    private FirstPersonLook look;
    private bool restoreMovement, restoreLook, restoreWeapons;
    private CursorLockMode previousLock;
    private bool previousCursor;
    private int openedFrame;
    private bool resumeInput;
    public bool IsOpen { get; private set; }
    /// <summary>Meat for the altar (from delivered bodies and meat caches).</summary>
    public int Meat => progress.meat;
    /// <summary>The Devil Dealer's currency, earned by selling him bodies.</summary>
    public int Coins => progress.coins;

    private void Awake()
    {
        weapons = GetComponent<WeaponSystem>();
        player = GetComponent<Player>();
        movement = GetComponent<PlayerMovement>();
        look = weapons.playerCamera.GetComponent<FirstPersonLook>();
        progress = SaveGameService.ActiveSave?.progress ?? new SaveProgress();
        quota = GetComponent<QuotaDays>();
        if (quota != null) quota.Bind(progress);
        if (progress.dealerWeapons == null) progress.dealerWeapons = new List<DealerWeaponSave>();
        if (progress.carriedBodies == null) progress.carriedBodies = new List<CarriedBodySave>();
        // without a loaded save (editor play) the inventory couldn't read this itself
        if (progress.hotbarSlots > weapons.Inventory.BaseCapacity) weapons.Inventory.SetCapacity(progress.hotbarSlots);
    }

    /// <summary>Hotbar slots everyone starts with; the dealer sells the rest, up to 9.</summary>
    public const int StartingSlots = 5;

    /// <summary>Price of the next hotbar slot from this offer, or -1 when the hotbar is already at 9.</summary>
    public int NextSlotPrice(DevilDealer.Offer offer)
    {
        int slots = weapons.Inventory.BaseCapacity;
        if (slots >= WeaponInventory.MaxCapacity) return -1;
        int bought = Mathf.Max(0, slots - StartingSlots);
        // each extra slot costs more: 1x, 1.75x, 2.5x, 3.25x, rounded to 5
        return Mathf.Max(5, Mathf.RoundToInt(offer.price * (1f + bought * .75f) / 5f) * 5);
    }

    private void BuySlot(DevilDealer.Offer offer)
    {
        int price = NextSlotPrice(offer);
        if (price < 0 || Coins < price) return;
        int slots = weapons.Inventory.BaseCapacity + 1;
        weapons.Inventory.SetCapacity(slots);
        progress.hotbarSlots = slots;
        progress.coins -= price;
        SaveGameService.SaveActive();
        shop.Refresh();
    }

    private void Start()
    {
        shop.Bind(this, dealer);
        if (progress.fieldGuns == null) progress.fieldGuns = new List<DealerWeaponSave>();
        // Back from the Boss Arena: the hotbar came along already (SceneTravel). Only put back what's lying in the
        // world, and forget guns that were lost over there.
        if (SceneTravel.ConsumeArrival())
        {
            RestoreWorldAfterTrip();
            SaveGameService.BeforeSave += CaptureInventory;
            return;
        }
        var pickups = FindObjectsByType<WeaponPickup>();
        foreach (var saved in progress.fieldGuns)
        {
            var original = System.Array.Find(pickups, pickup => pickup.OriginId == saved.id);
            if (!original || !(original.Definition is WeaponData definition)) continue;
            original.gameObject.SetActive(false);
            RestoreWeapon(saved, definition);
        }
        foreach (var offer in dealer.stock)
        {
            var saved = offer.IsSupply ? null : Owned(offer);
            if (saved != null) RestoreWeapon(saved, offer.weapon);
        }
        RestoreBodies();
        int selected = SlotWithOrigin(progress.equippedDealerId);
        if (selected >= 0) weapons.Inventory.Select(selected);
        else if (weapons.Inventory.Count > 0)
            for (int i = 0; i < weapons.Inventory.Capacity; i++)
                if (weapons.Inventory.GetSlot(i) == null) { weapons.Inventory.Select(i); break; }
        SaveGameService.BeforeSave += CaptureInventory;
    }

    /// <summary>
    /// After a trip (the hotbar already came along): hide field guns the player owns, put back guns that were dropped
    /// on the Island, and mark guns that were carried off but didn't come back as lost.
    /// </summary>
    private void RestoreWorldAfterTrip()
    {
        var pickups = FindObjectsByType<WeaponPickup>();
        foreach (var saved in progress.fieldGuns)
        {
            var original = System.Array.Find(pickups, pickup => pickup.OriginId == saved.id);
            if (original != null) original.gameObject.SetActive(false);
            if (SlotWithOrigin(saved.id) >= 0) continue;
            if (saved.dropped && original != null && original.Definition is WeaponData definition) RestoreWeapon(saved, definition);
            else if (!saved.dropped) { saved.dropped = true; saved.hasMagazine = false; } // lost in the arena
        }
        foreach (var offer in dealer.stock)
        {
            var saved = offer.IsSupply ? null : Owned(offer);
            if (saved == null || SlotWithOrigin(saved.id) >= 0) continue;
            if (saved.dropped) RestoreWeapon(saved, offer.weapon);
            else { saved.dropped = true; saved.hasMagazine = false; } // lost: reclaimable at the counter
        }
    }

    private void RestoreWeapon(DealerWeaponSave saved, WeaponData definition)
    {
        if (!saved.dropped)
        {
            weapons.Inventory.TryAdd(definition, saved.ammo, saved.SavedReserve, saved.id, saved.hasMagazine ? saved.slot : -1);
            return;
        }
        if (!saved.hasMagazine) return; // Old dropped purchases are reclaimable at the counter.
        var item = new WeaponInstance(definition, saved.ammo, saved.reserve, saved.id);
        var pickup = weapons.SpawnDropped(item);
        if (pickup) pickup.transform.SetPositionAndRotation(saved.dropPosition, saved.dropRotation);
    }

    private int SlotWithOrigin(string id)
    {
        if (string.IsNullOrEmpty(id)) return -1;
        for (int i = 0; i < weapons.Inventory.Capacity; i++)
            if (weapons.Inventory.GetSlot(i)?.OriginId == id) return i;
        return -1;
    }

    private void OnDestroy() => SaveGameService.BeforeSave -= CaptureInventory;

    private DealerWeaponSave Record(string id)
    {
        var record = progress.dealerWeapons.Find(s => s.id == id) ?? progress.fieldGuns.Find(s => s.id == id);
        if (record != null) return record;
        record = new DealerWeaponSave { id = id };
        progress.fieldGuns.Add(record);
        return record;
    }

    private void RestoreBodies()
    {
        Restore(progress.carriedBodies, CreatureBodyItem.ResourcesFolder, Resources.LoadAll<CreatureBodyItem>(CreatureBodyItem.ResourcesFolder));
        foreach (var saved in progress.carriedBodies) // their roulette winnings
        {
            var carried = weapons.Inventory.GetSlot(saved.slot);
            if (carried?.ItemDefinition is CreatureBodyItem) carried.ValueMultiplier = saved.multiplier;
        }
        if (progress.carriedConsumables == null) progress.carriedConsumables = new List<CarriedBodySave>();
        // potions and ammo crates
        Restore(progress.carriedConsumables, ConsumableItem.ResourcesFolder, Resources.LoadAll<InventoryItemData>(ConsumableItem.ResourcesFolder));
        // everything else: weapons found on the island, loot guns
        if (progress.carriedItems == null) progress.carriedItems = new List<CarriedItemSave>();
        foreach (var saved in progress.carriedItems)
        {
            var item = SaveCatalog.Find(saved.item);
            if (item != null) weapons.Inventory.TryAdd(item, saved.ammo, saved.reserve, saved.origin, saved.slot);
            else Debug.LogWarning("Saved item '" + saved.item + "' is not in the Save Catalog");
        }
    }

    /// <summary>
    /// Hotbar weapons the dealer and field-gun records don't already cover: guns with an origin are tracked by those
    /// records, and the dealer's own items come back from his.
    /// </summary>
    private bool SavedAsCarriedItem(WeaponInstance item)
    {
        if (!(item.ItemDefinition is WeaponData weapon)) return false;
        if (string.IsNullOrEmpty(item.OriginId)) return true;
        if (weapon.useType == WeaponUseType.Gun) return false;
        return progress.dealerWeapons.Find(owned => owned.id == item.OriginId) == null;
    }

    /// <summary>Puts saved hotbar items (bodies, potions) back in their slots, finding them by asset name.</summary>
    private void Restore<T>(List<CarriedBodySave> saves, string folder, T[] known) where T : InventoryItemData
    {
        foreach (var saved in saves)
        {
            var item = System.Array.Find(known, k => k.name == saved.item);
            if (item != null) weapons.Inventory.TryAdd(item, -1, -1, null, saved.slot);
            else Debug.LogWarning("Saved item '" + saved.item + "' not found in Resources/" + folder);
        }
    }

    private void CaptureInventory(SaveProgress saving)
    {
        if (saving != progress) return;
        progress.carriedBodies.Clear();
        if (progress.carriedConsumables == null) progress.carriedConsumables = new List<CarriedBodySave>();
        progress.carriedConsumables.Clear();
        for (int i = 0; i < weapons.Inventory.Capacity; i++)
        {
            var definition = weapons.Inventory.GetSlot(i)?.ItemDefinition;
            if (definition is CreatureBodyItem body)
                progress.carriedBodies.Add(new CarriedBodySave { item = body.name, slot = i, multiplier = weapons.Inventory.GetSlot(i).ValueMultiplier });
            else if (definition is ConsumableItem || definition is AmmoCrateItem || definition is DynamiteItem)
                progress.carriedConsumables.Add(new CarriedBodySave { item = definition.name, slot = i });
        }
        if (progress.carriedItems == null) progress.carriedItems = new List<CarriedItemSave>();
        progress.carriedItems.Clear();
        for (int i = 0; i < weapons.Inventory.Capacity; i++)
        {
            var item = weapons.Inventory.GetSlot(i);
            if (item == null || !SavedAsCarriedItem(item)) continue;
            progress.carriedItems.Add(new CarriedItemSave
            {
                item = item.ItemDefinition.name, slot = i, ammo = item.LoadedAmmo, reserve = item.ReserveAmmo, origin = item.OriginId,
            });
        }
        progress.equippedDealerId = weapons.Inventory.Selected?.OriginId;
        for (int i = 0; i < weapons.Inventory.Capacity; i++)
        {
            var item = weapons.Inventory.GetSlot(i);
            if (item?.Definition == null || item.Definition.useType != WeaponUseType.Gun || string.IsNullOrEmpty(item.OriginId)) continue;
            var saved = Record(item.OriginId);
            saved.ammo = item.LoadedAmmo;
            saved.reserve = item.ReserveAmmo;
            saved.hasMagazine = true;
            saved.dropped = false;
            saved.slot = i;
        }
        foreach (var pickup in FindObjectsByType<WeaponPickup>())
        {
            if (!pickup.isActiveAndEnabled || pickup.ReserveAmmo < 0 || string.IsNullOrEmpty(pickup.OriginId) ||
                !(pickup.Definition is WeaponData gun) || gun.useType != WeaponUseType.Gun) continue;
            var saved = Record(pickup.OriginId);
            saved.ammo = pickup.LoadedAmmo;
            saved.reserve = pickup.ReserveAmmo;
            saved.hasMagazine = true;
            saved.dropped = true;
            saved.dropPosition = pickup.transform.position;
            saved.dropRotation = pickup.transform.rotation;
        }
    }

    public int FindSlot(WeaponData weapon)
    {
        for (int i = 0; i < weapons.Inventory.Capacity; i++)
            if (weapons.Inventory.GetSlot(i)?.Definition == weapon) return i;
        return -1;
    }

    public DealerWeaponSave Owned(DevilDealer.Offer offer) =>
        progress.dealerWeapons.Find(item => item.id == offer.id);

    public void Collect(MeatPickup pickup)
    {
        int amount = pickup.Collect();
        progress.meat += amount;
        progress.harvestedItems += amount;
        SaveGameService.SaveActive();
    }

    /// <summary>Meat the bodies in the hotbar are worth.</summary>
    public int CarriedBodyMeat
    {
        get
        {
            int total = 0;
            if (weapons == null) return 0; // asked before Awake (QuotaDays runs earlier)
            for (int i = 0; i < weapons.Inventory.Capacity; i++)
                if (weapons.Inventory.GetSlot(i) is WeaponInstance carried && carried.ItemDefinition is CreatureBodyItem body) total += body.MeatWorth(carried.ValueMultiplier);
            return total;
        }
    }

    /// <summary>Coins the dealer would pay for the bodies in the hotbar.</summary>
    public int CarriedBodyCoins
    {
        get
        {
            int total = 0;
            if (weapons == null) return 0;
            for (int i = 0; i < weapons.Inventory.Capacity; i++)
                if (weapons.Inventory.GetSlot(i) is WeaponInstance carried && carried.ItemDefinition is CreatureBodyItem body) total += body.CoinWorth(carried.ValueMultiplier);
            return total;
        }
    }

    /// <summary>
    /// Lays carried bodies on the altar, turning them into meat, until at least <paramref name="needed"/> meat is gained.
    /// The rest stay in the hotbar (to sell, or for tomorrow). Returns the meat gained.
    /// </summary>
    public int DeliverBodies(int needed = int.MaxValue)
    {
        int gained = 0, bodies = 0;
        for (int i = 0; i < weapons.Inventory.Capacity && gained < needed; i++)
        {
            if (!(weapons.Inventory.GetSlot(i)?.ItemDefinition is CreatureBodyItem body)) continue;
            gained += body.MeatWorth(weapons.Inventory.Remove(i).ValueMultiplier);
            bodies++;
        }
        if (bodies == 0) return 0;
        progress.meat += gained;
        progress.harvestedItems += gained;
        SaveGameService.SaveActive();
        return gained;
    }

    /// <summary>Sells every carried body (animals and devils alike) to the dealer for coins. Returns the coins gained.</summary>
    public int SellBodies()
    {
        int gained = 0, bodies = 0;
        for (int i = 0; i < weapons.Inventory.Capacity; i++)
        {
            if (!(weapons.Inventory.GetSlot(i)?.ItemDefinition is CreatureBodyItem body)) continue;
            gained += body.CoinWorth(weapons.Inventory.Remove(i).ValueMultiplier);
            bodies++;
        }
        if (bodies == 0) return 0;
        progress.coins += gained;
        CaptureInventory(progress);
        SaveGameService.SaveActive();
        return gained;
    }

    public int OfferAmount => quota != null && quota.Accepting ? Mathf.Min(Meat + CarriedBodyMeat, quota.Remaining) : 0;
    public string AltarPrompt => OfferAmount > 0 ? $"offer {OfferAmount} meat" :
        quota != null && quota.Won ? "Fifty days. The devil is satisfied." :
        quota != null && quota.Met ? $"Day {quota.Day}'s quota is paid. Come back at dawn." :
        $"No meat to offer. Still owed: {quota?.Remaining ?? 0}";

    public int OfferMeat()
    {
        int amount = OfferAmount;
        if (amount <= 0) return 0;
        // bodies first (only as many as the quota needs), then the meat balance pays the rest
        if (Meat < amount) DeliverBodies(amount - Meat);
        progress.meat -= amount;
        quota.Offer(amount);
        return amount;
    }

    private void Update()
    {
        if (!IsOpen || Time.frameCount == openedFrame) return;
        var keyboard = Keyboard.current;
        if (player.IsDead || (keyboard != null && keyboard.escapeKey.wasPressedThisFrame) || GameInput.WasPressed(GameAction.Interact))
            Close();
    }

    private void LateUpdate()
    {
        if (!resumeInput || player.IsDead) return;
        resumeInput = false;
        weapons.enabled = restoreWeapons;
    }

    public void Open()
    {
        if (IsOpen || player.IsDead) return;
        openedFrame = Time.frameCount;
        IsOpen = true;
        GamePause.OverlayOpened(); // Escape closes the shop instead of opening the pause menu
        previousLock = Cursor.lockState;
        previousCursor = Cursor.visible;
        restoreMovement = movement.enabled;
        restoreLook = look.enabled;
        restoreWeapons = weapons.enabled;
        movement.enabled = look.enabled = weapons.enabled = false;
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;
        shop.Show();
    }

    public void CloseForRespawn()
    {
        Close();
        resumeInput = false;
        weapons.enabled = restoreWeapons;
    }

    public void Close()
    {
        if (!IsOpen) return;
        IsOpen = false;
        GamePause.OverlayClosed();
        shop.gameObject.SetActive(false);
        movement.enabled = restoreMovement && !player.IsDead;
        look.enabled = restoreLook;
        Cursor.lockState = previousLock;
        Cursor.visible = previousCursor;
        resumeInput = true;
    }

    /// <summary>A supply (ammo crate) costs its price every time and goes in a free hotbar slot.</summary>
    private void BuySupply(DevilDealer.Offer offer)
    {
        if (offer.price < 1 || Coins < offer.price || !weapons.Inventory.HasFreeSlot) return;
        if (!weapons.Inventory.TryAdd(offer.supply, -1, -1, null, -1)) return;
        progress.coins -= offer.price;
        CaptureInventory(progress);
        SaveGameService.SaveActive();
        shop.Refresh();
    }

    /// <summary>How many of this supply the hotbar holds.</summary>
    public int Carried(InventoryItemData item)
    {
        int count = 0;
        for (int i = 0; i < weapons.Inventory.Capacity; i++)
            if (weapons.Inventory.GetSlot(i)?.ItemDefinition == item) count++;
        return count;
    }

    private static WeaponPickup FindDropped(string id)
    {
        foreach (var pickup in FindObjectsByType<WeaponPickup>())
            if (pickup.isActiveAndEnabled && pickup.OriginId == id) return pickup;
        return null;
    }

    public void SelectOffer(int index)
    {
        if (!IsOpen || player.IsDead || index < 0 || index >= dealer.stock.Length) return;
        var offer = dealer.stock[index];
        if (offer.IsSupply)
        {
            BuySupply(offer);
            return;
        }
        if (offer.IsHotbarSlot)
        {
            BuySlot(offer);
            return;
        }
        if (offer.weapon == null || offer.weapon.ModelPrefab == null || offer.price < 1) return;
        var saved = Owned(offer);
        int existing = FindSlot(offer.weapon);
        if (existing >= 0) weapons.Inventory.Select(existing);
        else
        {
            if (saved == null && Coins < offer.price) return;
            // A paid item dropped with Q can also be reclaimed at the counter.
            var dropped = saved != null ? FindDropped(offer.id) : null;
            int ammo = dropped != null ? dropped.LoadedAmmo : saved?.ammo ?? offer.weapon.maxAmmo;
            int reserve = dropped != null ? dropped.ReserveAmmo : saved?.SavedReserve ?? -1;
            if (!weapons.Inventory.TryAdd(offer.weapon, ammo, reserve, offer.id)) return;
            if (dropped != null) dropped.gameObject.SetActive(false);
            if (saved == null)
            {
                progress.coins -= offer.price;
                progress.dealerWeapons.Add(new DealerWeaponSave { id = offer.id, ammo = ammo });
            }
        }
        CaptureInventory(progress);
        SaveGameService.SaveActive();
        shop.Refresh();
    }
}
