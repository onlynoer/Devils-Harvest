using UnityEngine;

/// <summary>
/// With dynamite selected, holding Interact (E) lights it: the fuse sparks in your hand for the item's Light Time,
/// then the stick is thrown along your view, burning (see <see cref="DynamiteCharge"/>). Letting go early puts the
/// match away. E still picks things up when you're looking at something (that press never lights a stick).
/// Added to the player automatically by WeaponSystem.
/// </summary>
[DisallowMultipleComponent]
[RequireComponent(typeof(WeaponSystem))]
public sealed class DynamiteThrower : MonoBehaviour
{
    private WeaponSystem weapons;
    private Player player;
    private CharacterController body;
    private WeaponInstance lightingFor;
    private float elapsed;
    private bool lighting, pressBlocked;
    private ParticleSystem heldSparks;

    public DynamiteItem Held => weapons != null ? weapons.Inventory.Selected?.ItemDefinition as DynamiteItem : null;
    public bool IsLighting => lighting;
    public float Progress => lighting && Held != null ? Mathf.Clamp01(elapsed / Held.lightTime) : 0f;
    /// <summary>True when holding Interact would light the stick (nothing to pick up in view).</summary>
    public bool CanLightNow => Usable(Held) && weapons.CurrentInteractable == null;

    private void Awake()
    {
        weapons = GetComponent<WeaponSystem>();
        player = GetComponent<Player>();
        body = GetComponent<CharacterController>();
    }

    private void OnDisable() => Stop();

    private bool Usable(DynamiteItem item) =>
        item != null && item.ModelPrefab != null && weapons.isActiveAndEnabled && GameInput.GameplayEnabled && (player == null || !player.IsDead);

    private void Update()
    {
        WeaponInstance selected = weapons.Inventory.Selected;
        var item = selected?.ItemDefinition as DynamiteItem;
        if (selected != lightingFor)
        {
            Stop();
            lightingFor = selected;
            pressBlocked = GameInput.IsHeld(GameAction.Interact); // still holding E from picking it up
        }

        bool held = GameInput.IsHeld(GameAction.Interact);
        if (!held) pressBlocked = false;
        if (GameInput.WasPressed(GameAction.Interact) && weapons.CurrentInteractable != null) pressBlocked = true;

        bool want = Usable(item) && held && !pressBlocked;
        if (want && !lighting) StartLighting();
        else if (!want && lighting) Stop();
        if (!lighting) return;

        elapsed += Time.deltaTime;
        if (elapsed >= item.lightTime) Throw(item);
    }

    private void StartLighting()
    {
        lighting = true;
        elapsed = 0f;
        // sparks on the stick in the hand (the held copy keeps its particle systems, not its scripts)
        heldSparks = weapons.HeldVisual != null ? weapons.HeldVisual.GetComponentInChildren<ParticleSystem>(true) : null;
        if (heldSparks != null) heldSparks.Play(true);
    }

    private void Stop()
    {
        lighting = false;
        elapsed = 0f;
        if (heldSparks != null) heldSparks.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        heldSparks = null;
    }

    private void Throw(DynamiteItem item)
    {
        Stop();
        pressBlocked = true;
        Transform eye = weapons.playerCamera != null ? weapons.playerCamera.transform : transform;
        Vector3 from = weapons.HeldVisual != null ? weapons.HeldVisual.transform.position : eye.position + eye.forward * .5f;
        // never start inside a wall right in front of you
        Vector3 toStart = from - eye.position;
        if (Physics.Raycast(eye.position, toStart.normalized, out RaycastHit wall, toStart.magnitude + .2f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
            from = eye.position + toStart.normalized * Mathf.Max(.1f, wall.distance - .2f);

        weapons.Inventory.Remove(weapons.Inventory.SelectedIndex);
        lightingFor = weapons.Inventory.Selected;

        var stick = Instantiate(item.ModelPrefab, from, Quaternion.LookRotation(eye.forward) * Quaternion.Euler(0f, 90f, 0f));
        stick.name = item.DisplayName + " (Lit)";
        if (stick.TryGetComponent(out WeaponPickup pickup)) pickup.enabled = false;
        if (stick.TryGetComponent(out Rigidbody rigidbody))
        {
            rigidbody.isKinematic = false;
            rigidbody.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            Vector3 carried = body != null ? body.velocity : Vector3.zero;
            rigidbody.linearVelocity = eye.forward * item.throwSpeed + Vector3.up * item.throwLift + carried * .5f;
            rigidbody.angularVelocity = Random.insideUnitSphere * 8f;
        }
        if (body != null)
            foreach (var collider in stick.GetComponentsInChildren<Collider>()) Physics.IgnoreCollision(collider, body);
        if (stick.TryGetComponent(out DynamiteCharge charge)) charge.Ignite(item.fuseSeconds, gameObject);
    }
}
