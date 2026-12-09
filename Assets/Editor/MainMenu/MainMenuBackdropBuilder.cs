using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

/// <summary>
/// Builds the main menu's backdrop: the island at night round the Devil's Altar, with the Lurker, devils and animals
/// standing about as still-life (their AI, physics and sound stripped; only the Animator idles). The terrain shares
/// the island's TerrainData asset; the altar, nearby props and the sea are copied from the island scene.
/// Rebuild after the island changes: <c>MainMenuBackdropBuilder.Build()</c> with the MainMenu scene open.
/// </summary>
public static class MainMenuBackdropBuilder
{
    const string IslandScene = "Assets/Scenes/DevilsHarvest_Island.unity";
    const string RootName = "Menu Backdrop";

    // the camera circles the altar from this bearing; creature spots are in its frame (x right, z away from camera)
    public static Vector3 Focus = new Vector3(440f, 50f, 330f);
    public static float BaseYaw = 200f, Distance = 23f, Height = 4.5f;
    public static float PropRadius = 110f;

    struct Actor { public string path; public Vector2 spot; public float face; public float scale; public Actor(string p, float x, float z, float face = 180f, float scale = 1f) { path = p; spot = new Vector2(x, z); this.face = face; this.scale = scale; } }

    static readonly Actor[] Cast =
    {
        // in front of the stone ring, right of frame, close to the camera: the Lurker
        new Actor("Assets/mobs/bosses/Lurker/Prefab/The Lurker.prefab", 4.5f, -10.5f, 15f, 1.25f),
        // devils keeping watch round the altar
        new Actor("Assets/mobs/enemies/Monster37/Prefab/Monster37_Melee.prefab", -1.5f, -8f, 345f),
        new Actor("Assets/mobs/enemies/Monster37/Prefab/Monster37_Melee.prefab", 10f, -6f, 330f),
        new Actor("Assets/mobs/enemies/Monster38/Prefab/Monster38_Shooter.prefab", 1.5f, -1.5f, 10f),
        // animals at the edge of the light
        new Actor("Assets/mobs/animals/Deer_001/Prefabs/Deer.prefab", 12.5f, 5f, 290f),
        new Actor("Assets/mobs/animals/Horse_001/Prefabs/Horse.prefab", -1f, 13f, 75f),
        new Actor("Assets/mobs/animals/Chicken_001/Prefabs/Chicken.prefab", 0.5f, -12.5f, 40f),
        new Actor("Assets/mobs/animals/Chicken_001/Prefabs/Chicken.prefab", 1.6f, -13.4f, 300f),
    };

    static readonly string[] CopiedRoots = { "Devil's Altar", "Ocean - Animated Coastal Water (Visual Only)", "Global Volume" };
    static readonly string[] NearbyPlaces = { "Altar Grounds", "Wilds", "Shoreline", "Hazards and Signs", "Landmarks" };

    public static string Build()
    {
        var menu = SceneManager.GetActiveScene();
        if (menu.name != "MainMenu") return "open the MainMenu scene first";
        var log = new System.Text.StringBuilder();

        var old = menu.GetRootGameObjects().FirstOrDefault(g => g.name == RootName);
        if (old != null) Undo.DestroyObjectImmediate(old);
        var root = new GameObject(RootName);
        Undo.RegisterCreatedObjectUndo(root, "Menu backdrop");

        // ---- copy the island pieces
        var island = SceneManager.GetSceneByPath(IslandScene);
        bool opened = !island.isLoaded;
        if (opened) island = EditorSceneManager.OpenScene(IslandScene, OpenSceneMode.Additive);
        try
        {
            var roots = island.GetRootGameObjects();
            var terrain = roots.Select(g => g.GetComponent<Terrain>()).FirstOrDefault(t => t != null);
            if (terrain == null) return "island terrain missing";
            var t = Terrain.CreateTerrainGameObject(terrain.terrainData);
            t.name = "Island Terrain";
            t.transform.SetParent(root.transform, false);
            t.transform.position = terrain.transform.position;
            var mt = t.GetComponent<Terrain>();
            mt.materialTemplate = terrain.materialTemplate;
            mt.treeDistance = 260f; mt.treeBillboardDistance = 90f;
            mt.detailObjectDistance = 55f; mt.detailObjectDensity = terrain.detailObjectDensity;
            mt.heightmapPixelError = 8f; mt.basemapDistance = 300f;
            mt.drawTreesAndFoliage = true;
            mt.drawInstanced = true; // without it URP's terrain shader renders this copy cyan
            Object.DestroyImmediate(t.GetComponent<TerrainCollider>());

            foreach (var name in CopiedRoots)
            {
                var src = roots.FirstOrDefault(g => g.name == name);
                if (src == null) { log.AppendLine("missing " + name); continue; }
                Copy(src, root.transform);
            }

            var props = new GameObject("Nearby Props").transform; props.SetParent(root.transform, false);
            int n = 0;
            var places = roots.FirstOrDefault(g => g.name == "Island Places");
            if (places != null)
                foreach (var placeName in NearbyPlaces)
                {
                    var place = places.transform.Find(placeName);
                    if (place == null) continue;
                    foreach (Transform child in place)
                    {
                        if (!child.gameObject.activeInHierarchy) continue;
                        if (Flat(child.position - Focus) > PropRadius) continue;
                        if (child.GetComponentInChildren<Renderer>() == null && child.GetComponentInChildren<Light>() == null) continue;
                        Copy(child.gameObject, props); n++;
                    }
                }
            log.AppendLine("props copied " + n);
        }
        finally
        {
            if (opened) EditorSceneManager.CloseScene(island, true);
        }

        // ---- the cast
        var cast = new GameObject("Creatures").transform; cast.SetParent(root.transform, false);
        Quaternion frame = Quaternion.Euler(0f, BaseYaw + 180f, 0f); // +z points from the camera toward the altar
        var mterrain = root.GetComponentInChildren<Terrain>();
        foreach (var a in Cast)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(a.path);
            if (prefab == null) { log.AppendLine("missing " + a.path); continue; }
            Vector3 p = Focus + frame * new Vector3(a.spot.x, 0f, a.spot.y);
            p.y = mterrain.SampleHeight(p) + mterrain.transform.position.y;
            var go = (GameObject)Object.Instantiate(prefab);
            go.name = prefab.name;
            go.transform.SetParent(cast, false);
            go.transform.SetPositionAndRotation(p, Quaternion.Euler(0f, BaseYaw + a.face, 0f));
            go.transform.localScale *= a.scale;
            Strip(go);
            foreach (var ps in go.GetComponentsInChildren<ParticleSystem>(true)) Object.DestroyImmediate(ps.gameObject); // vanish smoke etc.
            foreach (var line in go.GetComponentsInChildren<LineRenderer>(true)) Object.DestroyImmediate(line.gameObject); // attack telegraphs
            foreach (var anim in go.GetComponentsInChildren<Animator>(true))
            {
                anim.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                anim.updateMode = AnimatorUpdateMode.UnscaledTime;
                anim.applyRootMotion = false;
            }
        }

        // ---- night
        Light(root.transform);
        var cam = Camera.main;
        if (cam != null)
        {
            Undo.RecordObject(cam, "Menu backdrop"); Undo.RecordObject(cam.transform, "Menu backdrop");
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(.03f, .04f, .065f);
            cam.farClipPlane = 600f; cam.nearClipPlane = .2f; cam.fieldOfView = 50f;
            var mover = cam.GetComponent<MenuBackdropCamera>() ?? Undo.AddComponent<MenuBackdropCamera>(cam.gameObject);
            mover.focus = Focus; mover.baseYaw = BaseYaw; mover.distance = Distance; mover.height = Height;
            // aim left of the subject so the scene sits on the right, clear of the menu
            mover.lookOffset = frame * new Vector3(-6.5f, 1.5f, 0f);
            mover.transform.position = Focus + Quaternion.Euler(0f, BaseYaw, 0f) * Vector3.forward * Distance + Vector3.up * Height;
            mover.transform.rotation = Quaternion.LookRotation(Focus + mover.lookOffset - mover.transform.position);
            var urp = cam.GetComponent<UnityEngine.Rendering.Universal.UniversalAdditionalCameraData>();
            if (urp != null) { Undo.RecordObject(urp, "Menu backdrop"); urp.renderPostProcessing = true; }
        }

        EditorSceneManager.MarkSceneDirty(menu);
        return log.ToString().TrimEnd();
    }

    static void Light(Transform root)
    {
        RenderSettings.fog = true;
        RenderSettings.fogMode = FogMode.Linear;
        RenderSettings.fogColor = new Color(.03f, .04f, .065f);
        RenderSettings.fogStartDistance = 12f;
        RenderSettings.fogEndDistance = 150f;
        RenderSettings.skybox = null;
        RenderSettings.ambientMode = AmbientMode.Trilight;
        RenderSettings.ambientSkyColor = new Color(.2f, .24f, .38f);
        RenderSettings.ambientEquatorColor = new Color(.11f, .11f, .16f);
        RenderSettings.ambientGroundColor = new Color(.03f, .025f, .03f);

        // the scene's own directional light becomes the moon
        var moon = Object.FindObjectsByType<Light>(FindObjectsInactive.Exclude).FirstOrDefault(l => l.type == LightType.Directional && l.transform.parent == null);
        if (moon != null)
        {
            Undo.RecordObject(moon, "Menu backdrop"); Undo.RecordObject(moon.transform, "Menu backdrop");
            moon.name = moon.name; moon.color = new Color(.55f, .65f, 1f); moon.intensity = .55f;
            moon.shadows = LightShadows.Soft; moon.shadowStrength = .8f;
            moon.transform.rotation = Quaternion.Euler(32f, BaseYaw + 140f, 0f);
        }

        // altar fire: a red glow that flickers, and a warm rim from behind
        var fire = new GameObject("Altar Fire Glow", typeof(Light), typeof(MenuFireFlicker));
        fire.transform.SetParent(root, false);
        fire.transform.position = Focus + Vector3.up * 2.2f;
        var l = fire.GetComponent<Light>(); l.type = LightType.Point; l.color = new Color(1f, .32f, .12f); l.range = 22f; l.intensity = 9f; l.shadows = LightShadows.None;
        var flicker = fire.GetComponent<MenuFireFlicker>(); flicker.amount = .3f; flicker.speed = 2.5f;

        var rim = new GameObject("Blood Rim Light", typeof(Light));
        rim.transform.SetParent(root, false);
        rim.transform.position = Focus + Quaternion.Euler(0f, BaseYaw + 180f, 0f) * new Vector3(4f, 6f, 14f);
        // a low red glow on the Lurker so it reads against the dark
        var under = new GameObject("Lurker Glow", typeof(Light), typeof(MenuFireFlicker));
        under.transform.SetParent(root, false);
        under.transform.position = Focus + Quaternion.Euler(0f, BaseYaw + 180f, 0f) * new Vector3(3.5f, 1.2f, -13f);
        var u = under.GetComponent<Light>(); u.type = LightType.Point; u.color = new Color(1f, .25f, .1f); u.range = 9f; u.intensity = 5f; u.shadows = LightShadows.None;
        under.GetComponent<MenuFireFlicker>().amount = .2f;

        var r = rim.GetComponent<Light>(); r.type = LightType.Point; r.color = new Color(.85f, .1f, .08f); r.range = 30f; r.intensity = 6f; r.shadows = LightShadows.None;
    }

    static GameObject Copy(GameObject src, Transform parent)
    {
        var go = Object.Instantiate(src);
        go.name = src.name;
        SceneManager.MoveGameObjectToScene(go, parent.gameObject.scene);
        go.transform.SetParent(parent, true);
        go.transform.SetPositionAndRotation(src.transform.position, src.transform.rotation);
        Strip(go);
        return go;
    }

    /// <summary>Leaves only what's seen: renderers, lights, particles, animators and volumes.</summary>
    static void Strip(GameObject go)
    {
        foreach (var t in go.GetComponentsInChildren<Transform>(true))
        {
            // remove dependents before what they require ([RequireComponent]), so nothing refuses to go
            for (int pass = 0; pass < 8; pass++)
            {
                var doomed = t.GetComponents<Component>().Where(c => c != null && !Keep(c)).ToList();
                if (doomed.Count == 0) break;
                foreach (var c in doomed)
                    if (!t.GetComponents<Component>().Any(o => o != null && o != c && Requires(o.GetType(), c.GetType())))
                        Object.DestroyImmediate(c);
            }
        }
        foreach (var r in go.GetComponentsInChildren<Renderer>(true)) r.staticShadowCaster = false;
    }

    static bool Requires(System.Type owner, System.Type needed)
    {
        foreach (RequireComponent req in owner.GetCustomAttributes(typeof(RequireComponent), true))
            foreach (var x in new[] { req.m_Type0, req.m_Type1, req.m_Type2 })
                if (x != null && x.IsAssignableFrom(needed)) return true;
        return false;
    }

    static bool Keep(Component c) =>
        c is Transform || c is Renderer || c is MeshFilter || c is Light || c is ParticleSystem || c is Animator ||
        c is Volume || c is LODGroup || c is UnityEngine.Rendering.Universal.UniversalAdditionalLightData ||
        c is MenuFireFlicker || c.GetType().Name == "TrailRenderer";

    static float Flat(Vector3 v) => new Vector2(v.x, v.z).magnitude;
}
