using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// Makes ahead of time what the game used to build while running, so it costs nothing in play:
/// <list type="bullet">
/// <item>Assets: the secret variants' recoloured textures and materials, the dynamite's fuse hiss, the sleep screen,
/// secret banner and loading screen prefabs (and their sprites).</item>
/// <item>The Player prefab: the components it used to add to itself, the weapon audio voices, the blood overlay.</item>
/// <item>The open scene: the altar's gauge and ember, the offering card, the HUD's reload bar, gun sight and hold bar,
/// the dynamite's audio source.</item>
/// </list>
/// Every runtime builder is still there as a fallback, so anything not baked still works. Re-run after changing a
/// variant's colours or one of those layouts in code.
/// </summary>
public static class RuntimeContentBaker
{
    private const string ScreensFolder = "Assets/UI/Resources/UI Screens";
    private const string VariantFolder = "Assets/mobs/animals/_Shared/Variant Looks";
    private const string HissPath = "Assets/weapons/explosives/Fuse Hiss.wav";
    private const string DynamitePrefab = "Assets/weapons/explosives/Dynamite.prefab";
    private const string PlayerPrefab = "Assets/mobs/player/prefabs/Player.prefab";

    [MenuItem("Tools/Devils Harvest/Bake Runtime Content/Assets (variants, sounds, screens)")]
    public static void BakeAssets()
    {
        BakeSprites();
        BakeHiss();
        BakeVariantLooks();
        BakeScreens();
        BakeDynamite();
        BakeCreatureVoices();
        AssetDatabase.SaveAssets();
    }

    [MenuItem("Tools/Devils Harvest/Bake Runtime Content/Player Prefab")]
    public static void BakePlayer()
    {
        GameObject root = PrefabUtility.LoadPrefabContents(PlayerPrefab);
        try
        {
            Ensure<ConsumableDrinker>(root);
            Ensure<DynamiteThrower>(root);
            Ensure<WeaponAudio>(root).BakeInEditor();

            var powerups = Ensure<PlayerPowerups>(root);
            var serialized = new SerializedObject(powerups);
            var audio = serialized.FindProperty("audioSource");
            if (audio.objectReferenceValue == null)
            {
                var source = root.AddComponent<AudioSource>();
                source.playOnAwake = false;
                source.spatialBlend = 0f;
                audio.objectReferenceValue = source;
                serialized.ApplyModifiedPropertiesWithoutUndo();
            }

            Ensure<PlayerHitFeedback>(root);
            var look = root.GetComponentInChildren<FirstPersonLook>(true);
            if (look != null) Ensure<CameraShake>(look.gameObject);
            var blood = root.GetComponent<BloodScreen>();
            if (blood != null) blood.BakeInEditor();
            PrefabUtility.SaveAsPrefabAsset(root, PlayerPrefab);
        }
        finally
        {
            PrefabUtility.UnloadPrefabContents(root);
        }
    }

    [MenuItem("Tools/Devils Harvest/Bake Runtime Content/Open Scene")]
    public static void BakeOpenScene()
    {
        Undo.SetCurrentGroupName("Bake runtime content");
        foreach (var quota in Object.FindObjectsByType<QuotaDays>(FindObjectsInactive.Include))
        {
            Undo.RegisterFullObjectHierarchyUndo(quota.gameObject, "Bake quota");
            if (quota.objective != null)
            {
                AddUndoable<CarryBeacons>(quota.gameObject);
                var tracker = AddUndoable<OfferingTracker>(quota.gameObject);
                Transform card = quota.objective.transform.parent;
                Transform hud = card != null && card.parent != null ? card.parent : card;
                if (hud != null) Undo.RegisterFullObjectHierarchyUndo(hud.gameObject, "Bake card");
                tracker.BakeInEditor(quota);
            }
            AddUndoable<IslandDaylight>(quota.gameObject);
        }
        foreach (var altar in Object.FindObjectsByType<AltarOffering>(FindObjectsInactive.Include))
        {
            Undo.RegisterFullObjectHierarchyUndo(altar.gameObject, "Bake altar");
            var gauge = altar.GetComponent<AltarGauge>();
            Transform oldBoard = gauge != null ? new SerializedObject(gauge).FindProperty("board").objectReferenceValue as Transform : null;
            if (oldBoard != null) Undo.DestroyObjectImmediate(oldBoard.gameObject);
            altar.BakeInEditor();
            RegisterNew(altar.transform, "Offering ember");
            gauge = altar.GetComponent<AltarGauge>();
            var board = new SerializedObject(gauge).FindProperty("board").objectReferenceValue as Transform;
            if (board != null) Undo.RegisterCreatedObjectUndo(board.gameObject, "Bake altar gauge");
        }
        foreach (var hud in Object.FindObjectsByType<WeaponHud>(FindObjectsInactive.Include))
        {
            var canvas = hud.GetComponentInParent<Canvas>(true);
            Undo.RegisterFullObjectHierarchyUndo(canvas != null ? canvas.gameObject : hud.gameObject, "Bake weapon HUD");
            hud.BakeInEditor();
        }
        foreach (var prompt in Object.FindObjectsByType<InteractPromptHud>(FindObjectsInactive.Include))
        {
            Undo.RegisterFullObjectHierarchyUndo(prompt.gameObject, "Bake prompt");
            prompt.BakeInEditor();
        }
        foreach (var behaviour in Object.FindObjectsByType<MonoBehaviour>(FindObjectsInactive.Include))
            EditorUtility.SetDirty(behaviour);
        EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
    }

    // ------------------------------------------------------------------------------------------ helpers

    private static T Ensure<T>(GameObject target) where T : Component =>
        target.TryGetComponent(out T found) ? found : target.AddComponent<T>();

    private static T AddUndoable<T>(GameObject target) where T : Component =>
        target.TryGetComponent(out T found) ? found : Undo.AddComponent<T>(target);

    private static void RegisterNew(Transform parent, string child)
    {
        Transform made = parent.Find(child);
        if (made != null) Undo.RegisterCreatedObjectUndo(made.gameObject, "Bake " + child);
    }

    private static void EnsureFolder(string path)
    {
        if (AssetDatabase.IsValidFolder(path)) return;
        string parent = Path.GetDirectoryName(path).Replace('\\', '/');
        EnsureFolder(parent);
        AssetDatabase.CreateFolder(parent, Path.GetFileName(path));
    }

    private static Texture2D WritePng(Texture2D texture, string path, bool sprite, Texture like = null)
    {
        File.WriteAllBytes(path, texture.EncodeToPNG());
        AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
        var importer = (TextureImporter)AssetImporter.GetAtPath(path);
        importer.sRGBTexture = true;
        importer.alphaIsTransparency = true;
        if (sprite)
        {
            importer.textureType = TextureImporterType.Sprite;
            importer.mipmapEnabled = false;
            importer.wrapMode = TextureWrapMode.Clamp;
        }
        else
        {
            importer.textureType = TextureImporterType.Default;
            importer.mipmapEnabled = true;
            if (like != null) { importer.wrapMode = like.wrapMode; importer.filterMode = like.filterMode; }
            if (like != null && AssetImporter.GetAtPath(AssetDatabase.GetAssetPath(like)) is TextureImporter source)
            {
                importer.maxTextureSize = source.maxTextureSize;
                importer.textureCompression = source.textureCompression;
            }
        }
        importer.SaveAndReimport();
        return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
    }

    // ------------------------------------------------------------------------------------------ sprites & sound

    private static void BakeSprites()
    {
        EnsureFolder(ScreensFolder);
        var solid = new Texture2D(4, 4, TextureFormat.RGBA32, false);
        solid.SetPixels(Enumerable.Repeat(Color.white, 16).ToArray());
        WritePng(solid, ScreensFolder + "/Solid.png", true);
        Object.DestroyImmediate(solid);

        // opaque at the bottom, clear at the top (the loading screen's text shade)
        var shade = new Texture2D(4, 128, TextureFormat.RGBA32, false);
        for (int y = 0; y < 128; y++)
        {
            float t = y / 127f;
            float a = 1f - t * t * (3f - 2f * t);
            for (int x = 0; x < 4; x++) shade.SetPixel(x, y, new Color(1f, 1f, 1f, a));
        }
        WritePng(shade, ScreensFolder + "/Loading Shade.png", true);
        Object.DestroyImmediate(shade);
    }

    /// <summary>The dynamite fuse's hiss: filtered noise with a wobble and a few crackles, one looping second.</summary>
    private static void BakeHiss()
    {
        const int rate = 22050;
        var samples = new float[rate];
        var random = new System.Random(5);
        float low = 0f;
        for (int i = 0; i < samples.Length; i++)
        {
            float white = (float)random.NextDouble() * 2f - 1f;
            low += (white - low) * .35f;
            float crackle = random.NextDouble() < .004 ? (float)random.NextDouble() * .8f : 0f;
            float wobble = .75f + .25f * Mathf.Sin(i * 2f * Mathf.PI * 7f / rate);
            samples[i] = (white - low) * .5f * wobble + crackle;
        }
        using (var stream = new FileStream(HissPath, FileMode.Create))
        using (var writer = new BinaryWriter(stream))
        {
            int bytes = samples.Length * 2;
            writer.Write(System.Text.Encoding.ASCII.GetBytes("RIFF")); writer.Write(36 + bytes);
            writer.Write(System.Text.Encoding.ASCII.GetBytes("WAVEfmt ")); writer.Write(16);
            writer.Write((short)1); writer.Write((short)1); writer.Write(rate); writer.Write(rate * 2);
            writer.Write((short)2); writer.Write((short)16);
            writer.Write(System.Text.Encoding.ASCII.GetBytes("data")); writer.Write(bytes);
            foreach (float sample in samples) writer.Write((short)Mathf.RoundToInt(Mathf.Clamp(sample, -1f, 1f) * short.MaxValue));
        }
        AssetDatabase.ImportAsset(HissPath, ImportAssetOptions.ForceSynchronousImport);
    }

    private static void BakeDynamite()
    {
        GameObject root = PrefabUtility.LoadPrefabContents(DynamitePrefab);
        try
        {
            var charge = root.GetComponent<DynamiteCharge>();
            if (charge == null) return;
            var serialized = new SerializedObject(charge);
            var audio = serialized.FindProperty("fuseAudio");
            var source = audio.objectReferenceValue as AudioSource;
            if (source == null) source = root.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.loop = true;
            source.spatialBlend = 1f;
            source.rolloffMode = AudioRolloffMode.Linear;
            source.maxDistance = 20f;
            source.volume = .35f;
            audio.objectReferenceValue = source;
            serialized.FindProperty("hissClip").objectReferenceValue = AssetDatabase.LoadAssetAtPath<AudioClip>(HissPath);
            serialized.ApplyModifiedPropertiesWithoutUndo();
            PrefabUtility.SaveAsPrefabAsset(root, DynamitePrefab);
        }
        finally
        {
            PrefabUtility.UnloadPrefabContents(root);
        }
    }

    /// <summary>Animals with a call get their CreatureAudio and its AudioSource on the prefab, not added per spawn.</summary>
    private static void BakeCreatureVoices()
    {
        foreach (string guid in AssetDatabase.FindAssets("t:Prefab", new[] { "Assets/mobs" }))
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            var asset = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            var creature = asset != null ? asset.GetComponent<Creature>() : null;
            if (creature == null || creature.creatureData == null || creature.creatureData.call == null) continue;
            if (PrefabUtility.IsPartOfVariantPrefab(asset) && asset.GetComponent<CreatureAudio>() != null) continue;
            var existing = asset.GetComponent<CreatureAudio>();
            if (existing != null && new SerializedObject(existing).FindProperty("voice").objectReferenceValue != null) continue;

            GameObject root = PrefabUtility.LoadPrefabContents(path);
            try
            {
                var sounds = Ensure<CreatureAudio>(root);
                var serialized = new SerializedObject(sounds);
                var voice = serialized.FindProperty("voice");
                if (voice.objectReferenceValue == null)
                {
                    // its own source, as at runtime (an existing one may already have another job)
                    var source = root.AddComponent<AudioSource>();
                    source.playOnAwake = false;
                    source.spatialBlend = 1f;
                    voice.objectReferenceValue = source;
                    serialized.ApplyModifiedPropertiesWithoutUndo();
                }
                PrefabUtility.SaveAsPrefabAsset(root, path);
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }
    }

    // ------------------------------------------------------------------------------------------ screens

    private static void BakeScreens()
    {
        EnsureFolder(ScreensFolder);
        SaveScreen(SleepScreen.Build().gameObject, SleepScreen.PrefabPath);
        SaveScreen(SecretBanner.Build().transform.root.gameObject, SecretBanner.PrefabPath);
        SaveScreen(LoadingScreen.BuildForBake().gameObject, LoadingScreen.PrefabPath);
    }

    private static void SaveScreen(GameObject built, string resourcesPath)
    {
        string path = "Assets/UI/Resources/" + resourcesPath + ".prefab";
        built.name = Path.GetFileName(resourcesPath);
        PrefabUtility.SaveAsPrefabAsset(built, path);
        Object.DestroyImmediate(built);
    }

    // ------------------------------------------------------------------------------------------ secret variants

    private static void BakeVariantLooks()
    {
        var creaturePrefabs = AssetDatabase.FindAssets("t:Prefab", new[] { "Assets/mobs" })
            .Select(guid => AssetDatabase.LoadAssetAtPath<GameObject>(AssetDatabase.GUIDToAssetPath(guid)))
            .Where(prefab => prefab != null && prefab.GetComponent<Creature>() != null)
            .ToList();
        var bodies = AssetDatabase.FindAssets("t:CreatureBodyItem")
            .Select(guid => AssetDatabase.LoadAssetAtPath<CreatureBodyItem>(AssetDatabase.GUIDToAssetPath(guid)))
            .Where(body => body != null)
            .ToList();

        foreach (string guid in AssetDatabase.FindAssets("t:CreatureData"))
        {
            var data = AssetDatabase.LoadAssetAtPath<CreatureData>(AssetDatabase.GUIDToAssetPath(guid));
            if (data == null || data.secrets == null) continue;

            // every material a live creature, its ragdoll body, the carried copy or its icon can be drawn with
            var sources = new List<Material>();
            foreach (var prefab in creaturePrefabs.Where(p => p.GetComponent<Creature>().creatureData == data))
                Collect(prefab, sources);
            foreach (var body in bodies.Where(b => b.variantOf == data))
                Collect(body.ModelPrefab, sources);

            bool changed = false;
            foreach (var secret in data.secrets)
            {
                if (secret == null) continue;
                if (!secret.ChangesLooks || sources.Count == 0)
                {
                    if (secret.lookSources.Length > 0) { secret.lookSources = new Material[0]; secret.lookMaterials = new Material[0]; changed = true; }
                    continue;
                }
                string folder = VariantFolder + "/" + Safe(data.creatureName) + "/" + Safe(secret.label);
                EnsureFolder(folder);
                var baked = new Material[sources.Count];
                for (int i = 0; i < sources.Count; i++) baked[i] = BakeMaterial(sources[i], secret, folder);
                secret.lookSources = sources.ToArray();
                secret.lookMaterials = baked;
                changed = true;
            }
            if (changed) EditorUtility.SetDirty(data);
        }
    }

    private static void Collect(GameObject model, List<Material> into)
    {
        if (model == null) return;
        foreach (var renderer in model.GetComponentsInChildren<Renderer>(true))
        {
            if (!(renderer is SkinnedMeshRenderer) && !(renderer is MeshRenderer)) continue;
            foreach (var material in renderer.sharedMaterials)
                if (material != null && !into.Contains(material)) into.Add(material);
        }
    }

    private static Material BakeMaterial(Material source, CreatureSecret variant, string folder)
    {
        Material made = CreatureVariantLook.Make(source, variant);
        // swap the in-memory recoloured textures for saved ones
        foreach (string property in made.GetTexturePropertyNames())
        {
            Texture texture = made.GetTexture(property);
            if (texture == null || AssetDatabase.Contains(texture)) continue;
            Texture original = source.HasProperty(property) ? source.GetTexture(property) : null;
            string pngPath = folder + "/" + Safe(texture.name) + ".png";
            Texture2D saved = AssetDatabase.LoadAssetAtPath<Texture2D>(pngPath);
            if (saved == null || property == "_BaseMap" || property == "_MainTex")
                saved = WritePng((Texture2D)texture, pngPath, false, original);
            made.SetTexture(property, saved);
        }

        string path = folder + "/" + Safe(made.name) + ".mat";
        var existing = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (existing != null)
        {
            EditorUtility.CopySerialized(made, existing); // keeps the asset's GUID
            existing.name = Path.GetFileNameWithoutExtension(path);
            EditorUtility.SetDirty(existing);
            Object.DestroyImmediate(made);
            return existing;
        }
        AssetDatabase.CreateAsset(made, path);
        return made;
    }

    private static string Safe(string name)
    {
        foreach (char bad in Path.GetInvalidFileNameChars()) name = name.Replace(bad, '-');
        return name.Trim();
    }
}
