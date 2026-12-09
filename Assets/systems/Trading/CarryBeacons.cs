using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// While the player carries a creature body, the altar (if it still takes meat today) and the Devil Dealer blink
/// with a glowing outline that shows through walls, so the player can find where to take it.
/// Replaces the old destination-bearings panel. Added at runtime by <see cref="QuotaDays"/>.
/// </summary>
public sealed class CarryBeacons : MonoBehaviour
{
    public const string ResourcesFolder = "Beacon";
    private static readonly int ColorId = Shader.PropertyToID("_Color");

    // A blink: a quick rise, a short hold and a fade, then dark for the rest of the period.
    private const float Period = 2.4f, LitFraction = .5f;

    private sealed class Beacon
    {
        public readonly List<Renderer> renderers = new List<Renderer>();
        public Material outline;
        public Color color;
        public bool shown;
    }

    private QuotaDays quota;
    private WeaponInventory inventory;
    private Beacon altar, dealer;
    private float nextCheck;
    private bool carrying;

    public bool Carrying => carrying;

    public void Bind(QuotaDays day)
    {
        quota = day;
        inventory = GetComponent<WeaponInventory>();
        var mask = Resources.Load<Material>(ResourcesFolder + "/Beacon Mask");
        var outline = Resources.Load<Material>(ResourcesFolder + "/Beacon Outline");
        if (mask == null || outline == null)
        {
            Debug.LogWarning("CarryBeacons: Beacon Mask / Beacon Outline materials missing from Resources/" + ResourcesFolder, this);
            return;
        }
        var table = FindAnyObjectByType<AltarOffering>();
        var trade = GetComponent<HarvestTrade>();
        // The altar is the whole shrine round the offering table (its root), minus the wide ground foundation.
        if (table != null) altar = Build(table.transform.root, mask, outline, new Color(2.4f, .9f, .25f, 1f), "Foundation");
        if (trade != null && trade.dealer != null) dealer = Build(trade.dealer.transform, mask, outline, new Color(.5f, 1.6f, 2.2f, 1f), null);
    }

    private static Beacon Build(Transform root, Material mask, Material outlineTemplate, Color color, string skip)
    {
        var beacon = new Beacon { color = color, outline = new Material(outlineTemplate) { name = "Beacon Outline (" + root.name + ")" } };
        var sources = root.GetComponentsInChildren<Renderer>(true);
        foreach (var source in sources)
        {
            if (!(source is MeshRenderer) && !(source is SkinnedMeshRenderer)) continue;
            if (skip != null && source.name.Contains(skip)) continue;
            Mesh mesh = source is SkinnedMeshRenderer skinned ? skinned.sharedMesh : source.GetComponent<MeshFilter>()?.sharedMesh;
            if (mesh == null) continue;
            beacon.renderers.Add(Copy(source, mesh, mask, "Beacon mask"));
            beacon.renderers.Add(Copy(source, mesh, beacon.outline, "Beacon outline"));
        }
        return beacon;
    }

    /// <summary>A child renderer drawing the same mesh (skinned along with it) with one material per submesh.</summary>
    private static Renderer Copy(Renderer source, Mesh mesh, Material material, string title)
    {
        var child = new GameObject(title);
        child.layer = source.gameObject.layer;
        child.transform.SetParent(source.transform, false);
        Renderer copy;
        if (source is SkinnedMeshRenderer skinned)
        {
            var renderer = child.AddComponent<SkinnedMeshRenderer>();
            renderer.sharedMesh = mesh;
            renderer.bones = skinned.bones;
            renderer.rootBone = skinned.rootBone;
            renderer.localBounds = skinned.localBounds;
            renderer.updateWhenOffscreen = true; // its bounds are the source's; never cull the beacon off-screen edge
            copy = renderer;
        }
        else
        {
            child.AddComponent<MeshFilter>().sharedMesh = mesh;
            copy = child.AddComponent<MeshRenderer>();
        }
        var materials = new Material[Mathf.Max(1, mesh.subMeshCount)];
        for (int i = 0; i < materials.Length; i++) materials[i] = material;
        copy.sharedMaterials = materials;
        copy.shadowCastingMode = ShadowCastingMode.Off;
        copy.receiveShadows = false;
        copy.lightProbeUsage = LightProbeUsage.Off;
        copy.reflectionProbeUsage = ReflectionProbeUsage.Off;
        copy.allowOcclusionWhenDynamic = false;
        copy.enabled = false;
        return copy;
    }

    private void LateUpdate()
    {
        if (inventory == null) return;
        if (Time.unscaledTime >= nextCheck)
        {
            nextCheck = Time.unscaledTime + .25f;
            carrying = CarriesBody();
        }
        bool active = carrying && GameInput.GameplayEnabled;
        Show(altar, active && quota != null && quota.Accepting);
        Show(dealer, active);
        if (!active) return;
        float phase = Mathf.Repeat(Time.time / Period, 1f) / LitFraction;
        float glow = phase < 1f ? Mathf.Sin(phase * Mathf.PI) : 0f;
        glow = Mathf.Clamp01(glow * 1.6f); // flatten the top into a short hold
        Tint(altar, glow);
        Tint(dealer, glow);
    }

    private bool CarriesBody()
    {
        for (int i = 0; i < inventory.Capacity; i++)
            if (inventory.GetSlot(i)?.ItemDefinition is CreatureBodyItem) return true;
        return false;
    }

    private static void Show(Beacon beacon, bool visible)
    {
        if (beacon == null || beacon.shown == visible) return;
        beacon.shown = visible;
        foreach (var renderer in beacon.renderers)
            if (renderer != null) renderer.enabled = visible;
    }

    private static void Tint(Beacon beacon, float glow)
    {
        if (beacon == null || !beacon.shown) return;
        var color = beacon.color;
        color.a = glow;
        beacon.outline.SetColor(ColorId, color);
    }

    private void OnDestroy()
    {
        if (altar != null) Destroy(altar.outline);
        if (dealer != null) Destroy(dealer.outline);
    }
}
