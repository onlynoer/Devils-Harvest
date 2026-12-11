using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// Player-side weapon controller: reads input, picks up / drops items, shows the equipped model in the hand
/// and fires projectiles. What the player is carrying lives in <see cref="WeaponInventory"/>.
/// </summary>
[RequireComponent(typeof(WeaponInventory))]
public sealed class WeaponSystem : MonoBehaviour
{
    [Header("Scene References")]
    [Tooltip("Parent for the equipped weapon model.")]
    public Transform hand;
    [Tooltip("Used for aiming and for the pickup raycast.")]
    public Camera playerCamera;

    [Header("Projectile Spawn Points")]
    public Transform arrowSpawn;
    public Transform bulletSpawn;
    public Transform magicSpawn;

    [Header("Interaction")]
    [Tooltip("How far (in meters) the player can look at a pickup or other interactable and still use it.")]
    [Min(0f)] public float pickupRange = 4f;
    [Tooltip("Items you pick up (weapons, ammo crates, dynamite, potions) need you this close (m), looking right at them.")]
    [Min(0f)] public float itemPickupRange = 2.2f;
    [Tooltip("How directly you must face an item (in degrees off the crosshair) when your aim isn't exactly on it.")]
    [Range(1f, 60f)] public float itemPickupAngle = 14f;
    [Tooltip("Distance in front of the camera where dropped items spawn.")]
    [Min(0f)] [SerializeField] private float dropDistance = 2f;
    [Tooltip("How hard a carried body is thrown along your view when you drop it (m/s).")]
    [Min(0f)] [SerializeField] private float bodyThrowSpeed = 6f;

    [Header("Unarmed")]
    [Tooltip("Fists shown and used when the selected slot holds no weapon. Optional.")]
    [SerializeField] private FistsController fists;


    private static readonly Collider[] MeleeHits = new Collider[32];
    private readonly MeleeSwing swing = new MeleeSwing();
    private readonly System.Collections.Generic.HashSet<Creature> meleeVictims = new System.Collections.Generic.HashSet<Creature>();
    private WeaponData swingingWeapon;

    private WeaponInventory inventory;
    private WeaponAudio weaponAudio;
    private Player player;
    private IInteractable targetedInteractable;
    private GameObject equippedVisual;
    private WeaponInstance renderedInstance;
    private float nextFireTime;
    private FirstPersonLook look;
    private float normalFov, aimBlend, kick;
    private CharacterController controller;
    private bool awaitAimRelease, automaticHeld;
    private WeaponInstance reloading;
    private float reloadElapsed;
    public bool IsReloading => reloading != null && reloading == Inventory.Selected;
    public float ReloadProgress => IsReloading ? Mathf.Clamp01(reloadElapsed / reloading.Definition.reloadDuration) : 0f;
    public float AimBlend => aimBlend;
    public bool IsAiming => aimBlend > .1f;

    private void OnDisable()
    {
        reloading = null;
        ResetGunView();
        targetedInteractable = null;
    }

    private void ResetGunView()
    {
        aimBlend = kick = 0f;
        automaticHeld = false;
        awaitAimRelease = GameInput.IsHeld(GameAction.Aim);
        if (playerCamera != null && normalFov > 0f) playerCamera.fieldOfView = normalFov;
        if (look != null) look.ClearKick();
        if (equippedVisual != null) equippedVisual.SetActive(true);
    }

    private void UpdateGunView()
    {
        var weapon = EquippedWeapon;
        if (weapon == null || weapon.useType != WeaponUseType.Gun || playerCamera == null) return;
        bool held = GameInput.IsHeld(GameAction.Aim);
        if (!held) awaitAimRelease = false;
        float target = held && !IsReloading && !awaitAimRelease && GameInput.GameplayEnabled ? 1f : 0f;
        aimBlend = GameInput.GameplayEnabled ? Mathf.MoveTowards(aimBlend, target, Time.deltaTime * 8f) : 0f;
        playerCamera.fieldOfView = Mathf.Lerp(normalFov, normalFov * weapon.aimFieldOfViewScale, aimBlend);
        kick = Mathf.MoveTowards(kick, 0f, Time.deltaTime * 6f);
        if (equippedVisual != null) equippedVisual.SetActive(weapon.sightStyle != GunSightStyle.Scope || aimBlend < .8f);
    }

    public void GunFired(WeaponData weapon)
    {
        float lift = weapon.recoilDegrees * Mathf.Lerp(1f, .65f, aimBlend);
        if (look != null) look.Kick(lift);
        kick = Mathf.Min(1.5f, kick + lift * .55f);
    }

    public WeaponInventory Inventory
    {
        get
        {
            if (inventory == null) inventory = GetComponent<WeaponInventory>();
            return inventory;
        }
    }

    /// <summary>The selected item's weapon data, or null if the slot is empty or holds a non-weapon item.</summary>
    public WeaponData EquippedWeapon => Inventory.Selected != null ? Inventory.Selected.Definition : null;
    public int LoadedAmmo => Inventory.Selected != null ? Inventory.Selected.LoadedAmmo : 0;
    /// <summary>What the player is looking at and can press E on, or null. Read by InteractPromptHud.</summary>
    public IInteractable CurrentInteractable => targetedInteractable;

    /// <summary>Plays weapon sounds through the SFX volume. Also used by fists and ammo boxes.</summary>
    public WeaponAudio Audio
    {
        get
        {
            if (weaponAudio == null) weaponAudio = GetComponent<WeaponAudio>();
            if (weaponAudio == null) weaponAudio = gameObject.AddComponent<WeaponAudio>();
            return weaponAudio;
        }
    }

    private void Awake()
    {
        inventory = GetComponent<WeaponInventory>();
        player = GetComponent<Player>();
        controller = GetComponent<CharacterController>();
        weaponAudio = Audio;
        if (GetComponent<ConsumableDrinker>() == null) gameObject.AddComponent<ConsumableDrinker>(); // potions in the hotbar
        if (GetComponent<DynamiteThrower>() == null) gameObject.AddComponent<DynamiteThrower>(); // dynamite: hold E to light and throw
        if (playerCamera != null)
        {
            look = playerCamera.GetComponent<FirstPersonLook>();
            normalFov = playerCamera.fieldOfView;
        }
    }

    private void Update()
    {
        targetedInteractable = FindTargetedInteractable();
        HandleInput();
        SyncEquippedVisual();
        UpdateGunView();
        ApplyEquippedPose();
        if (swing.Tick()) ResolveMeleeHit(swingingWeapon);
    }

    private PlayerPowerups powerups;

    /// <summary>Player's damage amplifier times any Damage powerup.</summary>
    private float DamageMultiplier
    {
        get
        {
            float amplifier = player != null && player.playerData != null ? player.playerData.damageAmplifier : 1f;
            if (powerups == null) powerups = PlayerPowerups.For(gameObject);
            return amplifier * powerups.GetMultiplier(PowerupStat.Damage);
        }
    }

    // ---------------------------------------------------------------- Input

    /// <summary>Keys come from the Controls settings (GameInput); nothing here fires while the game is paused.</summary>
    private void HandleInput()
    {
        if (!GameInput.GameplayEnabled) return;
        if (GameInput.WasPressed(GameAction.Interact)) Interact();
        if (GameInput.WasPressed(GameAction.Drop)) DropSelected();

        int slotCount = Mathf.Min(inventory.Capacity, GameInput.HotbarActions.Length);
        for (int i = 0; i < slotCount; i++)
            if (GameInput.WasPressed(GameInput.HotbarActions[i])) inventory.Select(i);

        if (Mouse.current != null) SelectFromScrollWheel(Mouse.current.scroll.ReadValue().y);
        if (!isActiveAndEnabled) return;
        var selected = inventory.Selected;
        if (selected != reloading) reloading = null;
        if (reloading != null)
        {
            reloadElapsed += Time.deltaTime;
            if (reloadElapsed < reloading.Definition.reloadDuration) return;
            reloading.CompleteReload();
            reloading = null;
        }
        if (GameInput.WasPressed(GameAction.Reload) && selected != null && selected.CanReload)
        {
            reloading = selected;
            reloadElapsed = 0f;
            automaticHeld = false;
            Audio.Play(selected.Definition.reloadSound);
            return;
        }
        bool pressed = GameInput.WasPressed(GameAction.Attack);
        if (!GameInput.IsHeld(GameAction.Attack) || renderedInstance != selected) automaticHeld = false;
        if (pressed) automaticHeld = selected?.Definition != null && selected.Definition.automatic;
        if (pressed || automaticHeld) UseWeapon();
    }

    /// <summary>Scroll up = next slot, scroll down = previous slot, wrapping around the hotbar.</summary>
    private void SelectFromScrollWheel(float scroll)
    {
        int capacity = inventory.Capacity;
        if (capacity <= 0 || Mathf.Approximately(scroll, 0f)) return;

        int step = scroll < 0f ? -1 : 1;
        int current = inventory.SelectedIndex < 0 ? (step > 0 ? -1 : 0) : inventory.SelectedIndex;
        inventory.Select(((current + step) % capacity + capacity) % capacity);
    }

    // ---------------------------------------------------------------- Interaction / drop

    private readonly Collider[] nearbyHits = new Collider[160];
    private float nextNearbyScan;
    private Collider nearbyCollider;
    public IInteractable NearbyInteraction { get; private set; }

    private void ScanNearby(Vector3 eye, Vector3 forward)
    {
        nextNearbyScan = Time.time + .14f;
        NearbyInteraction = null;
        nearbyCollider = null;
        float best = float.PositiveInfinity;
        int count = Physics.OverlapSphereNonAlloc(eye, pickupRange + 5f, nearbyHits, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Collide);
        for (int i = 0; i < count; i++)
        {
            var hit = nearbyHits[i];
            if (hit.transform.IsChildOf(transform)) continue;
            var target = hit.GetComponentInParent<IInteractable>();
            if (!(target is Behaviour component) || !component.isActiveAndEnabled) continue;
            Vector3 delta = hit.bounds.center - eye;
            float facing = Vector3.Dot(forward, delta.normalized);
            float score = delta.magnitude + (1f - facing) * 3f;
            if (score >= best || !CanSee(eye, hit, target)) continue;
            best = score;
            NearbyInteraction = target;
            nearbyCollider = hit;
        }
    }

    private static bool CanSee(Vector3 eye, Collider target, IInteractable interaction)
    {
        Vector3 delta = target.bounds.center - eye;
        if (!Physics.Raycast(eye, delta, out var hit, delta.magnitude + .05f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Collide))
            return false;
        return hit.collider.GetComponentInParent<IInteractable>() == interaction;
    }

    private IInteractable FindTargetedInteractable()
    {
        if (playerCamera == null) return null;
        var ray = new Ray(playerCamera.transform.position, playerCamera.transform.forward);
        if (Time.time >= nextNearbyScan) ScanNearby(ray.origin, ray.direction);
        if (Physics.Raycast(ray, out var hit, pickupRange, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Collide))
        {
            var exact = hit.collider.GetComponentInParent<IInteractable>();
            if (exact is Behaviour component && component.isActiveAndEnabled && (!IsItemPickup(exact) || hit.distance <= itemPickupRange))
                return exact;
        }
        if (nearbyCollider == null || !nearbyCollider.enabled || !(NearbyInteraction is Behaviour nearby) ||
            nearby == null || !nearby.isActiveAndEnabled) { NearbyInteraction = null; return null; }
        Vector3 toward = nearbyCollider.bounds.center - ray.origin;
        bool item = IsItemPickup(NearbyInteraction);
        float range = item ? itemPickupRange : pickupRange;
        float minFacing = item ? Mathf.Cos(itemPickupAngle * Mathf.Deg2Rad) : .68f;
        if (toward.magnitude <= range && Vector3.Dot(ray.direction, toward.normalized) >= minFacing &&
            CanSee(ray.origin, nearbyCollider, NearbyInteraction)) return NearbyInteraction;
        return null;
    }

    /// <summary>Loose items (not the altar, dealer or doors): these use the shorter <see cref="itemPickupRange"/>.</summary>
    private static bool IsItemPickup(IInteractable target) => target is WeaponPickup || target is AmmoPickup;

    private void Interact()
    {
        if (targetedInteractable == null || !targetedInteractable.CanInteract(this)) return;
        targetedInteractable.Interact(this);
        if (!(targetedInteractable is IHoldInteractable)) targetedInteractable = null;
    }

    public void DropSelected()
    {
        WeaponInstance item = inventory.Remove(inventory.SelectedIndex);
        if (item == null) return;
        SpawnDropped(item);
        SyncEquippedVisual();
    }

    public WeaponPickup SpawnDropped(WeaponInstance item)
    {
        InventoryItemData definition = item.ItemDefinition;
        if (definition == null || definition.ModelPrefab == null) return null;
        WeaponData weapon = item.Definition;

        Transform origin = playerCamera != null ? playerCamera.transform : transform;
        Vector3 position = origin.position + origin.forward * dropDistance;
        Quaternion rotation = Quaternion.LookRotation(origin.forward, Vector3.up);
        if (weapon != null) rotation *= Quaternion.Euler(weapon.equippedRotation);

        // A carried body is thrown as a ragdoll along where you're looking (up, down or straight ahead).
        if (definition is CreatureBodyItem body)
        {
            Vector3 look = origin.forward;
            // Start it out in front, but never inside a wall or the ground you're facing.
            float reach = dropDistance;
            if (Physics.SphereCast(origin.position, .3f, look, out RaycastHit blocked, reach, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
                reach = Mathf.Max(.4f, blocked.distance - .2f);
            Vector3 throwFrom = origin.position + look * reach;
            Vector3 flat = Vector3.ProjectOnPlane(look, Vector3.up);
            if (flat.sqrMagnitude < .01f) flat = transform.forward;
            Quaternion sideways = Quaternion.LookRotation(Vector3.Cross(Vector3.up, flat.normalized), Vector3.up);
            body.SpawnBody(throwFrom, sideways, look * bodyThrowSpeed + Vector3.up * 1.5f, item.ValueMultiplier);
            return null;
        }

        // An ammo crate lands in front as a usable crate (switch to a gun, then use it to refill).
        if (definition is AmmoCrateItem crate)
        {
            Vector3 flat = Vector3.ProjectOnPlane(origin.forward, Vector3.up);
            if (flat.sqrMagnitude < .01f) flat = transform.forward;
            flat.Normalize();
            float reach = dropDistance;
            Vector3 eye = origin.position;
            if (Physics.SphereCast(eye, .35f, flat, out RaycastHit blocked, reach, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
                reach = Mathf.Max(.5f, blocked.distance - .3f);
            crate.SpawnCrate(eye + flat * reach - Vector3.up * .3f, Quaternion.LookRotation(flat, Vector3.up), flat * crate.dropSpeed);
            return null;
        }

        return WeaponPickup.SpawnWorldPickup(definition, item.LoadedAmmo, position, rotation, item.ReserveAmmo, item.OriginId);
    }

    // ---------------------------------------------------------------- Equipped model

    /// <summary>Swaps the model in the hand whenever the selected slot changes.</summary>
    private void SyncEquippedVisual()
    {
        WeaponInstance selected = inventory.Selected;
        if (selected == renderedInstance) return;

        ResetGunView();
        swing.Cancel();
        if (equippedVisual != null) Destroy(equippedVisual);
        equippedVisual = null;
        renderedInstance = selected;

        if (selected?.ItemDefinition is CreatureBodyItem carried && hand != null)
        {
            equippedVisual = CreateHeldBody(carried);
            ApplyEquippedPose();
            return;
        }
        if (selected?.ItemDefinition is DynamiteItem stick && stick.ModelPrefab != null && hand != null)
        {
            equippedVisual = CreateHeldProp(stick.ModelPrefab);
            ApplyEquippedPose();
            return;
        }
        if (selected?.ItemDefinition is AmmoCrateItem crateItem && crateItem.ModelPrefab != null && hand != null)
        {
            equippedVisual = CreateHeldProp(crateItem.ModelPrefab);
            ApplyEquippedPose();
            return;
        }

        WeaponData weapon = selected != null ? selected.Definition : null;
        if (weapon == null || weapon.ModelPrefab == null || hand == null) return;

        equippedVisual = Instantiate(weapon.ModelPrefab, hand);
        ApplyEquippedPose();
        Audio.Play(weapon.equipSound);

        // The hand model is visual only: it must not be picked up, collide or simulate physics.
        foreach (WeaponPickup pickup in equippedVisual.GetComponentsInChildren<WeaponPickup>(true)) pickup.enabled = false;
        foreach (Collider collider in equippedVisual.GetComponentsInChildren<Collider>(true)) collider.enabled = false;
        foreach (Rigidbody body in equippedVisual.GetComponentsInChildren<Rigidbody>(true)) body.isKinematic = true;
    }

    /// <summary>
    /// Puts the hand model at its WeaponData pose. Runs every frame (except mid-swing, which animates from this
    /// pose), so editing Equipped Position / Rotation / Scale in Play Mode shows up immediately.
    /// </summary>
    private void ApplyEquippedPose()
    {
        if (equippedVisual == null || swing.IsSwinging) return;
        if (renderedInstance?.ItemDefinition is DynamiteItem heldStick)
        {
            Transform held = equippedVisual.transform;
            held.localPosition = heldStick.heldPosition;
            held.localRotation = Quaternion.Euler(heldStick.heldRotation);
            held.localScale = Vector3.one * heldStick.heldScale;
            return;
        }
        if (renderedInstance?.ItemDefinition is AmmoCrateItem heldCrate)
        {
            Transform held = equippedVisual.transform;
            held.localPosition = heldCrate.heldPosition;
            held.localRotation = Quaternion.Euler(heldCrate.heldRotation);
            held.localScale = Vector3.one * heldCrate.heldScale;
            return;
        }
        if (renderedInstance?.ItemDefinition is CreatureBodyItem carried)
        {
            Transform held = equippedVisual.transform;
            held.localPosition = carried.heldPosition;
            held.localRotation = Quaternion.Euler(carried.heldRotation);
            held.localScale = Vector3.one * carried.heldScale;
            return;
        }
        WeaponData weapon = renderedInstance != null ? renderedInstance.Definition : null;
        if (weapon == null) return;
        Transform model = equippedVisual.transform;
        model.localPosition = weapon.equippedPosition;
        model.localRotation = Quaternion.Euler(weapon.equippedRotation);
        model.localScale = weapon.equippedScale;
        if (weapon.useType == WeaponUseType.Gun && playerCamera != null)
        {
            var eye = playerCamera.transform;
            Vector3 sight = eye.InverseTransformPoint(model.TransformPoint(weapon.sightReference));
            Vector3 offset = new Vector3(-sight.x, -.009f - sight.y, .035f) * aimBlend;
            offset.z -= kick * .06f;
            model.position += eye.TransformVector(offset);
            model.RotateAround(model.position, eye.right, -kick * 4f);
            if (IsReloading)
            {
                float dip = Mathf.Sin(Mathf.PI * ReloadProgress);
                model.position -= eye.up * (.14f * dip);
                model.RotateAround(model.position, eye.forward, -22f * dip);
            }
        }
    }

    /// <summary>
    /// True while a carried body, a potion (shown by <see cref="ConsumableDrinker"/>) or any other held non-weapon is
    /// in the hands, so the fists stay hidden.
    /// </summary>
    /// <summary>The model shown in the hand (weapon, body, crate or dynamite), or null.</summary>
    public GameObject HeldVisual => equippedVisual;

    public bool IsHoldingItem => equippedVisual != null && renderedInstance?.Definition == null ||
                                 Inventory.Selected?.ItemDefinition is ConsumableItem;

    /// <summary>
    /// A carried body shown in the hands: a copy of the creature with everything but its looks stripped off, so it
    /// never wakes up (no AI, sounds, secrets, collisions or physics). Built under an inactive parent so none of the
    /// creature's scripts run even for a frame.
    /// </summary>
    private GameObject CreateHeldProp(GameObject prefab)
    {
        // Built inactive and stripped of everything that would make it a working crate in the world.
        var holder = new GameObject(prefab.name + " (Held)");
        holder.SetActive(false);
        holder.transform.SetParent(hand, false);
        var model = Instantiate(prefab, holder.transform);
        model.transform.localPosition = Vector3.zero;
        model.transform.localRotation = Quaternion.identity;
        foreach (var script in model.GetComponentsInChildren<MonoBehaviour>(true)) DestroyImmediate(script);
        foreach (var c in model.GetComponentsInChildren<Collider>(true)) DestroyImmediate(c);
        foreach (var rb in model.GetComponentsInChildren<Rigidbody>(true)) DestroyImmediate(rb);
        foreach (var r in model.GetComponentsInChildren<Renderer>(true)) r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        foreach (var light in model.GetComponentsInChildren<Light>(true)) light.enabled = false;
        model.transform.SetParent(hand, false);
        Destroy(holder);
        return model;
    }

    private GameObject CreateHeldBody(CreatureBodyItem carried)
    {
        if (carried.bodyPrefab == null) return null;
        var holder = new GameObject(carried.DisplayName + " (Held)");
        holder.SetActive(false);
        holder.transform.SetParent(hand, false);
        var model = Instantiate(carried.bodyPrefab, holder.transform);
        model.transform.localPosition = Vector3.zero;
        model.transform.localRotation = Quaternion.identity;

        // Scripts first (dependents before what they require), then the physical parts.
        StripScripts(model);
        foreach (var c in model.GetComponentsInChildren<Collider>(true)) DestroyImmediate(c);
        foreach (var rb in model.GetComponentsInChildren<Rigidbody>(true)) DestroyImmediate(rb);
        foreach (var source in model.GetComponentsInChildren<AudioSource>(true)) DestroyImmediate(source);
        foreach (var line in model.GetComponentsInChildren<LineRenderer>(true)) line.gameObject.SetActive(false);
        CreatureVariantLook.Apply(model, carried.Variant, scale: false); // size comes from the body item's Held Scale

        holder.SetActive(true);
        // Hold the creature's idle pose, then stop animating: a carried body doesn't move on its own.
        foreach (var animator in model.GetComponentsInChildren<Animator>(true))
        {
            if (animator.runtimeAnimatorController != null) animator.Update(0f);
            animator.enabled = false;
        }
        return holder;
    }

    /// <summary>
    /// Removes every script from a copy, each pass removing only scripts nothing else still requires
    /// (e.g. EnemyBrain before the Creature it needs), so Unity never refuses a removal.
    /// </summary>
    private static void StripScripts(GameObject root)
    {
        for (int pass = 0; pass < 8; pass++)
        {
            var scripts = root.GetComponentsInChildren<MonoBehaviour>(true);
            if (scripts.Length == 0) return;
            var required = new System.Collections.Generic.HashSet<System.Type>();
            foreach (var script in scripts)
            {
                if (script == null) continue;
                foreach (RequireComponent need in script.GetType().GetCustomAttributes(typeof(RequireComponent), true))
                {
                    if (need.m_Type0 != null) required.Add(need.m_Type0);
                    if (need.m_Type1 != null) required.Add(need.m_Type1);
                    if (need.m_Type2 != null) required.Add(need.m_Type2);
                }
            }
            foreach (var script in scripts)
            {
                if (script == null) continue;
                bool needed = false;
                foreach (var type in required) if (type.IsInstanceOfType(script)) { needed = true; break; }
                if (!needed) DestroyImmediate(script);
            }
        }
    }

    // ---------------------------------------------------------------- Attacking

    private void UseWeapon()
    {
        WeaponInstance item = inventory.Selected;
        if (item == null || item.Definition == null)
        {
            if (fists != null && !IsHoldingItem) fists.TryPunch(); // hands are full while carrying a body
            return;
        }
        switch (item.Definition.useType)
        {
            case WeaponUseType.Bow:
            case WeaponUseType.Gun:
            case WeaponUseType.Staff:
                FireProjectile(item);
                break;
            case WeaponUseType.Melee:
                StartMeleeSwing(item.Definition);
                break;
        }
    }

    private void StartMeleeSwing(WeaponData weapon)
    {
        if (Time.time < nextFireTime || swing.IsSwinging) return;
        nextFireTime = Time.time + Mathf.Max(weapon.cooldown, weapon.swingDuration);
        swingingWeapon = weapon;
        Audio.Play(weapon.useSound);
        // Without a hand model the swing has nothing to animate, but the hit still lands at the hit time.
        if (equippedVisual != null) swing.Start(equippedVisual.transform, weapon);
        else ResolveMeleeHit(weapon);
    }

    private void ResolveMeleeHit(WeaponData weapon)
    {
        if (weapon != null) DealMeleeDamage(weapon.meleeRange, weapon.meleeRadius, weapon.damage, weapon.hitSound);
    }

    /// <summary>
    /// Damages every Creature inside a capsule from the camera out to <paramref name="range"/>, once each.
    /// Base damage is multiplied by the player's damage amplifier. Used by melee weapons and fists.
    /// If anything was hit, <paramref name="hitSound"/> plays where the first hit landed. Returns how many were hit.
    /// </summary>
    public int DealMeleeDamage(float range, float radius, float baseDamage, SoundEffect hitSound = null)
    {
        if (playerCamera == null) return 0;
        Transform view = playerCamera.transform;
        Vector3 start = view.position;
        Vector3 end = start + view.forward * range;
        int count = Physics.OverlapCapsuleNonAlloc(start, end, radius, MeleeHits,
            Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);

        meleeVictims.Clear();
        float damage = baseDamage * DamageMultiplier;
        for (int i = 0; i < count; i++)
        {
            Creature creature = MeleeHits[i].GetComponentInParent<Creature>();
            if (creature == null || creature.transform.IsChildOf(transform) || !meleeVictims.Add(creature)) continue;
            if (meleeVictims.Count == 1) Audio.PlayAt(hitSound, MeleeHits[i].ClosestPoint(start));
            creature.TakeDamage(damage, view.forward);
        }
        return meleeVictims.Count;
    }

    private void FireProjectile(WeaponInstance item)
    {
        WeaponData weapon = item.Definition;
        if (Time.time < nextFireTime) return;
        if (item.LoadedAmmo <= 0)
        {
            Audio.Play(weapon.emptySound);
            nextFireTime = Time.time + weapon.cooldown; // so holding the clicks doesn't stack dry-fire sounds
            return;
        }
        Transform spawn = GetSpawnPoint(weapon.spawnType);
        if (weapon.projectilePrefab == null || spawn == null || playerCamera == null) return;

        nextFireTime = Time.time + weapon.cooldown;
        LaunchProjectile(weapon, weapon.projectilePrefab, spawn, weapon.damage * DamageMultiplier);
        item.LoadedAmmo--;
        if (weapon.useType == WeaponUseType.Gun) GunFired(weapon);
        Audio.Play(weapon.useSound);
    }

    /// <summary>
    /// Fires one player projectile from <paramref name="spawn"/> (moved onto the sight line while aiming down sights)
    /// at whatever the crosshair is on. Fast shots use continuous collision so they can't pass through thin walls
    /// or the terrain. Also used by the MP5's burst rounds.
    /// </summary>
    public GameObject LaunchProjectile(WeaponData weapon, GameObject prefab, Transform spawn, float damage)
    {
        Vector3 origin = MuzzlePosition(spawn);
        Vector3 direction = GetAimDirection(weapon, origin, prefab);
        GameObject projectile = Instantiate(prefab, origin, Quaternion.LookRotation(direction));
        if (projectile.TryGetComponent(out Projectile hit)) hit.SetDamage(damage);
        if (projectile.TryGetComponent(out Rigidbody body))
        {
            body.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            body.linearVelocity = direction * weapon.projectileSpeed;
        }
        // Never bump into the shooter on the way out.
        if (controller != null)
            foreach (Collider mine in projectile.GetComponentsInChildren<Collider>())
                Physics.IgnoreCollision(mine, controller);
        return projectile;
    }

    /// <summary>
    /// Where a shot leaves from: the weapon's spawn point (to the lower right of the view), sliding onto the centre
    /// line while aiming down sights so the round comes out of the sights the player is looking through.
    /// </summary>
    public Vector3 MuzzlePosition(Transform spawn)
    {
        if (playerCamera == null) return spawn.position;
        Transform view = playerCamera.transform;
        float depth = Mathf.Max(.3f, Vector3.Dot(spawn.position - view.position, view.forward));
        Vector3 centred = view.position + view.forward * depth - view.up * .05f;
        return Vector3.Lerp(spawn.position, centred, aimBlend);
    }

    /// <summary>
    /// The direction from <paramref name="origin"/> that lands on whatever the crosshair is on. Every projectile
    /// converges on it (the spawn points sit to the right of the camera, so firing parallel to the view would always
    /// land right of the reticle). Shots that fall under gravity (arrows) are lifted to drop onto the aim point.
    /// </summary>
    public Vector3 GetAimDirection(WeaponData weapon, Vector3 origin, GameObject prefab = null)
    {
        Ray aimRay = playerCamera.ViewportPointToRay(new Vector3(.5f, .5f, 0f));
        const float aimDistance = 1000f;
        Vector3 aimPoint = aimRay.GetPoint(aimDistance);
        if (TryAimHit(aimRay, aimDistance, out Vector3 hitPoint)) aimPoint = hitPoint;
        Vector3 toAim = aimPoint - origin;
        if (Vector3.Dot(toAim, aimRay.direction) <= 0f) return aimRay.direction;

        if (prefab == null) prefab = weapon.projectilePrefab;
        float speed = Mathf.Max(1f, weapon.projectileSpeed);
        if (prefab != null && prefab.TryGetComponent(out Rigidbody body) && body.useGravity)
        {
            // Lift by the drop over the flight time (capped so a shot at the sky doesn't aim straight up).
            float flight = Mathf.Min(toAim.magnitude, 120f) / speed;
            toAim = toAim.normalized * speed * flight - Physics.gravity * (.5f * flight * flight);
        }
        return toAim.normalized;
    }

    public Vector3 GetAimDirection(WeaponData weapon, Transform spawn) => GetAimDirection(weapon, MuzzlePosition(spawn));

    private static readonly RaycastHit[] AimHits = new RaycastHit[16];

    /// <summary>The nearest solid hit along the crosshair ray that isn't the player (or anything they hold).</summary>
    private bool TryAimHit(Ray ray, float distance, out Vector3 point)
    {
        int count = Physics.RaycastNonAlloc(ray, AimHits, distance, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
        float best = float.MaxValue;
        point = default;
        for (int i = 0; i < count; i++)
        {
            if (AimHits[i].distance >= best || AimHits[i].collider.transform.IsChildOf(transform)) continue;
            best = AimHits[i].distance;
            point = AimHits[i].point;
        }
        return best < float.MaxValue;
    }

    private Transform GetSpawnPoint(WeaponSpawnType type)
    {
        switch (type)
        {
            case WeaponSpawnType.Arrow: return arrowSpawn;
            case WeaponSpawnType.Bullet: return bulletSpawn;
            case WeaponSpawnType.Magic: return magicSpawn;
            default: return null;
        }
    }
}
