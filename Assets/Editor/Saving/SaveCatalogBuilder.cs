using System.Linq;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

/// <summary>
/// Fills Resources/Save Catalog with every InventoryItemData in the project. Runs by itself when item assets are
/// added, removed or renamed, and before every build; also under Tools ▸ Devils Harvest ▸ Refresh Save Catalog.
/// </summary>
public sealed class SaveCatalogBuilder : AssetPostprocessor, IPreprocessBuildWithReport
{
    private const string AssetPath = "Assets/Resources/" + SaveCatalog.ResourcePath + ".asset";
    private static bool queued;

    public int callbackOrder => 0;
    public void OnPreprocessBuild(BuildReport report) => Refresh();

    [MenuItem("Tools/Devils Harvest/Refresh Save Catalog")]
    public static void Refresh()
    {
        var items = AssetDatabase.FindAssets("t:InventoryItemData")
            .Select(AssetDatabase.GUIDToAssetPath)
            .Where(path => path.StartsWith("Assets/") && !path.Contains("/_Archive/"))
            .Select(AssetDatabase.LoadAssetAtPath<InventoryItemData>)
            .Where(item => item != null)
            .OrderBy(item => item.name, System.StringComparer.Ordinal)
            .ToArray();

        foreach (var clash in items.GroupBy(item => item.name).Where(group => group.Count() > 1))
            Debug.LogWarning("Save Catalog: " + clash.Count() + " items are named '" + clash.Key +
                             "'. Saves find items by name, so only the first is used; rename the others.");

        var catalog = AssetDatabase.LoadAssetAtPath<SaveCatalog>(AssetPath);
        if (catalog == null)
        {
            catalog = ScriptableObject.CreateInstance<SaveCatalog>();
            catalog.items = items;
            AssetDatabase.CreateAsset(catalog, AssetPath);
            AssetDatabase.SaveAssets();
            return;
        }
        if (catalog.items != null && catalog.items.SequenceEqual(items)) return;
        catalog.items = items;
        EditorUtility.SetDirty(catalog);
        AssetDatabase.SaveAssetIfDirty(catalog);
    }

    private static void OnPostprocessAllAssets(string[] imported, string[] deleted, string[] moved, string[] movedFrom)
    {
        if (queued) return;
        bool touched = imported.Concat(deleted).Concat(moved).Any(path => path.EndsWith(".asset") && !path.EndsWith(SaveCatalog.ResourcePath + ".asset"));
        if (!touched) return;
        queued = true;
        EditorApplication.delayCall += () =>
        {
            queued = false;
            if (!EditorApplication.isPlayingOrWillChangePlaymode) Refresh();
        };
    }
}
