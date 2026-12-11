using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Every inventory item in the game, so a save can name an item and find the asset again when loading.
/// Lives at Resources/Save Catalog. Kept up to date by the editor (SaveCatalogBuilder) whenever items change and
/// before every build: there's nothing to fill in by hand.
/// </summary>
public sealed class SaveCatalog : ScriptableObject
{
    public const string ResourcePath = "Save Catalog";

    public InventoryItemData[] items = new InventoryItemData[0];

    private static Dictionary<string, InventoryItemData> byName;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics() => byName = null;

    /// <summary>The item saved under <paramref name="name"/> (its asset name), or null.</summary>
    public static InventoryItemData Find(string name)
    {
        if (string.IsNullOrEmpty(name)) return null;
        if (byName == null)
        {
            byName = new Dictionary<string, InventoryItemData>();
            var catalog = Resources.Load<SaveCatalog>(ResourcePath);
            if (catalog == null) Debug.LogWarning("Resources/" + ResourcePath + " is missing: saved items can't be restored.");
            else
                foreach (var item in catalog.items)
                    if (item != null && !byName.ContainsKey(item.name)) byName.Add(item.name, item);
        }
        return byName.TryGetValue(name, out var found) ? found : null;
    }

    public static T Find<T>(string name) where T : InventoryItemData => Find(name) as T;
}
