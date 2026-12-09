using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using L = NewIslandLayout;
using B = NewIslandTerrainBuilder;

/// <summary>
/// Trees, bushes and grass for the new island, as terrain trees and GPU-instanced terrain details (cheap to draw).
/// Each Synty source model is baked into a single-mesh prefab with a trunk capsule (a cheap collider that also carves
/// the NavMesh) under Environment/Prefabs/New Island Foliage, so the terrain can use it and it no longer depends on
/// the asset pack's prefabs.
/// </summary>
public static class NewIslandFoliageBuilder
{
    public const string PrefabFolder = "Assets/Environment/Prefabs/New Island Foliage";
    public const string MeshFolder = "Assets/Environment/Meshes/New Island Foliage";
    public const string MaterialFolder = "Assets/Environment/Materials/New Island";
    const string Adv = "Assets/Environment/Synty/PolygonAdventure/Prefabs/Environments/";
    const string Kn = "Assets/Environment/Synty/PolygonKnights/Prefabs/Environments/";

    enum T { Broadleaf, Pine, TallPine, Birch, Twisted, Dead, Charred, Palm, Bush, Tropical }

    class Proto { public T kind; public string source; public float trunk; public bool collider; public Material material; public int index = -1; }

    public static string Build()
    {
        var data = AssetDatabase.LoadAssetAtPath<TerrainData>(B.DataPath);
        if (data == null) return "no terrain data; build the terrain first";
        B.EnsureFolder("Assets/Environment/Prefabs", "New Island Foliage");
        B.EnsureFolder("Assets/Environment/Meshes", "New Island Foliage");
        B.EnsureFolder("Assets/Environment/Materials", "New Island");

        var atlas = SyntyPaths.Load<Material>("Assets/Environment/Synty/PolygonAdventure/Materials/PolyAdventureMaterial_01.mat");
        if (atlas == null) atlas = SyntyPaths.Load<GameObject>(Adv + "SM_Env_Tree_01.prefab").GetComponentInChildren<Renderer>().sharedMaterial;
        atlas.enableInstancing = true;
        EditorUtility.SetDirty(atlas);
        Material charred = TintedCopy(atlas, "Charred Foliage", new Color(.22f, .19f, .18f));
        Material deadGrass = TintedCopy(atlas, "Withered Foliage", new Color(.62f, .5f, .36f));
        Material meadowGrass = TintedCopy(atlas, "Meadow Foliage", new Color(.74f, .98f, .56f));

        float[,] heights = HeightsOf(data);
        float[,] trailDist = B.TrailDistanceCache ?? TrailDistanceFromScratch();

        // ---- trees
        var protos = new List<Proto>
        {
            new Proto { kind = T.Broadleaf, source = Adv + "SM_Env_Tree_01.prefab", trunk = .28f, collider = true },
            new Proto { kind = T.Broadleaf, source = Adv + "SM_Env_Tree_03.prefab", trunk = .28f, collider = true },
            new Proto { kind = T.Broadleaf, source = Adv + "SM_Env_Tree_05.prefab", trunk = .3f, collider = true },
            new Proto { kind = T.Broadleaf, source = Adv + "SM_Env_Tree_08.prefab", trunk = .28f, collider = true },
            new Proto { kind = T.Pine, source = Adv + "SM_Env_TreePine_01.prefab", trunk = .25f, collider = true },
            new Proto { kind = T.Pine, source = Adv + "SM_Env_TreePine_02.prefab", trunk = .22f, collider = true },
            new Proto { kind = T.TallPine, source = Adv + "SM_Env_TreePine_03.prefab", trunk = .3f, collider = true },
            new Proto { kind = T.TallPine, source = Adv + "SM_Env_Tree_010.prefab", trunk = .22f, collider = true },
            new Proto { kind = T.TallPine, source = Adv + "SM_Env_Tree_013.prefab", trunk = .24f, collider = true },
            new Proto { kind = T.Birch, source = Adv + "SM_Env_TreeBirch_03.prefab", trunk = .2f, collider = true },
            new Proto { kind = T.Twisted, source = Kn + "SM_Env_Tree_Twisted_01.prefab", trunk = .35f, collider = true },
            new Proto { kind = T.Twisted, source = Kn + "SM_Env_Tree_Twisted_02.prefab", trunk = .35f, collider = true },
            new Proto { kind = T.Dead, source = Adv + "SM_Env_TreeDead_02.prefab", trunk = .3f, collider = true },
            new Proto { kind = T.Charred, source = Adv + "SM_Env_TreeDead_01.prefab", trunk = .3f, collider = true, material = charred },
            new Proto { kind = T.Charred, source = Adv + "SM_Env_TreeDead_02.prefab", trunk = .3f, collider = true, material = charred },
            new Proto { kind = T.Palm, source = "Assets/Environment/Prefabs/Coastal Palm 1.prefab", trunk = .25f, collider = true },
            new Proto { kind = T.Palm, source = "Assets/Environment/Prefabs/Coastal Palm 2.prefab", trunk = .25f, collider = true },
            new Proto { kind = T.Palm, source = "Assets/Environment/Prefabs/Coastal Palm 3.prefab", trunk = .25f, collider = true },
            // tropical broadleaves: mixed into the forests and the lowland copses so the island reads as an island
            new Proto { kind = T.Tropical, source = "Assets/Environment/Prefabs/Rainforest Broadleaf 1.prefab", trunk = .3f, collider = true },
            new Proto { kind = T.Tropical, source = "Assets/Environment/Prefabs/Rainforest Broadleaf 2.prefab", trunk = .3f, collider = true },
            new Proto { kind = T.Tropical, source = "Assets/Environment/Prefabs/Rainforest Broadleaf 3.prefab", trunk = .3f, collider = true },
            new Proto { kind = T.Tropical, source = "Assets/Environment/Prefabs/Rainforest Broadleaf 4.prefab", trunk = .3f, collider = true },
            new Proto { kind = T.Bush, source = "Assets/Environment/Prefabs/Tropical Broadleaf Shrub.prefab" },
            new Proto { kind = T.Bush, source = "Assets/Environment/Prefabs/Tropical Fern Fan.prefab" },
            new Proto { kind = T.Bush, source = Adv + "SM_Env_Bush_01.prefab" },
            new Proto { kind = T.Bush, source = Adv + "SM_Env_Bush_02.prefab" },
            new Proto { kind = T.Bush, source = Adv + "SM_Env_Bush_03.prefab" },
        };
        var treeProtos = new List<TreePrototype>();
        foreach (Proto p in protos)
        {
            string suffix = p.material == charred ? " Charred" : "";
            GameObject prefab = BakePrefab(p.source, System.IO.Path.GetFileNameWithoutExtension(p.source) + suffix, p.material, p.collider ? p.trunk : 0f, true);
            if (prefab == null) { Debug.LogWarning("Foliage source missing: " + p.source); continue; }
            p.index = treeProtos.Count;
            treeProtos.Add(new TreePrototype { prefab = prefab, bendFactor = 0f, navMeshLod = 0 });
        }
        protos = protos.Where(p => p.index >= 0).ToList();
        data.treePrototypes = treeProtos.ToArray();
        int[] Of(T k) => protos.Where(p => p.kind == k).Select(p => p.index).ToArray();

        var rng = new System.Random(4242);
        float R() => (float)rng.NextDouble();
        var trees = new List<TreeInstance>();
        const float cell = 4f;
        int counts = 0;
        for (float z = 0f; z < L.Size; z += cell)
            for (float x = 0f; x < L.Size; x += cell)
            {
                float wx = x + R() * cell, wz = z + R() * cell;
                float h = B.Sample(heights, wx, wz), slope = B.Slope(heights, wx, wz), inland = L.Inland(wx, wz);
                if (inland < 4f || h < L.Sea + 1.2f) continue;
                if (!Clear(wx, wz, trailDist)) continue;
                float dense = L.DenseForestWeight(wx, wz), forest = L.ForestWeight(wx, wz), hw = L.HighlandWeight(wx, wz);
                float swamp = L.SwampWeight(wx, wz), waste = L.WastelandWeight(wx, wz), wrad = L.WastelandRadial(wx, wz);
                float clump = L.Fbm(wx / 38f, wz / 38f, 2, 301f);
                bool sandy = h < 22.6f && inland < 75f;

                int[] pick = null; float chance = 0f; float scaleMin = 1.5f, scaleMax = 2.2f;
                if (wrad < 1.25f)
                {
                    pick = Of(T.Charred); chance = waste > .5f ? .022f : .07f; scaleMin = 1.3f; scaleMax = 2f;
                    if (slope > 34f) chance = 0f;
                }
                else if (swamp > .35f)
                {
                    pick = R() < .7f ? Of(T.Twisted) : Of(T.Dead); chance = .07f * L.SS(.35f, .7f, swamp); scaleMin = 1.4f; scaleMax = 2.1f;
                    if (h < 20.1f) chance = 0f;   // not out in the pools
                }
                else if (sandy && wrad < 1.8f) chance = 0f; // no palms on the scar's shore
                else if (sandy)
                {
                    pick = Of(T.Palm); chance = .1f * L.SS(0f, .4f, clump + .3f); scaleMin = .9f; scaleMax = 1.25f;
                }
                else if (dense > .35f)
                {
                    float r = R();
                    pick = r < .5f ? Of(T.TallPine) : r < .85f ? Of(T.Pine) : Of(T.Broadleaf);
                    chance = .58f * L.SS(.35f, .7f, dense); scaleMin = 1.8f; scaleMax = 2.7f;
                }
                else if (forest > .3f)
                {
                    float r = R();
                    pick = r < .3f ? Of(T.Broadleaf) : r < .55f ? Of(T.Tropical) : r < .85f ? Of(T.Pine) : Of(T.Birch);
                    chance = .32f * L.SS(.3f, .65f, forest); scaleMin = 1.6f; scaleMax = 2.4f;
                }
                else if (hw > .25f)
                {
                    pick = R() < .7f ? Of(T.Pine) : Of(T.Birch); chance = .07f * L.SS(.25f, .5f, hw) * L.SS(32f, 20f, slope); scaleMin = 1.4f; scaleMax = 2.1f;
                }
                else
                {
                    // meadow: scattered copses; toward the coast, palms and tropical broadleaves take over
                    float coastal = L.SS(160f, 60f, inland);
                    float r = R();
                    pick = r < .35f * coastal ? Of(T.Palm) : r < .3f + .35f * coastal ? Of(T.Tropical) : r < .85f ? Of(T.Broadleaf) : Of(T.Birch); chance = .012f + .11f * L.SS(.25f, .55f, clump); scaleMin = 1.6f; scaleMax = 2.4f;
                }
                if (slope > 36f) chance *= .2f;
                if (slope > 38f) chance = 0f; // a trunk on ground this steep hangs in the air on its downhill side

                if (pick != null && pick.Length > 0 && R() < chance)
                {
                    int idx = pick[rng.Next(pick.Length)];
                    // the palms and rainforest trees are built at real size; the Synty trees need scaling up
                    T kind = protos.First(q => q.index == idx).kind;
                    if (kind == T.Palm || kind == T.Tropical) { scaleMin = .85f; scaleMax = 1.3f; }
                    AddTree(trees, data, idx, wx, wz, h, Mathf.Lerp(scaleMin, scaleMax, R()), R());
                    counts++;
                }
                else if (waste < .3f && !sandy && R() < BushChance(dense, forest, hw, swamp, clump, slope))
                {
                    int[] bushes = Of(T.Bush);
                    AddTree(trees, data, bushes[rng.Next(bushes.Length)], wx, wz, h, Mathf.Lerp(1.1f, 1.9f, R()), R());
                }
            }
        data.SetTreeInstances(trees.ToArray(), true);

        // ---- grass and ground cover
        BuildDetails(data, heights, trailDist, deadGrass, meadowGrass);
        EditorUtility.SetDirty(data);
        AssetDatabase.SaveAssets();
        return "trees " + counts + ", bushes " + (trees.Count - counts) + ", prototypes " + treeProtos.Count + ", detail layers " + data.detailPrototypes.Length;
    }

    static float BushChance(float dense, float forest, float hw, float swamp, float clump, float slope)
    {
        if (slope > 32f) return 0f;
        float c = .02f + .05f * L.SS(.2f, .5f, clump);
        c += .2f * L.SS(.3f, .6f, dense) + .1f * L.SS(.3f, .6f, forest) + .03f * L.SS(.3f, .6f, hw) + .04f * L.SS(.3f, .6f, swamp);
        return c;
    }

    static void AddTree(List<TreeInstance> list, TerrainData data, int proto, float wx, float wz, float h, float scale, float r)
    {
        list.Add(new TreeInstance
        {
            prototypeIndex = proto,
            position = new Vector3(wx / L.Size, h / L.MaxHeight, wz / L.Size),
            widthScale = scale * Mathf.Lerp(.9f, 1.1f, r),
            heightScale = scale,
            rotation = r * Mathf.PI * 2f * 7.3f,
            color = Color.white, lightmapColor = Color.white,
        });
    }

    /// <summary>Keeps foliage off trails and out of the places that need room.</summary>
    static bool Clear(float wx, float wz, float[,] trailDist)
    {
        var p = new Vector2(wx, wz);
        if (B.SampleNearest(trailDist, wx, wz) < L.TrailHalfWidth + 2.5f) return false;
        foreach (L.Pad pad in L.Pads())
            if (Vector2.Distance(p, pad.at) < pad.radius + (pad.at == L.Camp ? 8f : 4f)) return false;
        if (Vector2.Distance(p, L.DealerCave) < 22f) return false;
        foreach (Vector4 pool in L.LavaPools)
            if (Vector2.Distance(p, new Vector2(pool.x, pool.y)) < pool.z + 6f) return false;
        // the crevice into the gambling hollow stays passable (but hidden by the trees either side)
        Vector2 v = p - L.GambleDen;
        float along = Vector2.Dot(v, L.GambleGapDir), across = Mathf.Abs(v.x * L.GambleGapDir.y - v.y * L.GambleGapDir.x);
        if (along > 0f && along < L.GambleRadius + 26f && across < 3.5f) return false;
        return true;
    }

    // ------------------------------------------------------------------ details

    /// <summary>Grass from the FlipGameDev Terrain &amp; Grass pack (crossed cards) instead of the Synty grass meshes.</summary>
    public static bool UseCardGrass = true;
    /// <summary>Grass colour: how much it's greyed out (0..1) and dimmed (multiplier). Raise/lower to taste.</summary>
    public static float GrassMute = .27f, GrassDim = .86f;
    const string CardSource = "Assets/AssetPacks/FlipGameDev/Terrain&GrassPack/Art/Textures/Grass_Billboard/";
    const string CardFolder = "Assets/Environment/FlipGameDev/Grass";

    /// <summary>Rebuilds only the grass/ground-cover layers (trees and bushes untouched).</summary>
    public static string BuildGrassOnly()
    {
        var data = AssetDatabase.LoadAssetAtPath<TerrainData>(B.DataPath);
        if (data == null) return "no terrain data; build the terrain first";
        Material deadGrass = AssetDatabase.LoadAssetAtPath<Material>(MaterialFolder + "/Withered Foliage.mat");
        Material meadowGrass = AssetDatabase.LoadAssetAtPath<Material>(MaterialFolder + "/Meadow Foliage.mat");
        if (!UseCardGrass && (deadGrass == null || meadowGrass == null)) return "Synty grass materials missing; run Build()";
        BuildDetails(data, HeightsOf(data), B.TrailDistanceCache ?? TrailDistanceFromScratch(), deadGrass, meadowGrass);
        EditorUtility.SetDirty(data);
        AssetDatabase.SaveAssets();
        return "grass rebuilt (" + (UseCardGrass ? "FlipGameDev cards" : "Synty meshes") + "), layers " + data.detailPrototypes.Length;
    }

    static void BuildDetails(TerrainData data, float[,] heights, float[,] trailDist, Material deadGrass, Material meadowGrass)
    {
        if (UseCardGrass) { BuildCardDetails(data); PaintDetails(data, heights, trailDist); return; }
        var defs = new (string src, string name, Material mat, float minW, float maxW, float minH, float maxH)[]
        {
            (Adv + "SM_Env_Grass_01.prefab", "Tall Grass", meadowGrass, 2.6f, 3.8f, 2.9f, 4.4f),
            (Adv + "SM_Env_Grass_02.prefab", "Short Grass", meadowGrass, 1.6f, 2.6f, 1.4f, 2.3f),
            (Adv + "SM_Env_Flower_01.prefab", "Meadow Flowers", null, 1.3f, 2f, 1.3f, 2f),
            (Adv + "SM_Env_Flower_03.prefab", "Wild Flowers", null, 1.1f, 1.6f, 1.1f, 1.6f),
            (Adv + "SM_Env_Reeds_01.prefab", "Reeds", null, .8f, 1.2f, .85f, 1.35f),
            (Adv + "SM_Env_Plant_01.prefab", "Fern", null, 1f, 1.5f, .9f, 1.4f),
            (Adv + "SM_Env_Grass_02.prefab", "Withered Grass", deadGrass, 1.4f, 2.4f, 1.6f, 2.8f),
        };
        var protos = new List<DetailPrototype>();
        foreach (var d in defs)
        {
            GameObject prefab = BakePrefab(d.src, d.name, d.mat, 0f);
            // details are drawn by the thousand and can't use LODs: heavy ones (fern, flowers) get a lighter mesh
            var detailFilter = prefab.GetComponent<MeshFilter>();
            if (detailFilter.sharedMesh.triangles.Length / 3 > 150)
            {
                using (var edit = new PrefabUtility.EditPrefabContentsScope(AssetDatabase.GetAssetPath(prefab)))
                    edit.prefabContentsRoot.GetComponent<MeshFilter>().sharedMesh = LowPolyCopy(detailFilter.sharedMesh, d.name + " Simplified", 1);
            }
            protos.Add(new DetailPrototype
            {
                prototype = prefab, usePrototypeMesh = true, renderMode = DetailRenderMode.VertexLit, useInstancing = true,
                minWidth = d.minW, maxWidth = d.maxW, minHeight = d.minH, maxHeight = d.maxH,
                healthyColor = Color.white, dryColor = Color.white, noiseSpread = .3f, alignToGround = .4f, positionJitter = 1f,
                density = 1f, useDensityScaling = true,
            });
        }
        data.SetDetailResolution(1024, 32);
        data.SetDetailScatterMode(DetailScatterMode.InstanceCountMode);
        data.detailPrototypes = protos.ToArray();
        PaintDetails(data, heights, trailDist);
    }

    /// <summary>
    /// The same 7 layers (same order, so painting is shared) made of crossed alpha-clipped cards: 3 quads, 6 triangles,
    /// GPU-instanced, no shadows. Textures are copied out of the pack (it isn't in git) at 512 px.
    /// </summary>
    static void BuildCardDetails(TerrainData data)
    {
        B.EnsureFolder("Assets/Environment", "FlipGameDev");
        B.EnsureFolder("Assets/Environment/FlipGameDev", "Grass");
        Mesh card = CardMesh();
        // The grass/fern textures are grayscale: they're tinted to the average colour of the terrain texture they grow
        // on (meadow or forest floor), so blades and ground match. Flowers and reeds keep their own colours.
        Color meadow = AverageColor(data.terrainLayers[(int)B.Layer.Meadow].diffuseTexture);
        Color forestFloor = AverageColor(data.terrainLayers[(int)B.Layer.ForestFloor].diffuseTexture);
        var defs = new (string tex, string name, Color ground, float bright, float minW, float maxW, float minH, float maxH)[]
        {
            // wide height ranges: nobody mows this island
            ("Grass_1_Billboard.png", "Tall Grass", meadow, 1.05f, .8f, 1.6f, .7f, 2.2f),
            ("Grass_1_Billboard.png", "Short Grass", meadow, 1.2f, .5f, 1.3f, .2f, 1.2f),
            ("White_Daisies_Bilboard.png", "Meadow Flowers", Color.clear, 1f, .5f, .8f, .45f, .7f),
            ("Wild_Lupine_Bilboard.png", "Wild Flowers", Color.clear, 1f, .45f, .7f, .45f, .75f),
            ("Cattail_Bilboard.png", "Reeds", Color.clear, 1f, .8f, 1.2f, 1.2f, 1.8f),
            ("Brake_Ferns_Bilboard.png", "Fern", forestFloor, 1.15f, .7f, 1.1f, .6f, 1f),
            ("Pampas_Grass_Bilboard.png", "Withered Grass", new Color(.5f, .42f, .27f), 1f, .7f, 1.1f, .5f, .9f),
            // thickets: head-high clumps in drifts, tall enough to hide a crouching player or an animal
            ("Grass_1_Billboard.png", "Thicket Grass", meadow, .9f, 1.3f, 2f, 1.7f, 2.8f),
            // the same grass tinted to the darker forest floor: mixed in gradually where the ground darkens (see PaintDetails)
            ("Grass_1_Billboard.png", "Shaded Short Grass", forestFloor, 1.2f, .5f, 1.3f, .2f, 1.2f),
            ("Grass_1_Billboard.png", "Shaded Tall Grass", forestFloor, 1.05f, .8f, 1.6f, .7f, 2.2f),
        };
        var shader = Shader.Find("Universal Render Pipeline/Simple Lit");
        var protos = new List<DetailPrototype>();
        foreach (var d in defs)
        {
            string texPath = CardFolder + "/" + d.tex;
            WriteShadedCard(CardSource + d.tex, texPath);
            if (AssetImporter.GetAtPath(texPath) is TextureImporter ti)
            {
                ti.maxTextureSize = 512; ti.alphaIsTransparency = true; ti.mipmapEnabled = true; ti.mipMapsPreserveCoverage = true;
                ti.alphaTestReferenceValue = .5f; ti.wrapMode = TextureWrapMode.Clamp; ti.SaveAndReimport();
            }
            var tex = AssetDatabase.LoadAssetAtPath<Texture2D>(texPath);
            if (tex == null) throw new System.Exception("missing grass texture " + CardSource + d.tex + " (is the FlipGameDev pack imported?)");

            string matPath = CardFolder + "/" + d.name + " Card.mat";
            var mat = AssetDatabase.LoadAssetAtPath<Material>(matPath);
            if (mat == null) { mat = new Material(shader); AssetDatabase.CreateAsset(mat, matPath); }
            mat.shader = shader;
            Color tint = Color.white;
            if (d.ground.a > 0f)
            {
                // tint so the card's average colour lands on the ground's average colour (times brightness)
                Color cardAvg = AverageColor(tex);
                float lum = Mathf.Max(.05f, cardAvg.r * .3f + cardAvg.g * .59f + cardAvg.b * .11f);
                tint = new Color(Mathf.Clamp01(d.ground.r / lum * d.bright), Mathf.Clamp01(d.ground.g / lum * d.bright), Mathf.Clamp01(d.ground.b / lum * d.bright), 1f);
                // the darkened roots pull the card's average down, which would push the tips too bright: rein it in,
                // and mute the colour a little so it sits with the low-poly trees
                float grey = tint.r * .3f + tint.g * .59f + tint.b * .11f;
                tint = Color.Lerp(tint, new Color(grey, grey, grey), GrassMute) * GrassDim; tint.a = 1f;
            }
            mat.SetTexture("_BaseMap", tex); mat.SetColor("_BaseColor", tint);
            mat.SetFloat("_AlphaClip", 1f); mat.SetFloat("_Cutoff", .5f); mat.EnableKeyword("_ALPHATEST_ON");
            mat.SetFloat("_Cull", 0f); mat.doubleSidedGI = true; // both faces
            mat.SetFloat("_ReceiveShadows", 1f);
            mat.renderQueue = (int)UnityEngine.Rendering.RenderQueue.AlphaTest;
            mat.enableInstancing = true;
            EditorUtility.SetDirty(mat);

            string prefabPath = CardFolder + "/" + d.name + " Card.prefab";
            var go = new GameObject(d.name + " Card");
            go.AddComponent<MeshFilter>().sharedMesh = card;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = mat; mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            var prefab = PrefabUtility.SaveAsPrefabAsset(go, prefabPath);
            Object.DestroyImmediate(go);

            protos.Add(new DetailPrototype
            {
                prototype = prefab, usePrototypeMesh = true, renderMode = DetailRenderMode.VertexLit, useInstancing = true,
                minWidth = d.minW, maxWidth = d.maxW, minHeight = d.minH, maxHeight = d.maxH,
                healthyColor = Color.white, dryColor = Color.white, noiseSpread = 3f, alignToGround = .2f, positionJitter = 1f,
                density = 1f, useDensityScaling = true,
            });
        }
        // 16 cells per patch (~16 m): grass is culled to the camera view in smaller pieces, so less is drawn off screen
        data.SetDetailResolution(1024, 16);
        data.SetDetailScatterMode(DetailScatterMode.InstanceCountMode);
        data.detailPrototypes = protos.ToArray();
    }

    /// <summary>
    /// Writes the pack's card texture with its lower part darkened (a soft fade from about 35% brightness at the root
    /// to full at ~55% up): fake ambient occlusion, giving the tufts depth now that grass casts no shadows.
    /// Overwrites the copy in CardFolder (GUID kept); the pack itself is never changed.
    /// </summary>
    static void WriteShadedCard(string source, string target)
    {
        if (!System.IO.File.Exists(source)) throw new System.Exception("missing grass texture " + source + " (is the FlipGameDev pack imported?)");
        var tex = new Texture2D(2, 2, TextureFormat.RGBA32, false, false);
        tex.LoadImage(System.IO.File.ReadAllBytes(source)); // row 0 is the bottom
        int w = tex.width, h = tex.height;
        var px = tex.GetPixels32();
        for (int y = 0; y < h; y++)
        {
            float k = Mathf.Lerp(.35f, 1f, L.SS(0f, .55f, y / (float)(h - 1)));
            for (int x = 0; x < w; x++)
            {
                int i = y * w + x;
                var c = px[i];
                px[i] = new Color32((byte)(c.r * k), (byte)(c.g * k), (byte)(c.b * k), c.a);
            }
        }
        tex.SetPixels32(px); tex.Apply(false);
        System.IO.File.WriteAllBytes(target, tex.EncodeToPNG());
        Object.DestroyImmediate(tex);
        AssetDatabase.ImportAsset(target, ImportAssetOptions.ForceUpdate);
    }

    /// <summary>Average colour of a texture (any format: drawn down to 1 pixel on the GPU).</summary>
    static Color AverageColor(Texture tex)
    {
        if (tex == null) return new Color(.4f, .5f, .3f);
        var rt = RenderTexture.GetTemporary(64, 64, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
        Graphics.Blit(tex, rt);
        var prev = RenderTexture.active; RenderTexture.active = rt;
        var read = new Texture2D(64, 64, TextureFormat.RGBA32, false, false);
        read.ReadPixels(new Rect(0, 0, 64, 64), 0, 0); read.Apply();
        RenderTexture.active = prev; RenderTexture.ReleaseTemporary(rt);
        Color sum = Color.clear; float wsum = 0f;
        foreach (var c in read.GetPixels()) { sum += c * c.a; wsum += c.a; } // ignore the cut-out (transparent) parts
        Object.DestroyImmediate(read);
        sum /= Mathf.Max(wsum, 1e-4f); sum.a = 1f;
        return sum;
    }

    /// <summary>
    /// A star-shaped tuft of 5 blades (10 triangles). Each blade is turned to its own angle and slid sideways by a
    /// different amount, so they cross over the middle at different points (no hollow centre, more depth). Blades lean
    /// alternately a little to either side so the tuft still reads as grass from above. Pivot at the bottom centre;
    /// normals point mostly up for soft, even lighting.
    /// </summary>
    static Mesh CardMesh()
    {
        string path = CardFolder + "/Grass Card.asset";
        var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(path);
        if (mesh == null) { mesh = new Mesh(); AssetDatabase.CreateAsset(mesh, path); }
        mesh.Clear();
        var v = new List<Vector3>(); var uv = new List<Vector2>(); var n = new List<Vector3>(); var t = new List<int>();
        float[] angle = { 0f, 38f, 71f, 109f, 146f };      // uneven spacing round the star
        float[] slide = { 0f, .11f, -.08f, .14f, -.13f };   // sideways offset off the centre (m)
        float[] tilt = { 8f, -18f, 16f, -14f, 20f };        // lean (degrees) to one side or the other
        float[] scale = { 1f, .9f, .95f, .85f, .92f };      // slightly different blade heights
        for (int i = 0; i < angle.Length; i++)
        {
            float a = angle[i] * Mathf.Deg2Rad;
            var along = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a));
            var normal = new Vector3(-along.z, 0, along.x);
            Vector3 side = along * .5f, foot = normal * slide[i];
            float lean = tilt[i] * Mathf.Deg2Rad, hgt = scale[i];
            Vector3 top = foot + (normal * Mathf.Sin(lean) + Vector3.up * Mathf.Cos(lean)) * hgt;
            int b = v.Count;
            v.Add(foot - side); v.Add(foot + side); v.Add(top + side); v.Add(top - side);
            uv.Add(new Vector2(0, 0)); uv.Add(new Vector2(1, 0)); uv.Add(new Vector2(1, 1)); uv.Add(new Vector2(0, 1));
            var up = (Vector3.up * 2f + normal * Mathf.Sign(tilt[i])).normalized;
            for (int k = 0; k < 4; k++) n.Add(up);
            t.AddRange(new[] { b, b + 2, b + 1, b, b + 3, b + 2 });
        }
        mesh.SetVertices(v); mesh.SetUVs(0, uv); mesh.SetNormals(n); mesh.SetTriangles(t, 0);
        mesh.RecalculateBounds();
        EditorUtility.SetDirty(mesh);
        return mesh;
    }

    static void PaintDetails(TerrainData data, float[,] heights, float[,] trailDist)
    {
        int res = 1024;
        float cell = L.Size / res;
        var layers = new int[data.detailPrototypes.Length][,];
        bool thickets = layers.Length > 7;
        for (int i = 0; i < layers.Length; i++) layers[i] = new int[res, res];
        var rng = new System.Random(777);
        for (int z = 0; z < res; z++)
            for (int x = 0; x < res; x++)
            {
                float wx = (x + .5f) * cell, wz = (z + .5f) * cell;
                float h = B.Sample(heights, wx, wz), inland = L.Inland(wx, wz);
                if (inland < 2f) continue;
                if (Vector2.Distance(new Vector2(wx, wz), L.DealerCave - L.DealerCaveFacing.normalized * 3f) < 11f) continue; // the cave floor
                float slope = B.Slope(heights, wx, wz), td = B.SampleNearest(trailDist, wx, wz);
                float dense = L.DenseForestWeight(wx, wz), forest = Mathf.Max(L.ForestWeight(wx, wz), dense);
                float hw = L.HighlandWeight(wx, wz), swamp = L.SwampWeight(wx, wz), wrad = L.WastelandRadial(wx, wz);
                bool sandy = h < 22.4f && inland < 70f;
                bool onTrail = td < L.TrailHalfWidth + .6f;
                float campD = Vector2.Distance(new Vector2(wx, wz), L.Camp);
                float r = (float)rng.NextDouble();

                if (wrad < 1.3f)
                {
                    // the wasteland: a few withered tufts on the rim, nothing in the scar
                    if (wrad > .95f && slope < 30f && r < .35f) layers[6][z, x] = 1;
                    continue;
                }
                if (swamp > .3f && h < 22f)
                {
                    float wet = L.SS(20.6f, 19.7f, h);
                    if (!onTrail) layers[4][z, x] = wet > .2f ? (r < .7f ? 3 : 2) : (r < .25f ? 1 : 0);
                    if (wet < .3f && !onTrail) layers[1][z, x] = r < .5f ? 2 : 1;
                    continue;
                }
                if (sandy || slope > 34f || campD < 16f) continue;
                if (onTrail)
                {
                    // grass creeping back over the trail where it's less worn (matches the terrain's patchy dirt)
                    // sparser in the middle of the trail, thicker toward its edges
                    float grown = (1f - B.TrailWear(wx, wz)) * Mathf.Lerp(.35f, 1f, L.SS(0f, L.TrailHalfWidth + .6f, td));
                    if (r < .4f * grown) layers[1][z, x] = 1;
                    else if (r < .43f * grown) layers[0][z, x] = 1;
                    continue;
                }
                if (td < L.TrailHalfWidth + 2f || campD < 26f) { layers[1][z, x] = r < .5f ? 1 : 0; continue; }

                float patches = L.SS(.16f, .4f, L.Fbm(wx / 30f, wz / 30f, 3, 401f));
                float thicket = L.SS(.43f, .52f, L.Fbm(wx / 45f, wz / 45f, 3, 403f)) * L.SS(6f, 14f, td) * L.SS(40f, 60f, campD);
                float rocky = L.SS(.7f, .9f, hw) * L.SS(22f, 32f, slope);
                if (forest > .45f)
                {
                    layers[5][z, x] = dense > .4f ? (r < .15f ? 1 : 0) : (r < .07f ? 1 : 0);
                    layers[1][z, x] = r < .6f ? 1 : 0;
                    if (patches > .6f && dense < .4f) layers[0][z, x] = 1;
                    // thickets at the forest edges
                    if (thickets && forest < .7f && dense < .3f && thicket > .5f) layers[7][z, x] = r < .6f ? 1 : 0;
                    continue;
                }
                if (rocky > .5f) { if (r < .3f) layers[1][z, x] = 1; continue; }
                // meadows (and the gentler highland slopes): tall grass you can crouch in, in drifts
                layers[1][z, x] = patches > .5f ? 1 : 2;
                if (r > .8f) layers[0][z, x] = r > .9f ? 2 : 1; // stray tall tufts in the short grass
                if (thickets && r > .985f && hw < .6f) layers[7][z, x] = 1; // the odd head-high clump on its own
                layers[0][z, x] = Mathf.Max(layers[0][z, x], Mathf.RoundToInt(2.6f * patches * (1f - .6f * L.SS(.3f, .7f, hw)))); // keeps the stray tufts
                // head-high thickets in drifts across the meadows (cover for the player, and for what hunts them)
                if (thickets && thicket > .2f && hw < .6f) { layers[7][z, x] = thicket > .5f ? 2 : 1; layers[0][z, x] = 0; }
                float flowers = L.SS(.35f, .6f, L.Fbm(wx / 18f, wz / 18f, 2, 402f));
                if (r < .5f * flowers + .03f) layers[r < .25f * flowers ? 2 : 3][z, x] = 1; // wildflowers, in drifts and a few strays
            }
        if (layers.Length > 9) BlendShadedGrass(layers, res, cell);
        for (int i = 0; i < layers.Length; i++) data.SetDetailLayer(0, 0, i, layers[i]);
    }

    /// <summary>
    /// Where the ground darkens (forest floor, bare-earth patches) the grass swaps to its darker-tinted twin
    /// cell by cell, with a probability that ramps up gradually, so the colour fades across instead of stepping.
    /// A slow noise keeps a few hard-edged patches for that wild-island look.
    /// </summary>
    static void BlendShadedGrass(int[][,] layers, int res, float cell)
    {
        var rng = new System.Random(779);
        for (int z = 0; z < res; z++)
            for (int x = 0; x < res; x++)
            {
                if (layers[0][z, x] == 0 && layers[1][z, x] == 0) continue;
                float wx = (x + .5f) * cell, wz = (z + .5f) * cell;
                float forest = Mathf.Max(L.ForestWeight(wx, wz), L.DenseForestWeight(wx, wz) * 1.2f);
                float n2 = L.Fbm(wx / 40f, wz / 40f, 2, 92f);
                float bare = .8f * L.SS(.55f, .8f, n2) * (1f - forest);
                float wide = L.Fbm(wx / 90f, wz / 90f, 2, 404f); // > .55: sharper edges here
                float lo = wide > .55f ? .4f : .05f, hi = wide > .55f ? .55f : .8f;
                float shade = L.SS(lo, hi, Mathf.Max(forest + .15f * L.Fbm(wx / 12f, wz / 12f, 2, 405f), bare));
                if (shade <= 0f) continue;
                if (layers[1][z, x] > 0 && rng.NextDouble() < shade) { layers[8][z, x] = layers[1][z, x]; layers[1][z, x] = 0; }
                if (layers[0][z, x] > 0 && rng.NextDouble() < shade) { layers[9][z, x] = layers[0][z, x]; layers[0][z, x] = 0; }
            }
    }

    // ------------------------------------------------------------------ baking prefabs

    /// <summary>
    /// Bakes a model into a one-mesh prefab (root MeshFilter + MeshRenderer, as terrain trees and details need),
    /// optionally with a trunk capsule. Re-running overwrites the same assets, keeping their GUIDs.
    /// </summary>
    /// <summary>How far tree meshes are sunk below their pivot (m).</summary>
    const float TreeSink = .35f;

    static GameObject BakePrefab(string sourcePath, string name, Material overrideMaterial, float trunkRadius, bool withLod = false)
    {
        var source = SyntyPaths.Load<GameObject>(sourcePath);
        if (source == null) return null;
        var inst = (GameObject)Object.Instantiate(source);
        inst.transform.position = Vector3.zero; inst.transform.rotation = Quaternion.identity; inst.transform.localScale = Vector3.one;
        var byMat = new Dictionary<Material, List<CombineInstance>>();
        foreach (MeshFilter f in inst.GetComponentsInChildren<MeshFilter>(true))
        {
            var mr = f.GetComponent<MeshRenderer>();
            if (f.sharedMesh == null || mr == null || !mr.enabled) continue;
            for (int s = 0; s < f.sharedMesh.subMeshCount; s++)
            {
                Material m = overrideMaterial != null ? overrideMaterial : mr.sharedMaterials[Mathf.Min(s, mr.sharedMaterials.Length - 1)];
                if (!byMat.TryGetValue(m, out var list)) byMat[m] = list = new List<CombineInstance>();
                list.Add(new CombineInstance { mesh = f.sharedMesh, subMeshIndex = s, transform = f.transform.localToWorldMatrix });
            }
        }
        var subMeshes = new List<CombineInstance>();
        var mats = new List<Material>();
        foreach (var kv in byMat)
        {
            var part = new Mesh();
            part.CombineMeshes(kv.Value.ToArray(), true, true);
            subMeshes.Add(new CombineInstance { mesh = part, transform = Matrix4x4.identity });
            mats.Add(kv.Key);
        }
        var mesh = new Mesh { name = name, indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
        mesh.CombineMeshes(subMeshes.ToArray(), false, false);
        if (trunkRadius > 0f)
        {
            // terrain trees stand on the height at their pivot: sink the trunk a little so it never hovers on a slope
            var verts = mesh.vertices;
            for (int i = 0; i < verts.Length; i++) verts[i].y -= TreeSink;
            mesh.vertices = verts;
        }
        mesh.RecalculateBounds();
        Object.DestroyImmediate(inst);
        foreach (var c in subMeshes) Object.DestroyImmediate(c.mesh);

        string meshPath = MeshFolder + "/" + name + ".asset";
        var existingMesh = AssetDatabase.LoadAssetAtPath<Mesh>(meshPath);
        if (existingMesh == null) AssetDatabase.CreateAsset(mesh, meshPath);
        else { EditorUtility.CopySerialized(mesh, existingMesh); Object.DestroyImmediate(mesh); mesh = existingMesh; }
        EditorUtility.SetDirty(mesh);

        var go = new GameObject(name);
        MeshRenderer renderer;
        if (withLod && mesh.triangles.Length / 3 > 150)
        {
            // trees and bushes: full mesh up close, a ~third-of-the-triangles copy further out (terrain trees honour LODGroups)
            Mesh low = LowPolyCopy(mesh, name + " LOD1");
            renderer = LodChild(go, "LOD0", mesh, mats);
            var far = LodChild(go, "LOD1", low, mats);
            far.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            var group = go.AddComponent<LODGroup>();
            group.SetLODs(new[] { new LOD(.11f, new Renderer[] { renderer }), new LOD(.01f, new Renderer[] { far }) });
            group.fadeMode = LODFadeMode.None;
            group.RecalculateBounds();
        }
        else
        {
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            renderer = go.AddComponent<MeshRenderer>();
            renderer.sharedMaterials = mats.ToArray();
        }
        if (trunkRadius > 0f)
        {
            var cap = go.AddComponent<CapsuleCollider>();
            float height = Mathf.Max(2f, mesh.bounds.size.y * .55f);
            cap.radius = trunkRadius; cap.height = height; cap.center = new Vector3(0f, height * .5f, 0f);
        }
        else foreach (var r in go.GetComponentsInChildren<MeshRenderer>()) r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; // grass and bushes: no shadows
        string prefabPath = PrefabFolder + "/" + name + ".prefab";
        var prefab = PrefabUtility.SaveAsPrefabAsset(go, prefabPath);
        Object.DestroyImmediate(go);
        return prefab;
    }

    static MeshRenderer LodChild(GameObject parent, string name, Mesh mesh, List<Material> mats)
    {
        var child = new GameObject(name);
        child.transform.SetParent(parent.transform, false);
        child.AddComponent<MeshFilter>().sharedMesh = mesh;
        var r = child.AddComponent<MeshRenderer>();
        r.sharedMaterials = mats.ToArray();
        return r;
    }

    /// <summary>A simplified copy of a mesh (Unity's mesh LOD generator, one level taken out as its own mesh).</summary>
    static Mesh LowPolyCopy(Mesh source, string name, int wantedLevel = 2)
    {
        var work = Object.Instantiate(source);
        MeshLodUtility.GenerateMeshLods(work, 4);
        int level = Mathf.Min(wantedLevel, work.lodCount - 1);
        var low = new Mesh { name = name, indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
        low.vertices = work.vertices; low.normals = work.normals; low.uv = work.uv;
        if (work.colors.Length > 0) low.colors = work.colors;
        low.subMeshCount = work.subMeshCount;
        for (int s = 0; s < work.subMeshCount; s++) low.SetTriangles(work.GetTriangles(s, level, true), s);
        low.RecalculateBounds();
        Object.DestroyImmediate(work);
        string path = MeshFolder + "/" + name + ".asset";
        var existing = AssetDatabase.LoadAssetAtPath<Mesh>(path);
        if (existing == null) { AssetDatabase.CreateAsset(low, path); return low; }
        EditorUtility.CopySerialized(low, existing);
        Object.DestroyImmediate(low);
        return existing;
    }

    static Material TintedCopy(Material source, string name, Color tint)
    {
        string path = MaterialFolder + "/" + name + ".mat";
        var m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (m == null) { m = new Material(source); AssetDatabase.CreateAsset(m, path); }
        else m.CopyPropertiesFromMaterial(source);
        m.SetColor("_BaseColor", tint);
        m.enableInstancing = true;
        EditorUtility.SetDirty(m);
        return m;
    }

    static float[,] HeightsOf(TerrainData data)
    {
        int n = data.heightmapResolution;
        float[,] h = data.GetHeights(0, 0, n, n);
        for (int z = 0; z < n; z++) for (int x = 0; x < n; x++) h[z, x] *= L.MaxHeight;
        return h;
    }

    static float[,] TrailDistanceFromScratch()
    {
        B.Heights(out float[,] dist);
        return dist;
    }
}
