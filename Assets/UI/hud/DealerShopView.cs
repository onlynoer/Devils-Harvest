using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

public sealed class DealerShopView : MonoBehaviour
{
    [Serializable] public class Row
    {
        public TMP_Text title, detail, price, action;
        public Button button;
        [Tooltip("Shows the item's icon (optional).")]
        public RawImage icon;
    }

    public TMP_Text balance;
    public Button leave;
    public Row[] rows;
    [Tooltip("Scrolls the stock list; reset to the top each time the shop opens (optional).")]
    public ScrollRect scroll;

    private static readonly System.Collections.Generic.Dictionary<InventoryItemData, Texture> Icons =
        new System.Collections.Generic.Dictionary<InventoryItemData, Texture>();

    // button looks: what you can do now stands out, what you can't is dimmed
    private static readonly Color BuyColor = new Color(.62f, .36f, .2f), OwnedColor = new Color(.24f, .33f, .25f),
        LockedColor = new Color(.25f, .21f, .19f);
    private static readonly Color PriceColor = new Color(1f, .8f, .38f), ShortColor = new Color(.72f, .5f, .42f);
    private HarvestTrade trade;
    private DevilDealer dealer;
    private Button sell;
    private TMP_Text sellLabel;

    public void Bind(HarvestTrade owner, DevilDealer merchant)
    {
        trade = owner;
        dealer = merchant;
        leave.onClick.AddListener(trade.Close);
        // the dealer buys bodies: a button in the header between the title and the balance, styled like Leave
        sell = Instantiate(leave, leave.transform.parent);
        sell.name = "Sell creatures";
        sell.onClick = new Button.ButtonClickedEvent();
        sell.onClick.AddListener(() => { trade.SellBodies(); Refresh(); });
        var rect = (RectTransform)sell.transform;
        rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0f, 1f);
        // a full-width bar under the title (a "Sell bar" placeholder in the layout, if there is one, sets where)
        var bar = leave.transform.parent.Find("Sell bar") as RectTransform;
        rect.anchoredPosition = bar != null ? bar.anchoredPosition : new Vector2(32f, -104f);
        rect.sizeDelta = bar != null ? bar.sizeDelta : new Vector2(836f, 40f);
        if (bar != null) bar.gameObject.SetActive(false);
        sellLabel = sell.GetComponentInChildren<TMP_Text>();
        if (sellLabel != null)
        {
            var label = sellLabel.rectTransform;
            label.anchorMin = Vector2.zero; label.anchorMax = Vector2.one;
            label.offsetMin = new Vector2(8f, 0f); label.offsetMax = new Vector2(-8f, 0f);
            sellLabel.textWrappingMode = TextWrappingModes.NoWrap;
            sellLabel.alignment = TextAlignmentOptions.Center;
            sellLabel.enableAutoSizing = true;
            sellLabel.fontSizeMin = 11f; sellLabel.fontSizeMax = 16f;
            sellLabel.characterSpacing = 4f;
        }
        for (int i = 0; i < rows.Length; i++)
        {
            int slot = i;
            rows[i].button.onClick.AddListener(() => trade.SelectOffer(slot));
        }
    }

    public void Show()
    {
        Refresh();
        gameObject.SetActive(true);
        if (scroll != null)
        {
            Canvas.ForceUpdateCanvases();
            scroll.verticalNormalizedPosition = 1f;
            scroll.velocity = Vector2.zero;
        }
    }

    public void Refresh()
    {
        balance.text = trade.Coins + " COINS";
        int offer = trade.CarriedBodyCoins;
        if (sellLabel != null) sellLabel.text = offer > 0 ? "SELL CREATURES  +" + offer + " COINS" : "NO CREATURES TO SELL";
        if (sell != null)
        {
            sell.interactable = offer > 0;
            sell.image.color = offer > 0 ? new Color(.55f, .4f, .16f) : LockedColor;
        }
        for (int i = 0; i < rows.Length; i++)
        {
            var row = rows[i];
            var item = dealer.stock[i];
            if (item.IsSupply)
            {
                RefreshSupply(row, item);
                continue;
            }
            if (item.IsHotbarSlot)
            {
                RefreshSlot(row, item);
                continue;
            }
            var owned = trade.Owned(item);
            bool equipped = trade.GetComponent<WeaponSystem>().EquippedWeapon == item.weapon;
            row.title.text = item.weapon.DisplayName;
            row.detail.text = item.description;
            SetIcon(row, item.weapon);
            if (owned != null) row.action.text = equipped ? "EQUIPPED" : "EQUIP";
            else row.action.text = trade.Coins >= item.price ? "BUY & EQUIP" : "NEED " + (item.price - trade.Coins) + " MORE";
            bool full = trade.FindSlot(item.weapon) < 0 && !trade.GetComponent<WeaponSystem>().Inventory.HasFreeSlot;
            if (full) row.action.text = "HOTBAR FULL";
            row.button.interactable = !full && (owned != null ? !equipped : trade.Coins >= item.price);
            SetPrice(row, owned != null ? -1 : item.price);
            row.button.image.color = owned != null ? OwnedColor : row.button.interactable ? BuyColor : LockedColor;
        }
    }

    private void RefreshSupply(Row row, DevilDealer.Offer item)
    {
        var weapons = trade.GetComponent<WeaponSystem>();
        int carried = trade.Carried(item.supply);
        row.title.text = item.supply.DisplayName + (carried > 0 ? "  <size=70%>(" + carried + " carried)</size>" : "");
        row.detail.text = (item.description ?? "").Replace("{drop}", GameInput.GetBindingText(GameAction.Drop));
        SetIcon(row, item.supply);
        bool full = !weapons.Inventory.HasFreeSlot;
        row.action.text = full ? "HOTBAR FULL" : trade.Coins >= item.price ? "BUY" : "NEED " + (item.price - trade.Coins) + " MORE";
        row.button.interactable = !full && trade.Coins >= item.price;
        SetPrice(row, item.price);
        row.button.image.color = row.button.interactable ? BuyColor : LockedColor;
    }

    /// <summary>One more hotbar slot: its price climbs with each bought; done at 9.</summary>
    private void RefreshSlot(Row row, DevilDealer.Offer item)
    {
        var inventory = trade.GetComponent<WeaponSystem>().Inventory;
        int slots = inventory.BaseCapacity;
        int price = trade.NextSlotPrice(item);
        bool maxed = price < 0;
        row.title.text = maxed ? "Hotbar slots  <size=70%>(" + slots + " / " + WeaponInventory.MaxCapacity + ")</size>"
                               : "Hotbar slot " + (slots + 1) + "  <size=70%>(" + slots + " / " + WeaponInventory.MaxCapacity + ")</size>";
        row.detail.text = maxed ? "Every hotbar slot is unlocked" : item.description;
        SetModelIcon(row, item.iconModel);
        if (maxed)
        {
            row.price.text = "<size=70%>MAXED</size>";
            row.price.color = new Color(.62f, .78f, .6f);
            row.action.text = "ALL 9 SLOTS";
            row.button.interactable = false;
            row.button.image.color = OwnedColor;
            return;
        }
        row.action.text = trade.Coins >= price ? "BUY SLOT" : "NEED " + (price - trade.Coins) + " MORE";
        row.button.interactable = trade.Coins >= price;
        SetPrice(row, price);
        row.button.image.color = row.button.interactable ? BuyColor : LockedColor;
    }

    private static readonly System.Collections.Generic.Dictionary<GameObject, Texture> ModelIcons =
        new System.Collections.Generic.Dictionary<GameObject, Texture>();

    /// <summary>An icon rendered from a plain model (offers that aren't items).</summary>
    private static void SetModelIcon(Row row, GameObject model)
    {
        if (row.icon == null) return;
        if (model != null && (!ModelIcons.TryGetValue(model, out Texture texture) || texture == null))
            ModelIcons[model] = texture = InventoryIconRenderer.Render(model, 128, new Vector3(12f, -32f, 0f));
        row.icon.texture = model != null ? ModelIcons[model] : null;
        row.icon.uvRect = new Rect(0f, 0f, 1f, 1f);
        row.icon.enabled = row.icon.texture != null;
    }

    /// <summary>Gold when affordable, dull when not; "OWNED" (price -1) for weapons already bought.</summary>
    private void SetPrice(Row row, int price)
    {
        if (price < 0)
        {
            row.price.text = "<size=70%>OWNED</size>";
            row.price.color = new Color(.62f, .78f, .6f);
            return;
        }
        row.price.text = price + "<size=55%>  COINS</size>";
        row.price.color = trade.Coins >= price ? PriceColor : ShortColor;
    }

    /// <summary>The item's hotbar icon (its authored sprite, or one rendered from its model once and cached).</summary>
    private static void SetIcon(Row row, InventoryItemData item)
    {
        if (row.icon == null) return;
        if (item == null) { row.icon.enabled = false; return; }
        if (item.Icon != null)
        {
            Sprite sprite = item.Icon;
            row.icon.texture = sprite.texture;
            Rect r = sprite.textureRect;
            row.icon.uvRect = new Rect(r.x / sprite.texture.width, r.y / sprite.texture.height, r.width / sprite.texture.width, r.height / sprite.texture.height);
        }
        else
        {
            if (!Icons.TryGetValue(item, out Texture texture) || texture == null)
            {
                texture = item.ModelPrefab != null ? InventoryIconRenderer.Render(item.ModelPrefab, 128, item.IconRotation, prepare: item.PrepareIconModel) : null;
                Icons[item] = texture;
            }
            row.icon.texture = texture;
            row.icon.uvRect = new Rect(0f, 0f, 1f, 1f);
        }
        row.icon.enabled = row.icon.texture != null;
    }
}
