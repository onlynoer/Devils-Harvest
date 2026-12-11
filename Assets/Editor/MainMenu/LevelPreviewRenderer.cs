using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Renders the level art from the real scenes: a card for the New Game level picker and a full-screen picture for the
/// loading screen (<see cref="LoadingScreen"/> finds it in Resources/Loading by scene name).
/// Run <c>LevelPreviewRenderer.RenderAll()</c> from the MainMenu scene (saved); it reopens it when done and points
/// the level cards at the new pictures. Shots are tuned in <see cref="Shots"/>.
/// </summary>
public static class LevelPreviewRenderer
{
    public struct Shot
    {
        public string scene, sceneName, card;
        public Vector3 position, lookAt;
        public float fov;
        public bool fog;
        public Color fogColor;
        public Vector2 fogRange;
    }

    const string CardFolder = "Assets/UI/MainMenu/LevelPreviews";
    const string LoadingFolder = "Assets/UI/Resources/Loading";
    const string MainMenu = "Assets/Scenes/MainMenu/MainMenu.unity";

    public static Shot[] Shots =
    {
        new Shot { scene = "Assets/Scenes/DevilsHarvest_Island.unity", sceneName = "DevilsHarvest_Island", card = "Island Card",
            position = new Vector3(215f, 300f, 95f), lookAt = new Vector3(515f, 0f, 460f), fov = 44f,
            fog = true, fogColor = new Color(.8f, .84f, .79f), fogRange = new Vector2(350f, 1700f) },
        new Shot { scene = "Assets/Scenes/BossArena.unity", sceneName = "BossArena", card = "Boss Arena Card",
            position = new Vector3(0f, 8f, -40f), lookAt = new Vector3(0f, 4.5f, 0f), fov = 55f },
    };

    public static string RenderAll()
    {
        var active = SceneManager.GetActiveScene();
        if (active.isDirty) return "save the open scene first";
        string back = string.IsNullOrEmpty(active.path) ? MainMenu : active.path;
        Directory.CreateDirectory(CardFolder);
        Directory.CreateDirectory(LoadingFolder);

        var log = new System.Text.StringBuilder();
        foreach (var shot in Shots)
        {
            var scene = EditorSceneManager.OpenScene(shot.scene, OpenSceneMode.Single);
            // nobody's standing in the shot: hide the player's body
            foreach (var p in Object.FindObjectsByType<Player>(FindObjectsInactive.Exclude)) p.gameObject.SetActive(false);
            if (shot.fog)
            {
                RenderSettings.fog = true; RenderSettings.fogMode = FogMode.Linear;
                RenderSettings.fogColor = shot.fogColor;
                RenderSettings.fogStartDistance = shot.fogRange.x; RenderSettings.fogEndDistance = shot.fogRange.y;
            }
            foreach (var t in Object.FindObjectsByType<Terrain>(FindObjectsInactive.Exclude)) { t.treeDistance = 2000f; t.detailObjectDistance = 120f; }

            var go = new GameObject("Preview Camera");
            var cam = go.AddComponent<Camera>();
            var urp = go.AddComponent<UnityEngine.Rendering.Universal.UniversalAdditionalCameraData>();
            urp.renderPostProcessing = true;
            urp.antialiasing = UnityEngine.Rendering.Universal.AntialiasingMode.SubpixelMorphologicalAntiAliasing;
            cam.fieldOfView = shot.fov; cam.nearClipPlane = .3f; cam.farClipPlane = 3000f;
            go.transform.position = shot.position;
            go.transform.rotation = Quaternion.LookRotation(shot.lookAt - shot.position);

            Save(cam, 1200, 636, CardFolder + "/" + shot.card + ".png");
            Save(cam, 1920, 1080, LoadingFolder + "/" + shot.sceneName + ".png");
            Object.DestroyImmediate(go);
            log.AppendLine("rendered " + shot.sceneName);
            // the scene is thrown away unsaved when the next one opens: nothing above changes it on disk
        }

        EditorSceneManager.OpenScene(back, OpenSceneMode.Single);
        foreach (var shot in Shots)
        {
            Sprite(CardFolder + "/" + shot.card + ".png");
            Sprite(LoadingFolder + "/" + shot.sceneName + ".png");
        }

        var controller = Object.FindAnyObjectByType<NewGameMenuController>();
        if (controller != null)
        {
            Undo.RecordObject(controller, "Level previews");
            controller.levelPreviewSprites = Shots.Select(s => AssetDatabase.LoadAssetAtPath<Sprite>(CardFolder + "/" + s.card + ".png")).ToArray();
            EditorUtility.SetDirty(controller);
            foreach (var img in controller.levelPreviewImages)
                if (img != null) { Undo.RecordObject(img, "Level previews"); img.preserveAspect = false; }
            EditorSceneManager.MarkSceneDirty(controller.gameObject.scene);
            log.AppendLine("level cards updated");
        }
        return log.ToString().TrimEnd();
    }

    static void Save(Camera cam, int w, int h, string path)
    {
        var rt = RenderTexture.GetTemporary(w, h, 24, RenderTextureFormat.ARGB32);
        cam.aspect = (float)w / h;
        cam.targetTexture = rt;
        cam.Render();
        var prev = RenderTexture.active;
        RenderTexture.active = rt;
        var tex = new Texture2D(w, h, TextureFormat.RGB24, false);
        tex.ReadPixels(new Rect(0, 0, w, h), 0, 0);
        tex.Apply();
        RenderTexture.active = prev;
        cam.targetTexture = null;
        RenderTexture.ReleaseTemporary(rt);
        File.WriteAllBytes(path, tex.EncodeToPNG());
        Object.DestroyImmediate(tex);
    }

    static void Sprite(string path)
    {
        AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
        var importer = (TextureImporter)AssetImporter.GetAtPath(path);
        if (importer == null) return;
        importer.textureType = TextureImporterType.Sprite;
        importer.spriteImportMode = SpriteImportMode.Single;
        importer.mipmapEnabled = false;
        importer.maxTextureSize = 2048;
        importer.textureCompression = TextureImporterCompression.CompressedHQ;
        importer.SaveAndReimport();
    }
}
