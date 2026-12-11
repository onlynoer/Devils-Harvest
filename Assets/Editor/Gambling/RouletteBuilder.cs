using System.Collections.Generic;
using System.IO;
using TMPro;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Builds the Devil's Roulette: the wheel and bowl meshes, painted textures, materials, sounds and the table prefab
/// (Assets/Environment/Gambling/Roulette Table.prefab): bodies are thrown onto the felt and bets placed with the
/// red / black / green buttons on the rail, under a floating label.
/// Tools ▸ Devils Harvest ▸ Build Roulette Table. Re-running rebuilds them in place (GUIDs kept).
/// </summary>
public static class RouletteBuilder
{
    private const string Folder = "Assets/Environment/Gambling";
    private const string AudioFolder = Folder + "/Audio";
    public const string PrefabPath = Folder + "/Roulette Table.prefab";
    private const string OldViewPath = "Assets/UI/Resources/UI Screens/Roulette.prefab";
    private const string FontPath = "Fonts & Materials/FontdinerSwanky-Regular SDF";
    private const int Rate = 44100;

    [MenuItem("Tools/Devils Harvest/Build Roulette Table")]
    public static void Build()
    {
        if (!AssetDatabase.IsValidFolder(Folder)) AssetDatabase.CreateFolder("Assets/Environment", "Gambling");
        if (!AssetDatabase.IsValidFolder(AudioFolder)) AssetDatabase.CreateFolder(Folder, "Audio");

        var wood = Mat("Roulette Wood", new Color(.33f, .17f, .08f), .55f);
        var darkWood = Mat("Roulette Dark Wood", new Color(.16f, .075f, .035f), .6f);
        var leather = Mat("Roulette Rail Leather", new Color(.12f, .03f, .025f), .45f);
        var gold = Mat("Roulette Gold", new Color(1f, .74f, .3f), .8f, 1f);
        var ivory = Mat("Roulette Ball", new Color(.97f, .95f, .9f), .92f);
        var face = Mat("Roulette Wheel Face", Color.white, .6f);
        face.SetTexture("_BaseMap", Texture("Roulette Wheel Face", WheelFace(1024), 1024, 1024));
        var felt = Mat("Roulette Felt", Color.white, .08f);
        felt.SetTexture("_BaseMap", Texture("Roulette Felt Layout", FeltLayout(out int feltW, out int feltH), feltW, feltH));
        var chipColours = new[] { new Color(.75f, .1f, .08f), new Color(.08f, .08f, .09f), new Color(.92f, .9f, .85f), new Color(.1f, .35f, .7f), new Color(.1f, .5f, .2f) };
        var chips = new Material[chipColours.Length];
        for (int i = 0; i < chips.Length; i++) chips[i] = Mat("Roulette Chip " + (i + 1), chipColours[i], .5f);

        var head = HeadMesh();
        var bowl = BowlMesh();
        var roll = Sound("Roulette Roll", RollSound());
        var drop = Sound("Roulette Drop", DropSound());
        var win = Sound("Roulette Win", WinSound());
        var lose = Sound("Roulette Lose", LoseSound());
        var click = Sound("Roulette Button", ButtonSound());
        var font = Resources.Load<TMP_FontAsset>(FontPath);
        var red = Mat("Roulette Button Red", new Color(.8f, .08f, .06f), .75f);
        var black = Mat("Roulette Button Black", new Color(.06f, .06f, .07f), .8f);
        var green = Mat("Roulette Button Green", new Color(.06f, .55f, .2f), .75f);

        // ------------------------------------------------------------------ table (long side along X; players stand on the -Z side)
        const float length = 2.8f, depth = 1.4f, top = .86f;
        var root = new GameObject("Roulette Table");
        try
        {
            var collider = root.AddComponent<BoxCollider>();
            collider.center = new Vector3(0f, top / 2f, 0f); // up to the felt: thrown bodies land on it
            collider.size = new Vector3(length, top, depth);

            // frame, apron, legs
            Part(root.transform, "Table Body", PrimitiveType.Cube, new Vector3(0f, top - .07f, 0f), new Vector3(length, .14f, depth), wood);
            Part(root.transform, "Apron", PrimitiveType.Cube, new Vector3(0f, top - .17f, 0f), new Vector3(length - .2f, .08f, depth - .2f), darkWood);
            for (int x = -1; x <= 1; x += 2)
            for (int z = -1; z <= 1; z += 2)
            {
                var at = new Vector3(x * (length / 2f - .2f), (top - .2f) / 2f, z * (depth / 2f - .18f));
                Part(root.transform, "Leg", PrimitiveType.Cube, at, new Vector3(.11f, top - .2f, .11f), darkWood);
                Part(root.transform, "Foot", PrimitiveType.Cube, new Vector3(at.x, .03f, at.z), new Vector3(.15f, .06f, .15f), darkWood);
            }
            Part(root.transform, "Stretcher", PrimitiveType.Cube, new Vector3(0f, .18f, 0f), new Vector3(length - .4f, .06f, .06f), darkWood);

            // felt with the betting layout printed on it
            var feltTop = GameObject.CreatePrimitive(PrimitiveType.Quad);
            feltTop.name = "Felt";
            Object.DestroyImmediate(feltTop.GetComponent<Collider>());
            feltTop.transform.SetParent(root.transform, false);
            feltTop.transform.localPosition = new Vector3(0f, top + .001f, 0f);
            feltTop.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            feltTop.transform.localScale = new Vector3(FeltSize.x, FeltSize.y, 1f);
            feltTop.GetComponent<MeshRenderer>().sharedMaterial = felt;

            // padded rail round the edge, with a gold bead inside it
            float rail = .1f;
            Part(root.transform, "Rail Front", PrimitiveType.Cube, new Vector3(0f, top + .035f, -depth / 2f + rail / 2f), new Vector3(length, .07f, rail), leather);
            Part(root.transform, "Rail Back", PrimitiveType.Cube, new Vector3(0f, top + .035f, depth / 2f - rail / 2f), new Vector3(length, .07f, rail), leather);
            Part(root.transform, "Rail Left", PrimitiveType.Cube, new Vector3(-length / 2f + rail / 2f, top + .035f, 0f), new Vector3(rail, .07f, depth - rail * 2f), leather);
            Part(root.transform, "Rail Right", PrimitiveType.Cube, new Vector3(length / 2f - rail / 2f, top + .035f, 0f), new Vector3(rail, .07f, depth - rail * 2f), leather);
            // the far and end rails' colliders stand taller than the rails, so bodies thrown onto the felt don't skid off
            // (not the front rail: that's the player's side, and the bet buttons sit on it)
            root.transform.Find("Rail Front").gameObject.AddComponent<BoxCollider>();
            foreach (string side in new[] { "Rail Back", "Rail Left", "Rail Right" })
            {
                var wall = root.transform.Find(side).gameObject.AddComponent<BoxCollider>();
                wall.center = new Vector3(0f, 1.25f, 0f);
                wall.size = new Vector3(1f, 3.5f, 1f);
            }
            Part(root.transform, "Bead Front", PrimitiveType.Cube, new Vector3(0f, top + .006f, -depth / 2f + rail + .005f), new Vector3(length - rail * 2f, .012f, .01f), gold);
            Part(root.transform, "Bead Back", PrimitiveType.Cube, new Vector3(0f, top + .006f, depth / 2f - rail - .005f), new Vector3(length - rail * 2f, .012f, .01f), gold);

            // the wheel: a fixed wooden bowl (track and deflectors) round the turning head
            var pivot = new GameObject("Wheel Pivot").transform;
            pivot.SetParent(root.transform, false);
            pivot.localPosition = new Vector3(WheelX, top + .07f, 0f);
            var bowlObject = new GameObject("Bowl", typeof(MeshFilter), typeof(MeshRenderer));
            bowlObject.transform.SetParent(pivot, false);
            bowlObject.GetComponent<MeshFilter>().sharedMesh = bowl;
            bowlObject.GetComponent<MeshRenderer>().sharedMaterials = new[] { darkWood, wood, gold };
            var bowlCollider = bowlObject.AddComponent<BoxCollider>(); // bodies slide off the wheel, not into it
            bowlCollider.center = new Vector3(0f, .03f, 0f);
            bowlCollider.size = new Vector3(1.1f, .26f, 1.1f);
            for (int d = 0; d < 8; d++)
            {
                float a = (d + .5f) * 45f;
                var diamond = Part(bowlObject.transform, "Deflector", PrimitiveType.Cube,
                    Quaternion.Euler(0f, a, 0f) * Vector3.forward * .395f + Vector3.up * .03f, new Vector3(.012f, .01f, .03f), gold);
                diamond.transform.localRotation = Quaternion.Euler(-22f, a, 0f);
            }

            var wheel = new GameObject("Wheel", typeof(MeshFilter), typeof(MeshRenderer));
            wheel.transform.SetParent(pivot, false);
            wheel.GetComponent<MeshFilter>().sharedMesh = head;
            wheel.GetComponent<MeshRenderer>().sharedMaterials = new[] { face, gold };
            // the turret: a gold spindle with four arms
            Part(wheel.transform, "Turret", PrimitiveType.Cylinder, new Vector3(0f, .07f, 0f), new Vector3(.05f, .03f, .05f), gold);
            Part(wheel.transform, "Turret Cap", PrimitiveType.Sphere, new Vector3(0f, .105f, 0f), Vector3.one * .03f, gold);
            for (int arm = 0; arm < 4; arm++)
            {
                var bar = Part(wheel.transform, "Turret Arm", PrimitiveType.Cube, new Vector3(0f, .09f, 0f), new Vector3(.008f, .008f, .15f), gold);
                bar.transform.localRotation = Quaternion.Euler(0f, arm * 45f, 0f);
            }
            var ball = Part(pivot, "Ball", PrimitiveType.Sphere, Vector3.zero, Vector3.one * .032f, ivory);

            // a few stacks of chips on the layout
            var random = new System.Random(5);
            Vector3[] stacks = { new Vector3(.25f, 0f, .02f), new Vector3(.62f, 0f, .2f), new Vector3(.95f, 0f, -.15f), new Vector3(.4f, 0f, -.3f), new Vector3(1.15f, 0f, .38f) };
            foreach (var at in stacks)
            {
                int height = 3 + random.Next(6);
                var colour = chips[random.Next(chips.Length)];
                for (int c = 0; c < height; c++)
                    Part(root.transform, "Chip", PrimitiveType.Cylinder,
                        new Vector3(at.x + (float)(random.NextDouble() - .5) * .004f, top + .004f + c * .0075f, at.z), new Vector3(.04f, .0035f, .04f), colour);
            }

            var light = new GameObject("Table Lamp", typeof(Light)).GetComponent<Light>();
            light.transform.SetParent(root.transform, false);
            light.transform.localPosition = new Vector3(0f, 2.3f, 0f);
            light.type = LightType.Point;
            light.color = new Color(1f, .6f, .35f);
            light.range = 5.5f;
            light.intensity = 2.2f;
            light.shadows = LightShadows.None;

            // the betting console on the front rail: red, black and green buttons
            float consoleX = .55f, consoleZ = -depth / 2f + rail / 2f - .01f, consoleTop = top + .13f;
            Part(root.transform, "Button Console", PrimitiveType.Cube, new Vector3(consoleX, top + .1f, consoleZ), new Vector3(.6f, .06f, .15f), darkWood);
            Part(root.transform, "Button Console Trim", PrimitiveType.Cube, new Vector3(consoleX, top + .07f, consoleZ), new Vector3(.62f, .012f, .16f), gold);
            var buttons = new List<RouletteBetButton>();
            var colours = new[] { RouletteWheel.Pocket.Red, RouletteWheel.Pocket.Black, RouletteWheel.Pocket.Green };
            var capMaterials = new[] { red, black, green };
            for (int b = 0; b < 3; b++)
            {
                float x = consoleX + (b - 1) * .19f;
                var button = new GameObject("Bet " + colours[b]);
                button.transform.SetParent(root.transform, false);
                button.transform.localPosition = new Vector3(x, consoleTop, consoleZ);
                var hit = button.AddComponent<BoxCollider>();
                hit.center = new Vector3(0f, .025f, 0f);
                hit.size = new Vector3(.15f, .07f, .15f);
                Part(button.transform, "Ring", PrimitiveType.Cylinder, new Vector3(0f, .003f, 0f), new Vector3(.12f, .003f, .12f), gold);
                var cap = Part(button.transform, "Cap", PrimitiveType.Cylinder, new Vector3(0f, .016f, 0f), new Vector3(.095f, .012f, .095f), capMaterials[b]);
                var bet = button.AddComponent<RouletteBetButton>();
                bet.colour = colours[b];
                bet.cap = cap.transform;
                buttons.Add(bet);
                WorldText(root.transform, "Label " + colours[b], new Vector3(x, top + .1f, consoleZ - .076f), Quaternion.identity, .32f, new Vector2(.18f, .06f),
                    colours[b].ToString().ToUpper() + " x" + RouletteWheel.Payout(colours[b]), new Color(1f, .86f, .55f), font);
            }

            // the floating label over the betting layout
            var label = WorldText(root.transform, "Bet Label", new Vector3(consoleX, top + 1.3f, .1f), Quaternion.identity, 1.1f, new Vector2(3f, .6f),
                "Devil's Roulette", new Color(1f, .93f, .8f), font);

            var spinner = root.AddComponent<RouletteWheel>();
            spinner.wheel = wheel.transform;
            spinner.ball = ball.transform;
            spinner.rollAudio = Voice(root, .85f, 14f);
            spinner.rollClip = roll;
            spinner.dropClip = drop;

            var table = root.AddComponent<RouletteTable>();
            table.wheel = spinner;
            table.winSting = win;
            table.loseSting = lose;
            table.stingAudio = Voice(root, .3f, 25f);
            table.buttonClick = click;
            table.label = label;
            table.feltCentre = new Vector3(0f, top, 0f);
            table.feltHalfSize = new Vector2(length / 2f - rail, depth / 2f - rail);
            table.wheelClearance = .6f;
            foreach (var bet in buttons) bet.table = table;

            PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
        }
        finally { Object.DestroyImmediate(root); }

        // earlier versions' assets, replaced by the ones above (the on-screen panel is gone: betting happens on the table)
        foreach (string old in new[] { Folder + "/Roulette Wheel.asset", Folder + "/Roulette Red.mat", Folder + "/Roulette Black.mat",
                                       Folder + "/Roulette Green.mat", Folder + "/Roulette Track.mat", OldViewPath })
            if (AssetDatabase.LoadMainAssetAtPath(old) != null) AssetDatabase.MoveAssetToTrash(old);

        AssetDatabase.SaveAssets();
        Debug.Log("Built " + PrefabPath);
    }

    private const float WheelX = -.72f;
    private static readonly Vector2 FeltSize = new Vector2(2.6f, 1.2f);

    private static TMP_Text WorldText(Transform parent, string name, Vector3 at, Quaternion rotation, float size, Vector2 box, string text, Color colour, TMP_FontAsset font)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(TextMeshPro));
        go.transform.SetParent(parent, false);
        go.transform.localPosition = at;
        go.transform.localRotation = rotation;
        var label = go.GetComponent<TextMeshPro>();
        if (font != null) label.font = font;
        label.text = text;
        label.fontSize = size;
        label.color = colour;
        label.alignment = TextAlignmentOptions.Center;
        label.textWrappingMode = TextWrappingModes.NoWrap;
        label.rectTransform.sizeDelta = box;
        return label;
    }

    private static AudioSource Voice(GameObject on, float spatial, float range)
    {
        var source = on.AddComponent<AudioSource>();
        source.playOnAwake = false;
        source.spatialBlend = spatial;
        source.rolloffMode = AudioRolloffMode.Linear;
        source.minDistance = 2f;
        source.maxDistance = range;
        return source;
    }

    private static GameObject Part(Transform parent, string name, PrimitiveType shape, Vector3 at, Vector3 scale, Material material)
    {
        var go = GameObject.CreatePrimitive(shape);
        go.name = name;
        Object.DestroyImmediate(go.GetComponent<Collider>()); // the table's one box collider is enough
        go.transform.SetParent(parent, false);
        go.transform.localPosition = at;
        go.transform.localScale = scale;
        go.GetComponent<MeshRenderer>().sharedMaterial = material;
        return go;
    }

    private static Material Mat(string name, Color colour, float smoothness, float metallic = 0f)
    {
        string path = Folder + "/" + name + ".mat";
        var material = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (material == null)
        {
            material = new Material(Shader.Find("Universal Render Pipeline/Lit"));
            AssetDatabase.CreateAsset(material, path);
        }
        material.SetColor("_BaseColor", colour);
        material.SetFloat("_Smoothness", smoothness);
        material.SetFloat("_Metallic", metallic);
        EditorUtility.SetDirty(material);
        return material;
    }

    private static Texture2D Texture(string name, Color32[] pixels, int width, int height)
    {
        string path = Folder + "/" + name + ".png";
        var texture = new Texture2D(width, height, TextureFormat.RGBA32, false);
        texture.SetPixels32(pixels);
        texture.Apply();
        File.WriteAllBytes(path, texture.EncodeToPNG());
        Object.DestroyImmediate(texture);
        AssetDatabase.ImportAsset(path);
        var importer = (TextureImporter)AssetImporter.GetAtPath(path);
        importer.anisoLevel = 8;
        importer.wrapMode = TextureWrapMode.Clamp;
        importer.SaveAndReimport();
        return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
    }

    // ================================================================================================ meshes

    private const float HeadRadius = .36f, RingInner = .29f, PocketInner = .2f, PocketDepth = .012f, ConeTop = .05f, ConeInner = .065f;

    private static Vector3 P(float radius, float angle, float y) =>
        new Vector3(radius * Mathf.Sin(angle * Mathf.Deg2Rad), y, radius * Mathf.Cos(angle * Mathf.Deg2Rad));

    private sealed class Builder
    {
        public readonly List<Vector3> vertices = new List<Vector3>();
        public readonly List<Vector2> uvs = new List<Vector2>();
        public readonly List<int>[] tris;
        public Builder(int submeshes) { tris = new List<int>[submeshes]; for (int i = 0; i < submeshes; i++) tris[i] = new List<int>(); }

        /// <summary>A quad a-b-c-d (clockwise seen from the side it faces). UVs: planar from above over the head.</summary>
        public void Quad(int submesh, Vector3 a, Vector3 b, Vector3 c, Vector3 d)
        {
            int n = vertices.Count;
            foreach (var v in new[] { a, b, c, d })
            {
                vertices.Add(v);
                uvs.Add(new Vector2(.5f + v.x / (2f * HeadRadius), .5f + v.z / (2f * HeadRadius)));
            }
            tris[submesh].AddRange(new[] { n, n + 1, n + 2, n, n + 2, n + 3 });
        }

        public Mesh Save(string name)
        {
            string path = Folder + "/" + name + ".asset";
            var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (mesh == null) { mesh = new Mesh { name = name }; AssetDatabase.CreateAsset(mesh, path); }
            mesh.Clear();
            mesh.SetVertices(vertices);
            mesh.SetUVs(0, uvs);
            mesh.subMeshCount = tris.Length;
            for (int i = 0; i < tris.Length; i++) mesh.SetTriangles(tris[i], i);
            mesh.RecalculateNormals();
            mesh.RecalculateTangents();
            mesh.RecalculateBounds();
            EditorUtility.SetDirty(mesh);
            return mesh;
        }
    }

    /// <summary>
    /// The turning head (submesh 0 painted face, 1 gold): the numbered ring, the pockets sunk below it with gold frets
    /// between them, and a wooden cone rising to the turret.
    /// </summary>
    private static Mesh HeadMesh()
    {
        var m = new Builder(2);
        int count = RouletteWheel.Numbers.Length;
        float step = RouletteWheel.Step;
        const int sub = 3;
        for (int p = 0; p < count; p++)
        {
            float from = RouletteWheel.PocketAngle(p) - step / 2f;
            for (int s = 0; s < sub; s++)
            {
                float a0 = from + step * s / sub, a1 = from + step * (s + 1) / sub;
                m.Quad(0, P(RingInner, a0, 0f), P(HeadRadius, a0, 0f), P(HeadRadius, a1, 0f), P(RingInner, a1, 0f));                  // number ring
                m.Quad(0, P(RingInner, a0, -PocketDepth), P(RingInner, a0, 0f), P(RingInner, a1, 0f), P(RingInner, a1, -PocketDepth)); // step down into the pockets
                m.Quad(0, P(PocketInner, a0, -PocketDepth), P(RingInner, a0, -PocketDepth), P(RingInner, a1, -PocketDepth), P(PocketInner, a1, -PocketDepth)); // pocket floor
            }
            // the fret on this pocket's leading edge: a thin gold wall with a top
            const float half = .45f, height = .006f;
            float r0 = PocketInner, r1 = RingInner;
            Vector3 A(float r, float side, float y) => P(r, from + side * half, y);
            m.Quad(1, A(r0, -1, height), A(r1, -1, height), A(r1, 1, height), A(r0, 1, height));
            m.Quad(1, A(r0, -1, -PocketDepth), A(r1, -1, -PocketDepth), A(r1, -1, height), A(r0, -1, height));
            m.Quad(1, A(r1, 1, -PocketDepth), A(r0, 1, -PocketDepth), A(r0, 1, height), A(r1, 1, height));
        }
        // the cone, from the pockets' inner edge up to the turret
        for (int s = 0; s < 72; s++)
        {
            float a0 = s * 5f, a1 = (s + 1) * 5f;
            m.Quad(0, P(ConeInner, a0, ConeTop), P(PocketInner, a0, -PocketDepth), P(PocketInner, a1, -PocketDepth), P(ConeInner, a1, ConeTop));
            m.Quad(1, P(0f, a0, ConeTop), P(ConeInner, a0, ConeTop), P(ConeInner, a1, ConeTop), P(0f, a1, ConeTop));
        }
        return m.Save("Roulette Wheel Head");
    }

    /// <summary>
    /// The fixed bowl round the head (submesh 0 dark wood, 1 the polished track, 2 gold): the ball track sloping up
    /// from the head's rim, a gold lip, a flat wooden rim and the outer wall down to the table.
    /// </summary>
    private static Mesh BowlMesh()
    {
        var m = new Builder(3);
        const float trackOuter = .47f, lip = .48f, rim = .55f, trackTop = .045f, bottom = -.075f;
        for (int s = 0; s < 96; s++)
        {
            float a0 = s * 3.75f, a1 = (s + 1) * 3.75f;
            m.Quad(1, P(HeadRadius + .002f, a0, -.002f), P(trackOuter, a0, trackTop), P(trackOuter, a1, trackTop), P(HeadRadius + .002f, a1, -.002f));
            m.Quad(2, P(trackOuter, a0, trackTop), P(lip, a0, trackTop + .004f), P(lip, a1, trackTop + .004f), P(trackOuter, a1, trackTop));
            m.Quad(0, P(lip, a0, trackTop + .004f), P(rim, a0, trackTop + .004f), P(rim, a1, trackTop + .004f), P(lip, a1, trackTop + .004f));
            m.Quad(0, P(rim, a1, bottom), P(rim, a1, trackTop + .004f), P(rim, a0, trackTop + .004f), P(rim, a0, bottom));
        }
        return m.Save("Roulette Bowl");
    }

    // ================================================================================================ painted textures

    private static readonly Dictionary<char, string[]> Glyphs = new Dictionary<char, string[]>
    {
        { '0', new[] { "01110", "10001", "10011", "10101", "11001", "10001", "01110" } },
        { '1', new[] { "00100", "01100", "00100", "00100", "00100", "00100", "01110" } },
        { '2', new[] { "01110", "10001", "00001", "00010", "00100", "01000", "11111" } },
        { '3', new[] { "11110", "00001", "00001", "01110", "00001", "00001", "11110" } },
        { '4', new[] { "00010", "00110", "01010", "10010", "11111", "00010", "00010" } },
        { '5', new[] { "11111", "10000", "11110", "00001", "00001", "10001", "01110" } },
        { '6', new[] { "00110", "01000", "10000", "11110", "10001", "10001", "01110" } },
        { '7', new[] { "11111", "00001", "00010", "00100", "01000", "01000", "01000" } },
        { '8', new[] { "01110", "10001", "10001", "01110", "10001", "10001", "01110" } },
        { '9', new[] { "01110", "10001", "10001", "01111", "00001", "00010", "01100" } },
        { '-', new[] { "00000", "00000", "00000", "11111", "00000", "00000", "00000" } },
        { 'T', new[] { "11111", "00100", "00100", "00100", "00100", "00100", "00100" } },
        { 'O', new[] { "01110", "10001", "10001", "10001", "10001", "10001", "01110" } },
        { 'S', new[] { "01111", "10000", "10000", "01110", "00001", "00001", "11110" } },
        { 'N', new[] { "10001", "11001", "10101", "10011", "10001", "10001", "10001" } },
        { 'D', new[] { "11110", "10001", "10001", "10001", "10001", "10001", "11110" } },
        { 'R', new[] { "11110", "10001", "10001", "11110", "10100", "10010", "10001" } },
        { 'E', new[] { "11111", "10000", "10000", "11110", "10000", "10000", "11111" } },
        { 'V', new[] { "10001", "10001", "10001", "10001", "10001", "01010", "00100" } },
    };

    /// <summary>Whether text drawn in a box is "ink" at (u, v) in 0–1 box coordinates (v up). Glyphs 5x7 with 1-cell gaps.</summary>
    private static bool Ink(string text, float u, float v)
    {
        if (u < 0f || u >= 1f || v < 0f || v >= 1f) return false;
        int columns = text.Length * 6 - 1;
        int column = Mathf.FloorToInt(u * columns), row = 6 - Mathf.FloorToInt(v * 7f);
        int glyph = column / 6, inGlyph = column % 6;
        if (inGlyph == 5 || !Glyphs.TryGetValue(text[glyph], out var rows)) return false;
        return rows[row][inGlyph] == '1';
    }

    private static readonly Color32 Red = new Color32(170, 22, 18, 255), Black = new Color32(18, 16, 16, 255), Green = new Color32(16, 110, 48, 255);
    private static readonly Color32 Gold = new Color32(232, 184, 82, 255), White = new Color32(244, 238, 226, 255);
    private static readonly Color32 WoodLight = new Color32(120, 62, 28, 255), WoodDark = new Color32(70, 34, 14, 255);

    private static Color32 PocketColour(int pocket)
    {
        var colour = RouletteWheel.Pockets[pocket];
        return colour == RouletteWheel.Pocket.Red ? Red : colour == RouletteWheel.Pocket.Green ? Green : Black;
    }

    /// <summary>
    /// The head's painted face, seen from above (matches the head mesh's planar UVs): numbers on the outer ring
    /// (read from outside the wheel), coloured pockets, gold lines, and turned wood on the cone.
    /// </summary>
    private static Color32[] WheelFace(int size)
    {
        var pixels = new Color32[size * size];
        float step = RouletteWheel.Step;
        for (int y = 0; y < size; y++)
        for (int x = 0; x < size; x++)
        {
            float px = ((x + .5f) / size * 2f - 1f) * HeadRadius, pz = ((y + .5f) / size * 2f - 1f) * HeadRadius;
            float r = Mathf.Sqrt(px * px + pz * pz);
            float angle = Mathf.Atan2(px, pz) * Mathf.Rad2Deg;
            int pocket = RouletteWheel.PocketAt(angle);
            float offset = Mathf.DeltaAngle(RouletteWheel.PocketAngle(pocket), angle);           // degrees from the pocket's centre
            Color32 c;
            if (r > HeadRadius - .006f) c = Gold;                                                 // outer gold edge
            else if (r >= RingInner)
            {
                bool line = Mathf.Abs(Mathf.Abs(offset) - step / 2f) * Mathf.Deg2Rad * r < .0015f || r < RingInner + .003f;
                c = line ? Gold : PocketColour(pocket);
                // the number, upright for someone looking in from outside: its top towards the centre
                float glyphCentre = (RingInner + HeadRadius) / 2f + .002f, glyphHeight = .036f;
                string number = RouletteWheel.Numbers[pocket].ToString();
                float width = glyphHeight * (number.Length * 6 - 1) / 7f * .8f;
                float along = -offset * Mathf.Deg2Rad * r;                                       // left to right, seen from outside
                float u = (along + width / 2f) / width, v = (glyphCentre + glyphHeight / 2f - r) / glyphHeight;
                if (Ink(number, u, v)) c = White;
            }
            else if (r >= PocketInner)
            {
                var colour = PocketColour(pocket);
                float shade = .72f + .28f * Mathf.InverseLerp(PocketInner, RingInner, r);        // darker deep in the pocket
                c = new Color32((byte)(colour.r * shade), (byte)(colour.g * shade), (byte)(colour.b * shade), 255);
            }
            else
            {
                float grain = .5f + .5f * Mathf.Sin(r * 420f + Mathf.Sin(angle * .2f) * 2f);
                c = Color32.Lerp(WoodDark, WoodLight, grain * .6f + .2f);
                if (Mathf.Abs(r - .13f) < .003f || Mathf.Abs(r - .17f) < .002f) c = Gold;           // inlaid rings
            }
            pixels[y * size + x] = c;
        }
        return pixels;
    }

    /// <summary>
    /// The felt (the whole table top, seen from above, +Z up the image): the number grid with 0, the columns'
    /// "2 TO 1", the dozens and the even-money bets (red and black diamonds), in white lines on green.
    /// </summary>
    private static Color32[] FeltLayout(out int width, out int height)
    {
        const float pxPerM = 800f;
        width = Mathf.RoundToInt(FeltSize.x * pxPerM);
        height = Mathf.RoundToInt(FeltSize.y * pxPerM);
        var pixels = new Color32[width * height];
        var feltA = new Color32(18, 92, 46, 255);
        var feltB = new Color32(14, 78, 39, 255);
        var noise = new System.Random(3);
        for (int i = 0; i < pixels.Length; i++) pixels[i] = Color32.Lerp(feltA, feltB, (float)noise.NextDouble() * .5f);

        int w = width, h = height;
        Color32[] px = pixels;
        // felt coordinates in metres: x along the table (0 at the centre), z across it
        Vector2Int Pix(float x, float z) => new Vector2Int(Mathf.RoundToInt((x / FeltSize.x + .5f) * w), Mathf.RoundToInt((z / FeltSize.y + .5f) * h));
        void Fill(float x0, float z0, float x1, float z1, Color32 colour)
        {
            var a = Pix(Mathf.Min(x0, x1), Mathf.Min(z0, z1)); var b = Pix(Mathf.Max(x0, x1), Mathf.Max(z0, z1));
            for (int y = Mathf.Max(0, a.y); y < Mathf.Min(h, b.y); y++)
            for (int x = Mathf.Max(0, a.x); x < Mathf.Min(w, b.x); x++) px[y * w + x] = colour;
        }
        void Box(float x0, float z0, float x1, float z1, Color32? fill = null)
        {
            if (fill.HasValue) Fill(x0, z0, x1, z1, fill.Value);
            const float t = .004f;
            Fill(x0, z0, x1, z0 + t, White); Fill(x0, z1 - t, x1, z1, White);
            Fill(x0, z0, x0 + t, z1, White); Fill(x1 - t, z0, x1, z1, White);
        }
        void Write(string text, float cx, float cz, float textHeight, Color32 colour)
        {
            float textWidth = textHeight * (text.Length * 6 - 1) / 7f;
            var a = Pix(cx - textWidth / 2f, cz - textHeight / 2f); var b = Pix(cx + textWidth / 2f, cz + textHeight / 2f);
            for (int y = Mathf.Max(0, a.y); y < Mathf.Min(h, b.y); y++)
            for (int x = Mathf.Max(0, a.x); x < Mathf.Min(w, b.x); x++)
                if (Ink(text, (x - a.x + .5f) / (b.x - a.x), (y - a.y + .5f) / (b.y - a.y))) px[y * w + x] = colour;
        }
        void Diamond(float cx, float cz, float halfW, float halfH, Color32 colour)
        {
            var a = Pix(cx - halfW, cz - halfH); var b = Pix(cx + halfW, cz + halfH);
            float mx = (a.x + b.x) / 2f, my = (a.y + b.y) / 2f, rx = (b.x - a.x) / 2f, ry = (b.y - a.y) / 2f;
            for (int y = a.y; y < b.y; y++)
            for (int x = a.x; x < b.x; x++)
            {
                float d = Mathf.Abs(x - mx) / rx + Mathf.Abs(y - my) / ry;
                if (d <= 1f && x >= 0 && x < w && y >= 0 && y < h) px[y * w + x] = d > .9f ? White : colour;
            }
        }

        // the grid: 0, then twelve columns of three numbers, then "2 TO 1"
        const float cell = .085f, row = .12f, gridLeft = -.04f, gridTop = .36f;
        Box(gridLeft - .09f, gridTop - row * 3f, gridLeft, gridTop, Green);
        Write("0", gridLeft - .045f, gridTop - row * 1.5f, .055f, White);
        for (int c = 0; c < 12; c++)
        for (int r = 0; r < 3; r++)
        {
            int number = c * 3 + (3 - r);
            float x0 = gridLeft + c * cell, z1 = gridTop - r * row;
            Box(x0, z1 - row, x0 + cell, z1, RouletteWheel.ColourOf(number) == RouletteWheel.Pocket.Red ? Red : Black);
            Write(number.ToString(), x0 + cell / 2f, z1 - row / 2f, .04f, White);
        }
        float right = gridLeft + cell * 12f;
        for (int r = 0; r < 3; r++)
        {
            Box(right, gridTop - (r + 1) * row, right + .11f, gridTop - r * row);
            Write("2 TO 1", right + .055f, gridTop - (r + .5f) * row, .018f, White);
        }
        // dozens
        float dz = gridTop - row * 3f;
        string[] dozens = { "1ST 12", "2ND 12", "3RD 12" };
        for (int d = 0; d < 3; d++)
        {
            Box(gridLeft + d * cell * 4f, dz - .09f, gridLeft + (d + 1) * cell * 4f, dz);
            Write(dozens[d], gridLeft + (d + .5f) * cell * 4f, dz - .045f, .032f, White);
        }
        // even-money bets
        float oz = dz - .09f;
        string[] outside = { "1-18", "EVEN", "", "", "ODD", "19-36" };
        for (int o = 0; o < 6; o++)
        {
            float x0 = gridLeft + o * cell * 2f;
            Box(x0, oz - .09f, x0 + cell * 2f, oz);
            if (o == 2) Diamond(x0 + cell, oz - .045f, .05f, .03f, Red);
            else if (o == 3) Diamond(x0 + cell, oz - .045f, .05f, .03f, Black);
            else Write(outside[o], x0 + cell, oz - .045f, .03f, White);
        }
        // a gold ring on the felt round the wheel's foot
        var centre = Pix(WheelX, 0f);
        float ringPx = .585f / FeltSize.x * w;
        for (int y = 0; y < h; y++)
        for (int x = 0; x < w; x++)
        {
            float d = Mathf.Sqrt((x - centre.x) * (x - centre.x) + (y - centre.y) * (y - centre.y));
            if (Mathf.Abs(d - ringPx) < 3f) px[y * w + x] = Gold;
        }
        return pixels;
    }

    // ================================================================================================ sounds

    private static AudioClip Sound(string name, float[] samples)
    {
        string path = AudioFolder + "/" + name + ".wav";
        using (var stream = new FileStream(path, FileMode.Create))
        using (var writer = new BinaryWriter(stream))
        {
            int bytes = samples.Length * 2;
            writer.Write(System.Text.Encoding.ASCII.GetBytes("RIFF")); writer.Write(36 + bytes);
            writer.Write(System.Text.Encoding.ASCII.GetBytes("WAVEfmt ")); writer.Write(16);
            writer.Write((short)1); writer.Write((short)1); writer.Write(Rate); writer.Write(Rate * 2);
            writer.Write((short)2); writer.Write((short)16);
            writer.Write(System.Text.Encoding.ASCII.GetBytes("data")); writer.Write(bytes);
            float peak = 0f;
            foreach (float v in samples) peak = Mathf.Max(peak, Mathf.Abs(v));
            float gain = peak > 0f ? .85f / peak : 1f;
            foreach (float v in samples) writer.Write((short)Mathf.RoundToInt(Mathf.Clamp(v * gain, -1f, 1f) * short.MaxValue));
        }
        AssetDatabase.ImportAsset(path);
        return AssetDatabase.LoadAssetAtPath<AudioClip>(path);
    }

    private static readonly System.Random Noise = new System.Random(77);
    private static float N() => (float)Noise.NextDouble() * 2f - 1f;

    /// <summary>A short wooden/ivory click.</summary>
    private static void Click(float[] into, int at, float amp, float tone)
    {
        float low = 0f;
        for (int s = 0; s < 900 && at + s < into.Length; s++)
        {
            float t = s / (float)Rate;
            float n = N(); low += .35f * (n - low);
            into[(at + s) % into.Length] += ((n - low) * .6f + Mathf.Sin(2f * Mathf.PI * tone * t) * .5f) * amp * Mathf.Exp(-t * 900f);
        }
    }

    /// <summary>A bet button pressed: a chunky click and a low thunk.</summary>
    private static float[] ButtonSound()
    {
        var samples = new float[(int)(Rate * .35f)];
        Click(samples, 0, 1f, 650f);
        Click(samples, (int)(Rate * .05f), .5f, 1100f);
        Tone(samples, 0f, 130f, .3f, .5f, 22f);
        return samples;
    }

    /// <summary>The ball rattling round the track (loops).</summary>
    private static float[] RollSound()
    {
        var samples = new float[Rate * 2];
        float rumble = 0f;
        for (int i = 0; i < samples.Length; i++) { rumble += .004f * (N() - rumble); samples[i] = rumble * 2.5f; }
        for (int at = 0; at < samples.Length - 900; at += Rate / 28 + Noise.Next(-300, 300))
            Click(samples, at, .25f + (float)Noise.NextDouble() * .35f, 2400f + Noise.Next(0, 1400));
        return samples;
    }

    /// <summary>The ball dropping into a pocket: a few clacks, closer and quieter.</summary>
    private static float[] DropSound()
    {
        var samples = new float[(int)(Rate * .7f)];
        float[] times = { 0f, .13f, .23f, .3f, .35f, .385f };
        for (int i = 0; i < times.Length; i++) Click(samples, (int)(times[i] * Rate), 1f - i * .15f, 1800f);
        return samples;
    }

    private static void Tone(float[] into, float start, float hz, float seconds, float amp, float decay)
    {
        int from = (int)(start * Rate);
        for (int s = 0; s < seconds * Rate && from + s < into.Length; s++)
        {
            float t = s / (float)Rate;
            float env = Mathf.Min(1f, t * 300f) * Mathf.Exp(-t * decay);
            into[from + s] += (Mathf.Sin(2f * Mathf.PI * hz * t) + .3f * Mathf.Sin(4f * Mathf.PI * hz * t) * Mathf.Exp(-t * 6f)) * env * amp;
        }
    }

    private static float Hz(int midi) => 440f * Mathf.Pow(2f, (midi - 69) / 12f);

    /// <summary>A win: a bright arpeggio and a shower of coins.</summary>
    private static float[] WinSound()
    {
        var samples = new float[(int)(Rate * 2.2f)];
        int[] notes = { 72, 76, 79, 84, 88 };
        for (int i = 0; i < notes.Length; i++) Tone(samples, i * .08f, Hz(notes[i]), 1.6f, .3f, 3f);
        Tone(samples, .4f, Hz(84), 1.6f, .25f, 2f); Tone(samples, .4f, Hz(76), 1.6f, .2f, 2f);
        for (int i = 0; i < 26; i++) Click(samples, (int)((.3f + Noise.NextDouble() * 1.1f) * Rate), .35f, 4200f + Noise.Next(0, 2500));
        return samples;
    }

    /// <summary>A loss: a sour, sinking "wah wah".</summary>
    private static float[] LoseSound()
    {
        var samples = new float[(int)(Rate * 2.2f)];
        float phase = 0f;
        float[] starts = { 0f, .45f, .9f };
        int[] notes = { 55, 54, 50 };
        for (int k = 0; k < 3; k++)
        {
            int from = (int)(starts[k] * Rate), length = (int)((k == 2 ? 1.2f : .42f) * Rate);
            for (int s = 0; s < length && from + s < samples.Length; s++)
            {
                float t = s / (float)Rate;
                float bend = k == 2 ? Mathf.Pow(2f, -t * .8f / 12f * 3f) : 1f;  // the last note sags
                phase += Hz(notes[k]) * bend / Rate;
                float saw = 2f * (phase - Mathf.Floor(phase)) - 1f;
                float wah = .5f + .5f * Mathf.Sin(2f * Mathf.PI * 3f * t);
                float env = Mathf.Min(1f, t * 40f) * (k == 2 ? Mathf.Exp(-t * 1.5f) : 1f - t / .42f * .3f);
                samples[from + s] += (Mathf.Sin(2f * Mathf.PI * phase) * .7f + saw * .25f * wah) * env * .5f;
            }
        }
        return samples;
    }
}
