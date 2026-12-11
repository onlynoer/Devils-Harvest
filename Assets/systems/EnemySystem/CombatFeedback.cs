using System.Collections;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Shared "game feel" helpers: one-shot positional sounds and hit-stop (a split-second freeze that makes big hits
/// land with weight).
/// </summary>
public static class CombatFeedback
{
    private static Runner runner;
    private static float freezeUntil;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        runner = null;
        freezeUntil = 0f;
        Voices.Clear();
        nextSteal = 0;
    }

    private const int MaxVoices = 16;
    private static readonly List<AudioSource> Voices = new List<AudioSource>();
    private static int nextSteal;

    /// <summary>
    /// Plays a sound in the world through the SFX mixer group. Uses a small pool of reusable AudioSources instead of
    /// creating and destroying an object per sound.
    /// </summary>
    /// <param name="pitchScale">Multiplies the pitch; below 1 sounds heavier.</param>
    public static void PlayAt(SoundEffect sound, Vector3 position, float pitchScale = 1f, float maxDistance = 40f)
    {
        if (sound == null || !sound.HasClip || !Application.isPlaying) return;
        AudioSource source = FreeVoice();
        if (source == null) return;
        source.transform.position = position;
        source.maxDistance = maxDistance;
        source.pitch = Mathf.Max(.05f, sound.PickPitch() * pitchScale);
        source.volume = sound.volume;
        source.clip = sound.PickClip();
        source.Play();
    }

    private static AudioSource FreeVoice()
    {
        Runner host = Host();
        for (int i = Voices.Count - 1; i >= 0; i--)
        {
            if (Voices[i] == null) { Voices.RemoveAt(i); continue; }
            if (!Voices[i].isPlaying) return Voices[i];
        }
        if (Voices.Count < MaxVoices)
        {
            var voice = new GameObject("SFX Voice " + Voices.Count);
            voice.transform.SetParent(host.transform, false);
            var source = voice.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.spatialBlend = 1f;
            source.rolloffMode = AudioRolloffMode.Linear;
            source.minDistance = 2f;
            source.dopplerLevel = 0f;
            SettingsManager.Route(source, AudioChannel.SFX);
            Voices.Add(source);
            return source;
        }
        // Every voice busy: cut off the oldest-started one.
        nextSteal = (nextSteal + 1) % Voices.Count;
        return Voices[nextSteal];
    }

    private static Runner Host()
    {
        if (runner != null) return runner;
        var go = new GameObject("Combat Feedback");
        Object.DontDestroyOnLoad(go);
        go.hideFlags = HideFlags.HideInHierarchy;
        runner = go.AddComponent<Runner>();
        return runner;
    }

    /// <summary>
    /// Nearly freezes the game for <paramref name="seconds"/> of real time. Ignored while paused or in slow motion
    /// set by something else, so it never fights the pause menu.
    /// </summary>
    public static void HitStop(float seconds)
    {
        if (seconds <= 0f || !Application.isPlaying) return;
        if (Time.timeScale != 1f && Time.realtimeSinceStartup >= freezeUntil) return;
        Host();
        bool alreadyFrozen = Time.realtimeSinceStartup < freezeUntil;
        freezeUntil = Mathf.Max(freezeUntil, Time.realtimeSinceStartup + seconds);
        if (!alreadyFrozen) runner.StartCoroutine(Freeze());
    }

    private static IEnumerator Freeze()
    {
        const float frozenScale = .03f;
        Time.timeScale = frozenScale;
        while (Time.realtimeSinceStartup < freezeUntil) yield return null;
        // Only undo our own change: if the game was paused meanwhile, leave it paused.
        if (Mathf.Approximately(Time.timeScale, frozenScale)) Time.timeScale = 1f;
    }

    private sealed class Runner : MonoBehaviour { }
}
