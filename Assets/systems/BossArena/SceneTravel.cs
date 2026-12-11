using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Moves the player between scenes (the Island and the Boss Arena) carrying the hotbar along: every slot keeps its
/// item, ammo and origin, and the same slot stays selected. The player arrives at a named spot in the new scene.
///
/// The Island's own save restore (HarvestTrade) steps aside on a travel arrival — see <see cref="ConsumeArrival"/> —
/// so items aren't added twice.
/// </summary>
public static class SceneTravel
{
    private struct CarriedSlot
    {
        public InventoryItemData item;
        public int loadedAmmo, reserve, slot;
        public string origin;
    }

    private static readonly List<CarriedSlot> carried = new List<CarriedSlot>();
    private static int selected = -1;
    private static string arrivalPoint;
    private static string arrivedScene;
    private static int arrivedFrame = -100;
    private static string lastArrivedScene;
    private static int lastArrivedFrame = -100;

    /// <summary>
    /// True in the first frames of a scene reached by a trip. Unlike <see cref="ConsumeArrival"/> this can be asked
    /// any number of times (WorldSave uses it to keep the player at the arrival point instead of their saved spot).
    /// </summary>
    public static bool ArrivedByTrip => lastArrivedScene == SceneManager.GetActiveScene().name && Time.frameCount - lastArrivedFrame <= 2;

    /// <summary>True while a scene is loading for a trip (portals ignore the player then).</summary>
    public static bool Traveling { get; private set; }

    /// <summary>
    /// Saves the game (so the scene you leave is stored as it was), packs the hotbar, then loads
    /// <paramref name="scene"/> and puts the player at the object named <paramref name="arrivalPointName"/>.
    /// </summary>
    public static void Go(string scene, string arrivalPointName, WeaponSystem from)
    {
        if (Traveling) return;
        Traveling = true;
        SaveGameService.SaveActive();

        carried.Clear();
        selected = -1;
        if (from != null && from.Inventory != null)
        {
            var inventory = from.Inventory;
            for (int i = 0; i < inventory.Capacity; i++)
            {
                var item = inventory.GetSlot(i);
                if (item?.ItemDefinition == null) continue;
                carried.Add(new CarriedSlot
                {
                    item = item.ItemDefinition, loadedAmmo = item.LoadedAmmo, reserve = item.ReserveAmmo,
                    origin = item.OriginId, slot = i,
                });
            }
            selected = inventory.SelectedIndex;
        }

        arrivalPoint = arrivalPointName;
        SceneManager.sceneLoaded += OnArrived;
        LoadingScreen.Load(scene);
    }

    /// <summary>
    /// True (once) in the scene just reached by a trip: the hotbar was already delivered, so scene scripts that would
    /// restore it from the save should skip that.
    /// </summary>
    public static bool ConsumeArrival()
    {
        bool fresh = arrivedScene == SceneManager.GetActiveScene().name && Time.frameCount - arrivedFrame <= 2;
        arrivedScene = null;
        return fresh;
    }

    private static void OnArrived(Scene scene, LoadSceneMode mode)
    {
        SceneManager.sceneLoaded -= OnArrived;
        Traveling = false;
        arrivedScene = scene.name;
        arrivedFrame = Time.frameCount;
        lastArrivedScene = scene.name;
        lastArrivedFrame = Time.frameCount;

        var player = Object.FindAnyObjectByType<Player>();
        if (player == null) { Debug.LogWarning("SceneTravel: no Player in " + scene.name); return; }

        var spot = string.IsNullOrEmpty(arrivalPoint) ? null : GameObject.Find(arrivalPoint);
        if (spot != null)
        {
            var controller = player.GetComponent<CharacterController>();
            if (controller != null) controller.enabled = false;
            player.transform.SetPositionAndRotation(spot.transform.position, Quaternion.Euler(0f, spot.transform.eulerAngles.y, 0f));
            if (controller != null) controller.enabled = true;
        }
        else if (!string.IsNullOrEmpty(arrivalPoint)) Debug.LogWarning("SceneTravel: arrival point '" + arrivalPoint + "' not found in " + scene.name);

        var weapons = player.GetComponent<WeaponSystem>();
        if (weapons == null || weapons.Inventory == null) return;
        foreach (var slot in carried)
            weapons.Inventory.TryAdd(slot.item, slot.loadedAmmo, slot.reserve, slot.origin, slot.slot);
        if (selected >= 0) weapons.Inventory.Select(selected);
        carried.Clear();
    }
}
