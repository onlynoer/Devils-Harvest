using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using L = NewIslandLayout;

/// <summary>
/// Builds the new island's terrain from <see cref="NewIslandLayout"/>: painted textures (generated, tileable, with
/// normal maps), terrain layers, the heightmap with trails and levelled places cut in, and the texture painting.
/// Re-runnable: it rewrites the same assets. Foliage is done by <see cref="NewIslandFoliageBuilder"/>.
/// </summary>
public static class NewIslandTerrainBuilder
{
    public const string TerrainFolder = "Assets/Environment/Terrain/New Island";
    public const string TextureFolder = "Assets/Environment/Textures/New Island";
    public const string DataPath = TerrainFolder + "/New Island Terrain.asset";
    public const int HeightRes = 1025, SplatRes = 1024;
    const int TexSize = 512;

    public enum Layer { Meadow, ForestFloor, Sand, Dirt, Mud, Rock, Ash, LavaCracks }

    // ------------------------------------------------------------------ entry points

    public static TerrainData BuildTerrainData()
    {
        EnsureFolder("Assets/Environment/Terrain", "New Island");
        EnsureFolder("Assets/Environment/Textures", "New Island");
        var data = AssetDatabase.LoadAssetAtPath<TerrainData>(DataPath);
        if (data == null)
        {
            data = new TerrainData();
            AssetDatabase.CreateAsset(data, DataPath);
        }
        data.heightmapResolution = HeightRes;
        data.alphamapResolution = SplatRes;
        data.baseMapResolution = 1024;
        data.size = new Vector3(L.Size, L.MaxHeight, L.Size);

        float[,] heights = Heights(out float[,] trailDist);
        var normalized = new float[HeightRes, HeightRes];
        for (int z = 0; z < HeightRes; z++)
            for (int x = 0; x < HeightRes; x++)
                normalized[z, x] = Mathf.Clamp01(heights[z, x] / L.MaxHeight);
        data.SetHeights(0, 0, normalized);

        data.terrainLayers = Layers();
        Paint(data, heights, trailDist);
        EditorUtility.SetDirty(data);
        AssetDatabase.SaveAssets();
        TrailDistanceCache = trailDist;
        return data;
    }

    /// <summary>Distance (m) to the nearest trail centreline per heightmap cell, from the last build (null before).</summary>
    public static float[,] TrailDistanceCache;

    // ------------------------------------------------------------------ heights

    static float Cell => L.Size / (HeightRes - 1);

    public static float[,] Heights(out float[,] trailDist)
    {
        int n = HeightRes;
        var h = new float[n, n];
        for (int z = 0; z < n; z++)
            for (int x = 0; x < n; x++)
                h[z, x] = L.RawHeight(x * Cell, z * Cell);

        // levelled places
        foreach (L.Pad pad in L.Pads())
        {
            float target = pad.height >= 0f ? pad.height : Sample(h, pad.at.x, pad.at.y);
            ForEachCellNear(pad.at, pad.radius + pad.blend, (x, z, d) =>
                h[z, x] = Mathf.Lerp(h[z, x], target, L.SS(pad.radius + pad.blend, pad.radius, d)));
        }

        GambleHollow(h);
        DealerAlcove(h);
        trailDist = CutTrails(h);
        RelaxTrails(h, trailDist);
        return h;
    }

    /// <summary>Smooths the trail band so crossings and switchback corners don't leave steps mobs can't climb.</summary>
    static void RelaxTrails(float[,] h, float[,] trailDist)
    {
        int n = HeightRes;
        var tmp = new float[n, n];
        for (int it = 0; it < 12; it++)
        {
            for (int z = 1; z < n - 1; z++)
                for (int x = 1; x < n - 1; x++)
                {
                    float d = trailDist[z, x];
                    if (d > L.TrailHalfWidth + 3f) { tmp[z, x] = h[z, x]; continue; }
                    float avg = (h[z, x] * 2f + h[z - 1, x] + h[z + 1, x] + h[z, x - 1] + h[z, x + 1]
                                 + .7f * (h[z - 1, x - 1] + h[z - 1, x + 1] + h[z + 1, x - 1] + h[z + 1, x + 1])) / 8.8f;
                    tmp[z, x] = Mathf.Lerp(h[z, x], avg, L.SS(L.TrailHalfWidth + 3f, L.TrailHalfWidth, d) * .8f);
                }
            for (int z = 1; z < n - 1; z++)
                for (int x = 1; x < n - 1; x++) h[z, x] = tmp[z, x];
        }
    }

    /// <summary>A hidden hollow in the deep woods: a ring of steep rock with one narrow crevice in.</summary>
    static void GambleHollow(float[,] h)
    {
        float floorH = Sample(h, L.GambleDen.x, L.GambleDen.y);
        float r = L.GambleRadius;
        ForEachCellNear(L.GambleDen, r + 70f, (x, z, d) =>
        {
            Vector2 p = new Vector2(x * Cell, z * Cell);
            Vector2 dir = (p - L.GambleDen).normalized;
            // distance off the crevice's centreline, measured across it
            float along = Vector2.Dot(p - L.GambleDen, L.GambleGapDir);
            float across = Mathf.Abs(Vector3.Cross(L.GambleGapDir, p - L.GambleDen).z);
            float gap = along > 0f ? L.SS(2.6f, 1.4f, across) : 0f;
            // a ragged ring, not a stamp: its radius wanders with the angle and with rough local noise
            float dd = d * (1f + .14f * L.Fbm(dir.x * 1.7f + 5f, dir.y * 1.7f + 5f, 2, 72f)) + 2.5f * L.Fbm(p.x / 5f, p.y / 5f, 2, 73f);
            float ring = L.SS(r + 24f, r + 6f, dd) * L.SS(r - .5f, r + 3.5f, d);
            float crag = 13f + 7f * L.Ridged(p.x / 9f, p.y / 9f, 2, 71f);
            float rise = ring * (1f - gap);
            if (rise > .001f) h[z, x] = Mathf.Lerp(h[z, x], Mathf.Max(h[z, x], floorH + crag), rise);
            // the crevice floor: nearly level through the rocks, then a ramp (~17°) up and out until it meets the ground
            float crevice = floorH + .3f + .06f * Mathf.Min(along - r, 22f) + .3f * Mathf.Max(0f, along - r - 22f);
            if (gap > .01f && along > r - 2f && along < r + 70f) h[z, x] = Mathf.Lerp(h[z, x], Mathf.Min(h[z, x], crevice), gap);
        });
    }

    /// <summary>A slot cut into the highland flank for the dealer's hideout (the roof is rock props).</summary>
    static void DealerAlcove(float[,] h)
    {
        Vector2 f = L.DealerCaveFacing.normalized;
        Vector2 mouth = L.DealerCave + f * 9f;
        float floorH = Sample(h, mouth.x, mouth.y) + .2f;
        // (the work area must reach far enough for the ramp to meet the ground; cut short, it ended as a wall)
        ForEachCellNear(L.DealerCave, 90f, (x, z, d) =>
        {
            Vector2 v = new Vector2(x * Cell, z * Cell) - L.DealerCave;
            float along = Vector2.Dot(v, f);
            float across = Mathf.Abs(v.x * f.y - v.y * f.x);
            float inSlot = L.SS(6.5f, 5f, across) * L.SS(-15f, -12.5f, along) * L.SS(16f, 9f, along);
            // inside the hill the slot is cut level; out past the mouth it only ever cuts down (no causeway)
            float slotTarget = along > 4f ? Mathf.Min(h[z, x], floorH) : floorH;
            h[z, x] = Mathf.Lerp(h[z, x], slotTarget, inSlot);
            // walls rise steeply either side of the slot (and behind it) even where the hillside is soft
            float wall = L.SS(5.6f, 7f, across) * L.SS(15f, 10f, across) * L.SS(-20f, -15f, along) * L.SS(11f, 6f, along);
            float back = L.SS(-12.6f, -14.5f, along) * L.SS(-24f, -18f, along) * L.SS(14f, 9f, across);
            float w = Mathf.Max(wall, back);
            if (w > .001f) h[z, x] = Mathf.Max(h[z, x], Mathf.Lerp(h[z, x], floorH + 10.5f, w));
            // a walkable ramp down from the mouth (about 23 degrees), built up where the hillside falls away
            if (along > 6f && along < 85f)
            {
                float ramp = floorH - .42f * (along - 7f);
                float wr = L.SS(7f, 3.5f, across);
                if (wr > 0f) h[z, x] = Mathf.Lerp(h[z, x], Mathf.Max(h[z, x], ramp), wr);
            }
        });
    }

    /// <summary>Cuts gently graded trails between the places; returns distance-to-trail per cell.</summary>
    static float[,] CutTrails(float[,] h)
    {
        int n = HeightRes;
        var dist = new float[n, n];
        for (int z = 0; z < n; z++) for (int x = 0; x < n; x++) dist[z, x] = 999f;
        const float reach = L.TrailHalfWidth + 6f;

        for (int ti = 0; ti < L.Trails.Length; ti++)
        {
            Vector2[] trail = L.Trails[ti];
            // climbing trails find their own way up: a least-effort route over the ground (natural switchbacks)
            if (L.TrailGrades[ti] > .4f) trail = Climb(h, trail[0], trail[trail.Length - 1]);
            // sample the route every 2 m (with a gentle wander so it isn't ruler-straight)
            var pts = new List<Vector2>();
            for (int i = 0; i < trail.Length - 1; i++)
            {
                float len = Vector2.Distance(trail[i], trail[i + 1]);
                int steps = Mathf.Max(1, Mathf.CeilToInt(len / 2f));
                Vector2 side = Vector2.Perpendicular((trail[i + 1] - trail[i]).normalized);
                for (int s = 0; s < steps; s++)
                {
                    float t = s / (float)steps;
                    Vector2 p = Vector2.Lerp(trail[i], trail[i + 1], t);
                    // (no wander on climbs: switchback legs run close together and must not drift into each other)
                    float wander = L.TrailGrades[ti] > .4f ? 0f : 7f * Mathf.Sin(Mathf.PI * t) * L.Fbm(p.x / 70f, p.y / 70f, 2, 81f + i);
                    pts.Add(p + side * wander);
                }
            }
            pts.Add(trail[trail.Length - 1]);

            var ph = new float[pts.Count];
            for (int i = 0; i < pts.Count; i++) ph[i] = Mathf.Max(L.Sea + 1.2f, Sample(h, pts[i].x, pts[i].y));
            // smooth, then limit the grade both ways (about 16 degrees)
            for (int pass = 0; pass < 3; pass++)
            {
                var sm = new float[ph.Length];
                for (int i = 0; i < ph.Length; i++)
                {
                    float sum = 0f; int c = 0;
                    for (int k = -6; k <= 6; k++) { int j = Mathf.Clamp(i + k, 0, ph.Length - 1); sum += ph[j]; c++; }
                    sm[i] = sum / c;
                }
                ph = sm;
            }
            float grade = L.TrailGrades[ti] * 2f;
            for (int i = 1; i < ph.Length; i++) ph[i] = Mathf.Clamp(ph[i], ph[i - 1] - grade, ph[i - 1] + grade);
            for (int i = ph.Length - 2; i >= 0; i--) ph[i] = Mathf.Clamp(ph[i], ph[i + 1] - grade, ph[i + 1] + grade);

            // cut this trail now, so the next one (where they cross) is graded against the ground it left
            var mine = new Dictionary<int, (float d, float ht)>();
            for (int i = 0; i < pts.Count; i++)
            {
                float ht = ph[i];
                ForEachCellNear(pts[i], reach, (x, z, d) =>
                {
                    int key = z * n + x;
                    if (!mine.TryGetValue(key, out var cur) || d < cur.d) mine[key] = (d, ht);
                });
            }
            foreach (var kv in mine)
            {
                int x = kv.Key % n, z = kv.Key / n;
                float w = L.SS(reach, L.TrailHalfWidth + .5f, kv.Value.d);
                h[z, x] = Mathf.Lerp(h[z, x], kv.Value.ht, w);
                if (kv.Value.d < dist[z, x]) dist[z, x] = kv.Value.d;
            }
        }
        return dist;
    }

    /// <summary>A* over a 4 m grid: cost grows steeply with slope, so the route zigzags up hillsides.</summary>
    static Vector2[] Climb(float[,] h, Vector2 from, Vector2 to)
    {
        const float step = 8f;
        int n = Mathf.CeilToInt(L.Size / step);
        float H(int x, int z) => Sample(h, x * step, z * step);
        int Key(int x, int z) => z * n + x;
        var open = new SortedSet<(float f, int key)>();
        var g = new Dictionary<int, float>();
        var came = new Dictionary<int, int>();
        int sx = Mathf.RoundToInt(from.x / step), sz = Mathf.RoundToInt(from.y / step);
        int tx = Mathf.RoundToInt(to.x / step), tz = Mathf.RoundToInt(to.y / step);
        int start = Key(sx, sz), goal = Key(tx, tz);
        g[start] = 0f;
        open.Add((0f, start));
        int[] dx = { 1, -1, 0, 0, 1, 1, -1, -1, 2, 2, -2, -2, 1, 1, -1, -1 };
        int[] dz = { 0, 0, 1, -1, 1, -1, 1, -1, 1, -1, 1, -1, 2, -2, 2, -2 };
        int guard = 0;
        while (open.Count > 0 && guard++ < 400000)
        {
            var cur = open.Min; open.Remove(cur);
            if (cur.key == goal) break;
            int cx = cur.key % n, cz = cur.key / n;
            float ch = H(cx, cz);
            for (int i = 0; i < dx.Length; i++)
            {
                int nx = cx + dx[i], nz = cz + dz[i];
                if (nx < 0 || nz < 0 || nx >= n || nz >= n) continue;
                float run = step * Mathf.Sqrt(dx[i] * dx[i] + dz[i] * dz[i]);
                float grade = Mathf.Abs(H(nx, nz) - ch) / run;
                if (grade > 1f) continue;
                float cost = run * (1f + 30f * Mathf.Pow(grade / .4f, 4f));
                int k = Key(nx, nz);
                float ng = g[cur.key] + cost;
                if (g.TryGetValue(k, out float old) && old <= ng) continue;
                if (g.ContainsKey(k)) open.Remove((old + Vector2.Distance(new Vector2(nx, nz), new Vector2(tx, tz)) * step, k));
                g[k] = ng; came[k] = cur.key;
                open.Add((ng + Vector2.Distance(new Vector2(nx, nz), new Vector2(tx, tz)) * step, k));
            }
        }
        var route = new List<Vector2>();
        for (int k = goal; ; k = came[k])
        {
            route.Add(new Vector2(k % n, k / n) * step);
            if (k == start || !came.ContainsKey(k)) break;
        }
        route.Reverse();
        // keep every third node; the trail cutter adds its own gentle wander between them
        var simple = new List<Vector2>();
        for (int i = 0; i < route.Count; i += 2) simple.Add(route[i]);
        simple.Add(to);
        ClimbRoute = simple.ToArray();
        return ClimbRoute;
    }

    /// <summary>The last auto-routed climb (for set dressing and checks).</summary>
    public static Vector2[] ClimbRoute;

    // ------------------------------------------------------------------ painting

    static void Paint(TerrainData data, float[,] h, float[,] trailDist)
    {
        int res = SplatRes, layers = 8;
        var maps = new float[res, res, layers];
        float cell = L.Size / res;
        var w = new float[layers];
        for (int z = 0; z < res; z++)
            for (int x = 0; x < res; x++)
            {
                float wx = (x + .5f) * cell, wz = (z + .5f) * cell;
                float ht = Sample(h, wx, wz);
                float slope = Slope(h, wx, wz);
                float inland = L.Inland(wx, wz);
                float td = SampleNearest(trailDist, wx, wz);
                float n1 = L.Fbm(wx / 14f, wz / 14f, 2, 91f), n2 = L.Fbm(wx / 40f, wz / 40f, 2, 92f);

                for (int i = 0; i < layers; i++) w[i] = 0f;
                w[(int)Layer.Meadow] = 1f;
                float forest = Mathf.Max(L.ForestWeight(wx, wz), L.DenseForestWeight(wx, wz) * 1.2f);
                float n3 = L.Fbm(wx / 7f, wz / 7f, 2, 94f);
                Over(w, Layer.ForestFloor, L.SS(.2f, .7f, forest + .22f * n2 + .12f * n3));
                // grassy clearings in the meadow show patches of bare earth
                Over(w, Layer.Dirt, .45f * L.SS(.55f, .8f, n2) * (1f - forest));
                Over(w, Layer.Sand, L.SS(23.8f, 21.6f, ht + 1.2f * n1) * L.SS(70f, 30f, inland));
                float swamp = L.SwampWeight(wx, wz);
                Over(w, Layer.Mud, L.SS(.3f, .65f, swamp + .2f * n1) * L.SS(24f, 22f, ht));
                float hw = L.HighlandWeight(wx, wz);
                // slopes: grass gives way to dirt and loose stone, then bare rock on the steep faces
                Over(w, Layer.Dirt, .8f * L.SS(13f, 22f, slope + 5f * n1 + 3f * n3) * (1f - L.SS(.3f, .6f, swamp)));
                float rocky = Mathf.Max(L.SS(23f, 32f, slope + 6f * n1), L.SS(.78f, .95f, hw) * L.SS(.15f, .45f, n2 + .25f * n3));
                // highland grass thins to scree before the rock
                Over(w, Layer.Dirt, .35f * L.SS(.45f, .8f, hw) * L.SS(.0f, .4f, n3 + .3f));
                Over(w, Layer.Rock, rocky);
                float waste = L.WastelandWeight(wx, wz);
                float scorched = Mathf.Max(waste, L.SS(1.32f, 1.06f, L.WastelandRadial(wx, wz) + .08f * n1));
                Over(w, Layer.Ash, scorched);
                float cracks = waste * L.SS(.84f, .93f, L.Ridged(wx / 20f, wz / 20f, 2, 93f));
                foreach (Vector4 p in L.LavaPools)
                    cracks = Mathf.Max(cracks, L.SS(p.z + 14f, p.z + 1f, Vector2.Distance(new Vector2(wx, wz), new Vector2(p.x, p.y)) + 3f * n1));
                Over(w, Layer.LavaCracks, cracks);
                // trails are worn, not kept: grass grows back through the dirt in patches (same noise as the trail grass)
                float worn = TrailWear(wx, wz);
                float trail = L.SS(L.TrailHalfWidth + 1.4f, L.TrailHalfWidth - .8f, td + .9f * n1) * (1f - .6f * waste);
                Over(w, Layer.Dirt, trail * Mathf.Lerp(.65f, 1f, worn));
                // muddy, leaf-strewn stretches and forest litter along the trail, so it isn't one even surface
                Over(w, Layer.Mud, trail * .75f * L.SS(.5f, .7f, L.Fbm(wx / 11f, wz / 11f, 2, 96f)));
                Over(w, Layer.ForestFloor, trail * .6f * forest * L.SS(.35f, .6f, L.Fbm(wx / 5f, wz / 5f, 2, 97f)));
                // trampled ground in the camp
                float camp = Vector2.Distance(new Vector2(wx, wz), L.Camp);
                Over(w, Layer.Dirt, L.SS(20f, 9f, camp + 5f * n1));
                foreach (L.Pad pad in L.Pads())
                    if (pad.at != L.Camp && pad.at != L.Portal)
                        Over(w, Layer.Dirt, .8f * L.SS(pad.radius + 1.5f, pad.radius * .5f, Vector2.Distance(new Vector2(wx, wz), pad.at) + 2f * n1) * (1f - waste));

                for (int i = 0; i < layers; i++) maps[z, x, i] = w[i];
            }
        data.SetAlphamaps(0, 0, maps);
    }

    /// <summary>How bare a trail is here (0 = grown over, 1 = worn to dirt). Shared with the foliage builder.</summary>
    public static float TrailWear(float wx, float wz) => L.SS(.28f, .62f, L.Fbm(wx / 7f, wz / 7f, 2, 95f));

    /// <summary>Repaints the textures only (heights recomputed for the masks, not written).</summary>
    public static string RepaintOnly()
    {
        var data = AssetDatabase.LoadAssetAtPath<TerrainData>(DataPath);
        if (data == null) return "no terrain data";
        float[,] heights = Heights(out float[,] trailDist);
        Paint(data, heights, trailDist);
        TrailDistanceCache = trailDist;
        EditorUtility.SetDirty(data);
        AssetDatabase.SaveAssets();
        return "terrain repainted";
    }

    static void Over(float[] w, Layer layer, float amount)
    {
        amount = Mathf.Clamp01(amount);
        if (amount <= 0f) return;
        for (int i = 0; i < w.Length; i++) w[i] *= 1f - amount;
        w[(int)layer] += amount;
    }

    // ------------------------------------------------------------------ layers and textures

    /// <summary>Use the FlipGameDev Terrain &amp; Grass pack textures for the natural layers (ash and ember cracks stay generated).</summary>
    public static bool UsePackTextures = true;
    const string PackTextures = "Assets/AssetPacks/FlipGameDev/Terrain&GrassPack/Art/Textures/Terrain_Textures/";

    // layer -> (pack texture base name, tile size m, desaturation 0..1)
    static readonly Dictionary<Layer, (string tex, float tile, float desat)> PackLayers = new Dictionary<Layer, (string, float, float)>
    {
        { Layer.Meadow, ("Grass", 5f, .3f) },
        { Layer.ForestFloor, ("Grass_Leaves_1", 5f, .25f) },
        { Layer.Sand, ("Sand", 5f, 0f) },
        { Layer.Dirt, ("Mud", 4f, .1f) },          // packed earth: trails, camp, bare patches
        { Layer.Mud, ("Mud_Leaves_1", 5f, .1f) },  // wet mud with leaf litter: swamp, and puddles on trails
        { Layer.Rock, ("Rockwall", 8f, 0f) },
    };

    /// <summary>Re-applies the terrain layers (textures) without touching heights or painting.</summary>
    public static string ApplyLayers()
    {
        var data = AssetDatabase.LoadAssetAtPath<TerrainData>(DataPath);
        if (data == null) return "no terrain data";
        data.terrainLayers = Layers();
        EditorUtility.SetDirty(data);
        AssetDatabase.SaveAssets();
        return "terrain layers applied (" + (UsePackTextures ? "FlipGameDev textures" : "generated") + ")";
    }

    /// <summary>
    /// Reads a pack PNG straight from disk (raw RGB, also for normal maps), halves it down to 1024 and saves it
    /// DXT1-compressed under the island's texture folder, so the game doesn't need the pack (which isn't in git).
    /// </summary>
    static Texture2D PackTexture(string file, string assetName, bool normal, float desat)
    {
        string src = PackTextures + file;
        if (!System.IO.File.Exists(src)) throw new System.Exception("missing " + src + " (is the FlipGameDev pack imported?)");
        var raw = new Texture2D(2, 2, TextureFormat.RGBA32, false, normal);
        raw.LoadImage(System.IO.File.ReadAllBytes(src));
        int w = raw.width, h = raw.height;
        Color32[] px = raw.GetPixels32();
        Object.DestroyImmediate(raw);
        while (w > 1024)
        {
            int nw = w / 2, nh = h / 2;
            var half = new Color32[nw * nh];
            for (int y = 0; y < nh; y++)
                for (int x = 0; x < nw; x++)
                {
                    Color32 a = px[(2 * y) * w + 2 * x], b = px[(2 * y) * w + 2 * x + 1], c = px[(2 * y + 1) * w + 2 * x], d = px[(2 * y + 1) * w + 2 * x + 1];
                    half[y * nw + x] = new Color32((byte)((a.r + b.r + c.r + d.r) / 4), (byte)((a.g + b.g + c.g + d.g) / 4), (byte)((a.b + b.b + c.b + d.b) / 4), 255);
                }
            px = half; w = nw; h = nh;
        }
        if (desat > 0f)
            for (int i = 0; i < px.Length; i++)
            {
                Color c = px[i];
                float l = c.r * .3f + c.g * .59f + c.b * .11f;
                // pull toward grey and a little warmer (less saturated green)
                px[i] = (Color32)new Color(Mathf.Lerp(c.r, l * 1.06f, desat), Mathf.Lerp(c.g, l, desat), Mathf.Lerp(c.b, l * .9f, desat), 1f);
            }
        var tex = new Texture2D(w, h, TextureFormat.RGBA32, true, normal) { name = assetName, wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Trilinear, anisoLevel = 4 };
        tex.SetPixels32(px); tex.Apply(true);
        EditorUtility.CompressTexture(tex, TextureFormat.DXT1, TextureCompressionQuality.Best);
        return SaveTexture(tex, TextureFolder + "/" + assetName + ".asset");
    }

    static TerrainLayer[] Layers()
    {
        var specs = new (Layer layer, string name, float tile, float smooth)[]
        {
            (Layer.Meadow, "Meadow Grass", 13f, .05f), (Layer.ForestFloor, "Forest Floor", 10f, .08f),
            (Layer.Sand, "Island Sand", 11f, .06f), (Layer.Dirt, "Trail Dirt", 6f, .06f),
            (Layer.Mud, "Swamp Mud", 9f, .38f), (Layer.Rock, "Highland Rock", 12f, .1f),
            (Layer.Ash, "Corrupted Ash", 10f, .04f), (Layer.LavaCracks, "Ember Cracks", 8f, .12f),
        };
        var result = new TerrainLayer[specs.Length];
        foreach (var s in specs)
        {
            string path = TerrainFolder + "/" + s.name + ".terrainlayer";
            var layer = AssetDatabase.LoadAssetAtPath<TerrainLayer>(path);
            if (layer == null) { layer = new TerrainLayer(); AssetDatabase.CreateAsset(layer, path); }
            float tile = s.tile;
            Texture2D albedo, normal;
            if (UsePackTextures && PackLayers.TryGetValue(s.layer, out var pk))
            {
                albedo = PackTexture(pk.tex + "_AlbedoTransparency.png", s.name + " Pack Albedo", false, pk.desat);
                normal = PackTexture(pk.tex + "_Normal.png", s.name + " Pack Normal", true, 0f);
                tile = pk.tile;
            }
            else MakeTextures(s.layer, s.name, out albedo, out normal);
            layer.diffuseTexture = albedo;
            layer.normalMapTexture = normal;
            layer.normalScale = 1f;
            layer.tileSize = new Vector2(tile, tile);
            layer.smoothness = s.smooth;
            layer.metallic = 0f;
            EditorUtility.SetDirty(layer);
            result[(int)s.layer] = layer;
        }
        return result;
    }

    static void MakeTextures(Layer layer, string name, out Texture2D albedoAsset, out Texture2D normalAsset)
    {
        int n = TexSize;
        var col = new Color[n * n];
        var hgt = new float[n * n];
        for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                float u = x / (float)n, v = y / (float)n;
                Pixel(layer, u, v, out Color c, out float h);
                col[y * n + x] = c;
                hgt[y * n + x] = h;
            }
        var albedo = new Texture2D(n, n, TextureFormat.RGBA32, true, false) { name = name + " Albedo", wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Trilinear, anisoLevel = 4 };
        albedo.SetPixels(col); albedo.Apply(true);
        var nrm = new Color[n * n];
        float strength = layer == Layer.Rock || layer == Layer.LavaCracks ? 5f : layer == Layer.Sand ? 2.5f : 3.5f;
        for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                float dx = hgt[y * n + (x + 1) % n] - hgt[y * n + (x - 1 + n) % n];
                float dy = hgt[((y + 1) % n) * n + x] - hgt[((y - 1 + n) % n) * n + x];
                Vector3 nv = new Vector3(-dx * strength, -dy * strength, 1f).normalized;
                nrm[y * n + x] = new Color(nv.x * .5f + .5f, nv.y * .5f + .5f, nv.z * .5f + .5f, 1f);
            }
        var normal = new Texture2D(n, n, TextureFormat.RGBA32, true, true) { name = name + " Normal", wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Trilinear, anisoLevel = 4 };
        normal.SetPixels(nrm); normal.Apply(true);
        EditorUtility.CompressTexture(albedo, TextureFormat.DXT1, TextureCompressionQuality.Best);
        EditorUtility.CompressTexture(normal, TextureFormat.DXT1, TextureCompressionQuality.Best);
        albedoAsset = SaveTexture(albedo, TextureFolder + "/" + name + " Albedo.asset");
        normalAsset = SaveTexture(normal, TextureFolder + "/" + name + " Normal.asset");
    }

    static Texture2D SaveTexture(Texture2D tex, string path)
    {
        var existing = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        if (existing == null) { AssetDatabase.CreateAsset(tex, path); return tex; }
        EditorUtility.CopySerialized(tex, existing);
        EditorUtility.SetDirty(existing);
        Object.DestroyImmediate(tex);
        return existing;
    }

    // Tileable value noise (period in lattice cells) and fbm over it.
    static float Hash(int x, int y, int seed)
    {
        unchecked
        {
            int h = x * 374761393 + y * 668265263 + seed * 2147483647;
            h = (h ^ (h >> 13)) * 1274126177;
            return ((h ^ (h >> 16)) & 0xffff) / 65535f;
        }
    }

    static float TNoise(float u, float v, int period, int seed)
    {
        float x = u * period, y = v * period;
        int x0 = Mathf.FloorToInt(x), y0 = Mathf.FloorToInt(y);
        float fx = x - x0, fy = y - y0;
        fx = fx * fx * (3f - 2f * fx); fy = fy * fy * (3f - 2f * fy);
        int m(int a) => ((a % period) + period) % period;
        float a00 = Hash(m(x0), m(y0), seed), a10 = Hash(m(x0 + 1), m(y0), seed);
        float a01 = Hash(m(x0), m(y0 + 1), seed), a11 = Hash(m(x0 + 1), m(y0 + 1), seed);
        return Mathf.Lerp(Mathf.Lerp(a00, a10, fx), Mathf.Lerp(a01, a11, fx), fy);
    }

    static float TFbm(float u, float v, int period, int octaves, int seed)
    {
        float sum = 0f, amp = 1f, norm = 0f;
        for (int i = 0; i < octaves; i++) { sum += amp * TNoise(u, v, period, seed + i * 17); norm += amp; amp *= .5f; period *= 2; }
        return sum / norm;
    }

    static float TRidge(float u, float v, int period, int octaves, int seed)
    {
        float sum = 0f, amp = 1f, norm = 0f;
        for (int i = 0; i < octaves; i++)
        {
            float r = 1f - Mathf.Abs(TNoise(u, v, period, seed + i * 23) * 2f - 1f);
            sum += amp * r * r; norm += amp; amp *= .5f; period *= 2;
        }
        return sum / norm;
    }

    static Color C(float r, float g, float b) => new Color(r, g, b, 1f);

    static void Pixel(Layer layer, float u, float v, out Color c, out float h)
    {
        float big = TFbm(u, v, 3, 3, 1), mid = TFbm(u, v, 8, 3, 2), fine = TFbm(u, v, 48, 2, 3), grain = TNoise(u, v, 160, 4);
        switch (layer)
        {
            case Layer.Meadow:
            {
                float blades = TFbm(u + .02f * mid, v, 96, 2, 5);
                c = Color.Lerp(C(.19f, .33f, .10f), C(.40f, .55f, .19f), L.SS(.3f, .72f, mid * .6f + blades * .4f));
                c = Color.Lerp(c, C(.55f, .54f, .25f), .45f * L.SS(.58f, .78f, big));
                c *= .88f + .24f * blades;
                h = blades * .7f + mid * .3f;
                break;
            }
            case Layer.ForestFloor:
            {
                float leaves = TNoise(u, v, 64, 6), moss = TFbm(u, v, 6, 3, 7);
                c = Color.Lerp(C(.17f, .15f, .09f), C(.27f, .23f, .13f), mid);
                c = Color.Lerp(c, C(.22f, .31f, .11f), .7f * L.SS(.55f, .75f, moss));
                float leaf = L.SS(.66f, .74f, leaves);
                c = Color.Lerp(c, Color.Lerp(C(.40f, .27f, .13f), C(.31f, .2f, .1f), grain), leaf * .55f);
                c *= .9f + .2f * fine;
                h = .5f * mid + .5f * leaf + .2f * fine;
                break;
            }
            case Layer.Sand:
            {
                float ripple = Mathf.Sin((v * 9f + .45f * TFbm(u, v, 4, 2, 8)) * Mathf.PI * 2f) * .5f + .5f;
                c = Color.Lerp(C(.78f, .69f, .51f), C(.89f, .81f, .63f), mid * .7f + .3f * big);
                c *= .95f + .08f * grain - .05f * ripple;
                h = ripple * .4f + grain * .3f + mid * .3f;
                break;
            }
            case Layer.Dirt:
            {
                float pebble = L.SS(.74f, .8f, TNoise(u, v, 72, 9));
                c = Color.Lerp(C(.36f, .27f, .18f), C(.50f, .39f, .27f), mid);
                c = Color.Lerp(c, C(.55f, .48f, .40f), pebble * .4f);
                c *= .9f + .18f * grain;
                h = .4f * mid + .6f * pebble + .15f * grain;
                break;
            }
            case Layer.Mud:
            {
                float algae = L.SS(.55f, .72f, TFbm(u, v, 5, 3, 10));
                c = Color.Lerp(C(.13f, .12f, .08f), C(.24f, .21f, .13f), mid);
                c = Color.Lerp(c, C(.20f, .28f, .09f), algae * .8f);
                c *= .9f + .15f * fine;
                h = .6f * mid + .2f * fine - .3f * algae;
                break;
            }
            case Layer.Rock:
            {
                // blocky weathered stone (no regular strata: those read as stripes across a whole mountain)
                float strata = TFbm(u, v, 5, 4, 11);
                float cracks = L.SS(.82f, .95f, TRidge(u, v, 6, 3, 12));
                c = Color.Lerp(C(.40f, .36f, .31f), C(.60f, .54f, .46f), .5f * mid + .5f * strata);
                c = Color.Lerp(c, C(.20f, .19f, .18f), cracks * .8f);
                c = Color.Lerp(c, C(.48f, .51f, .30f), .5f * L.SS(.7f, .8f, TNoise(u, v, 30, 13)));
                c *= .9f + .16f * grain;
                h = .5f * strata + .4f * mid - .7f * cracks + .1f * grain;
                break;
            }
            case Layer.Ash:
            {
                c = Color.Lerp(C(.11f, .095f, .095f), C(.24f, .20f, .19f), .6f * mid + .4f * big);
                c = Color.Lerp(c, C(.27f, .12f, .11f), .35f * L.SS(.6f, .8f, big));
                float bone = L.SS(.86f, .9f, TNoise(u, v, 70, 14));
                c = Color.Lerp(c, C(.55f, .52f, .47f), bone * .5f);
                float ember = L.SS(.93f, .96f, TNoise(u, v, 90, 15));
                c = Color.Lerp(c, C(.9f, .3f, .05f), ember * .7f);
                c *= .9f + .2f * fine;
                h = .6f * mid + .3f * fine + .3f * bone;
                break;
            }
            default: // LavaCracks
            {
                float crack = TRidge(u, v, 5, 3, 16);
                float core = L.SS(.9f, .97f, crack), glow = L.SS(.76f, .92f, crack);
                c = Color.Lerp(C(.09f, .07f, .07f), C(.20f, .15f, .14f), mid);
                c = Color.Lerp(c, C(.75f, .18f, .03f), glow * .85f);
                c = Color.Lerp(c, C(1f, .62f, .16f), core);
                h = .5f * mid - 1.1f * glow;
                break;
            }
        }
        c.a = 1f;
    }

    // ------------------------------------------------------------------ helpers

    public static float Sample(float[,] h, float wx, float wz)
    {
        int n = h.GetLength(0);
        float cell = L.Size / (n - 1);
        float fx = Mathf.Clamp(wx / cell, 0f, n - 1.001f), fz = Mathf.Clamp(wz / cell, 0f, n - 1.001f);
        int x0 = (int)fx, z0 = (int)fz;
        float tx = fx - x0, tz = fz - z0;
        return Mathf.Lerp(Mathf.Lerp(h[z0, x0], h[z0, x0 + 1], tx), Mathf.Lerp(h[z0 + 1, x0], h[z0 + 1, x0 + 1], tx), tz);
    }

    public static float SampleNearest(float[,] m, float wx, float wz)
    {
        int n = m.GetLength(0);
        float cell = L.Size / (n - 1);
        int x = Mathf.Clamp(Mathf.RoundToInt(wx / cell), 0, n - 1), z = Mathf.Clamp(Mathf.RoundToInt(wz / cell), 0, n - 1);
        return m[z, x];
    }

    /// <summary>Slope in degrees.</summary>
    public static float Slope(float[,] h, float wx, float wz)
    {
        const float e = 1.5f;
        float dx = Sample(h, wx + e, wz) - Sample(h, wx - e, wz);
        float dz = Sample(h, wx, wz + e) - Sample(h, wx, wz - e);
        return Mathf.Atan(Mathf.Sqrt(dx * dx + dz * dz) / (2f * e)) * Mathf.Rad2Deg;
    }

    static void ForEachCellNear(Vector2 at, float radius, System.Action<int, int, float> act)
    {
        float cell = Cell;
        int x0 = Mathf.Max(0, Mathf.FloorToInt((at.x - radius) / cell)), x1 = Mathf.Min(HeightRes - 1, Mathf.CeilToInt((at.x + radius) / cell));
        int z0 = Mathf.Max(0, Mathf.FloorToInt((at.y - radius) / cell)), z1 = Mathf.Min(HeightRes - 1, Mathf.CeilToInt((at.y + radius) / cell));
        for (int z = z0; z <= z1; z++)
            for (int x = x0; x <= x1; x++)
            {
                float d = Vector2.Distance(new Vector2(x * cell, z * cell), at);
                if (d <= radius) act(x, z, d);
            }
    }

    public static void EnsureFolder(string parent, string name)
    {
        if (!AssetDatabase.IsValidFolder(parent + "/" + name)) AssetDatabase.CreateFolder(parent, name);
    }
}
