using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Displays the equipped weapon's existing state without owning ammo or input. Guns and the bow show their ammo in
/// the bottom right; anything else held (bodies, melee weapons, potions, dynamite, ammo crates) shows what it's worth
/// or does in an item panel in the same spot.
/// </summary>
public sealed class WeaponHud : MonoBehaviour
{
    [SerializeField] private WeaponSystem weaponSystem;
    [SerializeField] private Camera gameplayCamera;
    [SerializeField] private RectTransform reticle;
    [SerializeField] private GameObject ammoPanel;
    [SerializeField] private TMP_Text ammoText;

    private Canvas canvas;
    [Header("Built (Bake in the editor; made at runtime if empty)")]
    [SerializeField] private GunSight sight;
    [SerializeField] private Image reloadTrack;
    [SerializeField] private RectTransform reloadFill;
    [Tooltip("Item info panel (a copy of the ammo counter) for held items that aren't guns.")]
    [SerializeField] private GameObject infoPanel;
    [SerializeField] private TMP_Text infoText, infoCaption;
    private InventoryItemData lastInfoItem;
    private int lastInfoA = -1, lastInfoB = -1, lastInfoC = -1;
    private TMP_Text ammoCaption;
    private int lastProgress = -2;
    private Player player;
    private WeaponData lastWeapon;
    private int lastAmmo = -1;
    private int lastCapacity = -1;

    private void Awake()
    {
        canvas = GetComponentInParent<Canvas>();
        if (ammoPanel != null)
            foreach (var text in ammoPanel.GetComponentsInChildren<TMP_Text>(true))
                if (text != ammoText) { ammoCaption = text; break; }
        if (canvas != null && (reloadTrack == null || reloadFill == null || sight == null)) BuildParts();
        if (infoPanel == null) BuildInfoPanel();
        if (weaponSystem != null) player = weaponSystem.GetComponent<Player>();
    }

    /// <summary>Editor bake: makes the reload bar and gun sight now so the scene carries them.</summary>
    public void BakeInEditor()
    {
        canvas = GetComponentInParent<Canvas>();
        if (canvas == null) return;
        if (reloadTrack != null) DestroyImmediate(reloadTrack.gameObject);
        if (sight != null) DestroyImmediate(sight.gameObject);
        BuildParts();
        if (infoPanel != null) DestroyImmediate(infoPanel);
        BuildInfoPanel();
    }

    /// <summary>The item info panel: a copy of the ammo counter, a little wider for "10 meat · 16 coins".</summary>
    private void BuildInfoPanel()
    {
        if (ammoPanel == null) return;
        infoPanel = Instantiate(ammoPanel, ammoPanel.transform.parent);
        infoPanel.name = "Item Info";
        infoPanel.SetActive(false);
        var panel = (RectTransform)infoPanel.transform;
        panel.sizeDelta = new Vector2(320f, panel.sizeDelta.y);
        infoText = infoCaption = null;
        foreach (var text in infoPanel.GetComponentsInChildren<TMP_Text>(true))
        {
            text.rectTransform.sizeDelta = new Vector2(288f, text.rectTransform.sizeDelta.y);
            if (text.name == "Ammo Values" || (infoText == null && text.fontSize >= 20f))
            {
                infoText = text;
                text.name = "Item Value";
                text.enableAutoSizing = true;
                text.fontSizeMax = text.fontSize;
                text.fontSizeMin = 16f;
            }
            else { infoCaption = text; text.name = "Item Name"; }
        }
    }

    /// <summary>Shows what the held item is worth or does; hides the panel for nothing / guns.</summary>
    private void ShowItemInfo(bool visible)
    {
        if (infoPanel == null) return;
        WeaponInstance held = visible ? weaponSystem.Inventory.Selected : null;
        InventoryItemData item = held?.ItemDefinition;
        int a = 0, b = 0, c = 0;
        bool show = item != null;
        if (item is CreatureBodyItem body) { a = body.MeatWorth(held.ValueMultiplier); b = body.CoinWorth(held.ValueMultiplier); c = held.ValueMultiplier; }
        else if (item is WeaponData weapon) { show = weapon.useType == WeaponUseType.Melee; a = Mathf.RoundToInt(weapon.damage); }
        if (infoPanel.activeSelf != show) infoPanel.SetActive(show);
        if (!show || (item == lastInfoItem && a == lastInfoA && b == lastInfoB && c == lastInfoC)) return;
        lastInfoItem = item; lastInfoA = a; lastInfoB = b; lastInfoC = c;

        string name = item.DisplayName.ToUpperInvariant(), value;
        string use = GameInput.GetBindingText(GameAction.Interact), drop = GameInput.GetBindingText(GameAction.Drop);
        switch (item)
        {
            case CreatureBodyItem _:
                value = a + " meat  <color=#8a7a66>·</color>  <color=#ffd27a>" + b + " coins</color>";
                if (c > 1) name += "  <color=#ffd27a>·  WON x" + c + "</color>";
                break;
            case WeaponData _:
                value = a + " damage";
                break;
            case ConsumableItem potion:
                value = potion.effect != null ? potion.effect.DisplayName + "  ·  " + Mathf.RoundToInt(potion.effect.duration) + "s" : potion.DisplayName;
                name = "HOLD " + use + " TO " + (string.IsNullOrEmpty(potion.verb) ? "DRINK" : potion.verb.ToUpperInvariant());
                break;
            case DynamiteItem _:
                value = item.DisplayName;
                name = "HOLD " + use + " TO LIGHT AND THROW";
                break;
            case AmmoCrateItem _:
                value = item.DisplayName;
                name = drop + " TO DROP  ·  USE WITH A GUN";
                break;
            default:
                value = item.DisplayName;
                name = "";
                break;
        }
        if (infoText != null) infoText.text = value;
        if (infoCaption != null) infoCaption.text = name;
    }

    private void BuildParts()
    {
        {
            reloadTrack = new GameObject("Reload progress", typeof(RectTransform), typeof(Image)).GetComponent<Image>();
            reloadTrack.raycastTarget = false;
            reloadTrack.color = new Color(.06f, .04f, .035f, .85f);
            reloadTrack.rectTransform.SetParent(canvas.transform, false);
            reloadTrack.rectTransform.anchoredPosition = new Vector2(0, -48);
            reloadTrack.rectTransform.sizeDelta = new Vector2(108, 7);
            var fill = new GameObject("Fill", typeof(RectTransform), typeof(Image)).GetComponent<Image>();
            fill.raycastTarget = false;
            fill.color = new Color(.98f, .72f, .40f);
            reloadFill = fill.rectTransform;
            reloadFill.SetParent(reloadTrack.rectTransform, false);
            reloadFill.anchorMin = Vector2.zero;
            reloadFill.offsetMin = reloadFill.offsetMax = Vector2.zero;
            reloadTrack.gameObject.SetActive(false);
            var host = new GameObject("Gun sight", typeof(RectTransform), typeof(GunSight));
            sight = host.GetComponent<GunSight>();
            sight.raycastTarget = false;
            var bounds = sight.rectTransform;
            bounds.SetParent(canvas.transform, false);
            bounds.SetAsFirstSibling();
            bounds.anchorMin = Vector2.zero;
            bounds.anchorMax = Vector2.one;
            bounds.offsetMin = bounds.offsetMax = Vector2.zero;
        }
    }

    private void OnEnable()
    {
        GameInput.BindingsChanged += InvalidateWeapon;
        InvalidateWeapon();
        lastAmmo = -1;
        lastCapacity = -1;
    }

    private void InvalidateWeapon() { lastWeapon = null; lastInfoItem = null; }

    private void LateUpdate()
    {
        bool visible = weaponSystem != null && weaponSystem.isActiveAndEnabled &&
            gameplayCamera != null && gameplayCamera.isActiveAndEnabled &&
            (player == null || !player.IsDead);

        if (reticle != null)
        {
            reticle.gameObject.SetActive(visible);
            if (visible && canvas != null && reticle.parent is RectTransform parent)
            {
                Vector2 screenCenter = gameplayCamera.ViewportToScreenPoint(new Vector3(.5f, .5f, 0f));
                Camera uiCamera = canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera;
                if (RectTransformUtility.ScreenPointToLocalPointInRectangle(parent, screenCenter, uiCamera, out Vector2 point))
                {
                    reticle.position = parent.TransformPoint(point);
                }
            }
        }

        WeaponData weapon = weaponSystem != null ? weaponSystem.EquippedWeapon : null;
        if (sight != null)
            sight.Show(weapon != null ? weapon.sightStyle : GunSightStyle.Iron, visible && weapon != null ? weaponSystem.AimBlend : 0f);
        bool showAmmo = visible && weapon != null && (weapon.useType == WeaponUseType.Gun || weapon.useType == WeaponUseType.Bow);
        if (reloadTrack != null)
        {
            bool reloading = showAmmo && weaponSystem.IsReloading;
            reloadTrack.gameObject.SetActive(reloading);
            if (reloading) reloadFill.anchorMax = new Vector2(weaponSystem.ReloadProgress, 1f);
        }
        if (ammoPanel != null) ammoPanel.SetActive(showAmmo);
        ShowItemInfo(visible && !showAmmo);
        if (!showAmmo || ammoText == null) return;

        int ammo = weaponSystem.LoadedAmmo;
        bool bow = weapon.useType == WeaponUseType.Bow;
        int capacity = bow ? weapon.maxAmmo : weaponSystem.Inventory.Selected.ReserveAmmo;
        int progress = weaponSystem.IsReloading ? Mathf.FloorToInt(weaponSystem.ReloadProgress * 100f) : -1;
        if (weapon != lastWeapon || ammo != lastAmmo || capacity != lastCapacity || progress != lastProgress)
        {
            ammoText.text = ammo + " / " + capacity;
            if (ammoCaption != null)
            {
                if (bow) ammoCaption.text = "ARROWS";
                else if (progress >= 0) ammoCaption.SetText("RELOADING {0}%", progress);
                else if (ammo == 0 && capacity > 0) ammoCaption.text = GameInput.GetBindingText(GameAction.Reload) + "  RELOAD";
                else ammoCaption.text = "LOADED / RESERVE";
            }
            lastProgress = progress;
            ammoText.color = ammo == 0 ? new Color(1f, .62f, .5f) : Color.white;
            lastWeapon = weapon;
            lastAmmo = ammo;
            lastCapacity = capacity;
        }
    }

    private void OnDisable()
    {
        GameInput.BindingsChanged -= InvalidateWeapon;
        if (reloadTrack != null) reloadTrack.gameObject.SetActive(false);
        if (sight != null) sight.Show(GunSightStyle.Iron, 0f);
        if (reticle != null) reticle.gameObject.SetActive(false);
        if (ammoPanel != null) ammoPanel.SetActive(false);
        if (infoPanel != null) infoPanel.SetActive(false);
    }
}
