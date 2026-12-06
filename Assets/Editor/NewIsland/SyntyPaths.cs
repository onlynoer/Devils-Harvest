using UnityEditor;
using UnityEngine;

/// <summary>
/// The Synty assets the new island uses live under <see cref="Home"/> (moved out of the asset packs with their GUIDs
/// kept). Anything the builders reach for that hasn't been moved yet is still found in the original pack folder.
/// </summary>
public static class SyntyPaths
{
    public const string Home = "Assets/Environment/Synty/";
    public const string Pack = "Assets/AssetPacks/SyntyStudios/";

    /// <summary>Loads an asset by its island path, falling back to the same file inside the original Synty pack.</summary>
    public static T Load<T>(string path) where T : Object
    {
        var asset = AssetDatabase.LoadAssetAtPath<T>(path);
        if (asset != null) return asset;
        if (path.StartsWith(Home)) return AssetDatabase.LoadAssetAtPath<T>(Pack + path.Substring(Home.Length));
        if (path.StartsWith(Pack)) return AssetDatabase.LoadAssetAtPath<T>(Home + path.Substring(Pack.Length));
        return null;
    }
}
