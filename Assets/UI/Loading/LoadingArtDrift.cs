using UnityEngine;

/// <summary>A slow push-in on the loading picture so the screen never looks frozen.</summary>
public sealed class LoadingArtDrift : MonoBehaviour
{
    float t;

    void Update()
    {
        t += Time.unscaledDeltaTime;
        transform.localScale = Vector3.one * (1.02f + t * .006f);
    }
}
