using UnityEngine;

/// <summary>
/// Shows the selected <see cref="ConsumableItem"/> in the player's hand and drinks it while Interact (E) is held:
///   1. the bottle is raised to the mouth (a cork pop plays);
///   2. it tips further back while you gulp, for the item's Drink Time;
///   3. it's used up: the slot empties and the item's powerup starts.
/// Letting go early lowers it again and the drink starts over. E still picks things up when you're looking at
/// something (that press never starts a drink). Added to the player automatically by WeaponSystem.
/// Runs after <see cref="ViewModelSway"/>, so the held bottle bobs with the hand.
/// </summary>
[DefaultExecutionOrder(100)]
[DisallowMultipleComponent]
[RequireComponent(typeof(WeaponSystem))]
public sealed class ConsumableDrinker : MonoBehaviour
{
    [Tooltip("Seconds to raise the bottle to your mouth (lowering takes the same).")]
    [Min(.05f)] public float raiseTime = .3f;

    private WeaponSystem weapons;
    private Player player;
    private WeaponInstance shownFor;
    private ConsumableItem shownItem;
    private GameObject visual;
    private Vector3 neck;
    private float raise, elapsed, nextGulp;
    private bool drinking, opened, pressBlocked;

    /// <summary>The consumable in the selected slot, or null.</summary>
    public ConsumableItem Held => weapons != null ? weapons.Inventory.Selected?.ItemDefinition as ConsumableItem : null;
    public bool IsDrinking => drinking;
    /// <summary>0-1 while drinking (for the prompt's hold bar).</summary>
    public float Progress => drinking && shownItem != null ? Mathf.Clamp01(elapsed / shownItem.drinkTime) : 0f;
    /// <summary>True when holding Interact would start a drink (nothing to pick up in view).</summary>
    public bool CanDrinkNow => Usable(Held) && weapons.CurrentInteractable == null;

    private void Awake()
    {
        weapons = GetComponent<WeaponSystem>();
        player = GetComponent<Player>();
    }

    private void OnDisable()
    {
        StopDrinking();
        raise = 0f;
        DestroyVisual();
        shownFor = null;
    }

    private bool Usable(ConsumableItem item) =>
        item != null && item.effect != null && weapons.isActiveAndEnabled && GameInput.GameplayEnabled && (player == null || !player.IsDead);

    private void Update()
    {
        WeaponInstance selected = weapons.Inventory.Selected;
        var item = selected?.ItemDefinition as ConsumableItem;
        if (selected != shownFor)
        {
            StopDrinking();
            raise = 0f;
            DestroyVisual();
            shownFor = selected;
            shownItem = item;
            if (item != null) BuildVisual(item);
            // Still holding E from picking it up: wait for a fresh press.
            pressBlocked = GameInput.IsHeld(GameAction.Interact);
        }

        bool held = GameInput.IsHeld(GameAction.Interact);
        if (!held) pressBlocked = false;
        if (GameInput.WasPressed(GameAction.Interact) && weapons.CurrentInteractable != null) pressBlocked = true; // that press picks something up

        bool wantDrink = Usable(item) && held && !pressBlocked;
        if (wantDrink && !drinking) { drinking = true; opened = false; elapsed = 0f; }
        else if (!wantDrink && drinking) StopDrinking();

        if (GameInput.GameplayEnabled) raise = Mathf.MoveTowards(raise, drinking ? 1f : 0f, Time.deltaTime / raiseTime);
        if (!drinking) return;

        if (raise >= .7f)
        {
            if (!opened) { opened = true; weapons.Audio.Play(item.openSound); nextGulp = Time.time + .15f; }
            elapsed += Time.deltaTime;
            if (Time.time >= nextGulp) { nextGulp = Time.time + item.gulpInterval; weapons.Audio.Play(item.gulpSound); }
        }
        if (elapsed >= item.drinkTime) Finish(item);
    }

    private void StopDrinking()
    {
        drinking = false;
        elapsed = 0f;
    }

    private void Finish(ConsumableItem item)
    {
        StopDrinking();
        pressBlocked = true;
        weapons.Inventory.Remove(weapons.Inventory.SelectedIndex);
        PlayerPowerups.For(gameObject).Apply(item.effect);
        DestroyVisual();
        shownFor = null;
        shownItem = null;
        raise = 0f;
    }

    // ---------------------------------------------------------------- the bottle in the hand

    private void LateUpdate()
    {
        if (visual == null || shownItem == null || weapons.hand == null || weapons.playerCamera == null) return;
        Transform hand = weapons.hand, eye = weapons.playerCamera.transform;
        ConsumableItem item = shownItem;

        Vector3 heldPosition = hand.TransformPoint(item.heldPosition);
        Quaternion heldRotation = hand.rotation * Quaternion.Euler(item.heldRotation);

        // At the mouth the bottle is tipped back toward the face, the neck at the mouth, tipping further as you drink.
        float tilt = Mathf.Lerp(item.drinkTilt * .72f, item.drinkTilt, Mathf.SmoothStep(0f, 1f, Progress));
        float gulp = drinking && opened ? Mathf.Sin(Time.time * Mathf.PI * 2f / item.gulpInterval) * .004f : 0f;
        Quaternion mouthRotation = eye.rotation * Quaternion.Euler(-tilt, 0f, 0f);
        Vector3 mouthPosition = eye.TransformPoint(item.mouthOffset + new Vector3(0f, gulp, 0f)) - mouthRotation * neck;

        float r = Mathf.SmoothStep(0f, 1f, raise);
        visual.transform.SetPositionAndRotation(Vector3.Lerp(heldPosition, mouthPosition, r), Quaternion.Slerp(heldRotation, mouthRotation, r));
    }

    /// <summary>A visual-only copy of the item's model, scaled to Held Height with its pivot at the bottom centre.</summary>
    private void BuildVisual(ConsumableItem item)
    {
        if (item.ModelPrefab == null || weapons.hand == null) return;
        visual = new GameObject(item.DisplayName + " (Held)");
        visual.SetActive(false);
        visual.transform.SetParent(weapons.hand, false);
        var model = Instantiate(item.ModelPrefab, visual.transform);
        model.transform.localPosition = Vector3.zero;
        model.transform.localRotation = Quaternion.identity;
        // Removed right away (not end of frame): the copy is switched on below, and must never run or collide.
        foreach (var script in model.GetComponentsInChildren<MonoBehaviour>(true)) DestroyImmediate(script);
        foreach (var c in model.GetComponentsInChildren<Collider>(true)) DestroyImmediate(c);
        foreach (var rb in model.GetComponentsInChildren<Rigidbody>(true)) DestroyImmediate(rb);
        foreach (var light in model.GetComponentsInChildren<Light>(true)) light.enabled = false;

        Bounds bounds = LocalBounds(visual.transform, model.GetComponentsInChildren<Renderer>(true));
        float scale = item.heldHeight / Mathf.Max(.001f, bounds.size.y);
        model.transform.localScale *= scale;
        model.transform.localPosition = -new Vector3(bounds.center.x, bounds.min.y, bounds.center.z) * scale;
        neck = new Vector3(0f, bounds.size.y * scale, 0f);
        foreach (var renderer in model.GetComponentsInChildren<Renderer>(true))
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        visual.SetActive(true);
    }

    private void DestroyVisual()
    {
        if (visual != null) Destroy(visual);
        visual = null;
    }

    private static Bounds LocalBounds(Transform root, Renderer[] renderers)
    {
        var result = new Bounds(Vector3.zero, Vector3.zero);
        bool found = false;
        foreach (Renderer renderer in renderers)
        {
            if (renderer == null || renderer is ParticleSystemRenderer) continue;
            Bounds local = renderer.localBounds;
            for (int i = 0; i < 8; i++)
            {
                Vector3 corner = local.center + Vector3.Scale(local.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1));
                Vector3 point = root.InverseTransformPoint(renderer.transform.TransformPoint(corner));
                if (!found) { result = new Bounds(point, Vector3.zero); found = true; }
                else result.Encapsulate(point);
            }
        }
        return found ? result : new Bounds(Vector3.up * .1f, Vector3.one * .2f);
    }
}
