using TMPro;
using UnityEngine;

/// <summary>
/// Shows "Press E to ..." on the canvas for whatever the player is looking at (see IInteractable).
/// Style the panel and text in the scene; this script only sets the text and color and shows/hides the panel.
/// </summary>
public sealed class InteractPromptHud : MonoBehaviour
{
    [Header("References")]
    [SerializeField] private WeaponSystem weaponSystem;
    [Tooltip("Shown while there is something to interact with. Must be a child, not this object.")]
    [SerializeField] private GameObject panel;
    [SerializeField] private TMP_Text label;

    [Header("Text")]
    [SerializeField] private Color availableColor = Color.white;
    [Tooltip("Color when the action isn't possible right now (inventory full, ammo full...).")]
    [SerializeField] private Color blockedColor = new Color(1f, .62f, .5f);

    private string lastAction;
    private string binding;
    private bool lastNearby;
    [Header("Built (Bake in the editor; made at runtime if empty)")]
    [SerializeField] private RectTransform holdBar, filled;

    /// <summary>Editor bake: makes the hold bar now (hidden) so the scene carries it.</summary>
    public void BakeInEditor()
    {
        if (holdBar != null) DestroyImmediate(holdBar.gameObject);
        holdBar = filled = null;
        SetHoldBar(true, 0f);
        holdBar.gameObject.SetActive(false);
    }

    private void SetHoldBar(bool visible,float progress)
    {
        if (visible && (holdBar == null || filled == null))
        {
            holdBar = (RectTransform)new GameObject("Offering hold", typeof(RectTransform)).transform;
            holdBar.gameObject.AddComponent<UnityEngine.UI.LayoutElement>().ignoreLayout = true;
            holdBar.SetParent(panel.transform, false);
            holdBar.anchorMin = holdBar.anchorMax = new Vector2(.5f,0f);
            holdBar.sizeDelta = new Vector2(210,7);
            holdBar.anchoredPosition = new Vector2(0,-5);
            var track = holdBar.gameObject.AddComponent<UnityEngine.UI.Image>();
            track.color = new Color(.16f,.08f,.09f,.96f);
            track.raycastTarget = false;
            filled = (RectTransform)new GameObject("Progress",typeof(RectTransform)).transform;
            filled.SetParent(holdBar,false);
            filled.anchorMin = Vector2.zero;
            filled.offsetMin = filled.offsetMax = Vector2.zero;
            var ink = filled.gameObject.AddComponent<UnityEngine.UI.Image>();
            ink.color = new Color(1,.65f,.31f);
            ink.raycastTarget = false;
        }
        if (holdBar == null) return;
        holdBar.gameObject.SetActive(visible);
        if (visible) filled.anchorMax = new Vector2(progress,1);
    }

    private void OnEnable()
    {
        RefreshBinding();
        GameInput.BindingsChanged += RefreshBinding;
    }

    private void RefreshBinding()
    {
        binding = GameInput.GetBindingText(GameAction.Interact);
        lastAction = null;
        lastDrink = null;
    }
    private bool lastCanInteract;

    private void OnDisable()
    {
        GameInput.BindingsChanged -= RefreshBinding;
        if (panel != null) panel.SetActive(false);
        lastAction = null;
    }

    private ConsumableDrinker drinker;
    private ConsumableItem lastDrink;

    /// <summary>Holding a potion with nothing to pick up in view: "Hold [E] to drink ...", with the hold bar.</summary>
    private bool ShowDrinkPrompt()
    {
        if (weaponSystem == null || !weaponSystem.isActiveAndEnabled) return false;
        if (drinker == null) drinker = weaponSystem.GetComponent<ConsumableDrinker>();
        ConsumableItem held = drinker != null && (drinker.IsDrinking || drinker.CanDrinkNow) ? drinker.Held : null;
        if (held == null) { lastDrink = null; return false; }
        if (panel != null && !panel.activeSelf) panel.SetActive(true);
        SetHoldBar(drinker.IsDrinking, drinker.Progress);
        if (held != lastDrink && label != null)
        {
            label.text = $"Hold [{binding}] to {held.Prompt}";
            label.color = availableColor;
        }
        lastDrink = held;
        lastAction = null; // re-show the normal prompt as soon as it applies again
        return true;
    }

    private DynamiteThrower thrower;
    private bool showingDynamite;

    /// <summary>Holding dynamite with nothing to pick up in view: "Hold [E] to light & throw", with the hold bar.</summary>
    private bool ShowDynamitePrompt()
    {
        if (weaponSystem == null || !weaponSystem.isActiveAndEnabled) return false;
        if (thrower == null) thrower = weaponSystem.GetComponent<DynamiteThrower>();
        bool show = thrower != null && (thrower.IsLighting || thrower.CanLightNow);
        if (!show) { showingDynamite = false; return false; }
        if (panel != null && !panel.activeSelf) panel.SetActive(true);
        SetHoldBar(thrower.IsLighting, thrower.Progress);
        if (!showingDynamite && label != null)
        {
            label.text = $"Hold [{binding}] to light & throw";
            label.color = availableColor;
        }
        showingDynamite = true;
        lastAction = null;
        return true;
    }

    private void LateUpdate()
    {
        if (ShowDrinkPrompt() || ShowDynamitePrompt()) return;
        IInteractable target = weaponSystem != null && weaponSystem.isActiveAndEnabled ? weaponSystem.CurrentInteractable : null;
        bool hint = target == null;
        if (hint && weaponSystem != null && weaponSystem.isActiveAndEnabled) target = weaponSystem.NearbyInteraction;
        if (!(target is Behaviour component) || component == null || !component.isActiveAndEnabled || !GameInput.GameplayEnabled)
            target = null;
        string action = target?.GetPrompt(weaponSystem);

        var held = !hint ? target as IHoldInteractable : null;
        SetHoldBar(held != null && held.CanInteract(weaponSystem), held != null ? held.Progress : 0);
        bool show = !string.IsNullOrEmpty(action);
        if (panel != null && panel.activeSelf != show) panel.SetActive(show);
        if (!show || label == null)
        {
            lastAction = null;
            return;
        }

        bool canInteract = target.CanInteract(weaponSystem);
        if (action == lastAction && canInteract == lastCanInteract && hint == lastNearby) return;
        lastNearby = hint;
        lastAction = action;
        lastCanInteract = canInteract;
        if (hint)
        {
            string description = target is MeatPickup ? "Dropped meat" :
                target is CreatureBody body ? body.DisplayName :
                target is WeaponPickup pickup && pickup.Definition != null ? pickup.Definition.DisplayName :
                target is PowerupPickup potion && potion.Item != null ? potion.Item.DisplayName :
                target is PowerupPickup boost && boost.Powerup != null ? boost.Powerup.DisplayName :
                target is AltarOffering ? "Offering altar" : target is CampBed ? "Bed" : target is DevilDealer ? "Devil Dealer" : target is AmmoPickup ? "Ammo crate" : "Item";
            label.text = description + " nearby  /  Look toward it";
        }
        else if (held != null && canInteract) label.text = $"Hold [{binding}] to {action}";
        else label.text = canInteract ? "[" + binding + "]  " + action : action;
        label.color = canInteract ? availableColor : blockedColor;
    }
}
