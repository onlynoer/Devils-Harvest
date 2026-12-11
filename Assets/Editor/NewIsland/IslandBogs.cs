using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// Devils Harvest ▸ Island ▸ Build Poison Pools and Mud.
///  - Poison pools: a basin carved into the terrain, filled with glowing green sludge (the lava shader, recoloured),
///    bubbles, a low green mist, a sickly glow and a bubbling sound. <see cref="PoisonPool"/> poisons whoever wades in.
///  - Mud: dark, wet, glossy ground painted onto the terrain with a wet sheen on top. <see cref="MudPatch"/> slows
///    the player down.
/// Sites are picked in the swamp, the corrupted wasteland and on a couple of trails: flat ground, clear of trees,
/// props and other hazards, above the sea. Running it again rebuilds the pieces at the same sites without
/// carving the terrain twice. Grass is cleared where they sit. Rebake the NavMesh afterwards.
/// </summary>
public static class IslandBogs
{
    private const string Root = "Assets/Environment/Bogs";
    private const string GroupName = "Poison Pools and Mud";
    private const int SwampMudLayer = 4, TrailLayer = 3;
    private const float PoolDepth = .85f, SurfaceBelowRim = .28f;

    private sealed class Site
    {
        public string name;
        public bool pool;
        public Vector3 centre;   // on the ground (pool: at the rim)
        public float radius;
        public int seed;
        public bool existing;
    }

    private sealed class Region
    {
        public string name;
        public Vector2 centre;
        public float radius;
        public int pools, muds;
        public Region(string name, float x, float z, float radius, int pools, int muds)
        {
            this.name = name; centre = new Vector2(x, z); this.radius = radius; this.pools = pools; this.muds = muds;
        }
    }

    private static readonly Region[] Regions =
    {
        new Region("Swamp", 772f, 312f, 85f, 2, 4),
        new Region("Wasteland", 505f, 800f, 70f, 2, 0),
        new Region("Camp Trail", 505f, 255f, 40f, 0, 1),
        new Region("Shrine Trail", 300f, 520f, 60f, 0, 1),
    };

    private static Terrain terrain;
    private static TerrainData data;

    [MenuItem("Devils Harvest/Island/Build Poison Pools and Mud")]
    private static void Menu() => Debug.Log(Build());

    /// <summary>Lists the sites a fresh build would use (and how deep each pool site already is), changing nothing.</summary>
    public static string Preview()
    {
        terrain = Terrain.activeTerrain;
        if (terrain == null) return "no terrain";
        data = terrain.terrainData;
        var log = new System.Text.StringBuilder();
        foreach (var site in FindSites(log))
            log.Append(site.name + " at " + site.centre.ToString("0.0") + " r " + site.radius.ToString("0.0") +
                       (site.pool ? " rim-centre drop " + (Rim(site) - site.centre.y).ToString("0.00") : "") + "\n");
        return log.ToString();
    }

    public static string Build()
    {
        var log = new System.Text.StringBuilder();
        terrain = Terrain.activeTerrain;
        if (terrain == null) return "IslandBogs: no active terrain in the open scene.";
        data = terrain.terrainData;
        var places = GameObject.Find("Island Places/Hazards and Signs");
        if (places == null) return "IslandBogs: 'Island Places/Hazards and Signs' not found.";

        foreach (var folder in new[] { "Materials", "Meshes", "Audio" })
            if (!AssetDatabase.IsValidFolder(Root + "/" + folder))
            {
                if (!AssetDatabase.IsValidFolder(Root)) AssetDatabase.CreateFolder("Assets/Environment", "Bogs");
                AssetDatabase.CreateFolder(Root, folder);
            }

        var kit = MakeKit(log);
        if (kit == null) return log.ToString();

        // ---- sites: the ones already built, or new ones
        Transform group = places.transform.Find(GroupName);
        var sites = new List<Site>();
        if (group != null)
        {
            foreach (Transform child in group)
            {
                var pool = child.GetComponent<PoisonPool>();
                var mud = child.GetComponent<MudPatch>();
                if (pool != null) sites.Add(new Site { name = child.name, pool = true, centre = pool.builtCentre, radius = pool.builtRadius, seed = pool.builtSeed, existing = true });
                else if (mud != null) sites.Add(new Site { name = child.name, pool = false, centre = mud.builtCentre, radius = mud.builtRadius, seed = mud.builtSeed, existing = true });
            }
            Undo.DestroyObjectImmediate(group.gameObject);
        }
        if (sites.Count == 0) sites = FindSites(log);
        if (sites.Count == 0) return log.Append("No sites found.").ToString();

        var groupObject = new GameObject(GroupName);
        Undo.RegisterCreatedObjectUndo(groupObject, "Build poison pools and mud");
        groupObject.transform.SetParent(places.transform, false);
        group = groupObject.transform;

        // ---- terrain: carve, paint, clear grass (new sites only)
        var fresh = sites.Where(s => !s.existing).ToList();
        var undo = new List<Object> { data };
        undo.AddRange(data.alphamapTextures);
        Undo.RegisterCompleteObjectUndo(undo.ToArray(), "Build poison pools and mud");
        foreach (var site in fresh.Where(s => s.pool)) Carve(site);
        foreach (var site in fresh) Paint(site);
        foreach (var site in sites) ClearGrass(site);
        EditorUtility.SetDirty(data);

        // ---- the pieces
        foreach (var site in sites)
        {
            var go = site.pool ? BuildPool(site, kit) : BuildMud(site, kit);
            go.transform.SetParent(group, true);
            log.Append((site.pool ? "pool " : "mud ") + site.name + " at " + site.centre.ToString("0.0") + " r " + site.radius.ToString("0.0") + (site.existing ? " (rebuilt)" : " (new)") + "\n");
        }

        AssetDatabase.SaveAssets();
        EditorSceneManager.MarkSceneDirty(places.scene);
        return log.ToString();
    }

    // ------------------------------------------------------------------ site picking

    private static List<Site> FindSites(System.Text.StringBuilder log)
    {
        var rng = new System.Random(2027);
        float R(float a, float b) => a + (float)rng.NextDouble() * (b - a);
        var taken = new List<(Vector3 at, float radius)>();
        var trees = data.treeInstances.Select(t => Vector3.Scale(t.position, data.size) + terrain.transform.position).ToArray();
        float sea = SeaLevel();
        var avoid = Object.FindObjectsByType<Transform>(FindObjectsInactive.Exclude)
            .Where(t => t.name.StartsWith("Hidden Pitfall") || t.name.StartsWith("Concealed Spike Pit") || t.name.StartsWith("Scree Rockfall"))
            .Select(t => t.position).ToArray();
        var sites = new List<Site>();

        foreach (var region in Regions)
        {
            for (int kind = 0; kind < 2; kind++)
            {
                bool pool = kind == 0;
                int wanted = pool ? region.pools : region.muds;
                for (int n = 0; n < wanted; n++)
                {
                    Site best = null;
                    float bestScore = float.MinValue;
                    for (int attempt = 0; attempt < 900; attempt++)
                    {
                        float angle = R(0f, Mathf.PI * 2f), dist = Mathf.Sqrt(R(0f, 1f)) * region.radius;
                        var xz = region.centre + new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * dist;
                        float radius = pool ? R(3f, 4.2f) : R(3f, 4.6f);
                        var centre = Ground(xz.x, xz.y);
                        if (!Valid(centre, radius, pool, sea, trees, taken, avoid)) continue;
                        float trail = Weight(centre, TrailLayer);
                        float score;
                        if (pool)
                        {
                            if (trail > .25f) continue; // beside the trail, not on it
                            float near = 0f;
                            for (int i = 0; i < 8; i++)
                            {
                                float a = i * Mathf.PI / 4f;
                                near = Mathf.Max(near, Weight(centre + new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * (radius + 7f), TrailLayer));
                            }
                            score = near * 2f - Flatness(centre, radius) + (float)rng.NextDouble() * .3f;
                        }
                        else score = trail * 2f + Weight(centre, SwampMudLayer) - Flatness(centre, radius) * .5f + (float)rng.NextDouble() * .3f;
                        if (score > bestScore)
                        {
                            bestScore = score;
                            best = new Site { pool = pool, centre = centre, radius = radius, seed = rng.Next(1, 99999) };
                        }
                    }
                    if (best == null) { log.Append("no room for a " + (pool ? "pool" : "mud patch") + " in " + region.name + "\n"); continue; }
                    best.name = (pool ? "Poison Pool (" : "Mud Patch (") + region.name + " " + (n + 1) + ")";
                    taken.Add((best.centre, best.radius));
                    sites.Add(best);
                }
            }
        }
        return sites;
    }

    private static bool Valid(Vector3 centre, float radius, bool pool, float sea, Vector3[] trees, List<(Vector3 at, float radius)> taken, Vector3[] avoid)
    {
        if (centre.y < sea + 1.5f) return false;
        var tp = terrain.transform.position;
        if (centre.x < tp.x + 20f || centre.z < tp.z + 20f || centre.x > tp.x + data.size.x - 20f || centre.z > tp.z + data.size.z - 20f) return false;
        if (Flatness(centre, radius) > (pool ? .7f : 1.4f)) return false;
        float clear = radius + (pool ? 2f : .6f);
        foreach (var t in trees) if (Flat(t - centre).sqrMagnitude < clear * clear) return false;
        foreach (var (at, r) in taken) if (Flat(at - centre).magnitude < r + radius + 10f) return false;
        foreach (var a in avoid) if (Flat(a - centre).magnitude < radius + 12f) return false;
        foreach (var hit in Physics.OverlapBox(centre + Vector3.up * 2.2f, new Vector3(radius + 1f, 2f, radius + 1f), Quaternion.identity, ~0, QueryTriggerInteraction.Ignore))
        {
            if (hit is TerrainCollider) continue;
            if (hit.GetComponentInParent<Creature>() != null) continue;
            return false;
        }
        return true;
    }

    private static Vector3 Flat(Vector3 v) => new Vector3(v.x, 0f, v.z);

    /// <summary>Height range of the ground around the site.</summary>
    private static float Flatness(Vector3 centre, float radius)
    {
        float min = float.MaxValue, max = float.MinValue;
        for (int ring = 0; ring < 2; ring++)
        for (int i = 0; i < 16; i++)
        {
            float a = i * Mathf.PI / 8f, r = radius * (ring == 0 ? .6f : 1.3f);
            float h = Ground(centre.x + Mathf.Cos(a) * r, centre.z + Mathf.Sin(a) * r).y;
            min = Mathf.Min(min, h);
            max = Mathf.Max(max, h);
        }
        return max - min;
    }

    private static float SeaLevel()
    {
        float sea = 0f;
        foreach (var zone in Object.FindObjectsByType<WaterDeathZone>(FindObjectsInactive.Include))
            if (zone.TryGetComponent(out Collider c)) sea = Mathf.Max(sea, c.bounds.max.y);
        return sea;
    }

    private static Vector3 Ground(float x, float z)
    {
        var p = new Vector3(x, 0f, z);
        p.y = terrain.SampleHeight(p) + terrain.transform.position.y;
        return p;
    }

    private static float Weight(Vector3 world, int layer)
    {
        if (layer >= data.alphamapLayers) return 0f;
        var local = world - terrain.transform.position;
        int x = Mathf.Clamp(Mathf.RoundToInt(local.x / data.size.x * (data.alphamapWidth - 1)), 0, data.alphamapWidth - 1);
        int z = Mathf.Clamp(Mathf.RoundToInt(local.z / data.size.z * (data.alphamapHeight - 1)), 0, data.alphamapHeight - 1);
        return data.GetAlphamaps(x, z, 1, 1)[0, 0, layer];
    }

    /// <summary>The site's outline: its radius in this direction (an irregular blob, not a circle).</summary>
    private static float Shape(Site site, float angle)
    {
        var r = new System.Random(site.seed);
        float a = (float)r.NextDouble() * 6.28f, b = (float)r.NextDouble() * 6.28f, c = (float)r.NextDouble() * 6.28f;
        return site.radius * (1f + .16f * Mathf.Sin(2f * angle + a) + .09f * Mathf.Sin(3f * angle + b) + .05f * Mathf.Sin(5f * angle + c));
    }

    /// <summary>How far out a world point is, in units of the site's outline (1 = on the edge).</summary>
    private static float Reach(Site site, float x, float z)
    {
        float dx = x - site.centre.x, dz = z - site.centre.z;
        return Mathf.Sqrt(dx * dx + dz * dz) / Shape(site, Mathf.Atan2(dz, dx));
    }

    // ------------------------------------------------------------------ terrain edits

    private static float Rim(Site site)
    {
        float rim = float.MaxValue;
        for (int i = 0; i < 24; i++)
        {
            float a = i * Mathf.PI / 12f, r = Shape(site, a) * 1.25f;
            rim = Mathf.Min(rim, Ground(site.centre.x + Mathf.Cos(a) * r, site.centre.z + Mathf.Sin(a) * r).y);
        }
        return rim;
    }

    private static void Carve(Site site)
    {
        float rim = Rim(site);
        site.centre.y = rim;
        int res = data.heightmapResolution;
        var tp = terrain.transform.position;
        float cellX = data.size.x / (res - 1), cellZ = data.size.z / (res - 1);
        float reach = site.radius * 1.5f;
        int x0 = Mathf.Max(0, Mathf.FloorToInt((site.centre.x - reach - tp.x) / cellX));
        int z0 = Mathf.Max(0, Mathf.FloorToInt((site.centre.z - reach - tp.z) / cellZ));
        int x1 = Mathf.Min(res - 1, Mathf.CeilToInt((site.centre.x + reach - tp.x) / cellX));
        int z1 = Mathf.Min(res - 1, Mathf.CeilToInt((site.centre.z + reach - tp.z) / cellZ));
        var heights = data.GetHeights(x0, z0, x1 - x0 + 1, z1 - z0 + 1);
        for (int j = 0; j <= z1 - z0; j++)
        for (int i = 0; i <= x1 - x0; i++)
        {
            float wx = tp.x + (x0 + i) * cellX, wz = tp.z + (z0 + j) * cellZ;
            float k = Reach(site, wx, wz);
            if (k >= 1.15f) continue;
            float h = tp.y + heights[j, i] * data.size.y;
            float floor = rim - PoolDepth * (1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.35f, 1f, k)));
            float w = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.8f, 1.15f, k));
            float carved = Mathf.Min(h, Mathf.Lerp(h, floor, w));
            heights[j, i] = (carved - tp.y) / data.size.y;
        }
        data.SetHeights(x0, z0, heights);
    }

    private static void Paint(Site site)
    {
        int w = data.alphamapWidth, h = data.alphamapHeight, layers = data.alphamapLayers;
        if (SwampMudLayer >= layers) return;
        var tp = terrain.transform.position;
        float cellX = data.size.x / (w - 1), cellZ = data.size.z / (h - 1);
        float reach = site.radius * 1.7f, outer = site.pool ? 1.45f : 1.2f, inner = site.pool ? 1f : .8f;
        int x0 = Mathf.Max(0, Mathf.FloorToInt((site.centre.x - reach - tp.x) / cellX));
        int z0 = Mathf.Max(0, Mathf.FloorToInt((site.centre.z - reach - tp.z) / cellZ));
        int x1 = Mathf.Min(w - 1, Mathf.CeilToInt((site.centre.x + reach - tp.x) / cellX));
        int z1 = Mathf.Min(h - 1, Mathf.CeilToInt((site.centre.z + reach - tp.z) / cellZ));
        var maps = data.GetAlphamaps(x0, z0, x1 - x0 + 1, z1 - z0 + 1);
        for (int j = 0; j <= z1 - z0; j++)
        for (int i = 0; i <= x1 - x0; i++)
        {
            float k = Reach(site, tp.x + (x0 + i) * cellX, tp.z + (z0 + j) * cellZ);
            float amount = (1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(inner, outer, k))) * .95f;
            if (amount <= 0f) continue;
            for (int l = 0; l < layers; l++)
                maps[j, i, l] = Mathf.Lerp(maps[j, i, l], l == SwampMudLayer ? 1f : 0f, amount);
        }
        data.SetAlphamaps(x0, z0, maps);
    }

    private static void ClearGrass(Site site)
    {
        int res = data.detailResolution;
        if (res <= 0 || data.detailPrototypes.Length == 0) return;
        var tp = terrain.transform.position;
        float cellX = data.size.x / res, cellZ = data.size.z / res;
        float reach = site.radius * 1.5f, inside = site.pool ? 1.3f : 1.2f;
        int x0 = Mathf.Max(0, Mathf.FloorToInt((site.centre.x - reach - tp.x) / cellX));
        int z0 = Mathf.Max(0, Mathf.FloorToInt((site.centre.z - reach - tp.z) / cellZ));
        int x1 = Mathf.Min(res - 1, Mathf.CeilToInt((site.centre.x + reach - tp.x) / cellX));
        int z1 = Mathf.Min(res - 1, Mathf.CeilToInt((site.centre.z + reach - tp.z) / cellZ));
        for (int layer = 0; layer < data.detailPrototypes.Length; layer++)
        {
            var map = data.GetDetailLayer(x0, z0, x1 - x0 + 1, z1 - z0 + 1, layer);
            bool changed = false;
            // this terrain's detail map comes back indexed [x, z]
            for (int i = 0; i < map.GetLength(0); i++)
            for (int j = 0; j < map.GetLength(1); j++)
            {
                if (map[i, j] == 0) continue;
                if (Reach(site, tp.x + (x0 + i + .5f) * cellX, tp.z + (z0 + j + .5f) * cellZ) > inside) continue;
                map[i, j] = 0;
                changed = true;
            }
            if (changed) data.SetDetailLayer(x0, z0, layer, map);
        }
    }

    // ------------------------------------------------------------------ pieces

    private sealed class Kit
    {
        public Material sludge, mud, particles;
        public PowerupData poisoned;
        public AudioClip sting, splash, bubbling, squelch;
    }

    private static GameObject BuildPool(Site site, Kit kit)
    {
        float surface = site.centre.y - SurfaceBelowRim; // a pool's centre height is its rim (set when carved)
        var root = new GameObject(site.name);
        root.transform.position = new Vector3(site.centre.x, surface, site.centre.z);

        var sludge = Part(root.transform, "Poison Sludge", SurfaceMesh(site, "Poison Pool " + site.seed, .95f), kit.sludge);
        sludge.GetComponent<MeshRenderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

        // the trigger: a cylinder from the basin floor to just above the surface
        var collider = root.AddComponent<MeshCollider>();
        collider.sharedMesh = Cylinder(site.name + " Trigger", site.radius * .82f, -PoolDepth - .1f, .4f);
        collider.convex = true;
        collider.isTrigger = true;

        var pool = root.AddComponent<PoisonPool>();
        pool.lingerSeconds = 8f;
        pool.statusEffect = kit.poisoned;
        pool.sting = Sound(kit.sting, .8f);
        pool.splash = Sound(kit.splash, .7f);
        pool.builtCentre = site.centre;
        pool.builtRadius = site.radius;
        pool.builtSeed = site.seed;

        var glow = new GameObject("Toxic Glow", typeof(Light));
        glow.transform.SetParent(root.transform, false);
        glow.transform.localPosition = Vector3.up * .9f;
        var light = glow.GetComponent<Light>();
        light.type = LightType.Point;
        light.color = new Color(.45f, 1f, .25f);
        light.range = site.radius * 2.4f;
        light.intensity = 1.6f;
        light.shadows = LightShadows.None;

        Bubbles(root.transform, site, kit.particles);
        Mist(root.transform, site, kit.particles);

        var audio = new GameObject("Bubbling", typeof(AudioSource));
        audio.transform.SetParent(root.transform, false);
        var source = audio.GetComponent<AudioSource>();
        source.clip = kit.bubbling;
        source.loop = true;
        source.playOnAwake = true;
        source.spatialBlend = 1f;
        source.rolloffMode = AudioRolloffMode.Linear;
        source.minDistance = 2f;
        source.maxDistance = 18f;
        source.volume = .55f;
        source.dopplerLevel = 0f;
        return root;
    }

    private static GameObject BuildMud(Site site, Kit kit)
    {
        var root = new GameObject(site.name);
        root.transform.position = site.centre;
        var rotation = Quaternion.Euler(0f, new System.Random(site.seed).Next(0, 360), 0f);

        var wet = Part(root.transform, "Wet Mud", GroundMesh(site, "Mud Patch " + site.seed, rotation), kit.mud);
        var renderer = wet.GetComponent<MeshRenderer>();
        renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

        var collider = root.AddComponent<MeshCollider>();
        collider.sharedMesh = Cylinder(site.name + " Trigger", site.radius * .85f, -.8f, 1.8f);
        collider.convex = true;
        collider.isTrigger = true;

        var mud = root.AddComponent<MudPatch>();
        mud.squelch = Sound(kit.squelch, .75f);
        mud.builtCentre = site.centre;
        mud.builtRadius = site.radius;
        mud.builtSeed = site.seed;
        return root;
    }

    private static GameObject Part(Transform parent, string name, Mesh mesh, Material material)
    {
        var go = new GameObject(name, typeof(MeshFilter), typeof(MeshRenderer));
        go.transform.SetParent(parent, false);
        go.GetComponent<MeshFilter>().sharedMesh = mesh;
        go.GetComponent<MeshRenderer>().sharedMaterial = material;
        return go;
    }

    private static SoundEffect Sound(AudioClip clip, float volume) =>
        new SoundEffect { clips = clip != null ? new[] { clip } : new AudioClip[0], volume = volume, pitchVariation = .08f };

    /// <summary>The flat liquid surface, following the pool's outline (local, y = 0).</summary>
    private static Mesh SurfaceMesh(Site site, string name, float edge)
    {
        const int rings = 7, segments = 40;
        var verts = new List<Vector3> { Vector3.zero };
        var uvs = new List<Vector2> { new Vector2(site.centre.x, site.centre.z) };
        for (int r = 1; r <= rings; r++)
        for (int s = 0; s < segments; s++)
        {
            float a = s * Mathf.PI * 2f / segments, k = (float)r / rings;
            float radius = Shape(site, a) * edge * k;
            var p = new Vector3(Mathf.Cos(a) * radius, 0f, Mathf.Sin(a) * radius);
            verts.Add(p);
            uvs.Add(new Vector2(site.centre.x + p.x, site.centre.z + p.z));
        }
        return SaveMesh(name, verts, uvs, Disc(rings, segments), null);
    }

    /// <summary>The wet sheen over a mud patch: hugs the ground just above it. UVs map the mud texture across it.</summary>
    private static Mesh GroundMesh(Site site, string name, Quaternion rotation)
    {
        const int rings = 9, segments = 36;
        float size = site.radius * 1.3f;
        var verts = new List<Vector3>();
        var uvs = new List<Vector2>();
        void Add(Vector3 local)
        {
            var world = site.centre + local;
            world.y = Ground(world.x, world.z).y + .03f;
            verts.Add(world - site.centre);
            var turned = Quaternion.Inverse(rotation) * local;
            uvs.Add(new Vector2(.5f + turned.x / (2f * size), .5f + turned.z / (2f * size)));
        }
        Add(Vector3.zero);
        for (int r = 1; r <= rings; r++)
        for (int s = 0; s < segments; s++)
        {
            float a = s * Mathf.PI * 2f / segments, k = (float)r / rings * size;
            Add(new Vector3(Mathf.Cos(a) * k, 0f, Mathf.Sin(a) * k));
        }
        return SaveMesh(name, verts, uvs, Disc(rings, segments), null);
    }

    private static List<int> Disc(int rings, int segments)
    {
        var tris = new List<int>();
        for (int s = 0; s < segments; s++) { tris.Add(0); tris.Add(1 + (s + 1) % segments); tris.Add(1 + s); }
        for (int r = 1; r < rings; r++)
        for (int s = 0; s < segments; s++)
        {
            int a = 1 + (r - 1) * segments + s, b = 1 + (r - 1) * segments + (s + 1) % segments;
            int c = 1 + r * segments + s, d = 1 + r * segments + (s + 1) % segments;
            tris.Add(a); tris.Add(b); tris.Add(c);
            tris.Add(b); tris.Add(d); tris.Add(c);
        }
        return tris;
    }

    private static Mesh Cylinder(string name, float radius, float bottom, float top)
    {
        const int segments = 20;
        var verts = new List<Vector3>();
        for (int s = 0; s < segments; s++)
        {
            float a = s * Mathf.PI * 2f / segments;
            verts.Add(new Vector3(Mathf.Cos(a) * radius, bottom, Mathf.Sin(a) * radius));
            verts.Add(new Vector3(Mathf.Cos(a) * radius, top, Mathf.Sin(a) * radius));
        }
        var tris = new List<int>();
        for (int s = 0; s < segments; s++)
        {
            int a = s * 2, b = (s + 1) % segments * 2;
            tris.AddRange(new[] { a, a + 1, b, b, a + 1, b + 1 });
        }
        for (int s = 1; s < segments - 1; s++)
        {
            tris.AddRange(new[] { 0, s * 2, (s + 1) * 2 });
            tris.AddRange(new[] { 1, (s + 1) * 2 + 1, s * 2 + 1 });
        }
        return SaveMesh(name, verts, null, tris, null);
    }

    private static Mesh SaveMesh(string name, List<Vector3> verts, List<Vector2> uvs, List<int> tris, Mesh _)
    {
        string path = Root + "/Meshes/" + Safe(name) + ".asset";
        var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(path);
        bool create = mesh == null;
        if (create) mesh = new Mesh();
        mesh.Clear();
        mesh.name = name;
        mesh.SetVertices(verts);
        if (uvs != null) mesh.SetUVs(0, uvs);
        mesh.SetTriangles(tris, 0);
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
        if (create) AssetDatabase.CreateAsset(mesh, path);
        else EditorUtility.SetDirty(mesh);
        return mesh;
    }

    private static string Safe(string name)
    {
        foreach (char c in Path.GetInvalidFileNameChars()) name = name.Replace(c, '-');
        return name.Replace('(', '-').Replace(')', '-');
    }

    private static void Bubbles(Transform parent, Site site, Material material)
    {
        var go = new GameObject("Bubbles", typeof(ParticleSystem));
        go.transform.SetParent(parent, false);
        go.transform.localPosition = Vector3.up * .02f;
        go.transform.localRotation = Quaternion.Euler(-90f, 0f, 0f);
        var ps = go.GetComponent<ParticleSystem>();
        var main = ps.main;
        main.loop = true;
        main.startLifetime = new ParticleSystem.MinMaxCurve(.5f, 1.1f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(.05f, .25f);
        main.startSize = new ParticleSystem.MinMaxCurve(.08f, .26f);
        main.startColor = new ParticleSystem.MinMaxGradient(new Color(.55f, 1f, .3f, .9f), new Color(.25f, .75f, .12f, .8f));
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.maxParticles = 80;
        main.prewarm = true;
        var emission = ps.emission;
        emission.rateOverTime = 5f + site.radius * 2f;
        var shape = ps.shape;
        shape.shapeType = ParticleSystemShapeType.Circle;
        shape.radius = site.radius * .62f;
        var size = ps.sizeOverLifetime;
        size.enabled = true;
        size.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, .3f), new Keyframe(.85f, 1f), new Keyframe(1f, 1.4f)));
        var colour = ps.colorOverLifetime;
        colour.enabled = true;
        var fade = new Gradient();
        fade.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                     new[] { new GradientAlphaKey(.9f, 0f), new GradientAlphaKey(.9f, .85f), new GradientAlphaKey(0f, 1f) });
        colour.color = fade;
        var renderer = go.GetComponent<ParticleSystemRenderer>();
        renderer.sharedMaterial = material;
        renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
    }

    private static void Mist(Transform parent, Site site, Material material)
    {
        var go = new GameObject("Toxic Mist", typeof(ParticleSystem));
        go.transform.SetParent(parent, false);
        go.transform.localPosition = Vector3.up * .25f;
        go.transform.localRotation = Quaternion.Euler(-90f, 0f, 0f);
        var ps = go.GetComponent<ParticleSystem>();
        var main = ps.main;
        main.loop = true;
        main.startLifetime = new ParticleSystem.MinMaxCurve(5f, 8f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(.05f, .2f);
        main.startSize = new ParticleSystem.MinMaxCurve(1.6f, 3.2f);
        main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
        main.startColor = new Color(.45f, .9f, .25f, .16f);
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.maxParticles = 40;
        main.prewarm = true;
        var emission = ps.emission;
        emission.rateOverTime = 1.2f + site.radius * .4f;
        var shape = ps.shape;
        shape.shapeType = ParticleSystemShapeType.Circle;
        shape.radius = site.radius * .8f;
        var colour = ps.colorOverLifetime;
        colour.enabled = true;
        var fade = new Gradient();
        fade.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                     new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, .3f), new GradientAlphaKey(0f, 1f) });
        colour.color = fade;
        var rotation = ps.rotationOverLifetime;
        rotation.enabled = true;
        rotation.z = new ParticleSystem.MinMaxCurve(-.15f, .15f);
        var renderer = go.GetComponent<ParticleSystemRenderer>();
        renderer.sharedMaterial = material;
        renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
    }

    // ------------------------------------------------------------------ assets

    private static Kit MakeKit(System.Text.StringBuilder log)
    {
        var kit = new Kit();
        var lava = AssetDatabase.LoadAssetAtPath<Material>("Assets/Environment/Materials/Molten Lava.mat");
        if (lava == null) { log.Append("Missing Assets/Environment/Materials/Molten Lava.mat (the sludge uses its shader)."); return null; }

        kit.sludge = MaterialAt(Root + "/Materials/Poison Sludge.mat", lava.shader);
        kit.sludge.CopyPropertiesFromMaterial(lava);
        kit.sludge.SetColor("_HotColor", new Color(.9f, 3.1f, .35f));
        kit.sludge.SetColor("_WarmColor", new Color(.22f, 1.05f, .07f));
        kit.sludge.SetColor("_CrustColor", new Color(.018f, .045f, .012f));
        kit.sludge.SetFloat("_Glow", .5f);
        kit.sludge.SetFloat("_Tiling", .32f);
        kit.sludge.SetFloat("_CrustAmount", .6f);
        kit.sludge.SetFloat("_CrustScale", .5f);
        kit.sludge.SetFloat("_FlowSpeed", .045f);
        kit.sludge.SetFloat("_WaveHeight", .02f);
        kit.sludge.SetFloat("_WaveSpeed", .35f);
        EditorUtility.SetDirty(kit.sludge);

        var mudTexture = MudTexture(Root + "/Materials/Wet Mud.png");
        kit.mud = MaterialAt(Root + "/Materials/Wet Mud.mat", Shader.Find("Universal Render Pipeline/Lit"));
        kit.mud.SetTexture("_BaseMap", mudTexture);
        kit.mud.SetColor("_BaseColor", new Color(.5f, .4f, .33f, 1f)); // darker than the painted ground: soaked
        kit.mud.SetFloat("_Smoothness", .5f);
        kit.mud.SetFloat("_EnvironmentReflections", 0f); // a wet glint from the sun, not a mirror of the sky
        kit.mud.EnableKeyword("_ENVIRONMENTREFLECTIONS_OFF");
        kit.mud.SetFloat("_Metallic", 0f);
        kit.mud.SetFloat("_Surface", 1f);
        kit.mud.SetFloat("_Blend", 0f);
        kit.mud.SetFloat("_ZWrite", 0f);
        kit.mud.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
        kit.mud.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
        kit.mud.SetFloat("_SrcBlendAlpha", (float)UnityEngine.Rendering.BlendMode.One);
        kit.mud.SetFloat("_DstBlendAlpha", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
        kit.mud.SetFloat("_ReceiveShadows", 1f);
        kit.mud.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        kit.mud.SetOverrideTag("RenderType", "Transparent");
        kit.mud.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent - 10; // under other see-through things
        kit.mud.SetShaderPassEnabled("DepthOnly", false);
        kit.mud.SetShaderPassEnabled("ShadowCaster", false);
        EditorUtility.SetDirty(kit.mud);

        // soft round puffs for the bubbles and mist (alpha blended, tinted by the particle colour)
        var puff = PuffTexture(Root + "/Materials/Soft Puff.png");
        kit.particles = MaterialAt(Root + "/Materials/Bog Particles.mat", Shader.Find("Universal Render Pipeline/Particles/Unlit"));
        kit.particles.SetTexture("_BaseMap", puff);
        kit.particles.SetColor("_BaseColor", Color.white);
        kit.particles.SetFloat("_Surface", 1f);
        kit.particles.SetFloat("_Blend", 0f);
        kit.particles.SetFloat("_ZWrite", 0f);
        kit.particles.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
        kit.particles.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
        kit.particles.SetFloat("_ColorMode", 0f);
        kit.particles.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        kit.particles.SetOverrideTag("RenderType", "Transparent");
        kit.particles.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
        EditorUtility.SetDirty(kit.particles);

        string statusPath = Root + "/Poisoned.asset";
        kit.poisoned = AssetDatabase.LoadAssetAtPath<PowerupData>(statusPath);
        if (kit.poisoned == null)
        {
            kit.poisoned = ScriptableObject.CreateInstance<PowerupData>();
            AssetDatabase.CreateAsset(kit.poisoned, statusPath);
        }
        kit.poisoned.displayName = "Poisoned";
        kit.poisoned.color = new Color(.45f, .95f, .2f);
        kit.poisoned.duration = 8f;
        kit.poisoned.modifiers = new PowerupModifier[0];
        EditorUtility.SetDirty(kit.poisoned);

        kit.sting = Wav(Root + "/Audio/Poison Sting.wav", StingSound());
        kit.splash = Wav(Root + "/Audio/Poison Splash.wav", SplashSound());
        kit.bubbling = Wav(Root + "/Audio/Poison Bubbling.wav", BubblingSound());
        kit.squelch = Wav(Root + "/Audio/Mud Squelch.wav", SquelchSound());
        return kit;
    }

    private static Material MaterialAt(string path, Shader shader)
    {
        var material = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (material == null)
        {
            material = new Material(shader);
            AssetDatabase.CreateAsset(material, path);
        }
        else if (material.shader != shader) material.shader = shader;
        return material;
    }

    private static Texture2D PuffTexture(string path)
    {
        const int size = 64;
        var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
        var px = new Color[size * size];
        for (int y = 0; y < size; y++)
        for (int x = 0; x < size; x++)
        {
            float u = (x + .5f) / size * 2f - 1f, v = (y + .5f) / size * 2f - 1f;
            float d = Mathf.Sqrt(u * u + v * v);
            float a = Mathf.Pow(Mathf.Clamp01(1f - d), 1.6f);
            px[y * size + x] = new Color(1f, 1f, 1f, a);
        }
        tex.SetPixels(px);
        tex.Apply();
        File.WriteAllBytes(path, tex.EncodeToPNG());
        Object.DestroyImmediate(tex);
        AssetDatabase.ImportAsset(path);
        var importer = (TextureImporter)AssetImporter.GetAtPath(path);
        importer.alphaIsTransparency = true;
        importer.wrapMode = TextureWrapMode.Clamp;
        importer.SaveAndReimport();
        return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
    }

    /// <summary>Dark wet mud: an irregular blob, near-black brown with darker puddles, soft ragged edges.</summary>
    private static Texture2D MudTexture(string path)
    {
        const int size = 256;
        var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
        var px = new Color[size * size];
        for (int y = 0; y < size; y++)
        for (int x = 0; x < size; x++)
        {
            float u = (x + .5f) / size * 2f - 1f, v = (y + .5f) / size * 2f - 1f;
            float d = Mathf.Sqrt(u * u + v * v);
            float edge = Mathf.PerlinNoise(x * .025f + 3.1f, y * .025f + 7.7f) * .45f + Mathf.PerlinNoise(x * .09f, y * .09f) * .15f;
            float a = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.62f, .86f, d + edge - .3f));
            float puddle = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.55f, .7f, Mathf.PerlinNoise(x * .04f + 11f, y * .04f + 5f)));
            float grain = Mathf.PerlinNoise(x * .3f, y * .3f) * .03f;
            var colour = Color.Lerp(new Color(.13f + grain, .09f + grain, .06f), new Color(.05f, .035f, .025f), puddle);
            colour.a = a * Mathf.Lerp(.9f, .98f, puddle);
            px[y * size + x] = colour;
        }
        tex.SetPixels(px);
        tex.Apply();
        File.WriteAllBytes(path, tex.EncodeToPNG());
        Object.DestroyImmediate(tex);
        AssetDatabase.ImportAsset(path);
        var importer = (TextureImporter)AssetImporter.GetAtPath(path);
        importer.alphaIsTransparency = true;
        importer.wrapMode = TextureWrapMode.Clamp;
        importer.mipmapEnabled = true;
        importer.SaveAndReimport();
        return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
    }

    // ------------------------------------------------------------------ sounds

    private const int Rate = 44100;
    private static readonly System.Random Noise = new System.Random(77);
    private static float N() => (float)Noise.NextDouble() * 2f - 1f;

    private static AudioClip Wav(string path, float[] samples)
    {
        float peak = 0f;
        foreach (float v in samples) peak = Mathf.Max(peak, Mathf.Abs(v));
        float gain = peak > 0f ? .9f / peak : 1f;
        using (var stream = new FileStream(path, FileMode.Create))
        using (var writer = new BinaryWriter(stream))
        {
            int bytes = samples.Length * 2;
            writer.Write(System.Text.Encoding.ASCII.GetBytes("RIFF")); writer.Write(36 + bytes);
            writer.Write(System.Text.Encoding.ASCII.GetBytes("WAVEfmt ")); writer.Write(16); writer.Write((short)1); writer.Write((short)1);
            writer.Write(Rate); writer.Write(Rate * 2); writer.Write((short)2); writer.Write((short)16);
            writer.Write(System.Text.Encoding.ASCII.GetBytes("data")); writer.Write(bytes);
            foreach (float v in samples) writer.Write((short)Mathf.RoundToInt(Mathf.Clamp(v * gain, -1f, 1f) * short.MaxValue));
        }
        AssetDatabase.ImportAsset(path);
        return AssetDatabase.LoadAssetAtPath<AudioClip>(path);
    }

    /// <summary>A short bubble: a pitch that rises as it pops.</summary>
    private static void Bubble(float[] s, float at, float pitch, float level)
    {
        int start = (int)(at * Rate), n = (int)(.05f * Rate);
        float phase = 0f;
        for (int i = 0; i < n && start + i < s.Length; i++)
        {
            float t = i / (float)Rate;
            phase += 2f * Mathf.PI * pitch * (1f + t * 30f) / Rate;
            s[start + i] += Mathf.Sin(phase) * Mathf.Exp(-t * 70f) * Mathf.Clamp01(t / .002f) * level;
        }
    }

    /// <summary>The poison biting: a caustic hiss with crackles.</summary>
    private static float[] StingSound()
    {
        var s = new float[(int)(.8f * Rate)];
        float prev = 0f;
        for (int i = 0; i < s.Length; i++)
        {
            float t = i / (float)Rate, n = N();
            float hiss = n - prev; prev = n; // bright noise
            float env = Mathf.Clamp01(t / .02f) * Mathf.Exp(-t * 4f);
            s[i] = hiss * env * .5f + (Noise.NextDouble() < .002 ? N() * env : 0f);
        }
        for (int b = 0; b < 6; b++) Bubble(s, .05f + b * .09f, 300f + b * 40f, .4f);
        return s;
    }

    private static float[] SplashSound()
    {
        var s = new float[(int)(.7f * Rate)];
        float low = 0f;
        for (int i = 0; i < s.Length; i++)
        {
            float t = i / (float)Rate;
            low += (N() - low) * .08f;
            s[i] = low * Mathf.Clamp01(t / .01f) * Mathf.Exp(-t * 7f) * 2.2f;
        }
        for (int b = 0; b < 9; b++) Bubble(s, .04f + (float)Noise.NextDouble() * .5f, 160f + (float)Noise.NextDouble() * 260f, .5f);
        return s;
    }

    /// <summary>A loop of thick bubbling over a low churn.</summary>
    private static float[] BubblingSound()
    {
        const float seconds = 4f;
        var s = new float[(int)(seconds * Rate)];
        float low = 0f;
        for (int i = 0; i < s.Length; i++)
        {
            low += (N() - low) * .02f;
            s[i] = low * .6f;
        }
        for (float at = .05f; at < seconds - .1f; at += .06f + (float)Noise.NextDouble() * .25f)
            Bubble(s, at, 110f + (float)Noise.NextDouble() * 240f, .35f + (float)Noise.NextDouble() * .4f);
        // fade the churn in and out at the loop point so it doesn't click
        int fade = Rate / 20;
        for (int i = 0; i < fade; i++) { float k = i / (float)fade; s[i] *= k; s[s.Length - 1 - i] *= k; }
        return s;
    }

    /// <summary>A boot sinking into mud.</summary>
    private static float[] SquelchSound()
    {
        var s = new float[(int)(.5f * Rate)];
        float low = 0f, phase = 0f;
        for (int i = 0; i < s.Length; i++)
        {
            float t = i / (float)Rate;
            float cutoff = Mathf.Lerp(.25f, .03f, Mathf.Clamp01(t / .25f));
            low += (N() - low) * cutoff;
            phase += 2f * Mathf.PI * Mathf.Lerp(120f, 55f, Mathf.Clamp01(t / .3f)) / Rate;
            float env = Mathf.Clamp01(t / .015f) * Mathf.Exp(-t * 8f);
            s[i] = (low * 1.4f + Mathf.Sin(phase) * .6f) * env;
        }
        Bubble(s, .18f, 140f, .5f);
        return s;
    }
}
