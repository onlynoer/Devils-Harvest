using UnityEngine;

/// <summary>
/// A glowing rock thrown by <see cref="ArenaEruptions"/>. It only flies and looks the part: it falls along a slight
/// arc, tumbling, lands, then cools (its glow and light fade) and sinks away. Damage is dealt by ArenaEruptions.
/// </summary>
public sealed class MoltenRock : MonoBehaviour
{
    [Tooltip("Seconds it stays on the ground cooling before it's removed.")]
    [Min(0f)] public float coolTime = 3f;
    public Light glow;
    public TrailRenderer trail;
    [Tooltip("Degrees per second it tumbles while falling.")]
    public float spin = 360f;

    private Vector3 from, to, spinAxis;
    private float duration, started = -1f, landed = -1f, baseLight;
    private Renderer[] renderers;
    private MaterialPropertyBlock block;
    private static readonly int EmissionColor = Shader.PropertyToID("_EmissionColor");
    private Color baseEmission = new Color(4f, 1.2f, .2f);

    private void Awake()
    {
        renderers = GetComponentsInChildren<Renderer>();
        block = new MaterialPropertyBlock();
        if (glow != null) baseLight = glow.intensity;
        var shared = renderers.Length > 0 ? renderers[0].sharedMaterial : null;
        if (shared != null && shared.HasProperty(EmissionColor)) baseEmission = shared.GetColor(EmissionColor);
    }

    public void Launch(Vector3 start, Vector3 end, float time)
    {
        from = start;
        to = end;
        duration = Mathf.Max(.05f, time);
        started = Time.time;
        spinAxis = Random.onUnitSphere;
        transform.position = start;
    }

    private void Update()
    {
        if (started < 0f) return;
        if (landed < 0f)
        {
            float t = Mathf.Clamp01((Time.time - started) / duration);
            // Accelerating fall with a little sideways arc.
            Vector3 position = Vector3.Lerp(from, to, t * t);
            position += Vector3.up * Mathf.Sin(t * Mathf.PI) * 2f;
            transform.position = position;
            transform.Rotate(spinAxis, spin * Time.deltaTime, Space.World);
            if (t >= 1f) { landed = Time.time; transform.position = to; if (trail != null) trail.emitting = false; }
            return;
        }

        float cool = Mathf.Clamp01((Time.time - landed) / Mathf.Max(.01f, coolTime));
        if (glow != null) glow.intensity = baseLight * (1f - cool);
        foreach (var r in renderers)
        {
            if (r is TrailRenderer) continue;
            r.GetPropertyBlock(block);
            block.SetColor(EmissionColor, baseEmission * (1f - cool));
            r.SetPropertyBlock(block);
        }
        if (cool > .7f) transform.position = to + Vector3.down * ((cool - .7f) / .3f) * 1.2f;
        if (cool >= 1f) Destroy(gameObject);
    }
}
