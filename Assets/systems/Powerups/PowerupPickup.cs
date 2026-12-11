using UnityEngine;

/// <summary>
/// A powerup lying in the world, e.g. a potion on a rock. Look at it and press Interact (E) to put its
/// <see cref="ConsumableItem"/> in the hotbar; drink it from there (see <see cref="ConsumableDrinker"/>).
/// Spins and bobs so it reads as a pickup. Needs a Collider for the look raycast (a trigger sphere is added if it
/// has none). An exploration cache (<see cref="cacheId"/>) also pays out meat and is gone for good once taken.
/// </summary>
public sealed class PowerupPickup : MonoBehaviour, IInteractable
{
    [Tooltip("The item the player picks up (holds the powerup it gives).")]
    [SerializeField] private ConsumableItem item;
    [Tooltip("Older field: a powerup applied straight away, only used when Item is empty.")]
    [SerializeField] private PowerupData powerup;
    [Tooltip("Seconds until it comes back after being taken. 0 = one use only.")]
    [Min(0f)] [SerializeField] private float respawnTime = 0f;

    [Header("Idle Animation")]
    [Tooltip("Spin speed in degrees per second. 0 = no spin.")]
    [SerializeField] private float spinSpeed = 90f;
    [Tooltip("How far it floats up and down, in meters. 0 = no bob.")]
    [Min(0f)] [SerializeField] private float bobHeight = .15f;
    [Min(0f)] [SerializeField] private float bobSpeed = 2f;

    private Vector3 basePosition;
    private Renderer[] renderers;
    private Collider[] colliders;
    private Light[] lights;
    private float respawnAt = -1f;
    private string prompt;

    public ConsumableItem Item => item;
    /// <summary>The powerup this pickup ends up giving.</summary>
    public PowerupData Powerup => item != null ? item.effect : powerup;
    [Tooltip("Stable save key for a one-use exploration reward.")]
    public string cacheId;
    [Min(0)] public int cachedMeat;

    private void Start()
    {
        var progress = SaveGameService.ActiveSave?.progress;
        if (!string.IsNullOrEmpty(cacheId) && progress?.exploredCaches != null && progress.exploredCaches.Contains(cacheId))
            gameObject.SetActive(false);
    }

    private void Awake()
    {
        basePosition = transform.localPosition;
        colliders = GetComponentsInChildren<Collider>(true);
        if (colliders.Length == 0)
        {
            var sphere = gameObject.AddComponent<SphereCollider>();
            sphere.radius = .5f;
            colliders = new Collider[] { sphere };
        }
        foreach (Collider collider in colliders) collider.isTrigger = true;
        renderers = GetComponentsInChildren<Renderer>(true);
        lights = GetComponentsInChildren<Light>(true);
    }

    private void Update()
    {
        if (respawnAt >= 0f && Time.time >= respawnAt) SetAvailable(true);

        if (spinSpeed != 0f) transform.Rotate(0f, spinSpeed * Time.deltaTime, 0f, Space.World);
        if (bobHeight > 0f)
            transform.localPosition = basePosition + Vector3.up * (Mathf.Sin(Time.time * bobSpeed) * bobHeight);
    }

    private bool Available => respawnAt < 0f && (item != null || powerup != null);

    public string GetPrompt(WeaponSystem user)
    {
        if (!Available) return null;
        if (item == null) return "use " + powerup.DisplayName;
        if (!user.Inventory.HasFreeSlot) return "Inventory full";
        if (prompt == null) prompt = "pick up " + item.DisplayName;
        return prompt;
    }

    public bool CanInteract(WeaponSystem user) => Available && (item == null || user.Inventory.HasFreeSlot);

    public void Interact(WeaponSystem user)
    {
        if (!CanInteract(user)) return;
        Player player = user.GetComponent<Player>();
        if (player != null && player.IsDead) return;

        if (item != null) { if (!user.Inventory.TryAdd(item)) return; }
        else PlayerPowerups.For(user.gameObject).Apply(powerup);

        var progress = SaveGameService.ActiveSave?.progress;
        if (!string.IsNullOrEmpty(cacheId))
        {
            if (progress != null)
            {
                if (progress.exploredCaches == null) progress.exploredCaches = new System.Collections.Generic.List<string>();
                if (!progress.exploredCaches.Contains(cacheId)) { progress.exploredCaches.Add(cacheId); progress.meat += cachedMeat; }
            }
            gameObject.SetActive(false);
            SaveGameService.SaveActive();
            return;
        }

        if (respawnTime > 0f)
        {
            SetAvailable(false);
            respawnAt = Time.time + respawnTime;
        }
        else gameObject.SetActive(false);
    }

    private void SetAvailable(bool available)
    {
        if (available) respawnAt = -1f;
        foreach (Renderer renderer in renderers) if (renderer != null) renderer.enabled = available;
        foreach (Collider collider in colliders) if (collider != null) collider.enabled = available;
        foreach (Light light in lights) if (light != null) light.enabled = available;
    }
}
