using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

/// <summary>
/// Keeps the 3D view's cost in check, by itself in every scene (UI is always drawn at full resolution):
///   - never renders more than <see cref="MaxRenderHeight"/> pixels tall: on a bigger screen (1440p+, 4K, a maximised
///     editor Game view on a high-DPI monitor) URP renders at that height and upscales (FSR);
///   - dynamic resolution: when the GPU can't hold <see cref="TargetFps"/>, the render scale steps down a little
///     (to <see cref="MinScaleFraction"/> of the full scale at most) and comes back up once there's headroom, so a
///     fast GPU always gets the full-sharpness image and a slow one (integrated graphics) stays smooth. It goes by the
///     GPU's own frame time, so a frame held up by the CPU never costs sharpness; where the GPU time can't be read,
///     the scale just stays at full.
/// The pipeline asset's own render scale is put back when play stops.
/// </summary>
public static class RenderResolutionCap
{
    public const int MaxRenderHeight = 1440;
    public const float TargetFps = 60f;
    /// <summary>The lowest the dynamic scale goes, as a fraction of the full scale.</summary>
    public const float MinScaleFraction = .75f;

    private const float Step = .05f, CheckEvery = .5f, SettleAfterChange = 1f;
    private const float DropAbove = 1.06f, RiseBelow = .8f; // of the frame budget: a dead band, so it doesn't flicker

    private static UniversalRenderPipelineAsset pipeline;
    private static float originalScale = -1f;
    private static UpscalingFilterSelection originalFilter;
    private static int lastHeight;
    private static float maxScale = 1f, dynamicFraction = 1f, applied = -1f;
    private static float gpuMsSmoothed = -1f, nextCheck, settleUntil;
    private static readonly FrameTiming[] timing = new FrameTiming[1];

    /// <summary>The fraction of full resolution currently rendered (1 = full).</summary>
    public static float DynamicFraction => dynamicFraction;
    /// <summary>The GPU's smoothed frame time in ms, or -1 where it can't be read.</summary>
    public static float GpuMs => gpuMsSmoothed;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Install()
    {
        pipeline = GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
        if (pipeline == null) return;
        if (originalScale < 0f)
        {
            originalScale = pipeline.renderScale;
            originalFilter = pipeline.upscalingFilter;
        }
        lastHeight = 0;
        applied = -1f;
        dynamicFraction = 1f;
        gpuMsSmoothed = -1f;
        RenderPipelineManager.beginContextRendering -= OnBeginRendering;
        RenderPipelineManager.beginContextRendering += OnBeginRendering;
        Application.quitting -= Restore;
        Application.quitting += Restore;
    }

    private static void OnBeginRendering(ScriptableRenderContext context, System.Collections.Generic.List<Camera> cameras)
    {
        if (pipeline == null) return;
        if (Screen.height != lastHeight)
        {
            lastHeight = Screen.height;
            maxScale = Mathf.Min(originalScale, MaxRenderHeight / (float)Mathf.Max(1, Screen.height));
        }
        Adapt();
        float scale = Mathf.Clamp(maxScale * dynamicFraction, .5f, 2f);
        if (Mathf.Abs(scale - applied) < .001f) return;
        applied = scale;
        pipeline.renderScale = scale;
        pipeline.upscalingFilter = scale < originalScale - .001f ? UpscalingFilterSelection.FSR : originalFilter;
    }

    /// <summary>Steps the dynamic fraction by the GPU's frame time against the target's budget.</summary>
    private static void Adapt()
    {
        FrameTimingManager.CaptureFrameTimings();
        if (FrameTimingManager.GetLatestTimings(1, timing) < 1) return;
        float gpuMs = (float)timing[0].gpuFrameTime;
        if (gpuMs <= 0f || float.IsNaN(gpuMs)) return; // unreadable here: stay as we are
        gpuMsSmoothed = gpuMsSmoothed < 0f ? gpuMs : Mathf.Lerp(gpuMsSmoothed, gpuMs, .08f);

        float now = Time.unscaledTime;
        if (now < nextCheck || now < settleUntil) return;
        nextCheck = now + CheckEvery;
        float budget = 1000f / TargetFps;
        float before = dynamicFraction;
        if (gpuMsSmoothed > budget * DropAbove) dynamicFraction = Mathf.Max(MinScaleFraction, dynamicFraction - Step);
        else if (gpuMsSmoothed < budget * RiseBelow) dynamicFraction = Mathf.Min(1f, dynamicFraction + Step);
        if (!Mathf.Approximately(before, dynamicFraction))
        {
            settleUntil = now + SettleAfterChange; // let the new resolution show in the timings before judging again
            gpuMsSmoothed = -1f;
        }
    }

    private static void Restore()
    {
        RenderPipelineManager.beginContextRendering -= OnBeginRendering;
        if (pipeline == null || originalScale < 0f) return;
        pipeline.renderScale = originalScale;
        pipeline.upscalingFilter = originalFilter;
        originalScale = -1f;
    }
}
