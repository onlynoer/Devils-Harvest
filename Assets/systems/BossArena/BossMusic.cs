using UnityEngine;

/// <summary>
/// The boss fight's music: silent while the boss sleeps, fades in when the fight begins, swells a little when the
/// boss is enraged, and fades out on victory or defeat. Plays through the Music volume.
/// </summary>
[DisallowMultipleComponent]
[RequireComponent(typeof(AudioSource))]
public sealed class BossMusic : MonoBehaviour
{
    public BossEncounter encounter;
    [SerializeField, Min(0f)] private float fadeInSeconds = 1.5f;
    [SerializeField, Min(0f)] private float fadeOutSeconds = 4f;
    [Tooltip("Volume (of the source's own) while the boss is enraged.")]
    [SerializeField, Range(1f, 1.5f)] private float enragedBoost = 1.2f;
    [Tooltip("Played as the fight music fades on victory.")]
    public AudioClip victorySting;
    [Tooltip("Plays the victory sting (made at runtime if empty).")]
    [SerializeField] private AudioSource stingSource;

    private AudioSource source;
    private float level, fade, target;

    private void Awake()
    {
        source = GetComponent<AudioSource>();
        source.loop = true;
        source.playOnAwake = false;
        level = source.volume;
        source.volume = 0f;
        if (encounter == null) encounter = FindAnyObjectByType<BossEncounter>();
    }

    private void OnEnable() { if (encounter != null) encounter.StageChanged += OnStage; }
    private void OnDisable() { if (encounter != null) encounter.StageChanged -= OnStage; }

    private void Start()
    {
        SettingsManager.Route(source, AudioChannel.Music);
        if (stingSource == null)
        {
            stingSource = gameObject.AddComponent<AudioSource>();
            stingSource.playOnAwake = false;
            stingSource.spatialBlend = 0f;
        }
        SettingsManager.Route(stingSource, AudioChannel.Music);
        if (encounter != null) OnStage(encounter.CurrentStage); // the fight may already be on
    }

    private void OnStage(BossEncounter.Stage stage)
    {
        switch (stage)
        {
            case BossEncounter.Stage.Fight: target = 1f; break;
            case BossEncounter.Stage.Enraged: target = enragedBoost; break;
            default: target = 0f; break; // waiting, victory, defeat
        }
        if (stage == BossEncounter.Stage.Victory && victorySting != null && stingSource != null)
        {
            stingSource.clip = victorySting;
            stingSource.volume = level;
            stingSource.Play();
        }
        if (target > 0f && !source.isPlaying && source.clip != null) source.Play();
    }

    private void Update()
    {
        float seconds = target > fade ? fadeInSeconds : fadeOutSeconds;
        fade = seconds > 0f ? Mathf.MoveTowards(fade, target, Time.unscaledDeltaTime * Mathf.Max(1f, target) / seconds) : target;
        source.volume = level * fade;
        if (fade <= 0f && target <= 0f && source.isPlaying) source.Stop();
    }
}
