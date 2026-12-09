using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Makes a creature (alive, a ragdoll body, the copy in your hands or its hotbar icon) look like a secret
/// variant: scaled, its texture recoloured toward the variant's coat (keeping the shading), glowing, shiny.
/// One material per variant and source material is made the first time it's needed and shared after that.
/// </summary>
public static class CreatureVariantLook
{
    private static readonly int BaseMapId = Shader.PropertyToID("_BaseMap");
    private static readonly int MainTexId = Shader.PropertyToID("_MainTex");
    private static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");
    private static readonly int EmissionMapId = Shader.PropertyToID("_EmissionMap");
    private static readonly int SmoothnessId = Shader.PropertyToID("_Smoothness");
    private static readonly int MetallicId = Shader.PropertyToID("_Metallic");

    private static readonly Dictionary<(Material, CreatureSecret), Material> Materials = new Dictionary<(Material, CreatureSecret), Material>();
    private static readonly Dictionary<(Texture, CreatureSecret), Texture2D> Textures = new Dictionary<(Texture, CreatureSecret), Texture2D>();

    /// <param name="scale">False for copies whose size is set elsewhere (the body held in your hands, icons).</param>
    public static void Apply(GameObject root, CreatureSecret variant, bool scale)
    {
        if (root == null || variant == null) return;
        if (scale && !Mathf.Approximately(variant.sizeMultiplier, 1f)) root.transform.localScale *= variant.sizeMultiplier;
        if (!variant.ChangesLooks) return;

        foreach (Renderer renderer in root.GetComponentsInChildren<Renderer>(true))
        {
            if (!(renderer is SkinnedMeshRenderer) && !(renderer is MeshRenderer)) continue;
            Material[] materials = renderer.sharedMaterials;
            for (int i = 0; i < materials.Length; i++) materials[i] = For(materials[i], variant);
            renderer.sharedMaterials = materials;
        }
    }

    private static Material For(Material source, CreatureSecret variant)
    {
        if (source == null) return null;
        if (Materials.TryGetValue((source, variant), out Material made) && made != null) return made;
        Material baked = Baked(source, variant);
        if (baked != null) return Materials[(source, variant)] = baked;
        return Materials[(source, variant)] = Make(source, variant);
    }

    private static Material Baked(Material source, CreatureSecret variant)
    {
        if (variant.lookSources == null || variant.lookMaterials == null) return null;
        int count = Mathf.Min(variant.lookSources.Length, variant.lookMaterials.Length);
        for (int i = 0; i < count; i++)
            if (variant.lookSources[i] == source) return variant.lookMaterials[i];
        return null;
    }

    /// <summary>
    /// The variant's copy of a material. Used by the editor bake (saved as assets) and, if a pair wasn't baked,
    /// at runtime.
    /// </summary>
    public static Material Make(Material source, CreatureSecret variant)
    {
        var made = new Material(source) { name = source.name + " (" + variant.label + ")" };
        if (variant.coatStrength > 0f)
        {
            int textureId = made.HasProperty(BaseMapId) ? BaseMapId : MainTexId;
            Texture texture = made.HasProperty(textureId) ? made.GetTexture(textureId) : null;
            if (texture != null) made.SetTexture(textureId, Recolor(texture, variant));
        }
        if (variant.glow.maxColorComponent > 0f && made.HasProperty(EmissionColorId))
        {
            made.EnableKeyword("_EMISSION");
            made.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
            made.SetColor(EmissionColorId, variant.glow);
            // glow follows the (recoloured) texture, so markings stay visible
            int textureId = made.HasProperty(BaseMapId) ? BaseMapId : MainTexId;
            if (made.HasProperty(EmissionMapId) && made.HasProperty(textureId)) made.SetTexture(EmissionMapId, made.GetTexture(textureId));
        }
        if (variant.smoothness >= 0f && made.HasProperty(SmoothnessId)) made.SetFloat(SmoothnessId, variant.smoothness);
        if (variant.metallic >= 0f && made.HasProperty(MetallicId)) made.SetFloat(MetallicId, variant.metallic);
        return made;
    }

    /// <summary>A copy of the texture pulled toward the coat colour, keeping each texel's brightness.</summary>
    public static Texture2D Recolor(Texture source, CreatureSecret variant)
    {
        if (Textures.TryGetValue((source, variant), out Texture2D made) && made != null) return made;

        // Read it through the GPU so the source needn't be marked readable.
        var target = RenderTexture.GetTemporary(source.width, source.height, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
        Graphics.Blit(source, target);
        RenderTexture previous = RenderTexture.active;
        RenderTexture.active = target;
        made = new Texture2D(source.width, source.height, TextureFormat.RGBA32, true) { name = source.name + " (" + variant.label + ")" };
        made.ReadPixels(new Rect(0, 0, source.width, source.height), 0, 0);
        RenderTexture.active = previous;
        RenderTexture.ReleaseTemporary(target);

        Color coat = variant.coat;
        float strength = variant.coatStrength;
        Color[] pixels = made.GetPixels();
        for (int i = 0; i < pixels.Length; i++)
        {
            Color c = pixels[i];
            float luminance = c.r * .3f + c.g * .59f + c.b * .11f;
            Color shaded = coat * (.3f + luminance * 1.05f);
            pixels[i] = new Color(
                Mathf.Lerp(c.r, shaded.r, strength),
                Mathf.Lerp(c.g, shaded.g, strength),
                Mathf.Lerp(c.b, shaded.b, strength),
                c.a);
        }
        made.SetPixels(pixels);
        made.filterMode = source.filterMode;
        made.wrapMode = source.wrapMode;
        made.Apply(true, Application.isPlaying); // stays readable in the editor so the bake can save it
        Textures[(source, variant)] = made;
        return made;
    }
}
