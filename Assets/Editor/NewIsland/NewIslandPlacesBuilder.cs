using System.Collections.Generic;
using System.Linq;
using Unity.AI.Navigation;
using UnityEditor;
using UnityEngine;
using L = NewIslandLayout;

/// <summary>
/// Dresses the new island: base camp, altar, the dealer's hidden cave, the (empty, reserved) gambling hollow, the
/// corrupted wasteland, landmarks with supply caches, hazards, hints, animals and the night systems. Everything it
/// makes lives under the "Island Places" root, which it rebuilds from scratch each run. Objects migrated from the old
/// island (player, altar, dealer, portal, starting weapons) are moved into place, not rebuilt.
/// </summary>
public static class NewIslandPlacesBuilder
{
    const string A = "Assets/Environment/Synty/PolygonAdventure/Prefabs/";
    const string K = "Assets/Environment/Synty/PolygonKnights/Prefabs/";
    const string P = "Assets/Environment/Synty/PolygonPrototype/Prefabs/";
    const string E = "Assets/Environment/Prefabs/";
    const string F = NewIslandFoliageBuilder.PrefabFolder + "/";

    static Terrain terrain;
    static System.Random rng;
    static readonly List<Light> nightLights = new List<Light>();
    static readonly List<Vector2> holes = new List<Vector2>();
    static readonly System.Text.StringBuilder log = new System.Text.StringBuilder();
    static float R() => (float)rng.NextDouble();
    static float Range(float a, float b) => Mathf.Lerp(a, b, R());

    public static string Build()
    {
        terrain = Object.FindAnyObjectByType<Terrain>();
        if (terrain == null) return "no terrain";
        rng = new System.Random(9001);
        nightLights.Clear(); holes.Clear(); log.Clear();

        var old = GameObject.Find("Island Places");
        if (old != null)
        {
            // migrated objects are only moved, never rebuilt: lift them out before clearing the old build
            foreach (var keep in new[] { "Starting Weapons", "Starting Supplies", "Temp_Weapons", "Temp_Powerups" })
            {
                var t = old.transform.GetComponentsInChildren<Transform>(true).FirstOrDefault(x => x.name == keep);
                if (t != null) t.SetParent(null, true);
            }
            Object.DestroyImmediate(old);
        }
        var root = new GameObject("Island Places").transform;

        Transform camp = BaseCamp(root);
        Altar(root);
        DealerCave(root);
        GambleDen(root);
        Transform waste = Wasteland(root);
        Landmarks(root);
        Shoreline(root);
        Wilds(root);
        Hazards(root);
        Animals(root, camp, waste);
        Systems(root, camp, waste);
        PunchHoles();
        Optimize(root);
        Undo.RegisterCreatedObjectUndo(root.gameObject, "Build island places");
        return log.ToString();
    }

    // ------------------------------------------------------------------ shoreline

    /// <summary>Island dressing round the whole coast: driftwood washed up on the beaches, rocks in the surf.</summary>
    static void Shoreline(Transform root)
    {
        var g = Group(root, "Shoreline", L.Centre);
        int logs = 0, rocks = 0;
        for (int i = 0; i < 4000 && (logs < 40 || rocks < 60); i++)
        {
            Vector2 p = V(Range(20f, 980f), Range(20f, 980f));
            float inland = L.Inland(p.x, p.y);
            if (L.WastelandRadial(p.x, p.y) < 1.8f || Vector2.Distance(p, L.Camp) < 30f || Vector2.Distance(p, L.Shipwreck) < 25f) continue;
            float ground = Ground(p.x, p.y);
            if (logs < 40 && inland > 3f && inland < 22f && ground < 22.5f && ground > L.Sea + .3f)
            {
                Put(E + "Fallen Log.prefab", g, p, Range(0f, 360f), Range(.6f, 1f), 0f, "Driftwood");
                logs++;
            }
            else if (rocks < 60 && inland > -14f && inland < 1f)
            {
                // half sunk in the surf (bigger and more of them off the bluffs)
                float bluff = L.CoastBluff(p.x, p.y);
                Put(E + "Coast Rock " + (1 + rng.Next(3)) + ".prefab", g, p, Range(0f, 360f), Range(.8f, 1.6f) * (1f + bluff), -.4f, "Surf Rock");
                rocks++;
            }
        }
        log.AppendLine("shoreline: " + logs + " driftwood, " + rocks + " surf rocks");
    }

    /// <summary>
    /// Life across the island: mossy boulder outcrops on the hills and meadows, fallen logs and fern clumps in the
    /// woods, tropical ground cover round the lowland copses. Kept off the trails and away from the places.
    /// </summary>
    static void Wilds(Transform root)
    {
        var g = Group(root, "Wilds", L.Centre);
        var trail = NewIslandTerrainBuilder.TrailDistanceCache;
        int outcrops = 0, logs = 0, ferns = 0, cover = 0;
        for (int i = 0; i < 20000 && (outcrops < 45 || logs < 45 || ferns < 60 || cover < 60); i++)
        {
            Vector2 p = V(Range(20f, 980f), Range(20f, 980f));
            float inland = L.Inland(p.x, p.y);
            if (inland < 30f || L.WastelandRadial(p.x, p.y) < 1.5f || L.SwampWeight(p.x, p.y) > .3f) continue;
            if (trail != null && NewIslandTerrainBuilder.SampleNearest(trail, p.x, p.y) < L.TrailHalfWidth + 3f) continue;
            if (L.Pads().Any(pad => Vector2.Distance(p, pad.at) < pad.radius + 10f)) continue;
            Vector3 n = terrain.terrainData.GetInterpolatedNormal(p.x / L.Size, p.y / L.Size);
            float slope = Vector3.Angle(n, Vector3.up);
            float forest = Mathf.Max(L.ForestWeight(p.x, p.y), L.DenseForestWeight(p.x, p.y)), hw = L.HighlandWeight(p.x, p.y);
            if (outcrops < 45 && forest < .4f && slope < 30f && R() < .5f)
            {
                // a little cluster: one big boulder, two or three smaller ones round it
                float yaw = Range(0f, 360f);
                Put(E + "Boulder " + (1 + rng.Next(3)) + ".prefab", g, p, yaw, Range(1.1f, 1.8f) * (1f + .5f * hw), -.3f, "Outcrop Boulder");
                int k = 2 + rng.Next(2);
                for (int j = 0; j < k; j++)
                    Put(E + "Boulder " + (1 + rng.Next(3)) + ".prefab", g, Polar(p, yaw + j * 120f + Range(-30f, 30f), Range(2.2f, 3.6f)), Range(0f, 360f), Range(.45f, .8f), -.15f, "Outcrop Stone");
                outcrops++;
            }
            else if (logs < 45 && forest > .35f && slope < 22f)
            {
                Put(E + "Fallen Log.prefab", g, p, Range(0f, 360f), Range(.8f, 1.3f), -.05f, "Fallen Log");
                logs++;
            }
            else if (ferns < 60 && forest > .3f)
            {
                Put(E + (R() < .5f ? "Tropical Fern Fan.prefab" : "Fern Patch.prefab"), g, p, Range(0f, 360f), Range(.9f, 1.4f), 0f, "Fern Clump");
                ferns++;
            }
            else if (cover < 60 && forest < .3f && hw < .3f && inland < 200f && slope < 25f)
            {
                Put(E + (R() < .6f ? "Tropical Ground Cover.prefab" : "Tropical Broadleaf Shrub.prefab"), g, p, Range(0f, 360f), Range(.9f, 1.3f), 0f, "Tropical Cover");
                cover++;
            }
        }
        log.AppendLine("wilds: " + outcrops + " outcrops, " + logs + " logs, " + ferns + " ferns, " + cover + " tropical cover");
        Plains(g, trail);
    }

    /// <summary>
    /// The open grassland between the woods: lone stones and small rock piles, weathered logs, shrubs and plant
    /// clumps, so walking across the plains there's always something nearby.
    /// </summary>
    static void Plains(Transform g, float[,] trail)
    {
        string[] plants = { "Shrub 1.prefab", "Shrub 2.prefab", "Shrub 3.prefab", "Tropical Ground Cover.prefab", "Tropical Broadleaf Shrub.prefab", "Fern Patch.prefab", "Tropical Fern Fan.prefab" };
        int stones = 0, piles = 0, logs = 0, clumps = 0;
        for (int i = 0; i < 40000 && (stones < 90 || piles < 35 || logs < 40 || clumps < 140); i++)
        {
            Vector2 p = V(Range(20f, 980f), Range(20f, 980f));
            float inland = L.Inland(p.x, p.y);
            if (inland < 25f || L.WastelandRadial(p.x, p.y) < 1.5f || L.SwampWeight(p.x, p.y) > .3f) continue;
            if (Mathf.Max(L.ForestWeight(p.x, p.y), L.DenseForestWeight(p.x, p.y)) > .3f || L.HighlandWeight(p.x, p.y) > .35f) continue;
            if (Vector2.Distance(p, L.Camp) < 40f) continue;
            if (trail != null && NewIslandTerrainBuilder.SampleNearest(trail, p.x, p.y) < L.TrailHalfWidth + 2f) continue;
            if (L.Pads().Any(pad => Vector2.Distance(p, pad.at) < pad.radius + 8f)) continue;
            float slope = Vector3.Angle(terrain.terrainData.GetInterpolatedNormal(p.x / L.Size, p.y / L.Size), Vector3.up);
            if (slope > 28f) continue;
            float r = R();
            if (r < .25f && stones < 90)
            {
                Put(E + "Boulder " + (1 + rng.Next(3)) + ".prefab", g, p, Range(0f, 360f), Range(.3f, .65f), -.1f, "Field Stone");
                stones++;
            }
            else if (r < .38f && piles < 35)
            {
                float yaw = Range(0f, 360f);
                int k = 3 + rng.Next(3);
                for (int j = 0; j < k; j++)
                    Put(E + "Boulder " + (1 + rng.Next(3)) + ".prefab", g, Polar(p, yaw + j * 360f / k + Range(-25f, 25f), Range(.6f, 1.6f)), Range(0f, 360f), Range(.2f, .4f), -.05f, "Rock Pile Stone");
                piles++;
            }
            else if (r < .5f && logs < 40)
            {
                Put(E + "Fallen Log.prefab", g, p, Range(0f, 360f), Range(.55f, .9f), -.05f, "Weathered Log");
                logs++;
            }
            else if (clumps < 140)
            {
                // plants come in little groups of two or three
                float yaw = Range(0f, 360f);
                int k = 1 + rng.Next(3);
                for (int j = 0; j < k; j++)
                    Put(E + plants[rng.Next(plants.Length)], g, j == 0 ? p : Polar(p, yaw + j * 130f, Range(1.2f, 2.4f)), Range(0f, 360f), Range(.7f, 1.2f), 0f, "Plains Plant");
                clumps++;
            }
        }
        log.AppendLine("plains: " + stones + " stones, " + piles + " rock piles, " + logs + " logs, " + clumps + " plant clumps");
    }

    // ------------------------------------------------------------------ optimisation

    static readonly string[] PlantNames = { "Fern", "Shrub", "Ground Cover", "Plant", "Flower", "Bush", "Grass", "Reed" };

    /// <summary>
    /// The places are about 2,000 props, almost all of which never move. This pass:
    /// marks the ones that can't move static, so they batch;
    /// stops small props (stones, plants, clutter) casting shadows nobody sees;
    /// takes colliders off ground plants so the player and the NavMesh walk through them, as they would through grass.
    /// Anything with behaviour (a script, rigidbody, animator, light, particles, audio) on itself or above it is left alone.
    /// </summary>
    static void Optimize(Transform root)
    {
        int statics = 0, noShadow = 0, plantColliders = 0;
        foreach (var r in root.GetComponentsInChildren<Renderer>(true))
        {
            if (r is ParticleSystemRenderer || r is SkinnedMeshRenderer || r is LineRenderer || r is TrailRenderer) continue;
            if (Behaves(r.transform, root)) continue;

            GameObjectUtility.SetStaticEditorFlags(r.gameObject,
                StaticEditorFlags.BatchingStatic | StaticEditorFlags.OccludeeStatic | StaticEditorFlags.ReflectionProbeStatic);
            statics++;

            Vector3 size = r.bounds.size;
            if (Mathf.Max(size.x, size.y, size.z) < 1.5f && r.shadowCastingMode != UnityEngine.Rendering.ShadowCastingMode.Off)
            {
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                noShadow++;
            }
        }
        foreach (var c in root.GetComponentsInChildren<Collider>(true))
        {
            if (c.isTrigger || Behaves(c.transform, root)) continue;
            Transform item = c.transform;
            while (item.parent != null && item.parent.parent != null && item.parent.parent != root && item.parent != root) item = item.parent;
            if (!PlantNames.Any(n => item.name.Contains(n) || c.name.Contains(n))) continue;
            Object.DestroyImmediate(c);
            plantColliders++;
        }
        log.AppendLine("optimised: " + statics + " static renderers, " + noShadow + " small props without shadows, "
                       + plantColliders + " plant colliders removed");
    }

    /// <summary>True if the transform or anything above it (up to the places root) moves or runs code.</summary>
    static bool Behaves(Transform t, Transform root)
    {
        for (Transform x = t; x != null && x != root; x = x.parent)
            if (x.GetComponent<MonoBehaviour>() || x.GetComponent<Rigidbody>() || x.GetComponent<Animator>() || x.GetComponent<Animation>()
                || x.GetComponent<Light>() || x.GetComponent<ParticleSystem>() || x.GetComponent<AudioSource>()
                || x.GetComponent<UnityEngine.AI.NavMeshAgent>())
                return true;
        return false;
    }

    // ------------------------------------------------------------------ helpers

    static Bounds BoundsOf(Transform t)
    {
        var rs = t.GetComponentsInChildren<Renderer>().Where(r => !(r is ParticleSystemRenderer)).ToArray();
        if (rs.Length == 0) return new Bounds(t.position, Vector3.zero);
        Bounds b = rs[0].bounds;
        foreach (var r in rs) b.Encapsulate(r.bounds);
        return b;
    }

    /// <summary>Moves an existing object to (x, z) and sets it down so its lowest point rests on a surface at <paramref name="topY"/>.</summary>
    static void SitOn(Transform item, Vector3 xz, float topY)
    {
        item.position = new Vector3(xz.x, topY + 2f, xz.z);
        Bounds b = BoundsOf(item);
        item.position += Vector3.up * (topY + .02f - b.min.y);
    }

    static float Ground(float x, float z) => terrain.SampleHeight(new Vector3(x, 0f, z)) + terrain.transform.position.y;
    static Vector3 At(Vector2 xz, float up = 0f) => new Vector3(xz.x, Ground(xz.x, xz.y) + up, xz.y);
    static Vector2 V(float x, float z) => new Vector2(x, z);
    static Vector2 Polar(Vector2 c, float deg, float r) => c + new Vector2(Mathf.Sin(deg * Mathf.Deg2Rad), Mathf.Cos(deg * Mathf.Deg2Rad)) * r;
    static float Facing(Vector2 from, Vector2 to) { Vector2 d = to - from; return Mathf.Atan2(d.x, d.y) * Mathf.Rad2Deg; }

    static Transform Group(Transform parent, string name, Vector2 at)
    {
        var g = new GameObject(name).transform;
        g.SetParent(parent, false);
        g.position = At(at);
        return g;
    }

    static GameObject Put(string path, Transform parent, Vector2 xz, float yaw, float scale = 1f, float up = 0f, string name = null)
    {
        var prefab = SyntyPaths.Load<GameObject>(path);
        if (prefab == null) { log.AppendLine("missing prefab " + path); return null; }
        var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab, parent);
        go.transform.position = At(xz, up);
        go.transform.rotation = Quaternion.Euler(0f, yaw, 0f);
        go.transform.localScale *= scale;
        if (name != null) go.name = name;
        if (up < .3f) Settle(go, up);
        return go;
    }

    /// <summary>World bounds of everything drawn under an object (null when it draws nothing).</summary>
    static Bounds? DrawnBounds(GameObject go)
    {
        Bounds? b = null;
        foreach (var r in go.GetComponentsInChildren<Renderer>())
        {
            if (!(r is MeshRenderer || r is SkinnedMeshRenderer)) continue;
            if (b == null) b = r.bounds; else { var x = b.Value; x.Encapsulate(r.bounds); b = x; }
        }
        return b;
    }

    /// <summary>
    /// Drops an object so its lowest point meets the lowest ground under its footprint (plus <paramref name="offset"/>,
    /// negative to bed it in), whatever its pivot. Nothing hangs over a slope.
    /// </summary>
    static void Settle(GameObject go, float offset = 0f)
    {
        var b = DrawnBounds(go);
        if (b == null) return;
        Bounds w = b.Value;
        float low = float.MaxValue;
        for (int ix = -1; ix <= 1; ix++)
            for (int iz = -1; iz <= 1; iz++)
                low = Mathf.Min(low, Ground(w.center.x + ix * w.extents.x * .75f, w.center.z + iz * w.extents.z * .75f));
        // on very steep ground meeting the lowest point would swallow it: never bury more than a third of it
        low = Mathf.Max(low, Ground(w.center.x, w.center.z) - w.size.y * .33f);
        float sink = Mathf.Clamp(w.size.y * .03f, .03f, .2f);
        go.transform.position += Vector3.up * (low + offset - sink - w.min.y);
    }

    /// <summary>Stands an item on top of another object (a crate, a counter, a post) at the item's current x/z.</summary>
    static void OnTop(GameObject support, GameObject item, float lift = 0f)
    {
        if (support == null || item == null) return;
        var sb = DrawnBounds(support); var ib = DrawnBounds(item);
        if (sb == null || ib == null) return;
        float top = sb.Value.max.y;
        // prefer the real surface under the item (a counter's worktop, not its back panel)
        Physics.SyncTransforms();
        var from = new Vector3(ib.Value.center.x, sb.Value.max.y + 1f, ib.Value.center.z);
        foreach (var hit in Physics.RaycastAll(from, Vector3.down, sb.Value.size.y + 2f).OrderBy(h => h.distance))
            if (hit.collider.transform.IsChildOf(support.transform)) { top = hit.point.y; break; }
        item.transform.position += Vector3.up * (top + lift - ib.Value.min.y);
    }

    /// <summary>Like Put, but tries a few spots and skips any where a tall prop would bury itself on steep ground.</summary>
    static GameObject PutOnLevel(string path, Transform parent, System.Func<Vector2> spot, float yaw, float scale, float up)
    {
        for (int attempt = 0; attempt < 8; attempt++)
        {
            Vector2 p = spot();
            var go = Put(path, parent, p, yaw, scale, up);
            if (go == null) return null;
            var b = DrawnBounds(go);
            if (b == null) return go;
            float hi = float.MinValue, lo = float.MaxValue;
            for (int ix = -1; ix <= 1; ix += 2)
                for (int iz = -1; iz <= 1; iz += 2)
                {
                    float g = Ground(b.Value.center.x + ix * b.Value.extents.x * .75f, b.Value.center.z + iz * b.Value.extents.z * .75f);
                    hi = Mathf.Max(hi, g); lo = Mathf.Min(lo, g);
                }
            if (hi - lo <= Mathf.Max(.6f, b.Value.size.y * .35f) || attempt == 7) return go;
            Object.DestroyImmediate(go);
        }
        return null;
    }

    static Light Lamp(Transform parent, Vector3 pos, Color color, float range, float intensity, bool night = true, bool shadows = false)
    {
        var go = new GameObject("Light");
        go.transform.SetParent(parent, false);
        go.transform.position = pos;
        var l = go.AddComponent<Light>();
        l.type = LightType.Point; l.color = color; l.range = range; l.intensity = intensity;
        l.shadows = shadows ? LightShadows.Soft : LightShadows.None;
        if (night) nightLights.Add(l);
        return l;
    }

    static readonly Color Fire = new Color(1f, .55f, .22f), Amber = new Color(1f, .68f, .32f), Ember = new Color(1f, .3f, .08f);

    /// <summary>A lantern on a post (the camp lamp post) or hung on something (just the lantern).</summary>
    static void Lantern(Transform parent, Vector2 xz, float yaw, bool post, float range = 11f)
    {
        if (post)
        {
            var p = Put(K + "Props/SM_Prop_Lampost_01.prefab", parent, xz, yaw);
            Vector3 fwd = Quaternion.Euler(0f, yaw, 0f) * Vector3.forward;
            Lamp(parent, At(xz, 3.3f) + fwd * 1.1f, Amber, range, 2.2f);
        }
        else
        {
            Put(E + "Smuggler Lantern.prefab", parent, xz, yaw);
            Lamp(parent, At(xz, .6f), Amber, range * .7f, 1.4f);
        }
    }

    /// <summary>A supply cache: a crate, a lantern and the given pick-ups on top.</summary>
    static void Cache(Transform parent, string name, Vector2 xz, float yaw, params string[] powerups)
    {
        var g = Group(parent, name, xz);
        var crate = Put(E + "Contraband Crate.prefab", g, xz, yaw);
        Put(E + "Smuggler Lantern.prefab", g, Polar(xz, yaw + 70f, 1.3f), yaw);
        Vector2 across = new Vector2(Mathf.Cos(-yaw * Mathf.Deg2Rad), Mathf.Sin(-yaw * Mathf.Deg2Rad));
        for (int i = 0; i < powerups.Length; i++)
        {
            Vector2 spot = xz + across * ((i - (powerups.Length - 1) * .5f) * .32f);
            var item = Pickup(g, powerups[i], powerups[i] == "Ammo" ? Polar(xz, yaw - 60f, 1.3f) : spot);
            if (item != null && powerups[i] != "Ammo") OnTop(crate, item, .05f);
        }
    }

    static GameObject Pickup(Transform parent, string kind, Vector2 xz)
    {
        if (kind == "Ammo")
        {
            var ammo = GameObject.Find("Ammo Box (Reload)");
            if (ammo == null) { log.AppendLine("no ammo template"); return null; }
            var copy = Object.Instantiate(ammo, parent);
            copy.name = "Ammo Box (Reload)";
            copy.transform.position = At(xz);
            Settle(copy);
            return copy;
        }
        return Put("Assets/systems/Powerups/Prefabs/Powerup - " + kind + ".prefab", parent, xz, 0f, 1f, 0f);
    }

    static void Scatter(Transform parent, string[] paths, Vector2 c, float radius, int count, Vector2 scale, float up = 0f, float minR = 0f)
    {
        for (int i = 0; i < count; i++)
        {
            string path = paths[rng.Next(paths.Length)];
            PutOnLevel(path, parent, () => Polar(c, Range(0f, 360f), Mathf.Lerp(minR, radius, Mathf.Sqrt(R()))), Range(0f, 360f), Range(scale.x, scale.y), up);
        }
    }

    /// <summary>
    /// A wooden sign: two posts and a plank board facing <paramref name="yaw"/>, the words on both faces so it reads
    /// from either side. Returns the sign's root.
    /// </summary>
    static GameObject Hint(Transform parent, Vector2 xz, float yaw, string text, float size = 1.6f)
    {
        var root = new GameObject("Wooden Sign");
        root.transform.SetParent(parent, false);
        root.transform.SetPositionAndRotation(At(xz), Quaternion.Euler(0f, yaw, 0f));
        Vector3 right = root.transform.right, fwd = root.transform.forward;
        const float boardW = 1.7f, boardH = .85f, boardT = .07f, boardY = 1.55f;
        float low = Mathf.Min(Ground(xz.x + right.x * .75f, xz.y + right.z * .75f), Ground(xz.x - right.x * .75f, xz.y - right.z * .75f));
        float baseY = low;
        foreach (float sx in new[] { -.72f, .72f })
        {
            Vector3 at = root.transform.position + right * sx;
            var post = Put(A + "Buildings/SM_Bld_FencePost_01.prefab", root.transform, new Vector2(at.x, at.z), yaw, 1f, 0f, "Sign Post");
            if (post == null) continue;
            post.transform.localScale = new Vector3(1.3f, 1.85f, 1.3f);
            post.transform.position = new Vector3(at.x, Ground(at.x, at.z) - .25f, at.z);
        }
        var board = GameObject.CreatePrimitive(PrimitiveType.Cube);
        board.name = "Sign Board";
        board.transform.SetParent(root.transform, false);
        board.transform.position = new Vector3(root.transform.position.x, baseY + boardY, root.transform.position.z);
        board.transform.rotation = root.transform.rotation;
        board.transform.localScale = new Vector3(boardW, boardH, boardT);
        board.GetComponent<MeshRenderer>().sharedMaterial = SignWood();
        foreach (int face in new[] { 1, -1 })
        {
            var go = new GameObject(face > 0 ? "Sign Text" : "Sign Text (back)");
            go.transform.SetParent(root.transform, false);
            go.transform.position = board.transform.position + fwd * face * (boardT * .5f + .006f);
            // a TextMeshPro reads correctly when its forward points away from the reader
            go.transform.rotation = Quaternion.LookRotation(-fwd * face, Vector3.up);
            var tmp = go.AddComponent<TMPro.TextMeshPro>();
            tmp.text = text; tmp.alignment = TMPro.TextAlignmentOptions.Center;
            tmp.color = new Color(.96f, .9f, .74f);
            tmp.rectTransform.sizeDelta = new Vector2(boardW - .16f, boardH - .12f);
            tmp.enableAutoSizing = true; tmp.fontSizeMin = .4f; tmp.fontSizeMax = size * 1.6f;
            tmp.textWrappingMode = TMPro.TextWrappingModes.Normal;
            tmp.fontSharedMaterial = SignTextMaterial(tmp);
        }
        return root;
    }

    static Material signText;
    /// <summary>One shared outlined text material for every sign (setting outlines per text would copy the material).</summary>
    static Material SignTextMaterial(TMPro.TextMeshPro sample)
    {
        if (signText != null) return signText;
        const string path = NewIslandFoliageBuilder.MaterialFolder + "/Sign Text Outlined.mat";
        signText = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (signText == null)
        {
            signText = new Material(sample.font.material) { name = "Sign Text Outlined" };
            AssetDatabase.CreateAsset(signText, path);
        }
        signText.SetFloat(TMPro.ShaderUtilities.ID_OutlineWidth, .15f);
        signText.SetColor(TMPro.ShaderUtilities.ID_OutlineColor, new Color32(30, 18, 10, 255));
        signText.EnableKeyword(TMPro.ShaderUtilities.Keyword_Outline);
        EditorUtility.SetDirty(signText);
        return signText;
    }

    static Material signWood;
    static Material SignWood()
    {
        if (signWood != null) return signWood;
        const string path = NewIslandFoliageBuilder.MaterialFolder + "/Sign Board Wood.mat";
        signWood = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (signWood == null)
        {
            signWood = new Material(Shader.Find("Universal Render Pipeline/Lit")) { name = "Sign Board Wood" };
            signWood.SetColor("_BaseColor", new Color(.36f, .24f, .15f));
            signWood.SetFloat("_Smoothness", .08f);
            signWood.enableInstancing = true;
            AssetDatabase.CreateAsset(signWood, path);
        }
        return signWood;
    }

    static void Move(string name, Vector3 pos, float yaw)
    {
        var go = GameObject.Find(name);
        if (go == null) { log.AppendLine("can't find " + name + " to move"); return; }
        Undo.RecordObject(go.transform, "Move " + name);
        go.transform.SetPositionAndRotation(pos, Quaternion.Euler(0f, yaw, 0f));
    }

    // ------------------------------------------------------------------ base camp

    static Transform BaseCamp(Transform root)
    {
        Vector2 c = L.Camp;
        var g = Group(root, "Base Camp", c);
        new GameObject("Camp Safe Zone").transform.SetParent(g, false);

        // a proper campfire: a ring of stones round stacked logs, with the flames on top
        Put(A + "Environments/SM_Env_CampFire_01.prefab", g, c, 0f, 1.3f, 0f, "Campfire");
        var fire = Put(A + "FX/FX_Fire.prefab", g, c, 0f, 1.1f, .2f, "Campfire Flames");
        Lamp(g, At(c, 1.6f), Fire, 16f, 3.2f, true, true);
        // log seats round the fire: the model runs along its X axis, so yaw = the angle round the fire lays it
        // side-on to the flames (a bench you sit on facing the fire), not pointing at it
        for (int i = 0; i < 4; i++)
            Put(A + "Props/SM_Prop_Loghalf_01.prefab", g, Polar(c, 45f + i * 90f, 3.3f), 45f + i * 90f, 1.1f, 0f, "Fireside Log");

        // tents round the fire, opening toward it
        foreach (var (deg, r, tent) in new[] { (-55f, 11f, "SM_Bld_Tent_01"), (35f, 11.5f, "SM_Bld_Tent_02"), (155f, 12f, "SM_Bld_Tent_03"), (-140f, 11f, "SM_Bld_Tent_01") })
        {
            Vector2 p = Polar(c, deg, r);
            Put(K + "Buildings/" + tent + ".prefab", g, p, Facing(p, c), .85f);
        }

        // supply corner with the starting weapons on a table
        Vector2 table = Polar(c, 95f, 8f);
        var tableGo = Put(A + "Props/SM_Prop_Stall_Table_01.prefab", g, table, Facing(table, c) + 90f, 1f, 0f, "Supply Table");
        Bounds tb = BoundsOf(tableGo.transform);
        // the weapons lie spread along the table's long side, resting on its top
        Vector3 along = tb.size.x >= tb.size.z ? Vector3.right : Vector3.forward;
        float spread = Mathf.Max(tb.size.x, tb.size.z) * .28f;
        var weapons = GameObject.Find("Temp_Weapons") ?? GameObject.Find("Starting Weapons");
        if (weapons != null)
        {
            Undo.RecordObject(weapons.transform, "Move weapons");
            weapons.name = "Starting Weapons";
            weapons.transform.SetParent(null, true);
            int i = 0;
            foreach (Transform w in weapons.transform)
            {
                Undo.RecordObject(w, "Move weapon");
                SitOn(w, new Vector3(tb.center.x, 0f, tb.center.z) + along * (i - 1) * spread, tb.max.y);
                i++;
            }
        }
        var crates = new List<GameObject>();
        foreach (var (deg, r) in new[] { (110f, 9.5f), (120f, 10f), (80f, 10.2f) })
            crates.Add(Put(A + "Props/SM_Prop_Crate_0" + (1 + rng.Next(2)) + ".prefab", g, Polar(c, deg, r), Range(0f, 90f)));
        Put(A + "Props/SM_Prop_Barrel_01.prefab", g, Polar(c, 128f, 9f), 0f);
        Put(A + "Props/SM_Prop_Barrel_02.prefab", g, Polar(c, 133f, 8.3f), 30f);
        Put(A + "Props/SM_Prop_Sack_01.prefab", g, Polar(c, 70f, 9f), 10f);
        var powerups = GameObject.Find("Temp_Powerups") ?? GameObject.Find("Starting Supplies");
        if (powerups != null)
        {
            Undo.RecordObject(powerups.transform, "Move powerups");
            powerups.name = "Starting Supplies";
            powerups.transform.SetParent(null, true);
            int i = 0;
            // each on top of a supply crate (they used to hover over bare ground beside them)
            foreach (Transform p in powerups.transform)
            {
                Undo.RecordObject(p, "Move");
                Bounds cb = BoundsOf(crates[i % crates.Count].transform);
                SitOn(p, new Vector3(cb.center.x, 0f, cb.center.z) + Vector3.right * (i / crates.Count) * .4f, cb.max.y);
                i++;
            }
        }
        Move("Ammo Box (Reload)", At(Polar(c, 100f, 10.6f), .5f), 0f);

        Put(A + "Props/SM_Prop_Logpile_01.prefab", g, Polar(c, -100f, 9.5f), 10f);
        Put(K + "Props/SM_Prop_Cart_01.prefab", g, Polar(c, -95f, 14f), 160f);
        Put(K + "Props/SM_Prop_Banner_01.prefab", g, Polar(c, 0f, 15f), 180f);
        Put(A + "Props/SM_Prop_Washingline_01.prefab", g, Polar(c, -160f, 8f), 60f);
        Lantern(g, Polar(c, -20f, 16f), 180f, true);
        Lantern(g, Polar(c, 60f, 16f), 240f, true);
        Lantern(g, Polar(c, 200f, 15f), 20f, true);
        // a low fence on the seaward side, and the trail sign at the north edge
        // fence panels (3.1 m long, along X) laid end to end round the arc: yaw = angle keeps each one tangent
        const float fenceR = 19f, panel = 3.05f;
        float step = panel / fenceR * Mathf.Rad2Deg;
        for (int i = 0; i < 8; i++)
        {
            float deg = 147f + (i + .5f) * step;
            Put(A + "Buildings/SM_Bld_Fence_01.prefab", g, Polar(c, deg, fenceR), deg, 1f, 0f, "Camp Fence");
        }
        Hint(g, Polar(c, 8f, 20f), 180f, "ALTAR  N\nSWAMP  NE\nWOODS  NW\n<size=70%>stay by the fire\nafter dark</size>", 1.1f);

        // a lean-to shelter and a cooking pot by the fire, a second woodpile, and the boat they came in on
        Put(K + "Buildings/SM_Bld_Leanto_01.prefab", g, Polar(c, -60f, 6.5f), Facing(Polar(c, -60f, 6.5f), c) + 180f, 1f, 0f, "Lean-to");
        Put(A + "Props/SM_Prop_Pot_01.prefab", g, Polar(c, 20f, 1.9f), 40f, 1f, 0f, "Cooking Pot");
        Put(A + "Props/SM_Prop_Logpile_01.prefab", g, Polar(c, -75f, 9.5f), 100f, 1f, 0f, "Woodpile");
        Put(A + "Props/SM_Prop_Barrel_01.prefab", g, Polar(c, -48f, 9f), 0f, 1f, 0f, "Water Barrel");
        Vector2 shore = c;
        for (float r = 20f; r < 160f; r += 2f) { shore = Polar(c, 180f, r); if (L.Inland(shore.x, shore.y) < 9f) break; }
        Put(K + "Props/SM_Prop_Rowboat_01.prefab", g, shore, 160f, 1f, 0f, "Beached Rowboat");
        Put(E + "Fallen Log.prefab", g, shore + V(4f, 2f), 75f, .8f, 0f, "Driftwood");

        // the player starts by the fire, looking inland
        Move("Mercenary_Swordsman", At(Polar(c, 180f, 6f), .1f), 0f);
        log.AppendLine("camp at " + At(c));
        return g;
    }

    // ------------------------------------------------------------------ altar

    static void Altar(Transform root)
    {
        Vector2 c = L.Altar;
        // found by its new name on every rebuild after the first (it used to be skipped and left at the old ground height)
        var altar = GameObject.Find("Devil's Altar") ?? GameObject.Find("Devil's Altar - Grounded Saddle Sanctuary");
        if (altar != null)
        {
            Undo.RecordObject(altar.transform, "Move altar");
            altar.name = "Devil's Altar";
            altar.transform.SetPositionAndRotation(At(c, -.05f), Quaternion.Euler(0f, Facing(c, L.Camp) - 90f, 0f));
            var foundation = altar.transform.Find("Altar Conforming Foundation");
            if (foundation != null) { Undo.RecordObject(foundation.gameObject, "Hide"); foundation.gameObject.SetActive(false); } // shaped to the old ground
        }
        var g = Group(root, "Altar Grounds", c);
        for (int i = 0; i < 7; i++)
        {
            float deg = i * 51.4f + 10f;
            if (Mathf.Abs(Mathf.DeltaAngle(deg, Facing(c, L.Camp))) < 30f) continue; // the way in, from the camp trail
            Put(E + "Standing Stone.prefab", g, Polar(c, deg, 9.5f), deg + 180f, Range(.7f, 1f));
        }
        Put(E + "Broken Ritual Pillar.prefab", g, Polar(c, 120f, 6f), 30f);
        Put(E + "Broken Ritual Pillar.prefab", g, Polar(c, 250f, 6.5f), 200f, .8f);
        Scatter(g, new[] { P + "Icons/SM_Icon_Skull_01.prefab", P + "Icons/SM_Icon_Skull_02.prefab" }, c, 4.5f, 7, V(.9f, 1.3f), .1f, 2.5f);
        Scatter(g, new[] { E + "Ember Stone.prefab" }, c, 7f, 5, V(.8f, 1.2f), 0f, 4f);
        Lamp(g, At(c, 2.2f), Ember, 12f, 2.4f, false);
    }

    // ------------------------------------------------------------------ dealer's cave

    static void DealerCave(Transform root)
    {
        Vector2 c = L.DealerCave, f = L.DealerCaveFacing.normalized, side = Vector2.Perpendicular(f);
        float yaw = Facing(V(0, 0), f);          // looking out of the mouth
        Vector2 inside = c - f * 5f;
        float floorY = Ground(inside.x, inside.y);
        var g = Group(root, "Dealer's Hideout", inside);

        // the roof: a slab of cliff whose underside is the cave ceiling, its sides buried in the slot's walls;
        // rock piles dress the shoulders of the mouth
        var roof = Put(K + "Environments/SM_Env_Cliff_02.prefab", g, c - f * 4f, yaw, .8f, 0f, "Cave Roof");
        if (roof != null) roof.transform.position = new Vector3(c.x - f.x * 4f, floorY + 4.8f, c.y - f.y * 4f);
        // rock piles at the foot of the mouth's walls, where the slot floor meets them
        Put(K + "Environments/SM_Env_RockPile_01.prefab", g, c + f * 2.5f + side * 4.6f, yaw + 30f, .55f, -.2f, "Cave Shoulder");
        Put(K + "Environments/SM_Env_RockPile_01.prefab", g, c + f * 2.5f - side * 4.6f, yaw - 150f, .55f, -.2f, "Cave Shoulder");
        // a screen of boulders and bushes in front: the way in is a gap at one end
        // boulders on the ramp itself, alternating sides: the way in winds between them
        Put(E + "Boulder 1.prefab", g, c + f * 9f + side * 1.9f, yaw + 20f, .8f, -.25f, "Screen Boulder");
        Put(E + "Boulder 2.prefab", g, c + f * 12.5f - side * 2f, yaw - 40f, .75f, -.25f, "Screen Boulder");
        Put(E + "Boulder 3.prefab", g, c + f * 16f + side * 1.9f, yaw + 70f, .7f, -.25f, "Screen Boulder");
        foreach (int i in new[] { 0, 1, 2 })
            Put(F + "SM_Env_Bush_0" + (1 + i % 3) + ".prefab", g, c + f * (10.5f + i * 3.5f) + side * (i % 2 == 0 ? -1 : 1) * 2.6f, Range(0f, 360f), Range(.8f, 1f));

        // inside: the dealer behind his counter, his stock around him
        Vector2 counter = c - f * 6f;
        var counterGo = Put(E + "Dealer Counter.prefab", g, counter, yaw, 1f, 0f, "Dealer Counter");
        Move("Black Market Devil Dealer", new Vector3(counter.x - f.x * 1.3f, floorY, counter.y - f.y * 1.3f), yaw);
        Put(E + "Contraband Shelf.prefab", g, c - f * 9.5f + side * 3.6f, yaw - 90f + 180f);
        Put(E + "Contraband Shelf.prefab", g, c - f * 9.5f - side * 3.6f, yaw + 90f + 180f);
        Put(E + "Contraband Shelf.prefab", g, c - f * 11.5f, yaw);
        var crateA = Put(E + "Contraband Crate.prefab", g, c - f * 3f + side * 4f, yaw + 15f);
        Put(E + "Contraband Crate.prefab", g, c - f * 2f + side * 4.2f, yaw - 10f, .8f, .0f);
        var chest = Put(A + "Props/SM_Prop_Chest_01.prefab", g, c - f * 10f + side * 1.8f, yaw);
        var barrel = Put(A + "Props/SM_Prop_Barrel_01.prefab", g, c - f * 4f - side * 4.2f, 0f);
        Put(A + "Props/SM_Prop_Barrel_02.prefab", g, c - f * 5f - side * 4.4f, 40f);
        Put(A + "Props/SM_Prop_Sack_02.prefab", g, c - f * 3f - side * 3.8f, 10f);
        Put(A + "Props/SM_Prop_Pot_01.prefab", g, c - f * 7f + side * 3.8f, 0f);
        OnTop(counterGo, Put(A + "Props/SM_Prop_Scroll_01.prefab", g, counter + side * .4f, yaw), .01f);
        // lanterns stand on the crate, the barrel and the chest
        foreach (var holder in new[] { crateA, barrel, chest })
        {
            if (holder == null) continue;
            Vector3 hp = holder.transform.position;
            var lantern = Put(E + "Smuggler Lantern.prefab", g, new Vector2(hp.x, hp.z), yaw);
            OnTop(holder, lantern);
            var lb = DrawnBounds(lantern);
            Lamp(g, lb != null ? lb.Value.center + Vector3.up * .2f : hp + Vector3.up * 1.5f, Amber, 8f, 1.6f, false);
        }
        // one faint lantern by the gap: a hint at night, if you're looking
        Lantern(g, c + f * 12.5f + side * 9f, yaw, false, 9f);
        log.AppendLine("dealer cave floor y " + floorY.ToString("F1"));
    }

    // ------------------------------------------------------------------ gambling hollow (reserved)

    static void GambleDen(Transform root)
    {
        Vector2 c = L.GambleDen, gap = L.GambleGapDir.normalized;
        var g = Group(root, "Gambling Den (Reserved Area)", c);
        var marker = new GameObject("Reserved - gambling tables, dealer and games go here").transform;
        marker.SetParent(g, false);
        var bounds = marker.gameObject.AddComponent<BoxCollider>();
        bounds.isTrigger = true; bounds.size = new Vector3(L.GambleRadius * 1.8f, 6f, L.GambleRadius * 1.8f); bounds.center = Vector3.up * 3f;
        bounds.enabled = false; // only marks the usable floor in the editor
        // a ring of lantern posts so it reads as a place, and one at the inner end of the crevice
        for (int i = 0; i < 5; i++)
        {
            float deg = Facing(V(0, 0), gap) + 36f + i * 72f;
            Lantern(g, Polar(c, deg, L.GambleRadius - 2.5f), deg + 180f, true, 12f);
        }
        Lantern(g, c + gap * (L.GambleRadius + 1f) + Vector2.Perpendicular(gap) * 1.2f, 0f, false, 7f);
        Put(A + "Props/SM_Prop_Crate_02.prefab", g, Polar(c, 200f, 6f), 20f);
        Put(A + "Props/SM_Prop_Barrel_02.prefab", g, Polar(c, 215f, 7f), 0f);

        // the hints: coins dropped along the way from the hunter's camp to the crevice, and a sign
        Vector2 mouth = c + gap * (L.GambleRadius + 24f);
        var hints = Group(root, "Gambling Den Hints", L.HunterCamp);
        for (int i = 1; i <= 8; i++)
        {
            Vector2 p = Vector2.Lerp(L.HunterCamp + V(4f, 6f), mouth, i / 9f) + V(Range(-2f, 2f), Range(-2f, 2f));
            Put(E + "Unusual Coin.prefab", hints, p, Range(0f, 360f), 1.6f, .03f, "Dropped Coin");
        }
        for (int i = 0; i < 5; i++)
            Put(E + "Unusual Coin.prefab", hints, c + gap * Range(L.GambleRadius + 2f, L.GambleRadius + 20f) + Vector2.Perpendicular(gap) * Range(-1f, 1f), Range(0f, 360f), 1.6f, .03f, "Dropped Coin");
        Hint(hints, L.HunterCamp + V(5f, 9f), Facing(L.HunterCamp + V(5f, 9f), L.HunterCamp), "Lady Luck\nkeeps her table\nwhere the stones\nclose in", 1.15f);
    }

    // ------------------------------------------------------------------ wasteland

    static Transform Wasteland(Transform root)
    {
        Vector2 c = L.Wasteland;
        var g = Group(root, "Corrupted Wasteland", c);

        // the portal at its heart
        Move("Hell Portal (to Boss Arena)", At(L.Portal, .2f), 180f);
        Move("Arena Return Point", At(L.Portal + V(0f, -20f), .9f), 180f);

        // lava pools: glowing surface, burning trigger, NavMesh says no
        var lavaMat = AssetDatabase.LoadAssetAtPath<Material>("Assets/Environment/Materials/Molten Lava.mat");
        int n = 0;
        foreach (Vector4 p in L.LavaPools)
        {
            // the surface sits just below the lowest point of the bank, so it never hangs in the air
            float bank = float.MaxValue, radius = p.z + 3f;
            for (int i = 0; i < 32; i++) { Vector2 q = Polar(V(p.x, p.y), i * 11.25f, radius); bank = Mathf.Min(bank, Ground(q.x, q.y)); }
            float surfaceY = Mathf.Max(bank - .3f, Ground(p.x, p.y) + .6f);
            var pool = new GameObject("Lava Pool " + (++n)).transform;
            pool.SetParent(g, false);
            pool.position = new Vector3(p.x, surfaceY, p.y);
            var surface = new GameObject("Surface");
            surface.transform.SetParent(pool, false);
            surface.AddComponent<MeshFilter>().sharedMesh = DiscMesh(radius);
            var mr = surface.AddComponent<MeshRenderer>();
            mr.sharedMaterial = lavaMat; mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            var burn = new GameObject("Lava Damage Zone");
            burn.transform.SetParent(pool, false);
            burn.transform.localPosition = Vector3.down * 1.3f;
            var box = burn.AddComponent<BoxCollider>();
            box.size = new Vector3(p.z * 1.75f, 2f, p.z * 1.75f); box.isTrigger = true;
            burn.AddComponent<LavaZone>();
            var block = pool.gameObject.AddComponent<NavMeshModifierVolume>();
            block.size = new Vector3(radius * 2f, 5f, radius * 2f); block.center = Vector3.zero; block.area = 1;
            Lamp(pool, pool.position + Vector3.up * 2.5f, Ember, p.z * 2.4f, 4f, false);
            var bubbles = Put("Assets/systems/BossArena/Prefabs/Lava Bubbles.prefab", pool, V(p.x, p.y), 0f);
            if (bubbles != null) bubbles.transform.position = pool.position + Vector3.up * .05f;
            foreach (int k in new[] { 0, 1 })
            {
                var flames = Put("Assets/systems/BossArena/Prefabs/Fissure Flames.prefab", pool, Polar(V(p.x, p.y), Range(0f, 360f), p.z * .5f), Range(0f, 360f));
                if (flames != null) flames.transform.position = new Vector3(flames.transform.position.x, surfaceY, flames.transform.position.z);
            }
        }

        // a sickly, blood-red grade while you're in the scar
        var grade = new GameObject("Wasteland Grade (local volume)");
        grade.transform.SetParent(g, false);
        grade.transform.position = At(c, 10f);
        var gradeBox = grade.AddComponent<BoxCollider>();
        gradeBox.isTrigger = true; gradeBox.size = new Vector3(L.WastelandHalf.x * 2.1f, 80f, L.WastelandHalf.y * 2.4f);
        var volume = grade.AddComponent<UnityEngine.Rendering.Volume>();
        volume.isGlobal = false; volume.blendDistance = 45f; volume.priority = 5f; volume.weight = .85f;
        volume.sharedProfile = AssetDatabase.LoadAssetAtPath<UnityEngine.Rendering.VolumeProfile>("Assets/Environment/Lighting/Ruins Volume.asset");

        // what's left of the animals' kingdom: bones, skulls on stakes, toppled totems, the hunters who came for it
        var remains = Group(g, "Remains", c);
        string[] bones = { P + "Icons/SM_Icon_Skull_01.prefab", P + "Icons/SM_Icon_Skull_02.prefab", P + "Icons/SM_Icon_Bones_01.prefab" };
        Scatter(remains, bones, c, 140f, 70, V(.9f, 1.6f), .05f);
        foreach (Vector4 p in L.LavaPools) Scatter(remains, bones, V(p.x, p.y), p.z + 14f, 6, V(1f, 1.5f), .05f, p.z + 5f);
        for (int i = 0; i < 9; i++)
        {
            Vector2 p = Polar(c, Range(0f, 360f), Range(20f, 130f));
            p.y = c.y + (p.y - c.y) * .5f;
            if (NearPool(p, 6f)) continue;
            var stake = Put(K + "Props/SM_Prop_Beam_01.prefab", remains, p, Range(0f, 360f), .7f, 0f, "Skull Stake");
            if (stake == null) continue;
            // stand the beam on end, whichever local axis its length runs along
            var beamMesh = stake.GetComponentInChildren<MeshFilter>().sharedMesh.bounds.size;
            Quaternion upright = beamMesh.y >= beamMesh.x && beamMesh.y >= beamMesh.z ? Quaternion.identity
                               : beamMesh.x >= beamMesh.z ? Quaternion.Euler(0f, 0f, 90f) : Quaternion.Euler(90f, 0f, 0f);
            stake.transform.rotation = Quaternion.Euler(Range(-6f, 6f), Range(0f, 360f), Range(-6f, 6f)) * upright;
            Settle(stake, -.5f);
            var tip = DrawnBounds(stake).Value;
            var skull = Put(bones[rng.Next(2)], remains, new Vector2(tip.center.x, tip.center.z), Range(0f, 360f), 1.4f, 0f);
            if (skull != null) OnTop(stake, skull, -.12f);
        }
        Scatter(remains, new[] { E + "Jagged Volcanic Fin.prefab", E + "Basalt Spire.prefab", E + "Twisted Sanctuary Snag.prefab" }, c, 150f, 26, V(.5f, 1.1f), -.3f, 15f);
        Scatter(remains, new[] { E + "Ember Stone.prefab" }, c, 140f, 30, V(1f, 1.8f));
        Scatter(remains, new[] { K + "Props/SM_Prop_Gravestone_01.prefab", K + "Props/SM_Prop_Gravestone_02.prefab" }, c, 120f, 10, V(.9f, 1.2f), -.1f);
        Scatter(remains, new[] { E + "Broken Wall.prefab", E + "Broken Ritual Pillar.prefab" }, c, 120f, 8, V(.9f, 1.3f), -.2f, 25f);

        // rewards worth the danger
        Cache(g, "Scorched Chest - Portal", L.Portal + V(-9f, -6f), 30f, "Healing", "Speed Boost", "Ammo");
        Cache(g, "Scorched Chest - West Pools", V(445f, 790f), 120f, "Healing", "High Jump");
        Cache(g, "Scorched Chest - East Pools", V(590f, 822f), 250f, "Healing", "Speed Boost", "Ammo");
        Cache(g, "Scorched Chest - Far Rim", V(395f, 845f), 90f, "High Jump", "Healing");
        foreach (Transform t in g) if (t.name.StartsWith("Scorched Chest")) Put(A + "Props/SM_Prop_Chest_01.prefab", t, V(t.position.x, t.position.z) + V(1.2f, -1.2f), Range(0f, 360f));

        // its keepers: spawned in at play time and replaced when killed, so the wasteland is guarded day and night
        var keepers = Group(g, "Wasteland Devils", c);
        var area = keepers.gameObject.AddComponent<EnemyAreaSpawner>();
        area.radius = 85f;
        area.keepers = new[]
        {
            new EnemyAreaSpawner.Keeper { prefab = Enemy(MeleeDevil), count = 5 },
            new EnemyAreaSpawner.Keeper { prefab = Enemy(ShooterDevil), count = 3 },
        };
        return g;
    }

    static bool NearPool(Vector2 p, float margin)
    {
        foreach (Vector4 pool in L.LavaPools) if (Vector2.Distance(p, V(pool.x, pool.y)) < pool.z + margin) return true;
        return false;
    }

    /// <summary>A flat disc subdivided into rings (so the lava shader's waves have vertices to move), UVs in metres / 6.</summary>
    static Mesh DiscMesh(float radius)
    {
        string path = "Assets/Environment/Meshes/New Island Foliage/Lava Disc " + radius.ToString("F1") + ".asset";
        var existing = AssetDatabase.LoadAssetAtPath<Mesh>(path);
        if (existing != null) return existing;
        const int seg = 48, rings = 10;
        var v = new List<Vector3> { Vector3.zero };
        for (int r = 1; r <= rings; r++)
            for (int i = 0; i < seg; i++)
            {
                float a = i / (float)seg * Mathf.PI * 2f;
                v.Add(new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * radius * r / rings);
            }
        var t = new List<int>();
        for (int i = 0; i < seg; i++) { t.Add(0); t.Add(1 + (i + 1) % seg); t.Add(1 + i); }
        for (int r = 1; r < rings; r++)
            for (int i = 0; i < seg; i++)
            {
                int a0 = 1 + (r - 1) * seg + i, a1 = 1 + (r - 1) * seg + (i + 1) % seg;
                int b0 = 1 + r * seg + i, b1 = 1 + r * seg + (i + 1) % seg;
                t.Add(a0); t.Add(a1); t.Add(b0); t.Add(a1); t.Add(b1); t.Add(b0);
            }
        var m = new Mesh { name = "Lava Disc", vertices = v.ToArray(), triangles = t.ToArray(), uv = v.Select(p => new Vector2(p.x, p.z) / 6f).ToArray() };
        m.RecalculateNormals(); m.RecalculateBounds();
        AssetDatabase.CreateAsset(m, path);
        return m;
    }

    // ------------------------------------------------------------------ landmarks

    static void Landmarks(Transform root)
    {
        var g = new GameObject("Landmarks").transform; g.SetParent(root, false);

        // watchtower on the meadow
        var tower = Group(g, "Old Watchtower", L.Watchtower);
        Put(K + "Buildings/SM_Bld_Castle_Tower_Mini_01.prefab", tower, L.Watchtower, 30f, 1.6f, 4f);
        Scatter(tower, new[] { E + "Broken Wall.prefab" }, L.Watchtower, 6f, 3, V(.8f, 1f), -.2f, 3f);
        Cache(tower, "Watchtower Cache", L.Watchtower + V(3.5f, -2.5f), 200f, "Speed Boost");

        // forest shrine
        var shrine = Group(g, "Forest Shrine", L.Shrine);
        for (int i = 0; i < 5; i++) Put(E + "Standing Stone.prefab", shrine, Polar(L.Shrine, i * 72f, 6f), i * 72f, Range(.55f, .8f));
        Put(E + "Altar Slab.prefab", shrine, L.Shrine, 15f, .7f);
        Put(E + "Ember Stone.prefab", shrine, L.Shrine + V(.3f, .2f), 0f, 1f, .55f);
        Cache(shrine, "Shrine Offering", L.Shrine + V(-2.5f, 1.5f), 100f, "Healing");

        // hunter's camp, deep in the woods
        var hunter = Group(g, "Hunter's Camp", L.HunterCamp);
        Put(K + "Buildings/SM_Bld_Leanto_01.prefab", hunter, L.HunterCamp + V(-3f, 2f), 150f);
        Put(K + "Props/SM_Prop_CampFire_01.prefab", hunter, L.HunterCamp + V(1f, -1f), 0f, .9f, 0f, "Cold Campfire");
        var logs = Put(A + "Props/SM_Prop_Logpile_01.prefab", hunter, L.HunterCamp + V(-5f, -2f), 70f);
        Put(E + "Fallen Log.prefab", hunter, L.HunterCamp + V(3.5f, 1.5f), 20f);
        OnTop(logs, Put(A + "Props/SM_Prop_Meat_01.prefab", hunter, L.HunterCamp + V(-5f, -2f), 30f));
        Cache(hunter, "Hunter's Stash", L.HunterCamp + V(-1.5f, 4f), 160f, "High Jump", "Ammo");

        // swamp hut on stilts of mud
        var hut = Group(g, "Swamp Hut", L.SwampHut);
        Put(A + "Buildings/SM_Bld_Hut_01.prefab", hut, L.SwampHut, 200f);
        Put(K + "Props/SM_Prop_Rowboat_01.prefab", hut, L.SwampHut + V(-9f, -7f), 60f, 1f, -.25f);
        Put(A + "Props/SM_Prop_Barrel_02.prefab", hut, L.SwampHut + V(3.5f, -3f), 0f);
        Lantern(hut, L.SwampHut + V(-3f, -3.5f), 200f, false);
        Cache(hut, "Swamp Hermit's Cache", L.SwampHut + V(4f, 2f), 250f, "Healing", "Ammo");

        // shipwreck in the south-west bay
        var wreck = Group(g, "Shipwreck", L.Shipwreck);
        for (int i = 0; i < 12; i++)
        {
            var plank = Put(E + "Wreck Plank.prefab", wreck, L.Shipwreck + V(Range(-9f, 9f), Range(-6f, 6f)), Range(0f, 360f), Range(.9f, 1.6f), .05f);
            if (plank != null) { plank.transform.rotation = Quaternion.Euler(Range(-15f, 15f), Range(0f, 360f), Range(-25f, 25f)); Settle(plank, -.05f); }
        }
        var hull = Put(K + "Props/SM_Prop_Rowboat_01.prefab", wreck, L.Shipwreck + V(-2f, 1f), 130f, 2.2f, -.4f, "Broken Hull");
        if (hull != null) { hull.transform.rotation = Quaternion.Euler(0f, 130f, 28f); Settle(hull, -.4f); }
        var upturned = Put(K + "Props/SM_Prop_Rowboat_01.prefab", wreck, L.Shipwreck + V(6f, -5f), 40f, 1f, -.1f);
        if (upturned != null) { upturned.transform.rotation = Quaternion.Euler(0f, 40f, 170f); Settle(upturned, -.1f); }
        Scatter(wreck, new[] { A + "Props/SM_Prop_Barrel_01.prefab", A + "Props/SM_Prop_Crate_01.prefab", A + "Props/SM_Prop_Sack_03.prefab" }, L.Shipwreck, 10f, 7, V(.9f, 1.1f));
        Cache(wreck, "Wreck Salvage", L.Shipwreck + V(4f, 4f), 300f, "Speed Boost", "Ammo");

        // highland lookout
        var look = Group(g, "Highland Lookout", L.Lookout);
        Put(K + "Environments/SM_Env_RockPile_01.prefab", look, L.Lookout + V(-3f, 3f), 30f, .45f, -.3f, "Cairn");
        Put(K + "Props/SM_Prop_Banner_03.prefab", look, L.Lookout + V(-3f, 3f), 200f, 1f, 1.8f);
        Cache(look, "Lookout Chest", L.Lookout + V(2f, -1f), 210f, "High Jump", "Healing", "Speed Boost");
        Put(A + "Props/SM_Prop_Chest_01.prefab", look, L.Lookout + V(3.5f, -2.5f), 200f);
    }

    // ------------------------------------------------------------------ hazards and signs

    static void Hazards(Transform root)
    {
        var g = new GameObject("Hazards and Signs").transform; g.SetParent(root, false);

        // spike pits, just off the beaten track near things worth finding
        foreach (var (p, yaw) in new[] { (L.Shrine + V(9f, -7f), 20f), (L.Watchtower + V(-10f, 6f), 80f), (L.HunterCamp + V(10f, -12f), 140f) })
        {
            // the pit's shaft goes below ground: place it by its pivot (its rim), not its lowest point
            var pit = Put(E + "Concealed Spike Pit.prefab", g, p, yaw, 1f, 0f, "Concealed Spike Pit");
            if (pit != null) pit.transform.position = At(p);
            holes.Add(p);
        }
        // loose scree over the trails on the highland flank: local +z faces uphill
        foreach (Vector2 p in new[] { V(566f, 632f), V(548f, 690f), V(700f, 480f) })
        {
            float uphill = UphillYaw(p);
            Put(E + "Natural Scree Rockfall.prefab", g, p, uphill, 1f, 0f, "Scree Rockfall");
        }
        // warnings at the wasteland passes
        foreach (Vector2 p in new[] { V(528f, 742f), V(430f, 748f) })
        {
            var sign = Hint(g, p, Facing(p, L.Wasteland) + 180f, "TURN BACK\n<size=70%>the land is not ours anymore</size>", 1.15f);
            var post = sign.transform.Find("Sign Post");
            if (post != null)
            {
                var skull = Put(P + "Icons/SM_Icon_Skull_01.prefab", g, new Vector2(post.position.x, post.position.z), Facing(p, L.Camp), 1.3f, 0f);
                OnTop(post.gameObject, skull, -.05f);
            }
        }
        Hint(g, V(578f, 512f), 200f, "Highlands\n<size=70%>mind the scree</size>", 1.3f);
        Hint(g, V(728f, 300f), 250f, "Swamp\n<size=70%>no swimming</size>", 1.3f);
    }

    static float UphillYaw(Vector2 p)
    {
        const float e = 3f;
        float dx = Ground(p.x + e, p.y) - Ground(p.x - e, p.y), dz = Ground(p.x, p.y + e) - Ground(p.x, p.y - e);
        return Mathf.Atan2(dx, dz) * Mathf.Rad2Deg;
    }

    static void PunchHoles()
    {
        TerrainData data = terrain.terrainData;
        int res = data.holesResolution;
        bool[,] h = data.GetHoles(0, 0, res, res);
        for (int z = 0; z < res; z++) for (int x = 0; x < res; x++) h[z, x] = true;
        foreach (Vector2 p in holes)
        {
            int cx = Mathf.RoundToInt(p.x / L.Size * res), cz = Mathf.RoundToInt(p.y / L.Size * res);
            int r = Mathf.CeilToInt(2.4f / L.Size * res);
            for (int z = cz - r; z <= cz + r; z++)
                for (int x = cx - r; x <= cx + r; x++)
                    if (x >= 0 && z >= 0 && x < res && z < res) h[z, x] = false;
        }
        data.SetHoles(0, 0, h);
    }

    // ------------------------------------------------------------------ animals

    const string MeleeDevil = "Assets/mobs/enemies/Monster37/Prefab/Monster37_Melee.prefab";
    const string ShooterDevil = "Assets/mobs/enemies/Monster38/Prefab/Monster38_Shooter.prefab";

    static EnemyBrain Enemy(string path)
    {
        var go = AssetDatabase.LoadAssetAtPath<GameObject>(path);
        if (go == null) { log.AppendLine("MISSING enemy " + path); return null; }
        return go.GetComponent<EnemyBrain>();
    }

    /// <summary>
    /// No animals are placed by hand: a <see cref="WildlifeSpawner"/> scatters herds over the whole island at the start
    /// of play and replaces the ones that get hunted.
    /// </summary>
    static void Animals(Transform root, Transform camp, Transform waste)
    {
        var g = new GameObject("Wildlife").transform; g.SetParent(root, false);
        const string M = "Assets/mobs/animals/";
        GameObject Load(string path)
        {
            var go = AssetDatabase.LoadAssetAtPath<GameObject>(M + path);
            if (go == null) log.AppendLine("MISSING animal " + path);
            return go;
        }
        var spawner = g.gameObject.AddComponent<WildlifeSpawner>();
        spawner.camp = camp;
        spawner.avoidZones = new[] { waste };
        spawner.avoidRadius = 150f;
        spawner.minHeight = L.Sea + 1.5f;
        spawner.species = new[]
        {
            new WildlifeSpawner.Species { name = "Deer", prefab = Load("Deer_001/Prefabs/Deer.prefab"), max = 18, herd = new Vector2Int(2, 4) },
            new WildlifeSpawner.Species { name = "Horse", prefab = Load("Horse_001/Prefabs/Horse.prefab"), max = 9, herd = new Vector2Int(2, 3) },
            new WildlifeSpawner.Species { name = "Chicken", prefab = Load("Chicken_001/Prefabs/Chicken.prefab"), max = 6, herd = new Vector2Int(2, 3), near = camp, nearRadius = 24f, awayFromCamp = 0f },
            new WildlifeSpawner.Species { name = "Tiger", prefab = Load("Tiger_001/Prefabs/Tiger.prefab"), max = 3, herd = new Vector2Int(1, 1), awayFromCamp = 160f },
        };
        log.AppendLine("wildlife spawner: " + string.Join(", ", spawner.species.Select(x => x.name + " x" + x.max)));
    }

    // ------------------------------------------------------------------ night systems

    static void Systems(Transform root, Transform camp, Transform waste)
    {
        var g = new GameObject("Island Night").transform; g.SetParent(root, false);
        var night = g.gameObject.AddComponent<IslandNight>();
        night.nightLights = nightLights.Where(l => l != null).ToArray();

        var spawner = g.gameObject.AddComponent<NightSpawner>();
        spawner.enemies = new[]
        {
            new NightSpawner.Spawn { prefab = Enemy(MeleeDevil), weight = 3f },
            new NightSpawner.Spawn { prefab = Enemy(ShooterDevil), weight = 1.5f },
        };
        spawner.safeZones = new[] { camp };
        spawner.corruptedZones = new[] { waste };

        g.gameObject.AddComponent<AnimalNightRest>();

        var lurker = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/mobs/bosses/Lurker/Prefab/The Lurker.prefab");
        var director = g.gameObject.AddComponent<LurkerDirector>();
        director.lurkerPrefab = lurker != null ? lurker.GetComponent<LurkerStalker>() : null;
        log.AppendLine("night lights " + night.nightLights.Length + ", lurker " + (director.lurkerPrefab != null));
    }
}
