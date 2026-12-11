using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Saves and restores what's going on in a gameplay scene, on top of the progress the other systems already save
/// (day, time, coins, meat, quota, hotbar, guns, boosts, caches):
/// <list type="bullet">
/// <item>the player's spot, facing, look angle and health;</item>
/// <item>every living animal, wasteland keeper and night enemy, with its health and secret variant;</item>
/// <item>every body lying on the ground;</item>
/// <item>every item and ammo crate dropped in the world;</item>
/// <item>which of the scene's own pickups (starting weapons, supplies) have been taken.</item>
/// </list>
/// Added by the save system to every scene with a player (except the Boss Arena, which is a trip, not a place to
/// continue from), so nothing needs setting up. Captures whenever the game saves (every few seconds, on pause menu
/// exit, on quit, before a trip). Restores when the scene loads: arriving back from a trip restores the world but
/// leaves the player at the arrival point.
/// </summary>
[DefaultExecutionOrder(100)] // Start after the player's own Start (which resets health)
[DisallowMultipleComponent]
public sealed class WorldSave : MonoBehaviour
{
    private readonly Dictionary<string, GameObject> placed = new Dictionary<string, GameObject>();
    private readonly HashSet<GameObject> placedObjects = new HashSet<GameObject>();
    private SceneWorldSave loaded;
    private bool ready;

    /// <summary>Adds a WorldSave to <paramref name="scene"/> (before its Start calls run).</summary>
    public static void Attach(Scene scene)
    {
        var host = new GameObject("World Save");
        SceneManager.MoveGameObjectToScene(host, scene);
        host.AddComponent<WorldSave>();
    }

    private string SceneName => gameObject.scene.name;

    private void Awake()
    {
        // Remember the scene's own pickups before anything is dropped, so drops and placed items are told apart.
        foreach (var pickup in FindObjectsByType<WeaponPickup>(FindObjectsInactive.Include))
            Place(pickup.gameObject);
        foreach (var pickup in FindObjectsByType<PowerupPickup>(FindObjectsInactive.Include))
            if (string.IsNullOrEmpty(pickup.cacheId)) Place(pickup.gameObject); // caches are saved by id already

        var progress = SaveGameService.ActiveSave?.progress;
        loaded = progress?.worlds?.Find(world => world.scene == SceneName);
        if (loaded != null) RestoreWorld(loaded);
        SaveGameService.BeforeSave += Capture;
    }

    private void Place(GameObject pickup)
    {
        string key = WeaponPickup.SceneKey(pickup.transform);
        if (!placed.ContainsKey(key)) placed.Add(key, pickup);
        placedObjects.Add(pickup);
    }

    private void Start()
    {
        if (loaded != null && loaded.hasPlayer && !SceneTravel.ArrivedByTrip) RestorePlayer(loaded);
        ready = true; // saving before this would store the default spawn over the saved game
    }

    private void OnDestroy() => SaveGameService.BeforeSave -= Capture;

    // ================================================================================================ restore

    private void RestoreWorld(SceneWorldSave world)
    {
        foreach (string key in world.taken)
            if (placed.TryGetValue(key, out var pickup) && pickup != null) pickup.SetActive(false);

        var wildlife = FindAnyObjectByType<WildlifeSpawner>();
        if (wildlife != null) wildlife.Restore(world.wildlife);
        var areas = AreaSpawners();
        for (int i = 0; i < areas.Length; i++) areas[i].Restore(world.keepers, i);
        var night = FindAnyObjectByType<NightSpawner>();
        if (night != null) night.Restore(world.night);

        foreach (var saved in world.bodies)
        {
            var item = SaveCatalog.Find<CreatureBodyItem>(saved.item);
            if (item == null) continue;
            // dropped from just above where it lay, so it settles onto the ground again
            Vector3 at = saved.position;
            if (Physics.Raycast(at + Vector3.up * 1.5f, Vector3.down, out RaycastHit ground, 6f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
                at = ground.point;
            item.SpawnBody(at + Vector3.up * .3f, Quaternion.Euler(0f, saved.yaw, 0f), Vector3.zero, saved.multiplier);
        }

        foreach (var saved in world.drops)
        {
            var item = SaveCatalog.Find(saved.item);
            if (item == null) continue;
            WeaponPickup.SpawnWorldPickup(item, saved.ammo, saved.position, saved.rotation, saved.reserve,
                string.IsNullOrEmpty(saved.origin) ? null : saved.origin);
        }

        foreach (var saved in world.crates)
        {
            var crate = SaveCatalog.Find<AmmoCrateItem>(saved.item);
            if (crate != null) crate.SpawnCrate(saved.position, saved.rotation, Vector3.zero);
        }
    }

    private void RestorePlayer(SceneWorldSave world)
    {
        var player = FindAnyObjectByType<Player>();
        if (player == null) return;
        var controller = player.GetComponent<CharacterController>();
        if (controller != null) controller.enabled = false; // it would snap the player back to where it was
        player.transform.SetPositionAndRotation(world.playerPosition, Quaternion.Euler(0f, world.playerYaw, 0f));
        if (controller != null) controller.enabled = true;
        Physics.SyncTransforms();
        var look = player.GetComponentInChildren<FirstPersonLook>();
        if (look != null) look.Pitch = world.lookPitch;
        if (world.playerHealth > 0f) player.RestoreHealth(world.playerHealth);
    }

    // ================================================================================================ capture

    private void Capture(SaveProgress saving)
    {
        if (!ready || saving == null) return;
        if (saving.worlds == null) saving.worlds = new List<SceneWorldSave>();
        var world = saving.worlds.Find(w => w.scene == SceneName);
        if (world == null) saving.worlds.Add(world = new SceneWorldSave { scene = SceneName });

        var player = FindAnyObjectByType<Player>();
        // dead (waiting to be carried back to camp): keep the last good spot
        if (player != null && player.IsAlive)
        {
            world.hasPlayer = true;
            world.playerPosition = player.transform.position;
            world.playerYaw = player.transform.eulerAngles.y;
            var look = player.GetComponentInChildren<FirstPersonLook>();
            world.lookPitch = look != null ? look.Pitch : 0f;
            world.playerHealth = player.CurrentHealth;
        }

        world.wildlife.Clear();
        var wildlife = FindAnyObjectByType<WildlifeSpawner>();
        if (wildlife != null) wildlife.Capture(world.wildlife);
        world.keepers.Clear();
        var areas = AreaSpawners();
        for (int i = 0; i < areas.Length; i++) areas[i].Capture(world.keepers, i);
        world.night.Clear();
        var night = FindAnyObjectByType<NightSpawner>();
        if (night != null) night.Capture(world.night);

        world.bodies.Clear();
        foreach (var body in FindObjectsByType<CreatureBody>())
            if (body.Item != null && !body.Forfeit)
                world.bodies.Add(new SavedBody { item = body.Item.name, position = body.LyingAt, yaw = body.transform.eulerAngles.y, multiplier = body.ValueMultiplier });

        world.drops.Clear();
        foreach (var pickup in FindObjectsByType<WeaponPickup>())
        {
            if (placedObjects.Contains(pickup.gameObject) || pickup.Definition == null || !pickup.isActiveAndEnabled) continue;
            if (pickup.TryGetComponent(out DynamiteCharge charge) && charge.IsLit) continue; // about to go off
            if (TrackedElsewhere(saving, pickup)) continue;
            world.drops.Add(new SavedDrop
            {
                item = pickup.Definition.name, position = pickup.transform.position, rotation = pickup.transform.rotation,
                ammo = pickup.LoadedAmmo, reserve = pickup.ReserveAmmo, origin = pickup.OriginId,
            });
        }

        world.crates.Clear();
        foreach (var crate in FindObjectsByType<AmmoPickup>())
        {
            if (!crate.Dropped) continue;
            var item = CrateItem();
            if (item != null) world.crates.Add(new SavedDrop { item = item.name, position = crate.transform.position, rotation = crate.transform.rotation });
        }

        world.taken.Clear();
        foreach (var pair in placed)
            if (pair.Value == null || !pair.Value.activeSelf) world.taken.Add(pair.Key);
    }

    /// <summary>
    /// Saved (and put back) by HarvestTrade instead: dropped guns with an origin (its gun records) and the dealer's
    /// own items (they return to the hotbar).
    /// </summary>
    private static bool TrackedElsewhere(SaveProgress saving, WeaponPickup pickup)
    {
        string id = pickup.OriginId;
        if (string.IsNullOrEmpty(id)) return false;
        if (pickup.Definition is WeaponData weapon && weapon.useType == WeaponUseType.Gun) return true;
        return saving.dealerWeapons != null && saving.dealerWeapons.Exists(owned => owned.id == id);
    }

    private static AmmoCrateItem crateItem;
    private static AmmoCrateItem CrateItem()
    {
        if (crateItem == null)
            foreach (var item in Resources.LoadAll<AmmoCrateItem>(ConsumableItem.ResourcesFolder)) { crateItem = item; break; }
        return crateItem;
    }

    private static EnemyAreaSpawner[] AreaSpawners()
    {
        var spawners = FindObjectsByType<EnemyAreaSpawner>(FindObjectsInactive.Include);
        // a stable order, so each spawner gets its own keepers back
        System.Array.Sort(spawners, (a, b) => string.CompareOrdinal(WeaponPickup.SceneKey(a.transform), WeaponPickup.SceneKey(b.transform)));
        return spawners;
    }
}
