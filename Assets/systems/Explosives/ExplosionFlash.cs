using UnityEngine;

/// <summary>A light that flares and dies away over <see cref="duration"/> (an explosion's flash).</summary>
[RequireComponent(typeof(Light))]
public sealed class ExplosionFlash : MonoBehaviour
{
    [Min(.05f)] public float duration = .45f;
    private Light flash;
    private float peak, started;

    private void Awake()
    {
        flash = GetComponent<Light>();
        peak = flash.intensity;
        started = Time.time;
    }

    private void Update()
    {
        float t = (Time.time - started) / duration;
        flash.intensity = peak * Mathf.Clamp01(1f - t) * Mathf.Clamp01(1f - t);
        if (t >= 1f) flash.enabled = enabled = false;
    }
}
