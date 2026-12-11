using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// Tools ▸ Devils Harvest ▸ Build Casino Lights: dresses the Gambling Den like a casino (see <see cref="CasinoLights"/>).
///   - strings of marquee bulbs between tall masts beside the den's lampposts, two strung high across the den;
///   - a "DEVIL'S LUCK" neon sign with a bulb border, a gateway over the path in (where the coin trail ends);
///   - the roulette table scaled up to <see cref="TableScale"/>.
/// Running it again replaces the "Casino Lights" object it made; nothing else in the den is touched.
/// </summary>
public static class CasinoLightsBuilder
{
    private const string Root = "Assets/Environment/Gambling/Lights";
    private const string DenPath = "Island Places/Gambling Den (Reserved Area)";
    public const float TableScale = 1.3f;

    private static readonly Color[] Palette =
    {
        new Color(1f, .72f, .22f),   // gold
        new Color(1f, .12f, .1f),    // red
        new Color(1f, .9f, .72f),    // warm white
    };

    [MenuItem("Tools/Devils Harvest/Build Casino Lights")]
    private static void Menu() => Debug.Log(Build());

    public static string Build()
    {
        var den = GameObject.Find(DenPath);
        if (den == null) return "CasinoLightsBuilder: '" + DenPath + "' not found (open DevilsHarvest_Island).";
        var table = den.GetComponentInChildren<RouletteTable>();
        if (table == null) return "CasinoLightsBuilder: no Roulette Table in the den.";
        var terrain = Terrain.activeTerrain;
        if (terrain == null) return "CasinoLightsBuilder: no terrain.";
        var log = new System.Text.StringBuilder();
        if (!AssetDatabase.IsValidFolder(Root)) AssetDatabase.CreateFolder("Assets/Environment/Gambling", "Lights");

        // ---- the table, bigger
        Undo.RecordObject(table.transform, "Scale roulette table");
        table.transform.localScale = Vector3.one * TableScale;
        log.Append("roulette table scale " + TableScale + "\n");

        // ---- replace what we built before
        var old = den.transform.Find("Casino Lights");
        if (old != null) Undo.DestroyObjectImmediate(old.gameObject);
        var root = new GameObject("Casino Lights");
        Undo.RegisterCreatedObjectUndo(root, "Build casino lights");
        root.transform.SetParent(den.transform, false);
        root.transform.position = table.transform.position;

        // ---- assets
        var bulbMesh = BulbMesh();
        var on = new Material[Palette.Length];
        var off = new Material[Palette.Length];
        for (int i = 0; i < Palette.Length; i++)
        {
            on[i] = Lit(Root + "/Bulb " + i + " On.mat", Palette[i], Palette[i] * 4.5f);
            off[i] = Lit(Root + "/Bulb " + i + " Off.mat", Palette[i] * .35f, Palette[i] * .12f);
        }
        var wire = Lit(Root + "/Wire.mat", new Color(.05f, .045f, .04f), Color.black);
        var wood = Lit(Root + "/Sign Wood.mat", new Color(.16f, .07f, .05f), Color.black);

        var bulbs = new List<Renderer>();
        var colours = new List<int>();
        Vector3 centre = table.transform.position;

        // ---- lampposts: where the strings hang from
        var posts = den.GetComponentsInChildren<Light>()
            .Where(l => l.transform.parent == den.transform && l.name == "Light" && l.transform.position.y > centre.y + 2.5f)
            .Select(l => l.transform.position)
            .OrderBy(p => Mathf.Atan2(p.z - centre.z, p.x - centre.x))
            .ToList();
        if (posts.Count < 3) return log.Append("CasinoLightsBuilder: found only " + posts.Count + " lamppost lights in the den.").ToString();
        // a tall wooden mast beside each lamppost carries the strings well above head height
        var strings = new GameObject("Bulb Strings").transform;
        strings.SetParent(root.transform, false);
        var tops = new List<Vector3>();
        foreach (var head in posts)
        {
            var outward = (Flat(head) - Flat(centre)).normalized;
            var foot = Flat(head) + outward * .35f;
            foot.y = Ground(terrain, foot);
            var mast = Box(strings, "String Mast", Vector3.zero, new Vector3(.1f, MastHeight, .1f), wood, true);
            mast.transform.position = foot + Vector3.up * MastHeight * .5f;
            tops.Add(foot + Vector3.up * (MastHeight - .2f) - outward * .06f);
        }
        int bulbIndex = 0;
        for (int i = 0; i < tops.Count; i++)
            String(strings, tops[i], tops[(i + 1) % tops.Count], .45f, bulbMesh, on, wire, bulbs, colours, ref bulbIndex, terrain);
        // two strung across the den, high over the table
        var cross = new List<(int a, int b, float miss)>();
        for (int i = 0; i < tops.Count; i++)
        for (int j = i + 2; j < tops.Count; j++)
        {
            if (i == 0 && j == tops.Count - 1) continue; // neighbours
            cross.Add((i, j, Miss(tops[i], tops[j], centre)));
        }
        var spans = cross.OrderBy(c => c.miss).Take(2).ToList();
        foreach (var (a, b, _) in spans)
            String(strings, tops[a], tops[b], .6f, bulbMesh, on, wire, bulbs, colours, ref bulbIndex, terrain);
        log.Append(posts.Count + " masts, " + (posts.Count + spans.Count) + " bulb strings\n");

        // ---- the sign: a gateway over the way in, where the trail of dropped coins reaches the den, so it's one of
        // the first things you see. The words face whoever walks in along the trail.
        Entrance(centre, out Vector3 signAt, out Vector3 inward);
        signAt.y = Ground(terrain, signAt);
        var sign = new GameObject("Devil's Luck Sign").transform;
        sign.SetParent(root.transform, false);
        sign.position = signAt;
        sign.rotation = Quaternion.LookRotation(inward); // the lettering (on the -z face) reads to people arriving
        const float boardY = 3.15f, boardW = SignWidth, boardH = 1.05f;
        foreach (float x in new[] { -boardW * .5f + .1f, boardW * .5f - .1f })
            Box(sign, "Post", new Vector3(x, 1.85f, 0f), new Vector3(.14f, 3.7f, .14f), wood, true);
        Box(sign, "Board", new Vector3(0f, boardY, 0f), new Vector3(boardW, boardH, .1f), wood, false);

        var font = Resources.Load<TMP_FontAsset>("Fonts & Materials/FontdinerSwanky-Regular SDF");
        var neonOn = TextMat(Root + "/Neon On.mat", font, new Color(4.5f, .35f, .28f), new Color(1f, .15f, .1f, .55f));
        var neonDim = TextMat(Root + "/Neon Dim.mat", font, new Color(.45f, .05f, .05f), new Color(.3f, .02f, .02f, .1f));
        var goldText = TextMat(Root + "/Sign Gold.mat", font, new Color(2.2f, 1.5f, .45f), new Color(0f, 0f, 0f, 0f));
        var title = Text(sign, "Neon", "DEVIL'S LUCK", font, neonOn, new Vector3(0f, boardY + .1f, -.07f), new Vector2(boardW - .4f, .7f), 6.5f);
        Text(sign, "Tagline", "ROULETTE  ·  WAGER YOUR HARVEST", font, goldText, new Vector3(0f, boardY - .32f, -.07f), new Vector2(boardW - .4f, .25f), 1.9f);

        // bulb border round the board
        var border = new List<Vector3>();
        float bw = boardW * .5f + .02f, bh = boardH * .5f + .02f;
        for (float x = -bw; x <= bw + .001f; x += .3f) { border.Add(new Vector3(x, bh, 0f)); }
        for (float y = bh - .3f; y >= -bh - .001f; y -= .3f) { border.Add(new Vector3(bw, y, 0f)); }
        for (float x = bw - .3f; x >= -bw - .001f; x -= .3f) { border.Add(new Vector3(x, -bh, 0f)); }
        for (float y = -bh + .3f; y <= bh - .29f; y += .3f) { border.Add(new Vector3(-bw, y, 0f)); }
        foreach (var p in border)
        {
            var b = Bulb(sign, sign.TransformPoint(new Vector3(p.x, boardY + p.y, -.07f)), bulbMesh, on[0], .075f);
            bulbs.Add(b);
            colours.Add(bulbIndex++ % 2 == 0 ? 0 : 2);
        }
        var neonLight = new GameObject("Neon Glow", typeof(Light)).GetComponent<Light>();
        neonLight.transform.SetParent(sign, false);
        neonLight.transform.localPosition = new Vector3(0f, boardY, -1.1f);
        neonLight.type = LightType.Point;
        neonLight.color = new Color(1f, .18f, .14f);
        neonLight.range = 7f;
        neonLight.intensity = 2.4f;
        neonLight.shadows = LightShadows.None;

        // (No coloured point lights: this project's URP lights each object with at most 4 extra lights, and the den
        // already has its lampposts; more would push the table lamp off the felt. The bulbs carry the colour.)
        var accentColours = new Color[0];
        var accents = new List<Light>();

        // ---- glow: post-processing is off in this game, so each bulb gets a soft additive halo instead
        // (one particle system, a particle per bulb, coloured by the chase)
        var haloMat = AssetDatabase.LoadAssetAtPath<Material>(Root + "/Bulb Halo.mat");
        if (haloMat == null)
        {
            haloMat = new Material(Shader.Find("Universal Render Pipeline/Particles/Unlit"));
            AssetDatabase.CreateAsset(haloMat, Root + "/Bulb Halo.mat");
        }
        haloMat.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/Environment/Bogs/Materials/Soft Puff.png"));
        haloMat.SetColor("_BaseColor", Color.white);
        haloMat.SetFloat("_Surface", 1f);
        haloMat.SetFloat("_Blend", 2f); // additive
        haloMat.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
        haloMat.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.One);
        haloMat.SetFloat("_ZWrite", 0f);
        haloMat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        haloMat.SetOverrideTag("RenderType", "Transparent");
        haloMat.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent + 10;
        EditorUtility.SetDirty(haloMat);
        var halos = new GameObject("Bulb Halos", typeof(ParticleSystem)).GetComponent<ParticleSystem>();
        halos.transform.SetParent(root.transform, false);
        halos.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        var haloMain = halos.main;
        haloMain.loop = false;
        haloMain.playOnAwake = true;
        haloMain.duration = 1f;
        haloMain.startLifetime = 1e6f;
        haloMain.startSpeed = 0f;
        haloMain.simulationSpace = ParticleSystemSimulationSpace.World;
        haloMain.maxParticles = 512;
        var haloEmission = halos.emission;
        haloEmission.enabled = false;
        var haloShape = halos.shape;
        haloShape.enabled = false;
        var haloRenderer = halos.GetComponent<ParticleSystemRenderer>();
        haloRenderer.sharedMaterial = haloMat;
        haloRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        haloRenderer.receiveShadows = false;

        // ---- the controller
        var lights = root.AddComponent<CasinoLights>();
        lights.table = table;
        lights.bulbs = bulbs.ToArray();
        lights.bulbColours = colours.ToArray();
        lights.onMaterials = on;
        lights.offMaterials = off;
        lights.goldColour = 0;
        lights.redColour = 1;
        lights.tableLamp = null; // no lamp over the table
        lights.accents = accents.ToArray();
        lights.accentColours = accentColours;
        lights.neon = title;
        lights.neonOn = neonOn;
        lights.neonDim = neonDim;
        lights.neonLight = neonLight;
        lights.halos = halos;

        AssetDatabase.SaveAssets();
        EditorSceneManager.MarkSceneDirty(den.scene);
        log.Append(bulbs.Count + " bulbs, sign at " + signAt.ToString("0.0") + " facing " + (-inward).ToString("0.00"));
        return log.ToString();
    }

    private static Vector3 Flat(Vector3 v) => new Vector3(v.x, 0f, v.z);

    private const float MastHeight = 5.8f, SignWidth = 3.6f;

    private static float Gap(Vector3 from, Vector3 dir) =>
        Physics.Raycast(from, dir, out var hit, 10f, ~0, QueryTriggerInteraction.Ignore) ? hit.distance : 10f;

    /// <summary>
    /// Where players walk in: the dropped-coin trail (Gambling Den Hints) ends at the den's mouth. The sign stands
    /// just past its last coin, across the path. Falls back to the den's south side.
    /// </summary>
    private static void Entrance(Vector3 centre, out Vector3 at, out Vector3 inward)
    {
        var hints = GameObject.Find("Island Places/Gambling Den Hints");
        var coins = hints != null
            ? hints.GetComponentsInChildren<Transform>().Where(t => t.name.StartsWith("Dropped Coin")).Select(t => t.position)
                .Where(p => (Flat(p) - Flat(centre)).magnitude > 12f).OrderBy(p => (Flat(p) - Flat(centre)).sqrMagnitude).ToList()
            : new List<Vector3>();
        if (coins.Count >= 2)
        {
            var along = (Flat(coins[0]) - Flat(coins[Mathf.Min(4, coins.Count - 1)])).normalized;
            var toDen = (Flat(centre) - Flat(coins[0])).normalized;
            inward = (along + toDen).normalized;
            at = Flat(coins[0]) + toDen * 1.5f;
            // the coin trail runs down a narrow canyon: step on in until it's wide enough for the board (the sign then
            // stands at the canyon mouth, framed by the rock as you come out of it)
            var side = Vector3.Cross(Vector3.up, inward);
            for (float step = 0f; step <= 8f; step += .25f)
            {
                var probe = at + inward * step;
                probe.y = Terrain.activeTerrain.SampleHeight(probe) + Terrain.activeTerrain.transform.position.y + 1.5f;
                float left = Gap(probe, -side), right = Gap(probe, side);
                if (left + right < SignWidth + 2.5f) continue;
                at = probe + side * ((right - left) * .5f) * (left + right < 20f ? 1f : 0f); // centred in the gap
                at.y = 0f;
                at += inward * .5f;
                return;
            }
            return;
        }
        inward = Vector3.forward;
        at = Flat(centre) + Vector3.back * 14f;
    }
    private static float Ground(Terrain t, Vector3 p) => t.SampleHeight(p) + t.transform.position.y;

    /// <summary>Where a string ties on: just under the lamp head, a little toward the middle.</summary>
    private static Vector3 Anchor(Vector3 lampHead, Vector3 centre, float up) =>
        lampHead + Vector3.up * up + (Flat(centre) - Flat(lampHead)).normalized * .25f;

    /// <summary>How far a straight line between two posts passes from a point (flat).</summary>
    private static float Miss(Vector3 a, Vector3 b, Vector3 p)
    {
        Vector3 ab = Flat(b - a), ap = Flat(p - a);
        float t = Mathf.Clamp01(Vector3.Dot(ap, ab) / ab.sqrMagnitude);
        return (ap - ab * t).magnitude;
    }

    /// <summary>A sagging wire with bulbs along it. Returns the wire's height where it passes closest to the den's middle.</summary>
    private static float String(Transform parent, Vector3 a, Vector3 b, float sag, Mesh bulbMesh, Material[] on, Material wire,
        List<Renderer> bulbs, List<int> colours, ref int index, Terrain terrain)
    {
        const int segments = 24;
        var points = new Vector3[segments + 1];
        for (int i = 0; i <= segments; i++)
        {
            float t = i / (float)segments;
            points[i] = Vector3.Lerp(a, b, t) + Vector3.down * sag * 4f * t * (1f - t);
        }
        var go = new GameObject("String");
        go.transform.SetParent(parent, false);
        Line(go.transform, "Wire", points, .016f, wire);
        float length = Vector3.Distance(a, b);
        int count = Mathf.Max(2, Mathf.FloorToInt(length / .55f));
        for (int i = 1; i < count; i++)
        {
            float t = i / (float)count;
            var p = Vector3.Lerp(a, b, t) + Vector3.down * (sag * 4f * t * (1f - t) + .07f);
            int colour = index % 3;
            bulbs.Add(Bulb(go.transform, p, bulbMesh, on[colour], .11f));
            colours.Add(colour);
            index++;
        }
        return Mathf.Min(a.y, b.y) - sag; // the low point, near the middle
    }

    private static Renderer Bulb(Transform parent, Vector3 at, Mesh mesh, Material material, float size)
    {
        var go = new GameObject("Bulb", typeof(MeshFilter), typeof(MeshRenderer));
        go.transform.SetParent(parent, true);
        go.transform.position = at;
        go.transform.localScale = Vector3.one * size / Mathf.Max(.0001f, parent.lossyScale.x);
        go.GetComponent<MeshFilter>().sharedMesh = mesh;
        var r = go.GetComponent<MeshRenderer>();
        r.sharedMaterial = material;
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        r.receiveShadows = false;
        return r;
    }

    private static void Line(Transform parent, string name, Vector3[] points, float width, Material material)
    {
        var go = new GameObject(name, typeof(LineRenderer));
        go.transform.SetParent(parent, false);
        var line = go.GetComponent<LineRenderer>();
        line.useWorldSpace = true;
        line.positionCount = points.Length;
        line.SetPositions(points);
        line.startWidth = line.endWidth = width;
        line.sharedMaterial = material;
        line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        line.receiveShadows = false;
        line.numCapVertices = 0;
    }

    private static GameObject Box(Transform parent, string name, Vector3 local, Vector3 size, Material material, bool collider)
    {
        var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
        go.name = name;
        if (!collider) Object.DestroyImmediate(go.GetComponent<Collider>());
        go.transform.SetParent(parent, false);
        go.transform.localPosition = local;
        go.transform.localScale = size;
        go.GetComponent<MeshRenderer>().sharedMaterial = material;
        return go;
    }

    private static TMP_Text Text(Transform parent, string name, string words, TMP_FontAsset font, Material material, Vector3 local, Vector2 size, float fontSize)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(TextMeshPro));
        go.transform.SetParent(parent, false);
        var rect = (RectTransform)go.transform;
        rect.localPosition = local;
        rect.sizeDelta = size;
        var text = go.GetComponent<TextMeshPro>();
        if (font != null) text.font = font;
        text.text = words;
        text.fontSize = fontSize;
        text.enableAutoSizing = true;
        text.fontSizeMin = 1f;
        text.fontSizeMax = fontSize;
        text.alignment = TextAlignmentOptions.Center;
        text.color = Color.white;
        if (material != null) text.fontSharedMaterial = material;
        return text;
    }

    private static Material TextMat(string path, TMP_FontAsset font, Color face, Color glow)
    {
        if (font == null) return null;
        var material = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (material == null)
        {
            material = new Material(font.material);
            AssetDatabase.CreateAsset(material, path);
        }
        material.CopyPropertiesFromMaterial(font.material);
        material.SetColor("_FaceColor", face);
        if (glow.a > 0f)
        {
            material.EnableKeyword("GLOW_ON");
            material.SetColor("_GlowColor", glow);
            material.SetFloat("_GlowOffset", 0f);
            material.SetFloat("_GlowInner", .1f);
            material.SetFloat("_GlowOuter", .55f);
            material.SetFloat("_GlowPower", .75f);
        }
        else material.DisableKeyword("GLOW_ON");
        EditorUtility.SetDirty(material);
        return material;
    }

    private static Material Lit(string path, Color colour, Color emission, float smoothness = .35f)
    {
        var shader = Shader.Find("Universal Render Pipeline/Lit");
        var material = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (material == null)
        {
            material = new Material(shader);
            AssetDatabase.CreateAsset(material, path);
        }
        material.SetColor("_BaseColor", colour);
        material.SetFloat("_Smoothness", smoothness);
        bool emits = emission.maxColorComponent > 0f;
        material.SetColor("_EmissionColor", emits ? emission : Color.black);
        material.SetKeyword(new UnityEngine.Rendering.LocalKeyword(material.shader, "_EMISSION"), emits); // (a plain EnableKeyword didn't stick)
        material.globalIlluminationFlags = emits ? MaterialGlobalIlluminationFlags.RealtimeEmissive : MaterialGlobalIlluminationFlags.EmissiveIsBlack;
        EditorUtility.SetDirty(material);
        return material;
    }

    /// <summary>A small low-poly sphere for the bulbs (the built-in sphere is ~800 triangles each).</summary>
    private static Mesh BulbMesh()
    {
        string path = Root + "/Bulb.asset";
        var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(path);
        if (mesh != null) return mesh;
        const int rings = 5, segments = 8;
        var verts = new List<Vector3>();
        var tris = new List<int>();
        for (int r = 0; r <= rings; r++)
        {
            float v = Mathf.PI * r / rings;
            for (int s = 0; s <= segments; s++)
            {
                float u = Mathf.PI * 2f * s / segments;
                verts.Add(new Vector3(Mathf.Sin(v) * Mathf.Cos(u), Mathf.Cos(v), Mathf.Sin(v) * Mathf.Sin(u)) * .5f);
            }
        }
        for (int r = 0; r < rings; r++)
        for (int s = 0; s < segments; s++)
        {
            int a = r * (segments + 1) + s, b = a + segments + 1;
            tris.AddRange(new[] { a, a + 1, b, a + 1, b + 1, b });
        }
        mesh = new Mesh { name = "Bulb" };
        mesh.SetVertices(verts);
        mesh.SetTriangles(tris, 0);
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
        AssetDatabase.CreateAsset(mesh, path);
        return mesh;
    }
}
