using UnityEngine;

/// <summary>
/// A scene's music: fades in when the scene starts, through the Music volume, and fades out when a loading screen
/// starts taking the player somewhere else (instead of cutting off when the scene unloads).
/// </summary>
[DisallowMultipleComponent]
[RequireComponent(typeof(AudioSource))]
public sealed class SceneMusic : MonoBehaviour
{
    [SerializeField, Min(0f)] private float fadeInSeconds = 2.5f;
    [SerializeField, Min(0f)] private float fadeOutSeconds = .6f;

    private AudioSource source;
    private float level, fade;

    private void Awake()
    {
        source = GetComponent<AudioSource>();
        source.loop = true;
        source.playOnAwake = false;
        level = source.volume;
        source.volume = 0f;
    }

    private void Start()
    {
        SettingsManager.Route(source, AudioChannel.Music);
        if (source.clip != null) source.Play();
    }

    private void Update()
    {
        float target = LoadingScreen.Busy ? 0f : 1f;
        float seconds = target > fade ? fadeInSeconds : fadeOutSeconds;
        fade = seconds > 0f ? Mathf.MoveTowards(fade, target, Time.unscaledDeltaTime / seconds) : target;
        source.volume = level * Mathf.SmoothStep(0f, 1f, fade);
    }
}
