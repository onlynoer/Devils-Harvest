using System.IO;
using System.Linq;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// The menus' look: night-island colours (near-black panels, ember accents, warm ivory text), the decorative font for
/// titles and buttons and a plain one for everything you read. Applies it to the MainMenu scene's UI, the shared
/// Settings panel prefab (main menu and pause menu) and the Pause menu prefab. Safe to run again after tweaks.
/// Run from code: <c>MainMenuStyler.StyleAll()</c> (with the MainMenu scene open).
/// </summary>
public static class MainMenuStyler
{
    // ---- palette
    public static readonly Color Ink = new Color(.07f, .045f, .05f, .94f);
    public static readonly Color InkLight = new Color(.12f, .075f, .075f, .95f);
    public static readonly Color Rule = new Color(.42f, .12f, .08f, 1f);
    public static readonly Color Ember = new Color(.88f, .36f, .14f, 1f);
    public static readonly Color EmberDeep = new Color(.55f, .15f, .08f, 1f);
    public static readonly Color Gold = new Color(.95f, .76f, .5f, 1f);
    public static readonly Color Ivory = new Color(.93f, .89f, .82f, 1f);
    public static readonly Color Muted = new Color(.62f, .56f, .51f, 1f);
    public static readonly Color Primary = new Color(.62f, .19f, .09f, 1f);
    public static readonly Color Secondary = new Color(.17f, .11f, .1f, 1f);

    const string Folder = "Assets/UI/MainMenu/Backdrop";
    const string FadePath = Folder + "/Menu Fade.png";
    const string SettingsPrefab = "Assets/UI/Settings/SettingsPanel.prefab";
    const string PausePrefab = "Assets/UI/PauseMenu/PauseMenu.prefab";

    static TMP_FontAsset display, body;
    static Material bodyMaterial;
    static Sprite fade;
    const string BodyMaterialPath = Folder + "/LiberationSans Menu.mat";

    public static string StyleAll()
    {
        display = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>("Assets/TextMesh Pro/Resources/Fonts & Materials/FontdinerSwanky-Regular SDF.asset");
        body = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>("Assets/TextMesh Pro/Resources/Fonts & Materials/LiberationSans SDF.asset");
        if (display == null || body == null) return "fonts missing";
        fade = FadeSprite();
        bodyMaterial = BodyMaterial();
        string a = StyleMainMenuScene();
        string b = StylePrefab(SettingsPrefab, StyleSettings);
        string c = StylePrefab(PausePrefab, StylePause);
        return a + "\n" + b + "\n" + c;
    }

    // ------------------------------------------------------------------ main menu scene

    static string StyleMainMenuScene()
    {
        var canvas = GameObject.Find("Canvas");
        if (canvas == null) return "MainMenu: no Canvas (open the MainMenu scene)";
        var root = canvas.transform;
        Undo.RegisterFullObjectHierarchyUndo(canvas, "Style main menu");

        // the backdrop shows through; a dark fade on the left keeps the menu readable
        var panel = Find(root, "MainMenuPanel");
        var panelImage = panel.GetComponent<Image>();
        panelImage.sprite = fade; panelImage.type = Image.Type.Simple; panelImage.color = new Color(0f, 0f, 0f, .9f);
        panelImage.raycastTarget = false;
        Stretch(panel, Vector2.zero, new Vector2(.62f, 1f));
        DisableLayout(panel);

        // title, top left, with a tagline under it
        var titlePanel = Find(panel, "TitlePanel");
        DisableLayout(titlePanel);
        titlePanel.GetComponent<Image>().color = Color.clear;
        Place(titlePanel, new Vector2(0f, 1f), new Vector2(120f, -80f), new Vector2(1100f, 260f));
        var title = Find(titlePanel, "GameTitle").GetComponent<TMP_Text>();
        Place(title.rectTransform, new Vector2(0f, 1f), Vector2.zero, new Vector2(1100f, 175f));
        title.font = display; title.fontSize = 150; title.enableAutoSizing = false;
        title.alignment = TextAlignmentOptions.TopLeft;
        title.color = Color.white;
        title.enableVertexGradient = true;
        title.colorGradient = new VertexGradient(new Color(1f, .55f, .22f), new Color(1f, .55f, .22f), new Color(.62f, .07f, .04f), new Color(.62f, .07f, .04f));
        var tagline = Text(titlePanel, "Tagline", new Vector2(8f, -178f), new Vector2(1000f, 44f), body, 25, Gold);
        tagline.text = "FIFTY DAYS  •  ONE ALTAR  •  FEED THE DEVIL";
        tagline.characterSpacing = 9; tagline.alpha = .8f;

        // the buttons: a left-aligned column of big text, no boxes
        var buttons = Find(panel, "ButtonContainer");
        buttons.GetComponent<Image>().color = Color.clear;
        Place(buttons, Vector2.zero, new Vector2(110f, 100f), new Vector2(520f, 4 * 76f)); // from the bottom, so short screens never clip it
        var column = buttons.GetComponent<VerticalLayoutGroup>();
        column.enabled = true; column.spacing = 12; column.padding = new RectOffset(0, 0, 0, 0);
        column.childAlignment = TextAnchor.UpperLeft;
        column.childControlWidth = column.childControlHeight = true;
        column.childForceExpandWidth = true; column.childForceExpandHeight = false;
        foreach (Transform b in buttons) MenuButton(b, 64f, 50f);

        // sub-screens take the whole screen: the controller hides the title while they're open
        var controller = Object.FindAnyObjectByType<NewGameMenuController>();
        if (controller != null)
        {
            Undo.RecordObject(controller, "Style");
            controller.menuTitle = titlePanel.gameObject;
            controller.bodyFont = body;
            EditorUtility.SetDirty(controller);
        }
        var screens = Find(root, "SaveGameScreens");
        foreach (var s in new[] { "NewGameScreen", "LoadGameScreen" }) StyleScreen(Find(screens, s));

        UseBodyMaterial(root);
        // edits to prefab instances (the buttons) only stick once recorded as overrides
        foreach (var c in canvas.GetComponentsInChildren<Component>(true))
            if (c != null && PrefabUtility.IsPartOfPrefabInstance(c)) PrefabUtility.RecordPrefabInstancePropertyModifications(c);
        EditorSceneManager.MarkSceneDirty(canvas.scene);
        return "main menu scene styled";
    }

    /// <summary>New Game / Load Game: a dark card with an ember frame, readable labels, themed buttons and inputs.</summary>
    static void StyleScreen(Transform screen)
    {
        foreach (var img in screen.GetComponentsInChildren<Image>(true))
        {
            string n = img.name;
            if (n == "Dimmer") img.color = new Color(.02f, .01f, .015f, .55f);
            else if (n == "PanelBorder" || n == "SaveListFrame" || n == "ConfirmationBorder") img.color = Rule;
            else if (n == "PanelSurface" || n == "ConfirmationSurface") img.color = Ink;
            else if (n == "SaveListViewport") img.color = new Color(.04f, .025f, .03f, .97f);
            else if (n == "SaveListScrollbar") img.color = new Color(.1f, .06f, .06f, .95f);
            else if (n == "Handle") img.color = EmberDeep;
            else if (n == "SaveNameInput") img.color = new Color(.035f, .02f, .025f, 1f);
            else if (n == "DeleteConfirmationPopup") img.color = new Color(.02f, .01f, .015f, .75f);
            else if (n.StartsWith("TrashCan")) img.color = n.Contains("Rib") ? Primary : Ivory;
        }
        foreach (var button in screen.GetComponentsInChildren<Button>(true))
        {
            string n = button.name;
            if (n.EndsWith("Card")) continue; // level cards are coloured by the controller
            bool primary = n.StartsWith("StartHarvest") || n.StartsWith("PlaySelected") || n.StartsWith("ConfirmDelete");
            bool danger = n.StartsWith("DeleteSelected");
            BoxButton(button, primary ? Primary : danger ? new Color(.32f, .09f, .07f, 1f) : Secondary);
        }
        foreach (var text in screen.GetComponentsInChildren<TMP_Text>(true))
        {
            string n = text.name;
            if (n == "SectionHeading") { text.font = display; text.color = Gold; text.fontSize = 46; }
            else if (text.GetComponentInParent<Button>(true) != null && n == "Label") { text.font = display; text.color = Ivory; }
            else if (n == "LevelSelectHeading" || n == "SaveNameLabel")
            {
                text.font = body; text.color = Gold; text.fontSize = 20; text.characterSpacing = 6;
                text.text = text.text.ToUpperInvariant(); text.fontStyle = FontStyles.Bold;
            }
            else if (n == "Placeholder") { text.font = body; text.color = Muted; text.fontStyle = FontStyles.Italic; }
            else if (n == "DeleteConfirmationText") { text.font = display; text.color = Ivory; }
            else { text.font = body; text.color = n == "Message" ? Muted : Ivory; }
        }
    }

    // ------------------------------------------------------------------ settings panel prefab

    static void StyleSettings(GameObject root)
    {
        var dim = Find(root.transform, "BackgroundDimmer");
        if (dim != null) dim.GetComponent<Image>().color = new Color(.02f, .01f, .015f, .62f);

        var title = Find(root.transform, "OptionsTitle")?.GetComponent<TMP_Text>();
        if (title != null) { title.font = display; title.color = Color.white; title.fontSize = 70; GradientText(title); }

        // Graphics is out for now (its tab and page are kept, switched off, for when it returns)
        var controller = root.GetComponent<OptionsMenuController>();
        var graphicsTab = Find(root.transform, "GraphicsTab");
        var graphicsPage = Find(root.transform, "GraphicsPage");
        if (graphicsTab != null) graphicsTab.gameObject.SetActive(false);
        if (graphicsPage != null) graphicsPage.gameObject.SetActive(false);
        if (controller != null)
        {
            controller.tabs = controller.tabs.Where(t => t != null && t.name != "GraphicsTab").ToArray();
            controller.tabImages = controller.tabImages.Where(t => t != null && t.name != "GraphicsTab").ToArray();
            controller.pages = controller.pages.Where(p => p != null && p.name != "GraphicsPage").ToArray();
            var so = new SerializedObject(controller);
            so.FindProperty("selectedTabColor").colorValue = EmberDeep;
            so.FindProperty("idleTabColor").colorValue = new Color(.09f, .055f, .055f, .94f);
            so.ApplyModifiedPropertiesWithoutUndo();
        }
        foreach (var tab in new[] { "AudioTab", "ControlsTab", "CreditsTab" })
        {
            var t = Find(root.transform, tab);
            if (t == null) continue;
            var img = t.GetComponent<Image>(); img.sprite = null;
            var label = t.GetComponentInChildren<TMP_Text>(true); label.font = display; label.fontSize = 30;
            var button = t.GetComponent<Button>(); var cb = button.colors;
            cb.normalColor = Color.white; cb.highlightedColor = new Color(1.25f, 1.15f, 1.1f); cb.pressedColor = new Color(.75f, .7f, .7f);
            cb.selectedColor = Color.white; cb.colorMultiplier = 1.4f; button.colors = cb;
        }

        var border = Find(root.transform, "SettingsCardBorder");
        if (border != null) { var i = border.GetComponent<Image>(); i.sprite = null; i.color = Rule; }
        var surface = Find(root.transform, "SettingsCardSurface");
        if (surface != null) { var i = surface.GetComponent<Image>(); i.sprite = null; i.color = Ink; }
        var heading = Find(root.transform, "SectionHeading")?.GetComponent<TMP_Text>();
        if (heading != null) { heading.font = display; heading.color = Gold; heading.fontSize = 42; }

        var pages = Find(root.transform, "SettingsPages");
        foreach (var text in pages.GetComponentsInChildren<TMP_Text>(true))
        {
            bool onButton = text.GetComponentInParent<Button>(true) != null;
            bool value = text.name.ToLowerInvariant().Contains("value");
            text.font = onButton && text.GetComponentInParent<KeybindRow>(true) == null ? display : body;
            if (text.name.EndsWith("Heading")) { text.font = display; text.color = Gold; }
            else if (onButton) text.color = text.GetComponentInParent<KeybindRow>(true) != null ? Gold : Ivory;
            else if (value) text.color = Gold;
            else if (text.name.Contains("Description")) text.color = new Color(Ivory.r, Ivory.g, Ivory.b, .85f);
            else text.color = Ivory;
            if (!onButton && !value && !text.name.EndsWith("Heading") && text.fontSize > 30) text.fontSize = 28;
        }
        foreach (var slider in pages.GetComponentsInChildren<Slider>(true)) StyleSlider(slider);

        // RectMask2D clipping draws the plain font as solid blocks here; a stencil Mask clips it properly
        var scroll = Find(root.transform, "KeybindScroll");
        if (scroll != null)
        {
            var rect = scroll.GetComponent<RectMask2D>(); if (rect != null) rect.enabled = false;
            var img = scroll.GetComponent<Image>() ?? scroll.gameObject.AddComponent<Image>(); img.color = Color.white; img.sprite = null;
            var mask = scroll.GetComponent<Mask>() ?? scroll.gameObject.AddComponent<Mask>(); mask.showMaskGraphic = false;
        }
        foreach (var bar in pages.GetComponentsInChildren<Scrollbar>(true))
        {
            var track = bar.GetComponent<Image>(); track.sprite = null; track.color = new Color(.09f, .055f, .055f, .95f);
            if (bar.handleRect != null) { var h = bar.handleRect.GetComponent<Image>(); h.sprite = null; h.color = EmberDeep; }
        }
        UseBodyMaterial(root.transform);
        foreach (var button in root.GetComponentsInChildren<Button>(true))
        {
            if (button.name.EndsWith("Tab")) continue;
            bool key = button.GetComponentInParent<KeybindRow>(true) != null;
            BoxButton(button, key ? new Color(.11f, .07f, .07f, 1f) : Secondary);
        }
    }

    static void StyleSlider(Slider slider)
    {
        foreach (var img in slider.GetComponentsInChildren<Image>(true))
        {
            string n = img.name;
            img.sprite = null;
            if (n == "Background")
            {
                img.color = new Color(.16f, .1f, .09f, 1f);
                var r = img.rectTransform; r.anchorMin = new Vector2(0f, .4f); r.anchorMax = new Vector2(1f, .6f); r.offsetMin = r.offsetMax = Vector2.zero;
            }
            else if (n == "Fill")
            {
                img.color = Ember;
                var area = img.rectTransform.parent as RectTransform;
                if (area != null) { area.anchorMin = new Vector2(0f, .4f); area.anchorMax = new Vector2(1f, .6f); area.offsetMin = new Vector2(0f, 0f); area.offsetMax = new Vector2(0f, 0f); }
                img.rectTransform.offsetMin = new Vector2(0f, 0f); img.rectTransform.offsetMax = new Vector2(0f, 0f);
            }
            else if (n == "Handle")
            {
                img.color = Gold;
                img.rectTransform.sizeDelta = new Vector2(18f, 0f);
            }
        }
    }

    // ------------------------------------------------------------------ pause menu prefab

    static void StylePause(GameObject root)
    {
        var dim = Find(root.transform, "Dimmer");
        if (dim != null) dim.GetComponent<Image>().color = new Color(.02f, .01f, .015f, .5f);
        var panel = Find(root.transform, "PausePanel");
        if (panel == null) return;
        var img = panel.GetComponent<Image>();
        img.sprite = fade; img.type = Image.Type.Simple; img.color = new Color(0f, 0f, 0f, .92f);
        Stretch(panel, Vector2.zero, new Vector2(.55f, 1f));
        var column = panel.GetComponent<VerticalLayoutGroup>();
        column.padding = new RectOffset(120, 0, 0, 0);
        column.spacing = 12;
        column.childAlignment = TextAnchor.MiddleLeft;
        column.childControlWidth = column.childControlHeight = false;
        column.childForceExpandWidth = column.childForceExpandHeight = false;
        var title = Find(panel, "Title")?.GetComponent<TMP_Text>();
        if (title != null)
        {
            title.font = display; title.fontSize = 96; title.alignment = TextAlignmentOptions.BottomLeft; title.color = Color.white;
            GradientText(title);
            title.rectTransform.sizeDelta = new Vector2(520f, 150f);
        }
        foreach (Transform b in panel)
            if (b.GetComponent<Button>() != null) { MenuButton(b, 64f, 48f); ((RectTransform)b).sizeDelta = new Vector2(480f, 64f); }
    }

    // ------------------------------------------------------------------ pieces

    /// <summary>A big text button with an ember bar and glow on hover (<see cref="MenuButtonStyle"/>).</summary>
    static void MenuButton(Transform t, float height, float fontSize)
    {
        var element = t.GetComponent<LayoutElement>() ?? t.gameObject.AddComponent<LayoutElement>();
        element.preferredHeight = height; element.minHeight = height;
        var img = t.GetComponent<Image>(); img.sprite = null; img.color = new Color(0f, 0f, 0f, 0f); // still catches the pointer
        var button = t.GetComponent<Button>(); button.transition = Selectable.Transition.None;
        var hover = t.GetComponent<HoverEvent>(); if (hover != null) hover.hoverScale = 1f; // the style animates instead (the event still plays the sound)

        var glow = Child(t, "Glow", true);
        glow.SetAsFirstSibling();
        glow.anchorMin = Vector2.zero; glow.anchorMax = Vector2.one; glow.offsetMin = Vector2.zero; glow.offsetMax = new Vector2(-40f, 0f);
        var glowImg = glow.GetComponent<Image>() ?? glow.gameObject.AddComponent<Image>();
        glowImg.sprite = fade; glowImg.color = new Color(Ember.r, Ember.g, Ember.b, 0f); glowImg.raycastTarget = false;

        var accent = Child(t, "Accent", true);
        accent.anchorMin = new Vector2(0f, .18f); accent.anchorMax = new Vector2(0f, .82f); accent.pivot = new Vector2(0f, .5f);
        accent.anchoredPosition = new Vector2(0f, 0f); accent.sizeDelta = new Vector2(5f, 0f);
        var accentImg = accent.GetComponent<Image>() ?? accent.gameObject.AddComponent<Image>();
        accentImg.sprite = null; accentImg.color = new Color(Ember.r, Ember.g, Ember.b, 0f); accentImg.raycastTarget = false;

        var label = t.GetComponentsInChildren<TMP_Text>(true).First();
        var lr = label.rectTransform;
        lr.anchorMin = Vector2.zero; lr.anchorMax = Vector2.one; lr.offsetMin = new Vector2(26f, 0f); lr.offsetMax = Vector2.zero;
        label.font = display; label.fontSize = fontSize; label.enableAutoSizing = false;
        label.alignment = TextAlignmentOptions.MidlineLeft; label.color = Ivory; label.raycastTarget = false;
        label.textWrappingMode = TextWrappingModes.NoWrap;

        var style = t.GetComponent<MenuButtonStyle>() ?? t.gameObject.AddComponent<MenuButtonStyle>();
        style.label = label; style.accent = accentImg; style.glow = glowImg;
        style.idleText = Ivory; style.hoverText = new Color(1f, .58f, .28f);
    }

    /// <summary>A boxed button (dialogs, settings): flat colour that brightens on hover and dims when pressed.</summary>
    static void BoxButton(Button button, Color color)
    {
        var img = button.targetGraphic as Image ?? button.GetComponent<Image>();
        if (img != null) { img.sprite = null; img.color = color; }
        button.transition = Selectable.Transition.ColorTint;
        var cb = button.colors;
        cb.normalColor = new Color(.85f, .85f, .85f); cb.highlightedColor = new Color(1f, 1f, 1f); cb.selectedColor = new Color(.92f, .92f, .92f);
        cb.pressedColor = new Color(.65f, .62f, .6f); cb.disabledColor = new Color(.5f, .5f, .5f, .6f); cb.colorMultiplier = 1.35f; cb.fadeDuration = .08f;
        button.colors = cb;
    }

    static void GradientText(TMP_Text text)
    {
        text.enableVertexGradient = true;
        text.colorGradient = new VertexGradient(new Color(1f, .62f, .3f), new Color(1f, .62f, .3f), new Color(.7f, .1f, .05f), new Color(.7f, .1f, .05f));
    }

    static TMP_Text Text(Transform parent, string name, Vector2 pos, Vector2 size, TMP_FontAsset font, float fontSize, Color color)
    {
        var rect = Child(parent, name, false);
        Place(rect, new Vector2(0f, 1f), pos, size);
        var text = rect.GetComponent<TextMeshProUGUI>() ?? rect.gameObject.AddComponent<TextMeshProUGUI>();
        text.font = font; text.fontSize = fontSize; text.color = color; text.raycastTarget = false;
        text.alignment = TextAlignmentOptions.TopLeft; text.textWrappingMode = TextWrappingModes.NoWrap;
        return text;
    }

    static RectTransform Child(Transform parent, string name, bool ignoreLayout)
    {
        var existing = parent.Find(name);
        RectTransform rect = existing != null ? (RectTransform)existing : (RectTransform)new GameObject(name, typeof(RectTransform)).transform;
        if (existing == null)
        {
            rect.SetParent(parent, false);
            Undo.RegisterCreatedObjectUndo(rect.gameObject, "Style menu");
        }
        if (ignoreLayout) (rect.GetComponent<LayoutElement>() ?? rect.gameObject.AddComponent<LayoutElement>()).ignoreLayout = true;
        return rect;
    }

    static void Place(Transform t, Vector2 anchor, Vector2 pos, Vector2 size)
    {
        var r = (RectTransform)t;
        r.anchorMin = r.anchorMax = r.pivot = anchor;
        r.anchoredPosition = pos; r.sizeDelta = size;
    }

    static void Stretch(Transform t, Vector2 min, Vector2 max)
    {
        var r = (RectTransform)t;
        r.anchorMin = min; r.anchorMax = max; r.pivot = new Vector2(.5f, .5f);
        r.offsetMin = r.offsetMax = Vector2.zero;
    }

    static void DisableLayout(Transform t)
    {
        var layout = t.GetComponent<LayoutGroup>();
        if (layout != null) layout.enabled = false;
    }

    static Transform Find(Transform root, string name) =>
        root.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == name);

    static string StylePrefab(string path, System.Action<GameObject> style)
    {
        var root = PrefabUtility.LoadPrefabContents(path);
        try
        {
            style(root);
            PrefabUtility.SaveAsPrefabAsset(root, path);
        }
        finally { PrefabUtility.UnloadPrefabContents(root); }
        return path + " styled";
    }

    /// <summary>
    /// The plain font's own material uses TMP's mobile shader, which draws solid blocks inside a RectMask2D
    /// (the keybind list); this copy uses the full SDF shader.
    /// </summary>
    static Material BodyMaterial()
    {
        var mat = AssetDatabase.LoadAssetAtPath<Material>(BodyMaterialPath);
        if (mat == null)
        {
            mat = new Material(body.material) { name = "LiberationSans Menu" };
            AssetDatabase.CreateAsset(mat, BodyMaterialPath);
        }
        var shader = Shader.Find("TextMeshPro/Distance Field");
        if (shader != null && mat.shader != shader) mat.shader = shader;
        mat.SetTexture("_MainTex", body.atlasTexture);
        EditorUtility.SetDirty(mat);
        return mat;
    }

    /// <summary>Points every plain-font text under root at <see cref="bodyMaterial"/>.</summary>
    static void UseBodyMaterial(Transform root)
    {
        foreach (var text in root.GetComponentsInChildren<TMP_Text>(true))
            if (text.font == body) text.fontSharedMaterial = bodyMaterial;
    }

    /// <summary>A horizontal fade sprite: opaque at the left edge, clear at the right.</summary>
    static Sprite FadeSprite()
    {
        if (!AssetDatabase.IsValidFolder(Folder)) AssetDatabase.CreateFolder("Assets/UI/MainMenu", "Backdrop");
        if (AssetDatabase.LoadAssetAtPath<Sprite>(FadePath) == null)
        {
            var tex = new Texture2D(256, 4, TextureFormat.RGBA32, false);
            for (int x = 0; x < 256; x++)
            {
                float t = x / 255f;
                float a = 1f - t * t * (3f - 2f * t);
                for (int y = 0; y < 4; y++) tex.SetPixel(x, y, new Color(1f, 1f, 1f, a));
            }
            File.WriteAllBytes(FadePath, tex.EncodeToPNG());
            Object.DestroyImmediate(tex);
            AssetDatabase.ImportAsset(FadePath);
            var importer = (TextureImporter)AssetImporter.GetAtPath(FadePath);
            importer.textureType = TextureImporterType.Sprite;
            importer.spriteImportMode = SpriteImportMode.Single;
            importer.wrapMode = TextureWrapMode.Clamp;
            importer.alphaIsTransparency = true;
            importer.mipmapEnabled = false;
            importer.SaveAndReimport();
        }
        return AssetDatabase.LoadAssetAtPath<Sprite>(FadePath);
    }
}
