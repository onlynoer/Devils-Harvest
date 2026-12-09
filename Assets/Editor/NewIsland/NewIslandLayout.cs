using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// The plan of the new Devil's Harvest island (New_DevilsHarvest_island): where every biome, landmark and trail is,
/// and the height function the terrain is built from. Shared by the terrain, foliage and set-dressing builders so
/// they all agree on where things are. World units: metres, terrain at (0,0,0), 1000 x 1000.
/// </summary>
public static class NewIslandLayout
{
    public const float Size = 1000f;
    public const float MaxHeight = 200f;
    public const float Sea = 18f;              // the ocean plane (and its death zone) sits here
    public static readonly Vector2 Centre = new Vector2(500f, 500f);

    // ---- places
    public static readonly Vector2 Camp = new Vector2(500f, 150f);
    public const float CampHeight = 25f, CampRadius = 30f;
    public static readonly Vector2 Altar = new Vector2(440f, 330f);
    public static readonly Vector2 Meadow = new Vector2(560f, 300f);
    public static readonly Vector2 Watchtower = new Vector2(625f, 225f);
    public static readonly Vector2 Forest = new Vector2(330f, 430f);
    public static readonly Vector2 Shrine = new Vector2(292f, 468f);
    public static readonly Vector2 DenseForest = new Vector2(225f, 625f);
    public static readonly Vector2 HunterCamp = new Vector2(232f, 585f);
    public static readonly Vector2 GambleDen = new Vector2(205f, 685f);
    public const float GambleRadius = 17f;
    public static readonly Vector2 GambleGapDir = new Vector2(.62f, -.78f); // crevice opens to the south-east
    public static readonly Vector2 Swamp = new Vector2(765f, 330f);
    public static readonly Vector2 SwampHut = new Vector2(790f, 372f);
    public static readonly Vector2 Highlands = new Vector2(715f, 655f);
    public static readonly Vector2 Lookout = new Vector2(712f, 652f);
    public static readonly Vector2 DealerCave = new Vector2(791f, 522f);
    public static readonly Vector2 DealerCaveFacing = new Vector2(.5f, -.87f); // the mouth looks south-south-east, over the swamp
    public static readonly Vector2 Wasteland = new Vector2(505f, 805f);
    public static readonly Vector2 WastelandHalf = new Vector2(155f, 68f);   // the scar runs east-west
    public static readonly Vector2 Portal = new Vector2(505f, 818f);
    public static readonly Vector2 Shipwreck = new Vector2(248f, 248f);

    public static readonly Vector4[] LavaPools =            // x, z, radius, depth
    {
        new Vector4(428f, 812f, 13f, 3.2f), new Vector4(566f, 842f, 11f, 3f),
        new Vector4(612f, 792f, 10f, 2.8f), new Vector4(462f, 852f, 8f, 2.6f), new Vector4(548f, 776f, 7f, 2.4f),
    };
    public const float WastelandFloor = 28f;
    public const float LavaSurface = WastelandFloor - 1.35f;

    public static readonly Vector2[][] Trails =
    {
        new[] { Camp, new Vector2(486f, 222f), new Vector2(458f, 290f), Altar },                                        // camp - altar
        new[] { Altar, new Vector2(385f, 392f), Forest, new Vector2(300f, 515f), HunterCamp },                          // altar - forest - deep woods
        new[] { Camp, new Vector2(572f, 196f), new Vector2(655f, 248f), new Vector2(722f, 292f), Swamp },               // camp - swamp
        new[] { new Vector2(572f, 196f), new Vector2(600f, 300f), new Vector2(604f, 420f), new Vector2(588f, 520f) },   // meadow - highland foot
        new[] { new Vector2(588f, 520f), new Vector2(565f, 620f), new Vector2(540f, 712f), new Vector2(522f, 765f), Portal }, // highlands - wasteland (east pass)
        new[] { Forest, new Vector2(352f, 560f), new Vector2(392f, 680f), new Vector2(436f, 760f), new Vector2(470f, 800f) }, // forest - wasteland (west pass)
        new[] { Swamp, new Vector2(745f, 430f), new Vector2(680f, 495f), new Vector2(588f, 520f) },                     // swamp - highland foot
        new[] { new Vector2(680f, 495f), new Vector2(712f, 518f), new Vector2(670f, 540f), new Vector2(706f, 560f), new Vector2(668f, 580f),
                new Vector2(704f, 602f), new Vector2(690f, 630f), Lookout },                                             // switchbacks up to the lookout
    };
    /// <summary>Steepest grade (rise over run) each trail may take; the lookout climb is allowed to be steeper.</summary>
    public static readonly float[] TrailGrades = { .28f, .28f, .28f, .28f, .28f, .28f, .28f, .52f };
    public const float TrailHalfWidth = 2.4f;

    // ------------------------------------------------------------------ noise

    public static float Fbm(float x, float z, int octaves, float seed)
    {
        float sum = 0f, amp = 1f, norm = 0f, f = 1f;
        for (int i = 0; i < octaves; i++)
        {
            sum += amp * (Mathf.PerlinNoise(x * f + seed * 13.1f + i * 7.7f, z * f - seed * 5.3f + i * 3.1f) * 2f - 1f);
            norm += amp; amp *= .5f; f *= 2.03f;
        }
        return sum / norm;
    }

    /// <summary>Ridged noise with rounded crests (no knife-edge creases): for rolling ground, not rock.</summary>
    public static float RidgedSoft(float x, float z, int octaves, float seed)
    {
        float sum = 0f, amp = 1f, norm = 0f, f = 1f;
        for (int i = 0; i < octaves; i++)
        {
            float v = Mathf.PerlinNoise(x * f + seed * 9.7f + i * 5.5f, z * f + seed * 2.9f - i * 4.4f) * 2f - 1f;
            float n = 1f - Mathf.Sqrt(v * v + .04f) + .2f; // sqrt(v² + k) rounds off the crease at the crest
            sum += amp * n * n; norm += amp; amp *= .45f; f *= 2.1f;
        }
        return sum / norm;
    }

    public static float Ridged(float x, float z, int octaves, float seed)
    {
        float sum = 0f, amp = 1f, norm = 0f, f = 1f;
        for (int i = 0; i < octaves; i++)
        {
            float n = 1f - Mathf.Abs(Mathf.PerlinNoise(x * f + seed * 9.7f + i * 5.5f, z * f + seed * 2.9f - i * 4.4f) * 2f - 1f);
            sum += amp * n * n; norm += amp; amp *= .5f; f *= 2.1f;
        }
        return sum / norm;
    }

    public static float SS(float a, float b, float x) => Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(a, b, x));

    /// <summary>Soft blob weight (1 at the centre, 0 past the radius) with a noisy edge.</summary>
    public static float Blob(float x, float z, Vector2 c, float radius, float wobble, float seed)
    {
        // domain-warped so the edges meander instead of drawing circles
        float wx = x + radius * .32f * Fbm(x / 110f, z / 110f, 3, seed + .5f);
        float wz = z + radius * .32f * Fbm(x / 110f + 31f, z / 110f - 17f, 3, seed + .7f);
        float d = Vector2.Distance(new Vector2(wx, wz), c);
        float edge = radius * (1f + wobble * Fbm(x / 60f, z / 60f, 3, seed));
        return SS(edge, edge * .45f, d);
    }

    // ------------------------------------------------------------------ coast

    /// <summary>Distance from the island centre to the shoreline in the direction of (x, z).</summary>
    public static float CoastRadius(float x, float z)
    {
        float a = Mathf.Atan2(z - Centre.y, x - Centre.x);
        float r = 398f;
        r += 46f * Fbm(Mathf.Cos(a) * 1.3f + 10f, Mathf.Sin(a) * 1.3f + 10f, 3, 1f);
        r += 14f * Fbm(Mathf.Cos(a) * 4.5f + 40f, Mathf.Sin(a) * 4.5f + 40f, 2, 2f);
        r += 5f * Fbm(Mathf.Cos(a) * 14f + 70f, Mathf.Sin(a) * 14f + 70f, 2, 3f);
        // a peninsula reaching out east past the swamp, and a rocky headland in the north-west
        r += 38f * Mathf.Exp(-Mathf.Pow(Mathf.DeltaAngle(a * Mathf.Rad2Deg, -8f) / 11f, 2f));
        r += 26f * Mathf.Exp(-Mathf.Pow(Mathf.DeltaAngle(a * Mathf.Rad2Deg, 148f) / 9f, 2f));
        // a sheltered bay on the south-west, by the shipwreck
        r -= 34f * Mathf.Exp(-Mathf.Pow(Mathf.DeltaAngle(a * Mathf.Rad2Deg, -136f) / 16f, 2f));
        return r;
    }

    /// <summary>Metres inland from the shoreline (negative out at sea).</summary>
    public static float Inland(float x, float z) => CoastRadius(x, z) - Vector2.Distance(new Vector2(x, z), Centre);

    // ------------------------------------------------------------------ biome weights

    public static float HighlandWeight(float x, float z) => Blob(x, z, Highlands, 205f, .22f, 3f);
    public static float SwampWeight(float x, float z) => Blob(x, z, Swamp, 118f, .3f, 4f);
    public static float DenseForestWeight(float x, float z) => Blob(x, z, DenseForest, 150f, .28f, 5f);
    public static float ForestWeight(float x, float z) => Blob(x, z, Forest, 125f, .3f, 6f);

    /// <summary>The wasteland scar: an elongated, ragged ellipse.</summary>
    public static float WastelandWeight(float x, float z)
    {
        float wx = (x - Wasteland.x) / WastelandHalf.x, wz = (z - Wasteland.y) / WastelandHalf.y;
        float d = Mathf.Sqrt(wx * wx + wz * wz) * (1f + .2f * Fbm(x / 60f, z / 60f, 3, 7f));
        return SS(1.08f, .72f, d);
    }

    public static float WastelandRadial(float x, float z)
    {
        float wx = (x - Wasteland.x) / WastelandHalf.x, wz = (z - Wasteland.y) / WastelandHalf.y;
        return Mathf.Sqrt(wx * wx + wz * wz) * (1f + .2f * Fbm(x / 60f, z / 60f, 3, 7f));
    }

    // ------------------------------------------------------------------ height

    /// <summary>The natural ground height before trails are cut in.</summary>
    public static float RawHeight(float x, float z)
    {
        float inland = Inland(x, z);

        // ---- the inland body
        float h = 25f + 6.5f * Fbm(x / 210f, z / 210f, 3, 11f) + 2.2f * Fbm(x / 48f, z / 48f, 3, 12f);
        // the island climbs toward its middle (a broad old volcanic rise), not a flat plain
        h += 16f * SS(40f, 300f, inland);
        // rolling hills and knolls; kept gentle around camp so the base stays level and open
        float calm = SS(55f, 150f, Vector2.Distance(new Vector2(x, z), Camp)) * (1f - SS(.1f, .6f, HighlandWeight(x, z))); // the highlands have their own shape (hills fade out slowly into them)
        float hills = SS(.3f, .62f, Fbm(x / 140f, z / 140f, 3, 13f));
        h += calm * SS(30f, 140f, inland) * (24f * hills + 7f * RidgedSoft(x / 70f, z / 70f, 2, 14f));
        // the middle of the island: a broken ridge country of crests and valleys (the pads level the places on it)
        float middle = calm * SS(300f, 110f, Vector2.Distance(new Vector2(x, z), Centre)) * (1f - SS(.1f, .35f, SwampWeight(x, z)));
        h += middle * (20f * RidgedSoft(x / 115f, z / 115f, 3, 18f) + 9f * Fbm(x / 45f, z / 45f, 2, 19f) - 6f);
        // inland cliffs: raised shelves with steep rock faces (two tiers), away from camp, beaches, swamp and wasteland
        float shelfMask = calm * SS(60f, 130f, inland) * (1f - SS(.1f, .35f, SwampWeight(x, z))) * SS(1.5f, 1.9f, WastelandRadial(x, z));
        if (shelfMask > 0f)
        {
            float edge = Fbm(x / 150f, z / 150f, 3, 16f) + .03f * Fbm(x / 12f, z / 12f, 2, 17f); // ragged cliff line
            // broken into separate escarpments (not one continuous wall), with faces steep but not sheer
            float broken = SS(.0f, .25f, Fbm(x / 70f, z / 70f, 2, 20f));
            h += shelfMask * broken * (9f * SS(.47f, .515f, edge) + 6f * SS(.555f, .6f, edge));
        }
        h += 2.5f * Fbm(x / 20f, z / 20f, 2, 15f) * SS(10f, 60f, inland); // small lumps and dips underfoot

        // rocky highlands: a broad massif with a ridged crown and the lookout on top
        float hw = HighlandWeight(x, z);
        if (hw > 0f)
        {
            // the foot flares out gently (no wall where the massif meets the lowland); the ridges grow in toward the top
            float crown = Mathf.Pow(hw, 1.6f);
            float ridges = Ridged(x / 95f, z / 95f, 4, 21f) * SS(.12f, .5f, hw);
            h += crown * (62f + 34f * ridges) + hw * 6f * Fbm(x / 22f, z / 22f, 2, 22f);
        }

        // forests: soft hills; the dense forest is a little wilder
        h += ForestWeight(x, z) * 3f * Fbm(x / 60f, z / 60f, 2, 31f);
        h += DenseForestWeight(x, z) * (4f * Fbm(x / 55f, z / 55f, 3, 32f) + 3f);

        // swamp: settles into a wet basin just above sea level, with shallow pools
        float sw = SwampWeight(x, z);
        if (sw > 0f)
        {
            float bed = 20.5f + .6f * Fbm(x / 30f, z / 30f, 3, 41f);
            float pools = SS(.12f, .38f, Fbm(x / 34f, z / 34f, 3, 42f));
            bed -= 1.35f * pools;
            h = Mathf.Lerp(h, bed, Mathf.Pow(sw, .75f));
        }

        // wasteland: a sunken scar ringed by crags
        float ww = WastelandWeight(x, z);
        if (ww > 0f || WastelandRadial(x, z) < 1.4f)
        {
            float rad = WastelandRadial(x, z);
            float floorH = WastelandFloor + 1.4f * Fbm(x / 26f, z / 26f, 3, 51f) + 1.6f * Ridged(x / 40f, z / 40f, 2, 52f);
            h = Mathf.Lerp(h, floorH, ww);
            // the crag rim
            float rim = Mathf.Exp(-Mathf.Pow((rad - 1.04f) / .14f, 2f));
            h += rim * (9f + 9f * Ridged(x / 30f, z / 30f, 3, 53f));
            foreach (Vector4 p in LavaPools)
            {
                float d = Vector2.Distance(new Vector2(x, z), new Vector2(p.x, p.y));
                float r = p.z * (1f + .18f * Fbm(x / 9f, z / 9f, 2, p.x));
                // a bowl: gentle banks (mobs walk out), flat molten floor
                h -= p.w * SS(r + 7f, r - 1.5f, d);
            }
        }

        // ---- the shore: inland body -> beach -> shallows -> sea floor
        float beachWidth = 26f + 12f * Fbm(x / 70f, z / 70f, 2, 61f) + 18f * SS(380f, 240f, z); // wider dunes in the south
        float beachH = 18.6f + 2.6f * SS(0f, beachWidth, inland);
        // dunes on the southern beaches
        beachH += 1.6f * SS(0f, 12f, inland) * SS(beachWidth + 10f, beachWidth * .4f, inland) * SS(360f, 200f, z) *
                  Mathf.Max(0f, Fbm(x / 18f, z / 26f, 2, 62f) + .2f);
        float toInland = SS(beachWidth - 6f, beachWidth + 42f, inland);
        float land = Mathf.Lerp(beachH, h, toInland);
        // the highlands meet the sea as cliffs: skip the beach where the massif is high
        land = Mathf.Lerp(land, h, SS(.25f, .6f, hw) * SS(-2f, 14f, inland));
        // rocky bluffs on stretches of the coast (none on the southern beaches or the shipwreck bay)
        float bluff = CoastBluff(x, z);
        if (bluff > 0f) land = Mathf.Lerp(land, Mathf.Max(land, h + 4f + 5f * Ridged(x / 25f, z / 25f, 2, 64f)), bluff * SS(-3f, 10f, inland) * SS(70f, 25f, inland)); // only along the shore

        float seaFloor = 6f + 3f * Fbm(x / 80f, z / 80f, 2, 63f);
        float shallows = Mathf.Lerp(seaFloor, 17.2f, SS(-55f, 0f, inland));
        if (inland >= 0f) return Mathf.Lerp(Mathf.Min(17.6f, land), land, SS(0f, 3f, inland));
        float sea = Mathf.Min(shallows, Mathf.Lerp(shallows, land, SS(-6f, 0f, inland)));
        return Mathf.Max(sea, IsletHeight(x, z));
    }

    /// <summary>0..1: how much the coast here is a rocky bluff instead of a beach.</summary>
    public static float CoastBluff(float x, float z)
    {
        float a = Mathf.Atan2(z - Centre.y, x - Centre.x);
        float b = SS(.42f, .56f, Fbm(Mathf.Cos(a) * 2.2f + 90f, Mathf.Sin(a) * 2.2f + 90f, 2, 65f));
        b *= SS(340f, 420f, z);                                                        // not the southern beaches
        b *= SS(90f, 150f, Vector2.Distance(new Vector2(x, z), Shipwreck));            // nor the shipwreck bay
        return b;
    }

    /// <summary>Small rock islets offshore (centre, radius, peak height above sea).</summary>
    public static readonly Vector4[] Islets =
    {
        new Vector4(70f, 520f, 16f, 12f), new Vector4(925f, 760f, 22f, 16f), new Vector4(640f, 42f, 12f, 8f),
        new Vector4(300f, 935f, 18f, 13f), new Vector4(955f, 300f, 10f, 7f),
    };

    static float IsletHeight(float x, float z)
    {
        float best = 0f;
        foreach (Vector4 i in Islets)
        {
            float d = Vector2.Distance(new Vector2(x, z), new Vector2(i.x, i.y));
            float r = i.z * (1f + .3f * Fbm(x / 12f, z / 12f, 2, i.x));
            if (d > r * 1.8f) continue;
            float k = SS(r * 1.8f, 0f, d);
            best = Mathf.Max(best, 12f + (i.w + 6f) * Mathf.Pow(k, 1.6f) * (.75f + .5f * Ridged(x / 9f, z / 9f, 2, i.y)));
        }
        return best;
    }

    // ------------------------------------------------------------------ flattened places

    public struct Pad { public Vector2 at; public float radius, blend, height; public bool keepAbove; }

    /// <summary>Spots levelled for building on. Heights of -1 take the natural ground height at the centre.</summary>
    public static List<Pad> Pads() => new List<Pad>
    {
        new Pad { at = Camp, radius = CampRadius, blend = 26f, height = CampHeight },
        new Pad { at = Altar, radius = 8f, blend = 16f, height = -1f },
        new Pad { at = Watchtower, radius = 7f, blend = 12f, height = -1f },
        new Pad { at = Shrine, radius = 9f, blend = 12f, height = -1f },
        new Pad { at = HunterCamp, radius = 9f, blend = 12f, height = -1f },
        new Pad { at = GambleDen, radius = GambleRadius, blend = 6f, height = -1f },
        new Pad { at = SwampHut, radius = 6f, blend = 10f, height = 21.2f },
        new Pad { at = Portal, radius = 11f, blend = 12f, height = WastelandFloor + .8f },
        new Pad { at = Lookout, radius = 7f, blend = 14f, height = -1f },
        new Pad { at = Shipwreck, radius = 10f, blend = 10f, height = -1f },
    };
}
