using UnityEngine;

/// <summary>
/// The Island's music, following the day:
/// <list type="bullet">
/// <item><b>Day</b>: the day tracks in turn, with quiet stretches between them (the island's own sounds carry those);</item>
/// <item><b>Night</b> from sunset, <b>Deep Night</b> once the day's time has run out, <b>Blood Moon</b> on a blood day
/// from moonrise. These loop.</item>
/// </list>
/// Changes crossfade. Events play a short sting over the top while the music dips: dawn, the quota met, a secret
/// animal found, the blood moon rising. Everything plays through the Music volume.
/// The scene's AudioSource is the first voice; <see cref="second"/> and <see cref="stingSource"/> sit beside it.
/// </summary>
[DisallowMultipleComponent]
[RequireComponent(typeof(AudioSource))]
public sealed class IslandMusic : MonoBehaviour
{
    [SerializeField, Min(0f)] private float fadeSeconds = 3f;

    [Header("Tracks")]
    [Tooltip("Played one after another through the day, with a quiet gap between.")]
    public AudioClip[] dayTracks = new AudioClip[0];
    [Tooltip("Seconds of quiet between day tracks (min, max).")]
    public Vector2 dayGap = new Vector2(20f, 55f);
    public AudioClip nightTrack, deepNightTrack, bloodMoonTrack;
    [Tooltip("Part of the day (0 sunrise, 1 nightfall) when the night music takes over.")]
    [Range(0f, 1f)] public float nightFrom = .76f;
    [Tooltip("Part of the day when the blood moon music starts on a blood day.")]
    [Range(0f, 1f)] public float bloodFrom = .72f;

    [Header("Event stings")]
    public AudioClip dawnSting;
    public AudioClip quotaMetSting, secretSting, bloodMoonSting;
    [Tooltip("The music dips to this while a sting plays.")]
    [Range(0f, 1f)] public float duckTo = .3f;
    [Range(0f, 1f)] public float stingVolume = .85f;

    [Header("Voices (set up in the scene; made at runtime if empty)")]
    [SerializeField] private AudioSource second;
    [SerializeField] private AudioSource stingSource;

    private enum Mood { None, Day, Night, Deep, Blood }

    private sealed class Voice
    {
        public AudioSource source;
        public float fade, target;
    }

    private Voice active, other;
    private Mood mood = Mood.None;
    private float level, duck = 1f, nextDayTrackAt = -1f;
    private int dayIndex = -1;
    private QuotaDays clock;

    private void Awake()
    {
        var first = GetComponent<AudioSource>();
        level = first.volume;
        // older scenes had Still Water as the source's clip and no day list: keep it as the day music
        if ((dayTracks == null || dayTracks.Length == 0) && first.clip != null) dayTracks = new[] { first.clip };
        if (second == null) second = Copy(first);
        if (stingSource == null) { stingSource = Copy(first); stingSource.loop = false; }
        foreach (var source in new[] { first, second })
        {
            source.playOnAwake = false;
            source.volume = 0f;
            source.Stop();
        }
        active = new Voice { source = first };
        other = new Voice { source = second };
        dayIndex = Random.Range(-1, Mathf.Max(0, dayTracks.Length - 1));
    }

    private AudioSource Copy(AudioSource from)
    {
        var made = gameObject.AddComponent<AudioSource>();
        made.playOnAwake = false;
        made.spatialBlend = from.spatialBlend;
        made.priority = from.priority;
        made.outputAudioMixerGroup = from.outputAudioMixerGroup;
        return made;
    }

    private void Start()
    {
        foreach (var source in new[] { active.source, other.source, stingSource }) SettingsManager.Route(source, AudioChannel.Music);
        clock = QuotaDays.Current != null ? QuotaDays.Current : FindAnyObjectByType<QuotaDays>();
        if (clock != null)
        {
            clock.NewDay += OnNewDay;
            clock.QuotaMet += OnQuotaMet;
        }
        SecretBanner.SecretShown += OnSecret;
        BloodMoon.Rose += OnBloodMoon;
    }

    private void OnDestroy()
    {
        if (clock != null)
        {
            clock.NewDay -= OnNewDay;
            clock.QuotaMet -= OnQuotaMet;
        }
        SecretBanner.SecretShown -= OnSecret;
        BloodMoon.Rose -= OnBloodMoon;
    }

    private void OnNewDay(int day) => Sting(dawnSting);
    private void OnQuotaMet() => Sting(quotaMetSting);
    private void OnSecret() => Sting(secretSting);
    private void OnBloodMoon() => Sting(bloodMoonSting);

    /// <summary>Plays a short piece over the music, which dips while it plays.</summary>
    public void Sting(AudioClip clip)
    {
        if (clip == null || stingSource == null) return;
        stingSource.Stop();
        stingSource.clip = clip;
        stingSource.volume = level * stingVolume;
        stingSource.Play();
    }

    private Mood CurrentMood()
    {
        if (clock == null || !clock.HasClock) return Mood.Day;
        float day = clock.DayFraction;
        if (BloodMoon.Today && day >= bloodFrom && bloodMoonTrack != null) return Mood.Blood;
        if (clock.DayOver && IslandNight.DeepValue > .25f && deepNightTrack != null) return Mood.Deep;
        if (day >= nightFrom && nightTrack != null) return Mood.Night;
        return Mood.Day;
    }

    private AudioClip LoopFor(Mood m) => m == Mood.Night ? nightTrack : m == Mood.Deep ? deepNightTrack : m == Mood.Blood ? bloodMoonTrack : null;

    private void Update()
    {
        float dt = Time.unscaledDeltaTime;
        bool paused = GamePause.IsPaused;

        Mood now = CurrentMood();
        if (now != mood)
        {
            bool first = mood == Mood.None;
            mood = now;
            if (mood == Mood.Day)
            {
                active.target = 0f;                                         // let the night fade out…
                nextDayTrackAt = Time.unscaledTime + (first ? 1.5f : fadeSeconds + 4f); // …then the day comes back
            }
            else Switch(LoopFor(mood), loop: true);
        }

        // day: one track, a quiet stretch, the next track
        if (mood == Mood.Day && !paused && dayTracks.Length > 0)
        {
            bool playing = active.source.isPlaying && active.target > 0f;
            if (!playing && nextDayTrackAt < 0f) nextDayTrackAt = Time.unscaledTime + Random.Range(dayGap.x, dayGap.y);
            if (nextDayTrackAt >= 0f && Time.unscaledTime >= nextDayTrackAt)
            {
                nextDayTrackAt = -1f;
                dayIndex = (dayIndex + 1) % dayTracks.Length;
                Switch(dayTracks[dayIndex], loop: false);
            }
        }

        duck = Mathf.MoveTowards(duck, stingSource != null && stingSource.isPlaying ? duckTo : 1f, dt / (duck > duckTo + .01f ? .4f : 1.5f));
        Fade(active, dt);
        Fade(other, dt);
    }

    private void Switch(AudioClip clip, bool loop)
    {
        if (clip == null) return;
        if (active.source.clip == clip && active.source.isPlaying && loop) { active.target = 1f; return; }
        var swap = active; active = other; other = swap;
        other.target = 0f;
        active.source.clip = clip;
        active.source.loop = loop;
        active.source.Play();
        active.fade = 0f;
        active.target = 1f;
    }

    private void Fade(Voice voice, float dt)
    {
        voice.fade = fadeSeconds > 0f ? Mathf.MoveTowards(voice.fade, voice.target, dt / fadeSeconds) : voice.target;
        voice.source.volume = level * duck * Mathf.SmoothStep(0f, 1f, voice.fade);
        if (voice.fade <= 0f && voice.target <= 0f && voice.source.isPlaying) voice.source.Stop();
    }
}
