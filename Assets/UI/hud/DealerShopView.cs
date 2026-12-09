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
    }

    public TMP_Text balance;
    public Button leave;
    public Row[] rows;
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
        rect.anchoredPosition = new Vector2(325f, -49f);
        rect.sizeDelta = new Vector2(236f, 40f);
        sellLabel = sell.GetComponentInChildren<TMP_Text>();
        if (sellLabel != null)
        {
            var label = sellLabel.rectTransform;
            label.anchorMin = Vector2.zero; label.anchorMax = Vector2.one;
            label.offsetMin = new Vector2(8f, 0f); label.offsetMax = new Vector2(-8f, 0f);
            sellLabel.textWrappingMode = TextWrappingModes.NoWrap;
            sellLabel.alignment = TextAlignmentOptions.Center;
            sellLabel.enableAutoSizing = true;
            sellLabel.fontSizeMin = 11f; sellLabel.fontSizeMax = 15f;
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
    }

    public void Refresh()
    {
        balance.text = trade.Coins + " COINS";
        int offer = trade.CarriedBodyCoins;
        if (sellLabel != null) sellLabel.text = offer > 0 ? "SELL CREATURES  +" + offer + " COINS" : "NO CREATURES TO SELL";
        if (sell != null) sell.interactable = offer > 0;
        for (int i = 0; i < rows.Length; i++)
        {
            var row = rows[i];
            var item = dealer.stock[i];
            var owned = trade.Owned(item);
            bool equipped = trade.GetComponent<WeaponSystem>().EquippedWeapon == item.weapon;
            row.title.text = item.weapon.DisplayName;
            row.detail.text = item.description;
            row.price.text = item.price + " COINS";
            if (owned != null) row.action.text = equipped ? "OWNED  /  EQUIPPED" : "OWNED  /  EQUIP";
            else row.action.text = trade.Coins >= item.price ? "BUY & EQUIP" : "NEED " + (item.price - trade.Coins) + " MORE";
            bool full = trade.FindSlot(item.weapon) < 0 && !trade.GetComponent<WeaponSystem>().Inventory.HasFreeSlot;
            if (full) row.action.text = "HOTBAR FULL";
            row.button.interactable = !full && (owned != null ? !equipped : trade.Coins >= item.price);
        }
    }
}
