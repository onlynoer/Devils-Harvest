using System.Collections.Generic;
using System.Linq;
using DevilsHarvest;
using Unity.AI.Navigation;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// Hidden spike pitfalls on the new island, built to fit the terrain exactly:
/// <list type="bullet">
/// <item>The opening is a block of terrain hole cells, and the shaft walls are made from the terrain's own edge
/// vertices, so there are no gaps, floating rims or buried walls whatever the slope.</item>
/// <item>A false floor (no collider) covers the opening, textured with the ground layer around it so it reads as
/// ground. Only a few loose twigs and a faint sag give it away. It gives way when something drops through.</item>
/// <item>Each pit sits on flat ground on a trail near a landmark, clear of props and trees, and is cut out of the
/// NavMesh so animals and devils walk round it.</item>
/// </list>
/// Rebuilding is idempotent: old pits (the earlier "Concealed Spike Pit" prefab, which was made for a slope on the
/// old island) are switched off and their holes filled, and earlier hidden pitfalls are replaced.
/// </summary>
public static class IslandPitfalls
{
    public const string PitName = "Hidden Pitfall";
    const string OldPitName = "Concealed Spike Pit";
    const string OldPitPrefab = "Assets/Environment/Prefabs/Concealed Spike Pit.prefab";
    const string Folder = "Assets/Environment/Pitfalls";
    const int CellsX = 4, CellsZ = 4;     // opening in hole cells (about 3.9 m square)
    const int Subdivide = 2;              // cover/wall segments per cell edge
    const float Depth = 3.8f;             // below the lowest point of the rim
    const float Sag = .05f;               // the cover dips a little in the middle: a faint tell
    const int TrailLayer = 3;
    static readonly string[] Landmarks = { "Forest Shrine", "Old Watchtower", "Hunter's Camp" };

    static Terrain terrain;
    static TerrainData data;
    static float cell;

    [MenuItem("Devils Harvest/Island/Rebuild Hidden Pitfalls")]
    static void Menu() => Debug.Log(Rebuild());

    /// <param name="parent">Where the pits go; "Hazards and Signs" by default.</param>
    public static string Rebuild(Transform parent = null)
    {
        terrain = Terrain.activeTerrain;
        if (terrain == null) return "IslandPitfalls: no terrain";
        data = terrain.terrainData;
        if (data.holesResolution != data.heightmapResolution - 1) return "IslandPitfalls: holes and heightmap grids differ";
        cell = data.size.x / data.holesResolution;
        if (parent == null) parent = GameObject.Find("Hazards and Signs")?.transform;
        if (parent == null) return "IslandPitfalls: no 'Hazards and Signs' group";
        var log = new System.Text.StringBuilder();

        Undo.RegisterCompleteObjectUndo(data, "Rebuild pitfalls");
        ClearOld(parent, log);

        var pieces = Pieces();
        if (pieces.wall == null) return "IslandPitfalls: can't read " + OldPitPrefab;
        Physics.SyncTransforms();
        var trees = data.treeInstances.Select(t => Vector3.Scale(t.position, data.size) + terrain.transform.position).ToList();
        var taken = new List<Vector3>();
        foreach (string name in Landmarks)
        {
            var landmark = GameObject.Find("Landmarks")?.transform.Find(name);
            if (landmark == null) { log.AppendLine("no landmark " + name); continue; }
            if (!FindSite(landmark.position, trees, taken, out Vector2Int site, out int layer, out string why))
            {
                log.AppendLine("no site near " + name);
                continue;
            }
            var pit = Build(parent, site, layer, pieces, name);
            taken.Add(pit.transform.position);
            log.AppendLine($"{pit.name} at {pit.transform.position} ({why})");
        }
        terrain.Flush();
        EditorUtility.SetDirty(data);
        EditorSceneManager.MarkSceneDirty(parent.gameObject.scene);
        return log.ToString();
    }

    // ------------------------------------------------------------------ old pits

    static void ClearOld(Transform parent, System.Text.StringBuilder log)
    {
        foreach (Transform child in parent.Cast<Transform>().ToList())
        {
            if (child.name == OldPitName && child.gameObject.activeSelf)
            {
                // The old prefab punched a square of holes 2.4 m round its pivot.
                var c = Cell(child.position);
                int r = Mathf.CeilToInt(2.4f / cell) + 1;
                Fill(new Vector2Int(c.x - r, c.y - r), new Vector2Int(2 * r + 1, 2 * r + 1));
                Undo.RecordObject(child.gameObject, "Rebuild pitfalls");
                child.gameObject.SetActive(false);
                log.AppendLine("switched off old pit at " + child.position);
            }
            else if (child.name.StartsWith(PitName))
            {
                var cover = child.GetComponentInChildren<PitfallCover>(true);
                if (cover != null) Fill(cover.holeMin, cover.holeSize);
                Undo.DestroyObjectImmediate(child.gameObject);
            }
        }
    }

    static void Fill(Vector2Int min, Vector2Int size) => SetHoles(min, size, true);

    static void SetHoles(Vector2Int min, Vector2Int size, bool solid)
    {
        int res = data.holesResolution;
        int x0 = Mathf.Clamp(min.x, 0, res), z0 = Mathf.Clamp(min.y, 0, res);
        int x1 = Mathf.Clamp(min.x + size.x, 0, res), z1 = Mathf.Clamp(min.y + size.y, 0, res);
        if (x1 <= x0 || z1 <= z0) return;
        var holes = new bool[z1 - z0, x1 - x0];
        for (int z = 0; z < holes.GetLength(0); z++)
            for (int x = 0; x < holes.GetLength(1); x++) holes[z, x] = solid;
        data.SetHoles(x0, z0, holes);
    }

    // ------------------------------------------------------------------ choosing a site

    static Vector2Int Cell(Vector3 world)
    {
        var local = world - terrain.transform.position;
        return new Vector2Int(Mathf.FloorToInt(local.x / cell), Mathf.FloorToInt(local.z / cell));
    }

    /// <summary>World position of heightmap vertex (i, j): exactly where the terrain draws it.</summary>
    static Vector3 Vertex(float i, float j)
    {
        int i0 = Mathf.FloorToInt(i), j0 = Mathf.FloorToInt(j);
        float fi = i - i0, fj = j - j0;
        float h = fi > 0f && fj > 0f
            ? Mathf.Lerp(Mathf.Lerp(data.GetHeight(i0, j0), data.GetHeight(i0 + 1, j0), fi), Mathf.Lerp(data.GetHeight(i0, j0 + 1), data.GetHeight(i0 + 1, j0 + 1), fi), fj)
            : fi > 0f ? Mathf.Lerp(data.GetHeight(i0, j0), data.GetHeight(i0 + 1, j0), fi)
            : fj > 0f ? Mathf.Lerp(data.GetHeight(i0, j0), data.GetHeight(i0, j0 + 1), fj)
            : data.GetHeight(i0, j0);
        return terrain.transform.position + new Vector3(i * cell, h, j * cell);
    }

    // splat weights round the landmark being searched, fetched once (alphamap texels line up with hole cells)
    static float[,,] splat;
    static Vector2Int splatMin;

    static void FetchSplat(Vector2Int min, int size)
    {
        int res = data.alphamapResolution;
        splatMin = new Vector2Int(Mathf.Clamp(min.x, 0, res - size), Mathf.Clamp(min.y, 0, res - size));
        splat = data.GetAlphamaps(splatMin.x, splatMin.y, size, size);
    }

    static float Weight(Vector2Int c, int layer)
    {
        int x = Mathf.Clamp(c.x - splatMin.x, 0, splat.GetLength(1) - 1), z = Mathf.Clamp(c.y - splatMin.y, 0, splat.GetLength(0) - 1);
        return splat[z, x, layer];
    }

    static int Dominant(Vector2Int c, out float weight, out float trail)
    {
        int x = Mathf.Clamp(c.x - splatMin.x, 0, splat.GetLength(1) - 1), z = Mathf.Clamp(c.y - splatMin.y, 0, splat.GetLength(0) - 1);
        int top = 0;
        for (int k = 1; k < splat.GetLength(2); k++) if (splat[z, x, k] > splat[z, x, top]) top = k;
        weight = splat[z, x, top];
        trail = TrailLayer < splat.GetLength(2) ? splat[z, x, TrailLayer] : 0f;
        return top;
    }

    /// <summary>
    /// The best opening 7-24 m from the landmark: flat, one ground layer throughout (so the cover matches it),
    /// preferably trail, clear of props and trees and of the other pits.
    /// </summary>
    static bool FindSite(Vector3 landmark, List<Vector3> trees, List<Vector3> taken, out Vector2Int best, out int bestLayer, out string why)
    {
        best = default; bestLayer = 0; why = null;
        float bestScore = float.MinValue;
        var centre = Cell(landmark);
        int reach = Mathf.CeilToInt(24f / cell);
        FetchSplat(new Vector2Int(centre.x - reach - 2, centre.y - reach - 2), 2 * reach + CellsX + CellsZ + 6);
        for (int dz = -reach; dz <= reach; dz++)
        for (int dx = -reach; dx <= reach; dx++)
        {
            var min = new Vector2Int(centre.x + dx, centre.y + dz);
            Vector3 mid = Vertex(min.x + CellsX * .5f, min.y + CellsZ * .5f);
            float distance = Vector2.Distance(new Vector2(mid.x, mid.z), new Vector2(landmark.x, landmark.z));
            if (distance < 7f || distance > 24f) continue;
            if (taken.Any(t => Vector3.Distance(t, mid) < 30f)) continue;

            // flat: the rim and a cell beyond it within .8 m
            float low = float.MaxValue, high = float.MinValue;
            for (int j = -1; j <= CellsZ + 1; j++)
                for (int i = -1; i <= CellsX + 1; i++)
                {
                    float h = data.GetHeight(min.x + i, min.y + j);
                    low = Mathf.Min(low, h); high = Mathf.Max(high, h);
                }
            if (high - low > .8f) continue;

            // one ground layer under the opening (the cover shows it); the rim at least partly the same, so the
            // cover's edge blends into the ground round it
            int layer = Dominant(new Vector2Int(min.x + CellsX / 2, min.y + CellsZ / 2), out _, out _);
            if (layer >= 4) continue; // the cover shader shows the first four layers only
            int matching = 0, rimMismatch = 0, samples = 0, rimSamples = 0;
            float trail = 0f, dominance = 0f;
            for (int j = -1; j <= CellsZ; j++)
                for (int i = -1; i <= CellsX; i++)
                {
                    var at = new Vector2Int(min.x + i, min.y + j);
                    int top = Dominant(at, out float weight, out float onTrail);
                    for (int k = 4; k < splat.GetLength(2); k++) if (Weight(at, k) > .05f) rimMismatch += 1000;
                    float mine = Weight(at, layer);
                    bool inside = i >= 0 && j >= 0 && i < CellsX && j < CellsZ;
                    if (inside)
                    {
                        samples++;
                        if (top == layer && weight >= .5f) matching++;
                        dominance += mine;
                        trail += onTrail;
                    }
                    else
                    {
                        rimSamples++;
                        if (mine < .3f) rimMismatch++;
                    }
                }
            if (rimMismatch >= 1000) continue;
            trail /= samples; dominance /= samples;

            // clear of props and trees
            Vector3 half = new Vector3(CellsX * cell * .5f + 1.5f, 2f, CellsZ * cell * .5f + 1.5f);
            if (Physics.OverlapBox(mid + Vector3.up * 1.6f, half, Quaternion.identity, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)
                .Any(c => !(c is TerrainCollider))) continue;
            float clearance = Mathf.Max(half.x, half.z) + 1f;
            if (trees.Any(t => Mathf.Abs(t.x - mid.x) < clearance && Mathf.Abs(t.z - mid.z) < clearance)) continue;

            float score = trail * 4f + dominance - (high - low) * 2f - Mathf.Abs(distance - 13f) * .05f;
            if (score <= bestScore) continue;
            bestScore = score; best = min; bestLayer = layer;
            why = $"{data.terrainLayers[layer].name}, trail {trail:F2}, rim spread {high - low:F2} m, {distance:F0} m out";
        }
        return bestScore > float.MinValue;
    }

    // ------------------------------------------------------------------ building one

    struct Kit
    {
        public Material wall;
        public List<(Mesh mesh, Material material)> spikes;
        public (Mesh mesh, Material material) twig;
    }

    static Kit Pieces()
    {
        var kit = new Kit { spikes = new List<(Mesh, Material)>() };
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(OldPitPrefab);
        if (prefab == null) return kit;
        foreach (var filter in prefab.GetComponentsInChildren<MeshFilter>(true))
        {
            var renderer = filter.GetComponent<MeshRenderer>();
            if (renderer == null || filter.sharedMesh == null) continue;
            if (filter.name.StartsWith("Visible Wooden Spike") && kit.spikes.Count < 6) kit.spikes.Add((filter.sharedMesh, renderer.sharedMaterial));
            else if (filter.name.StartsWith("Sparse Broken Cover Branch") && kit.twig.mesh == null) kit.twig = (filter.sharedMesh, renderer.sharedMaterial);
            else if (filter.name == "Solid Pit Bottom") kit.wall = renderer.sharedMaterial;
        }
        return kit;
    }

    static GameObject Build(Transform parent, Vector2Int min, int layer, Kit kit, string landmark)
    {
        var random = new System.Random(min.x * 7919 + min.y);
        float R(float a, float b) => a + (float)random.NextDouble() * (b - a);

        // perimeter of the opening, in fractional vertex coordinates, counter-clockwise from the min corner
        var rim = new List<Vector2>();
        void Edge(Vector2 from, Vector2 to, int cells)
        {
            for (int s = 0; s < cells * Subdivide; s++) rim.Add(Vector2.Lerp(from, to, s / (float)(cells * Subdivide)));
        }
        Vector2 a = min, b = min + new Vector2(CellsX, 0), c = min + new Vector2(CellsX, CellsZ), d = min + new Vector2(0, CellsZ);
        Edge(a, b, CellsX); Edge(b, c, CellsZ); Edge(c, d, CellsX); Edge(d, a, CellsZ);
        var rimWorld = rim.Select(p => Vertex(p.x, p.y)).ToList();
        float rimLow = rimWorld.Min(p => p.y);
        Vector3 centre = Vertex(min.x + CellsX * .5f, min.y + CellsZ * .5f);
        centre.y = rimWorld.Average(p => p.y);
        float bottom = rimLow - Depth;

        var root = new GameObject(PitName + " (" + landmark + ")");
        Undo.RegisterCreatedObjectUndo(root, "Rebuild pitfalls");
        root.transform.SetParent(parent, false);
        root.transform.position = centre;
        Vector3 Local(Vector3 world) => world - centre;

        // the shaft: a wall hanging from every rim segment straight down, facing in
        var wall = new Mesh { name = "Pitfall Shaft" };
        var verts = new List<Vector3>(); var uvs = new List<Vector2>(); var tris = new List<int>();
        float run = 0f;
        for (int s = 0; s < rimWorld.Count; s++)
        {
            Vector3 p = rimWorld[s], q = rimWorld[(s + 1) % rimWorld.Count];
            float len = Vector3.Distance(new Vector3(p.x, 0, p.z), new Vector3(q.x, 0, q.z));
            int v = verts.Count;
            verts.Add(Local(p)); verts.Add(Local(q));
            verts.Add(Local(new Vector3(p.x, bottom, p.z))); verts.Add(Local(new Vector3(q.x, bottom, q.z)));
            uvs.Add(new Vector2(run, p.y - bottom)); uvs.Add(new Vector2(run + len, q.y - bottom));
            uvs.Add(new Vector2(run, 0f)); uvs.Add(new Vector2(run + len, 0f));
            run += len;
            // the rim runs counter-clockwise seen from above, so this winding faces the inside
            tris.AddRange(new[] { v, v + 1, v + 2, v + 1, v + 3, v + 2 });
        }
        wall.SetVertices(verts); wall.SetUVs(0, uvs); wall.SetTriangles(tris, 0);
        wall.RecalculateNormals(); wall.RecalculateBounds();
        FixInward(wall, Vector3.zero);
        var shaft = Part(root.transform, "Shaft", wall, kit.wall);
        shaft.AddComponent<MeshCollider>().sharedMesh = wall;

        var floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
        floor.name = "Pit Floor";
        floor.transform.SetParent(root.transform, false);
        floor.transform.localPosition = new Vector3(0f, bottom - centre.y - .2f, 0f);
        floor.transform.localScale = new Vector3(CellsX * cell, .4f, CellsZ * cell);
        floor.GetComponent<MeshRenderer>().sharedMaterial = kit.wall;
        Quiet(floor.GetComponent<MeshRenderer>());

        // spikes on the floor, jittered
        int spike = 0;
        for (int iz = 0; iz < 3; iz++)
            for (int ix = 0; ix < 3; ix++)
            {
                if (kit.spikes.Count == 0) break;
                var (mesh, material) = kit.spikes[spike++ % kit.spikes.Count];
                var go = Part(root.transform, "Spike", mesh, material);
                go.transform.localPosition = new Vector3(
                    ((ix + .5f) / 3f - .5f) * CellsX * cell * .8f + R(-.25f, .25f), bottom - centre.y,
                    ((iz + .5f) / 3f - .5f) * CellsZ * cell * .8f + R(-.25f, .25f));
                go.transform.localRotation = Quaternion.Euler(R(-12f, 12f), R(0f, 360f), R(-12f, 12f));
                go.transform.localScale = Vector3.one * R(.85f, 1.25f);
            }

        // the false floor: the ground surface itself, sagging a touch, no collider
        var cover = new GameObject("Cover");
        cover.transform.SetParent(root.transform, false);
        var skin = CoverMesh(min, centre);
        Part(cover.transform, "Ground Skin", skin, CoverMaterial());
        if (kit.twig.mesh != null)
            for (int t = 0; t < 5; t++)
            {
                var twig = Part(cover.transform, "Loose Twig", kit.twig.mesh, kit.twig.material);
                float u = R(.15f, .85f), w = R(.15f, .85f);
                Vector3 at = Vertex(min.x + u * CellsX, min.y + w * CellsZ);
                float edge = Mathf.Min(Mathf.Min(u, 1f - u), Mathf.Min(w, 1f - w)) * 2f;
                at.y -= Sag * Mathf.Sin(edge * Mathf.PI * .5f) - .02f;
                twig.transform.position = at;
                twig.transform.rotation = Quaternion.Euler(R(-4f, 4f), R(0f, 360f), R(-4f, 4f));
                twig.transform.localScale = new Vector3(R(.6f, 1.3f), .05f, R(.06f, .1f));
            }

        // the trap: below the skin, inside the shaft
        var trap = new GameObject("Pitfall Trigger");
        trap.transform.SetParent(root.transform, false);
        // from just under the cover down to the floor, so a fall always ends inside it (even at a low frame rate)
        float trapTop = rimLow - .45f, trapBottom = bottom + .05f;
        trap.transform.localPosition = new Vector3(0f, (trapTop + trapBottom) * .5f - centre.y, 0f);
        var box = trap.AddComponent<BoxCollider>();
        box.isTrigger = true;
        box.size = new Vector3(CellsX * cell - .4f, trapTop - trapBottom, CellsZ * cell - .4f);
        var body = trap.AddComponent<Rigidbody>();
        body.isKinematic = true; body.useGravity = false;
        trap.AddComponent<SpikePitHazard>();
        var collapse = trap.AddComponent<PitfallCover>();
        collapse.cover = cover;
        collapse.holeMin = min;
        collapse.holeSize = new Vector2Int(CellsX, CellsZ);

        // walkers path round it
        var block = root.AddComponent<NavMeshModifierVolume>();
        block.size = new Vector3(CellsX * cell + 1.2f, 6f, CellsZ * cell + 1.2f);
        block.center = Vector3.zero;
        block.area = 1;

        SetHoles(min, new Vector2Int(CellsX, CellsZ), false);
        return root;
    }

    /// <summary>The ground over the opening, from the terrain's own vertices (so its edge meets the terrain exactly).</summary>
    static Mesh CoverMesh(Vector2Int min, Vector3 centre)
    {
        int nx = CellsX * Subdivide, nz = CellsZ * Subdivide;
        var verts = new Vector3[(nx + 1) * (nz + 1)];
        var uvs = new Vector2[verts.Length];
        for (int j = 0; j <= nz; j++)
            for (int i = 0; i <= nx; i++)
            {
                float u = i / (float)nx, w = j / (float)nz;
                Vector3 p = Vertex(min.x + u * CellsX, min.y + w * CellsZ);
                float edge = Mathf.Min(Mathf.Min(u, 1f - u), Mathf.Min(w, 1f - w)) * 2f; // 0 at the rim, 1 in the middle
                p.y -= Sag * Mathf.Sin(edge * Mathf.PI * .5f);
                verts[j * (nx + 1) + i] = p - centre;
                uvs[j * (nx + 1) + i] = new Vector2((p.x - terrain.transform.position.x) / data.size.x, (p.z - terrain.transform.position.z) / data.size.z);
            }
        var tris = new List<int>();
        for (int j = 0; j < nz; j++)
            for (int i = 0; i < nx; i++)
            {
                int v = j * (nx + 1) + i;
                tris.AddRange(new[] { v, v + nx + 1, v + 1, v + 1, v + nx + 1, v + nx + 2 });
            }
        var mesh = new Mesh { name = "Pitfall Cover" };
        mesh.vertices = verts; mesh.uv = uvs; mesh.SetTriangles(tris, 0);
        mesh.RecalculateNormals(); mesh.RecalculateTangents(); mesh.RecalculateBounds();
        return mesh;
    }

    /// <summary>Flips any wall triangle whose face points away from the shaft's axis.</summary>
    static void FixInward(Mesh mesh, Vector3 axis)
    {
        var v = mesh.vertices; var t = mesh.triangles;
        for (int i = 0; i < t.Length; i += 3)
        {
            Vector3 n = Vector3.Cross(v[t[i + 1]] - v[t[i]], v[t[i + 2]] - v[t[i]]);
            Vector3 mid = (v[t[i]] + v[t[i + 1]] + v[t[i + 2]]) / 3f;
            Vector3 toAxis = axis - mid; toAxis.y = 0f;
            if (Vector3.Dot(n, toAxis) < 0f) (t[i + 1], t[i + 2]) = (t[i + 2], t[i + 1]);
        }
        mesh.triangles = t;
        mesh.RecalculateNormals();
    }

    /// <summary>
    /// A material for DevilsHarvest/TerrainPatch: the terrain's first splat map blending its first four layers,
    /// tiled as the terrain tiles them, so the cover reads exactly as the ground round it.
    /// Sites only use layers 0-3 (the first control texture), which <see cref="FindSite"/> makes sure of.
    /// </summary>
    static Material CoverMaterial()
    {
        if (!AssetDatabase.IsValidFolder(Folder)) AssetDatabase.CreateFolder("Assets/Environment", "Pitfalls");
        const string path = Folder + "/Pitfall Ground.mat";
        var shader = Shader.Find("DevilsHarvest/TerrainPatch");
        var material = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (material == null)
        {
            material = new Material(shader);
            AssetDatabase.CreateAsset(material, path);
        }
        material.shader = shader;
        material.shaderKeywords = new string[0];
        material.SetTexture("_Control", data.alphamapTextures[0]);
        Vector4 normalScales = Vector4.one, smoothness = Vector4.zero, metallic = Vector4.zero;
        for (int i = 0; i < 4; i++)
        {
            var layer = i < data.terrainLayers.Length ? data.terrainLayers[i] : null;
            if (layer == null) continue;
            material.SetTexture("_Splat" + i, layer.diffuseTexture);
            material.SetTexture("_Normal" + i, layer.normalMapTexture);
            // the terrain tiles a layer tileSize metres per repeat over its whole size
            material.SetTextureScale("_Splat" + i, new Vector2(data.size.x / layer.tileSize.x, data.size.z / layer.tileSize.y));
            material.SetTextureOffset("_Splat" + i, new Vector2(layer.tileOffset.x / layer.tileSize.x, layer.tileOffset.y / layer.tileSize.y));
            normalScales[i] = layer.normalMapTexture != null ? layer.normalScale : 0f;
            smoothness[i] = layer.smoothness;
            metallic[i] = layer.metallic;
        }
        material.SetVector("_NormalScales", normalScales);
        material.SetVector("_Smoothness", smoothness);
        material.SetVector("_Metallic", metallic);
        EditorUtility.SetDirty(material);
        return material;
    }

    static GameObject Part(Transform parent, string name, Mesh mesh, Material material)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        var renderer = go.AddComponent<MeshRenderer>();
        renderer.sharedMaterial = material;
        Quiet(renderer);
        return go;
    }

    static void Quiet(MeshRenderer renderer)
    {
        renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        renderer.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off;
        renderer.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;
    }
}
