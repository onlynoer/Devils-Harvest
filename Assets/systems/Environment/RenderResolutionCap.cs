using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

/// <summary>
/// Keeps the 3D view from rendering more than <see cref="MaxRenderHeight"/> pixels tall: on a bigger screen (1440p+, 4K,
/// or a maximised editor Game view on a high-DPI monitor) URP renders at that height and upscales (FSR), so the cost
/// of grass, fog and lighting doesn't grow with the screen. UI is unaffected (it's drawn at full resolution).
/// Runs by itself in every scene; the pipeline asset's own render scale is put back when play stops.
/// </summary>
public static class RenderResolutionCap
{
    public const int MaxRenderHeight = 1440;

    private static UniversalRenderPipelineAsset pipeline;
    private static float originalScale = -1f;
    private static UpscalingFilterSelection originalFilter;
    private static int lastHeight;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Install()
    {
        pipeline = GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
        if (pipeline == null) return;
        originalScale = pipeline.renderScale;
        originalFilter = pipeline.upscalingFilter;
        lastHeight = 0;
        RenderPipelineManager.beginContextRendering -= OnBeginRendering;
        RenderPipelineManager.beginContextRendering += OnBeginRendering;
        Application.quitting -= Restore;
        Application.quitting += Restore;
    }

    private static void OnBeginRendering(ScriptableRenderContext context, System.Collections.Generic.List<Camera> cameras)
    {
        if (pipeline == null || Screen.height == lastHeight) return;
        lastHeight = Screen.height;
        float scale = Mathf.Min(originalScale, MaxRenderHeight / (float)Mathf.Max(1, Screen.height));
        pipeline.renderScale = Mathf.Clamp(scale, .5f, 2f);
        pipeline.upscalingFilter = scale < originalScale ? UpscalingFilterSelection.FSR : originalFilter;
    }

    private static void Restore()
    {
        RenderPipelineManager.beginContextRendering -= OnBeginRendering;
        if (pipeline == null || originalScale < 0f) return;
        pipeline.renderScale = originalScale;
        pipeline.upscalingFilter = originalFilter;
    }
}
