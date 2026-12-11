using UnityEngine;

/// <summary>Makes a light flicker like fire or embers: its intensity wanders round its starting value.</summary>
[RequireComponent(typeof(Light))]
public sealed class MenuFireFlicker : MonoBehaviour
{
    [Range(0f, 1f)] public float amount = .35f;
    [Min(.1f)] public float speed = 3f;

    private Light fire;
    private float baseIntensity, seed;

    private void Awake()
    {
        fire = GetComponent<Light>();
        baseIntensity = fire.intensity;
        seed = Random.value * 100f;
    }

    private void Update()
    {
        float t = Time.unscaledTime * speed + seed;
        float n = Mathf.PerlinNoise(t, seed) * .7f + Mathf.PerlinNoise(t * 3.1f, seed + 7f) * .3f;
        fire.intensity = baseIntensity * (1f + (n - .5f) * 2f * amount);
    }
}
