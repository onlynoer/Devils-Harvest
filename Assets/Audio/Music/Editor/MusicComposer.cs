using System;
using System.IO;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Writes the game's two original music loops as WAV files, synthesized from the scores below (no samples):
/// <list type="bullet">
/// <item><b>Menu Theme</b>: D harmonic minor, 72 BPM, 16 bars. A low drone, dark detuned pads, a heartbeat drum and
/// a music-box bell melody with echoes.</item>
/// <item><b>Boss Theme</b>: E Phrygian, 150 BPM, 32 bars. A chugging bass riff, rock kit and taiko drums, brass stabs,
/// a choir pad and a saw lead that climbs in the second half.</item>
/// </list>
/// Everything (reverb tails and echoes included) wraps around the end of the buffer, so both loop seamlessly.
/// Tools ▸ Devils Harvest ▸ Compose Music. Re-run after changing a score.
/// </summary>
public static class MusicComposer
{
    private const int Rate = 44100;
    private const string Folder = "Assets/Audio/Music";
    public const string MenuPath = Folder + "/Menu Theme.wav";
    public const string BossPath = Folder + "/Boss Theme.wav";
    public const string MorningPath = Folder + "/Island Morning.wav";
    public const string TrailPath = Folder + "/Hunter's Trail.wav";
    public const string NightPath = Folder + "/Night Falls.wav";
    public const string DeepPath = Folder + "/Deep Night.wav";
    public const string BloodPath = Folder + "/Blood Moon.wav";
    public const string StingFolder = Folder + "/Stings";
    public const string DawnPath = StingFolder + "/Dawn.wav";
    public const string QuotaPath = StingFolder + "/Quota Met.wav";
    public const string SecretPath = StingFolder + "/Secret Found.wav";
    public const string BloodRisesPath = StingFolder + "/Blood Moon Rises.wav";
    public const string VictoryPath = StingFolder + "/Victory.wav";

    [MenuItem("Tools/Devils Harvest/Compose Music")]
    public static void ComposeAll()
    {
        var pieces = new (string path, Func<Track> score)[]
        {
            (MenuPath, ComposeMenu), (BossPath, ComposeBoss),
            (MorningPath, ComposeMorning), (TrailPath, ComposeTrail), (NightPath, ComposeNight), (DeepPath, ComposeDeep),
            (BloodPath, ComposeBlood),
            (DawnPath, ComposeDawn), (QuotaPath, ComposeQuotaMet), (SecretPath, ComposeSecret),
            (BloodRisesPath, ComposeBloodRises), (VictoryPath, ComposeVictory),
        };
        try
        {
            for (int i = 0; i < pieces.Length; i++)
            {
                EditorUtility.DisplayProgressBar("Composing music", Path.GetFileNameWithoutExtension(pieces[i].path), i / (float)pieces.Length);
                Write(pieces[i].path, pieces[i].score());
            }
        }
        finally { EditorUtility.ClearProgressBar(); }
        AssetDatabase.Refresh();
        foreach (var piece in pieces)
        {
            bool sting = piece.path.StartsWith(StingFolder);
            var importer = (AudioImporter)AssetImporter.GetAtPath(piece.path);
            var settings = importer.defaultSampleSettings;
            // long music is streamed, not held decoded in memory; stings are short and must start instantly
            settings.loadType = sting ? AudioClipLoadType.CompressedInMemory : AudioClipLoadType.Streaming;
            settings.compressionFormat = AudioCompressionFormat.Vorbis;
            settings.quality = .7f;
            importer.defaultSampleSettings = settings;
            importer.loadInBackground = true;
            importer.SaveAndReimport();
        }
    }

    // ============================================================================================== menu theme

    private static Track ComposeMenu()
    {
        const float bpm = 72f;
        var t = new Track(bpm, 16);
        // chords, two bars each (MIDI notes)
        int[][] chords =
        {
            new[] { 50, 57, 62, 65 }, new[] { 46, 53, 58, 62 }, new[] { 43, 50, 55, 58 }, new[] { 45, 52, 57, 61 },
            new[] { 50, 57, 62, 65 }, new[] { 43, 50, 55, 58 }, new[] { 46, 53, 58, 62 }, new[] { 45, 52, 57, 61 },
        };
        for (int i = 0; i < chords.Length; i++)
        {
            float at = i * 8f;
            t.Pad(chords[i], at, 8.6f, .055f, 1300f, attack: 1.6f, release: 2.2f);
            t.Sub(chords[i][0] - 12, at, 8.4f, .16f);
        }
        // the drone under everything
        t.Drone(38, .07f);
        t.Drone(45, .025f);

        // a slow heartbeat: lub-dub on the first beat of every bar
        for (int bar = 0; bar < 16; bar++)
        {
            t.Taiko(bar * 4f, .30f, 58f);
            t.Taiko(bar * 4f + .32f, .20f, 52f);
        }

        // music-box melody (beat, note)
        float[,] melody =
        {
            { 0, 74 }, { 1.5f, 77 }, { 2, 81 }, { 3, 79 }, { 4, 77 }, { 6, 76 },
            { 8, 74 }, { 9.5f, 77 }, { 10, 82 }, { 11, 81 }, { 12, 77 }, { 14, 74 },
            { 16, 79 }, { 17.5f, 82 }, { 18, 86 }, { 19, 82 }, { 20, 81 }, { 22, 79 },
            { 24, 76 }, { 25.5f, 79 }, { 26, 85 }, { 27, 81 }, { 28, 76 }, { 30, 73 },
            { 32, 86 }, { 33, 81 }, { 34, 77 }, { 35, 81 }, { 36, 74 }, { 38, 76 },
            { 40, 79 }, { 41, 82 }, { 42, 86 }, { 43, 82 }, { 44, 81 }, { 46, 79 },
            { 48, 77 }, { 49, 82 }, { 50, 86 }, { 51, 89 }, { 52, 86 }, { 54, 82 },
            { 56, 81 }, { 57, 85 }, { 58, 88 }, { 59, 85 }, { 60, 81 }, { 62, 73 },
        };
        for (int i = 0; i < melody.GetLength(0); i++)
        {
            float beat = melody[i, 0];
            int note = (int)melody[i, 1];
            float pan = Mathf.Sin(i * 1.7f) * .35f;
            t.Bell(note, beat, .16f, pan);
            t.Bell(note, beat + .75f, .055f, -pan - .3f);  // echoes
            t.Bell(note, beat + 1.5f, .025f, pan + .3f);
        }
        t.reverbMix = .42f;
        return t;
    }

    // ============================================================================================== boss theme

    private static Track ComposeBoss()
    {
        const float bpm = 150f;
        var t = new Track(bpm, 32);
        // one chord root (as a triad) per bar
        string[] bars =
        {
            "Em", "Em", "F", "F", "Em", "Em", "D", "C", "Em", "Em", "F", "F", "G", "G", "B", "B",
            "Am", "Am", "F", "F", "C", "C", "B", "B", "Am", "Am", "F", "F", "C", "D", "B", "B",
        };
        for (int bar = 0; bar < 32; bar++)
        {
            float at = bar * 4f;
            bool second = bar >= 16;
            int[] triad = Triad(bars[bar]);
            int root = triad[0];

            // bass: chugging eighths; the E bars get the Phrygian E-F rub
            int[] riff = bars[bar] == "Em" ? new[] { 0, 0, 0, 1, 0, 0, 3, 1 } : new[] { 0, 0, 12, 0, 0, 0, 7, 0 };
            for (int e = 0; e < 8; e++) t.Bass(root - 24 + riff[e], at + e * .5f, .19f, .24f);

            // drums
            for (int s = 0; s < 16; s++)
            {
                float beat = at + s * .25f;
                bool kick = second ? s == 0 || s == 1 || s == 8 || s == 9 || s == 11 : s == 0 || s == 8 || s == 10;
                if (kick) t.Kick(beat, .62f);
                if (s == 4 || s == 12) t.Snare(beat, .34f);
                if (second ? true : s % 2 == 0) t.Hat(beat, s % 4 == 2 ? .10f : .055f);
            }
            if (bar % 4 == 0 || second) t.Taiko(at, .5f, 62f);
            if (bar % 4 == 3) // fill into the next phrase
                for (int f = 0; f < 4; f++) t.Taiko(at + 3f + f * .25f, .25f + f * .09f, 70f - f * 4f);

            // brass: stabs in the first half, long swelling chords in the second
            int[] voicing = { triad[0] - 12, triad[1] - 12, triad[2] - 12, triad[0] };
            if (!second)
            {
                t.Brass(voicing, at, .55f, .07f);
                t.Brass(voicing, at + 2.5f, .3f, .05f);
            }
            else
            {
                t.Brass(voicing, at, 1.5f, .055f, swell: true);
                t.Pad(new[] { triad[0], triad[1], triad[2], triad[0] + 12 }, at, 1.7f, .035f, 2400f, attack: .25f, release: .5f);
            }
        }

        // the lead (beat, note, length), bars 9-16 and 25-32
        float[,] lead =
        {
            { 32, 76, 1.5f }, { 33.5f, 74, .5f }, { 34, 76, .5f }, { 34.5f, 77, .5f }, { 35, 79, 1 },
            { 36, 77, 1 }, { 37, 76, 1 }, { 38, 71, 2 },
            { 40, 72, 1.5f }, { 41.5f, 69, .5f }, { 42, 72, .5f }, { 42.5f, 77, .5f }, { 43, 81, 1 },
            { 44, 79, 1 }, { 45, 77, 1 }, { 46, 76, 2 },
            { 48, 74, 1 }, { 49, 79, 1 }, { 50, 83, 1 }, { 51, 81, .5f }, { 51.5f, 79, .5f },
            { 52, 81, 1 }, { 53, 79, 1 }, { 54, 74, 2 },
            { 56, 75, 1.5f }, { 57.5f, 78, .5f }, { 58, 81, 1 }, { 59, 83, 1 },
            { 60, 81, .5f }, { 60.5f, 79, .5f }, { 61, 78, 1 }, { 62, 75, 2 },

            { 96, 81, 1.5f }, { 97.5f, 83, .5f }, { 98, 84, 1 }, { 99, 88, 1 },
            { 100, 86, 1 }, { 101, 84, 1 }, { 102, 83, 1 }, { 103, 81, 1 },
            { 104, 84, 1.5f }, { 105.5f, 81, .5f }, { 106, 77, 1 }, { 107, 81, 1 },
            { 108, 79, 2 }, { 110, 81, 1 }, { 111, 83, 1 },
            { 112, 84, 1 }, { 113, 88, 1 }, { 114, 91, 2 },
            { 116, 90, 1 }, { 117, 88, 1 }, { 118, 86, 1 }, { 119, 84, 1 },
            { 120, 83, 2 }, { 122, 87, 1 }, { 123, 90, 1 },
            { 124, 87, 2 }, { 126, 83, 2 },
        };
        for (int i = 0; i < lead.GetLength(0); i++)
            t.Lead((int)lead[i, 1], lead[i, 0], lead[i, 2], .11f);

        // dark bell arpeggios while the lead rests (bars 17-24)
        for (int bar = 16; bar < 24; bar++)
        {
            int[] triad = Triad(bars[bar]);
            for (int q = 0; q < 4; q++)
            {
                int note = triad[q % 3] + 12 + (q == 3 ? 12 : 0);
                t.Bell(note, bar * 4f + q, .07f, q % 2 == 0 ? -.4f : .4f);
            }
        }
        t.reverbMix = .22f;
        t.drive = 1.6f;
        return t;
    }

    private static int[] Triad(string name)
    {
        switch (name)
        {
            case "Em": return new[] { 64, 67, 71 };
            case "F": return new[] { 65, 69, 72 };
            case "G": return new[] { 67, 71, 74 };
            case "D": return new[] { 62, 66, 69 };
            case "C": return new[] { 60, 64, 67 };
            case "B": return new[] { 59, 63, 66 };
            case "Am": return new[] { 57, 60, 64 };
            default: throw new ArgumentException(name);
        }
    }

    // ============================================================================================== island day

    /// <summary>A triad from a chord name ("G", "Em", "Bb", "F#m"), rooted between G3 and F#4.</summary>
    private static int[] Chord(string name)
    {
        int[] steps = { 9, 11, 0, 2, 4, 5, 7 }; // A B C D E F G
        int root = 60 + steps[name[0] - 'A'];
        int i = 1;
        if (i < name.Length && name[i] == 'b') { root--; i++; }
        else if (i < name.Length && name[i] == '#') { root++; i++; }
        bool minor = i < name.Length && name[i] == 'm';
        if (root > 66) root -= 12;
        return new[] { root, root + (minor ? 3 : 4), root + 7 };
    }

    /// <summary>Plays (beat, note, length) rows on an instrument.</summary>
    private static void Melody(float[,] notes, Action<int, float, float> play)
    {
        for (int i = 0; i < notes.GetLength(0); i++) play((int)notes[i, 1], notes[i, 0], notes[i, 2]);
    }

    /// <summary>Day 1: warm and open, G major. Plucked arpeggios, a soft pad, a wooden flute tune.</summary>
    private static Track ComposeMorning()
    {
        var t = new Track(92f, 16);
        string[] bars = { "G", "Em", "C", "D", "G", "Em", "Am", "D", "C", "G", "Em", "D", "C", "D", "G", "G" };
        int[] arp = { 0, 2, 1, 2, 3, 2, 1, 2 };
        for (int bar = 0; bar < 16; bar++)
        {
            float at = bar * 4f;
            int[] c = Chord(bars[bar]);
            t.Pad(c, at, 4.2f, .022f, 1700f, attack: .8f, release: 1.2f);
            t.Sub(c[0] - 24, at, 3.8f, .11f);
            for (int e = 0; e < 8; e++)
            {
                int note = arp[e] == 3 ? c[0] + 12 : c[arp[e]];
                t.Pluck(note + 12, at + e * .5f, e % 4 == 0 ? .11f : .075f, e % 2 == 0 ? -.35f : .35f, 1.6f, .45f);
            }
            if (bar >= 4)
            {
                t.Kick(at, .22f); t.Kick(at + 2f, .16f);
                for (int e = 0; e < 8; e++) t.Hat(at + e * .5f, e % 2 == 1 ? .035f : .018f);
            }
        }
        Melody(new float[,]
        {
            { 16, 74, 1.5f }, { 17.5f, 76, .5f }, { 18, 79, 1 }, { 19, 76, 1 }, { 20, 74, 2 }, { 22, 71, 2 },
            { 24, 72, 1.5f }, { 25.5f, 74, .5f }, { 26, 76, 1 }, { 27, 74, 1 }, { 28, 69, 3 },
            { 32, 76, 1.5f }, { 33.5f, 79, .5f }, { 34, 81, 1 }, { 35, 79, 1 }, { 36, 76, 1 }, { 37, 74, 1 }, { 38, 71, 2 },
            { 40, 72, 1 }, { 41, 74, 1 }, { 42, 76, 1 }, { 43, 79, 1 }, { 44, 78, 3 },
            { 48, 79, 1 }, { 49, 76, 1 }, { 50, 74, 2 }, { 52, 72, 1 }, { 53, 74, 1 }, { 54, 76, 2 },
            { 56, 74, 1.5f }, { 57.5f, 71, .5f }, { 58, 69, 2 }, { 60, 67, 4 },
        }, (note, beat, beats) => t.Flute(note, beat, beats, .13f, .1f));
        t.reverbMix = .38f;
        t.peak = .7f;
        return t;
    }

    /// <summary>Day 2: a folk hunting tune, A minor. A driving pluck ostinato, hand drums, a whistled melody.</summary>
    private static Track ComposeTrail()
    {
        var t = new Track(104f, 16);
        string[] bars = { "Am", "Am", "G", "G", "F", "F", "E", "E", "Am", "G", "F", "G", "Am", "G", "F", "E" };
        t.Drone(45, .035f);
        for (int bar = 0; bar < 16; bar++)
        {
            float at = bar * 4f;
            int[] c = Chord(bars[bar]);
            int[] riff = { 0, 7, 12, 7, 0, 7, 12, 15 };
            for (int e = 0; e < 8; e++)
            {
                int note = c[0] + (riff[e] == 15 ? c[1] - c[0] + 12 : riff[e]);
                t.Pluck(note, at + e * .5f, e == 0 ? .12f : .08f, Mathf.Sin(e) * .4f, 1.2f, .6f);
            }
            t.Sub(c[0] - 24, at, 3.6f, .1f);
            t.Taiko(at, .2f, 110f);
            t.Taiko(at + 1.5f, .11f, 150f);
            t.Taiko(at + 2.5f, .14f, 130f);
            if (bar % 4 == 3) { t.Taiko(at + 3.25f, .1f, 160f); t.Taiko(at + 3.5f, .12f, 150f); t.Taiko(at + 3.75f, .14f, 140f); }
            if (bar >= 8) t.Pad(c, at, 4.2f, .018f, 1400f, attack: .6f, release: 1f);
        }
        Melody(new float[,]
        {
            { 32, 81, 1 }, { 33, 84, 1 }, { 34, 86, 1.5f }, { 35.5f, 84, .5f }, { 36, 81, 1 }, { 37, 79, 1 }, { 38, 76, 2 },
            { 40, 77, 1 }, { 41, 79, 1 }, { 42, 81, 1 }, { 43, 84, 1 }, { 44, 83, 3 },
            { 48, 81, 1 }, { 49, 84, 1 }, { 50, 88, 2 }, { 52, 86, 1 }, { 53, 84, 1 }, { 54, 81, 2 },
            { 56, 79, 1 }, { 57, 81, 1 }, { 58, 79, 1 }, { 59, 76, 1 }, { 60, 80, 3.5f },
        }, (note, beat, beats) => t.Flute(note, beat, beats, .09f, -.15f));
        t.reverbMix = .3f;
        t.peak = .72f;
        return t;
    }

    // ============================================================================================== island night

    /// <summary>Night: slow and watchful, D minor. A low drone, a dark pad, a heartbeat, far-off bells and voices.</summary>
    private static Track ComposeNight()
    {
        var t = new Track(64f, 16);
        string[] pairs = { "Dm", "Bb", "Gm", "A", "Dm", "F", "Gm", "A" };
        t.Drone(38, .06f);
        for (int i = 0; i < pairs.Length; i++)
        {
            float at = i * 8f;
            int[] c = Chord(pairs[i]);
            t.Pad(c, at, 8.4f, .04f, 900f, attack: 2f, release: 2.5f);
            if (i >= 4) t.Choir(new[] { c[0], c[2], c[1] + 12 }, at, 7.6f, .03f, 2f, 2.5f, ooh: true);
        }
        for (int bar = 0; bar < 16; bar++) { t.Taiko(bar * 4f, .16f, 55f); t.Taiko(bar * 4f + .35f, .1f, 50f); }
        float[,] bells =
        {
            { 2, 74, 0 }, { 3, 77, 0 }, { 6, 76, 0 }, { 10, 74, 0 }, { 11, 70, 0 }, { 14, 69, 0 },
            { 18, 74, 0 }, { 19, 79, 0 }, { 22, 77, 0 }, { 26, 73, 0 }, { 27, 76, 0 }, { 30, 69, 0 },
            { 34, 81, 0 }, { 35, 77, 0 }, { 38, 74, 0 }, { 42, 77, 0 }, { 43, 72, 0 }, { 46, 70, 0 },
            { 50, 74, 0 }, { 51, 79, 0 }, { 54, 77, 0 }, { 58, 76, 0 }, { 59, 73, 0 }, { 62, 69, 0 },
        };
        for (int i = 0; i < bells.GetLength(0); i++)
        {
            float pan = i % 2 == 0 ? -.45f : .45f;
            t.Bell((int)bells[i, 1], bells[i, 0], .07f, pan);
            t.Bell((int)bells[i, 1], bells[i, 0] + 1f, .025f, -pan);
        }
        for (int bar = 1; bar < 16; bar += 2) t.Pluck(Chord(pairs[bar / 2])[0] - 12, bar * 4f + 2f, .07f, .2f, 2.5f, .3f);
        t.reverbMix = .5f;
        t.peak = .62f;
        return t;
    }

    /// <summary>Deep night (the day's time is up): C minor, tense. A pulsing bass, dissonant pads, gongs, a high choir.</summary>
    private static Track ComposeDeep()
    {
        var t = new Track(84f, 16);
        string[] pairs = { "Cm", "Ab", "Fm", "G", "Cm", "Ab", "Fm", "G" };
        for (int i = 0; i < pairs.Length; i++)
        {
            float at = i * 8f;
            int[] c = Chord(pairs[i]);
            t.Pad(new[] { c[0], c[0] + 1, c[1], c[2] }, at, 8.3f, .03f, 1100f, attack: 1.2f, release: 1.5f);
            if (i >= 4) t.Choir(new[] { c[0] + 12, c[2] + 12 }, at, 7.8f, .03f, 1.5f, 2f);
            for (int e = 0; e < 32; e++)
            {
                if (e % 4 == 3) continue; // a limping pulse
                t.Bass(c[0] - 24 + (e % 8 == 6 ? 1 : 0), at + e * .25f, .12f, e % 4 == 0 ? .16f : .09f);
            }
        }
        for (int bar = 0; bar < 16; bar++)
        {
            float at = bar * 4f;
            t.Taiko(at, .26f, 58f); t.Taiko(at + .4f, .16f, 54f);
            t.Taiko(at + 2f, .2f, 58f); t.Taiko(at + 2.4f, .12f, 54f);
            for (int e = 0; e < 8; e++) t.Hat(at + e * .5f, .02f);
            if (bar % 4 == 0) t.Gong(at, .16f, 52f);
        }
        for (int i = 0; i < 16; i++) // a tritone motif, high and far away
        {
            float at = i * 4f + 1f;
            t.Bell(i % 2 == 0 ? 84 : 78, at, .045f, i % 2 == 0 ? -.5f : .5f);
        }
        t.reverbMix = .45f;
        t.drive = 1.4f;
        t.peak = .7f;
        return t;
    }

    /// <summary>Blood Moon: D harmonic minor, 132 BPM. Taiko barrage, a choir, brass and a driving bass; a lead takes over halfway.</summary>
    private static Track ComposeBlood()
    {
        var t = new Track(132f, 32);
        string[] pairs = { "Dm", "Dm", "Bb", "A", "Dm", "Gm", "Bb", "A", "Dm", "Dm", "Bb", "A", "Gm", "Bb", "A", "A" };
        for (int i = 0; i < pairs.Length; i++)
        {
            float at = i * 8f;
            bool second = i >= 8;
            int[] c = Chord(pairs[i]);
            if (c[0] == 57) c = new[] { 57, 61, 64 }; // A major: the harmonic minor's raised seventh
            t.Choir(second ? new[] { c[0], c[1], c[2], c[0] + 12 } : new[] { c[0], c[1], c[2] }, at, 7.8f, second ? .045f : .035f, .4f, .8f);
            int[] riff = pairs[i] == "Dm" ? new[] { 0, 0, 0, 1, 0, 0, -1, 0 } : new[] { 0, 0, 12, 0, 0, 0, 7, 0 };
            for (int e = 0; e < 16; e++) t.Bass(c[0] - 24 + riff[e % 8], at + e * .5f, .2f, .22f);
            int[] brass = { c[0] - 12, c[1] - 12, c[2] - 12 };
            if (!second) { t.Brass(brass, at, .5f, .06f); t.Brass(brass, at + 2.5f, .3f, .045f); t.Brass(brass, at + 4f, .5f, .06f); }
            else t.Brass(brass, at, 3.5f, .05f, swell: true);
        }
        for (int bar = 0; bar < 32; bar++)
        {
            float at = bar * 4f;
            bool second = bar >= 16;
            for (int q = 0; q < 4; q++) t.Taiko(at + q, q % 2 == 0 ? .42f : .28f, q % 2 == 0 ? 60f : 75f);
            t.Kick(at, .5f); t.Kick(at + 2f, .45f);
            if (second) { t.Kick(at + .75f, .3f); t.Snare(at + 1f, .25f); t.Snare(at + 3f, .25f); }
            for (int s = 0; s < 16; s++) if (second || s % 2 == 0) t.Hat(at + s * .25f, s % 4 == 2 ? .07f : .04f);
            if (bar % 4 == 3) for (int f = 0; f < 8; f++) t.Taiko(at + 2f + f * .25f, .18f + f * .04f, 90f - f * 4f);
            if (bar % 16 == 0) t.Gong(at, .35f, 62f);
        }
        Melody(new float[,]
        {
            { 64, 74, 1.5f }, { 65.5f, 76, .5f }, { 66, 77, 1 }, { 67, 81, 1 }, { 68, 82, 2 }, { 70, 81, 1 }, { 71, 77, 1 },
            { 72, 79, 1.5f }, { 73.5f, 77, .5f }, { 74, 76, 1 }, { 75, 73, 1 }, { 76, 74, 4 },
            { 80, 81, 1 }, { 81, 82, 1 }, { 82, 85, 2 }, { 84, 86, 2 }, { 86, 85, 1 }, { 87, 82, 1 },
            { 88, 81, 2 }, { 90, 77, 1 }, { 91, 79, 1 }, { 92, 76, 4 },
            { 96, 86, 1.5f }, { 97.5f, 85, .5f }, { 98, 86, 1 }, { 99, 89, 1 }, { 100, 88, 2 }, { 102, 86, 2 },
            { 104, 82, 1.5f }, { 105.5f, 81, .5f }, { 106, 79, 1 }, { 107, 77, 1 }, { 108, 76, 4 },
            { 112, 74, 1 }, { 113, 77, 1 }, { 114, 81, 1 }, { 115, 86, 1 }, { 116, 85, 4 },
            { 120, 82, 2 }, { 122, 81, 2 }, { 124, 73, 2 }, { 126, 74, 2 },
        }, (note, beat, beats) => t.Lead(note, beat, beats, .1f));
        t.reverbMix = .25f;
        t.drive = 1.6f;
        return t;
    }

    // ============================================================================================== stings

    /// <summary>A new day: a rising G major swell with bells, like sunlight.</summary>
    private static Track ComposeDawn()
    {
        var t = Track.OneShot(76f, 6f, 3.5f);
        t.Pad(new[] { 55, 62, 67, 71, 74 }, 0f, 5f, .05f, 2600f, attack: 1.5f, release: 2.5f);
        t.Choir(new[] { 67, 71, 74 }, 1f, 4f, .03f, 1.5f, 2.5f, ooh: true);
        int[] rise = { 67, 71, 74, 79, 83, 86 };
        for (int i = 0; i < rise.Length; i++) t.Bell(rise[i], i * .5f, .11f, i % 2 == 0 ? -.4f : .4f);
        t.Flute(79, 3f, 3f, .1f);
        t.reverbMix = .45f; t.peak = .75f;
        return t;
    }

    /// <summary>The quota met: a short brass fanfare over taiko, C major.</summary>
    private static Track ComposeQuotaMet()
    {
        var t = Track.OneShot(120f, 6f, 2.5f);
        t.Taiko(0f, .4f, 70f); t.Taiko(.5f, .3f, 80f); t.Taiko(1f, .45f, 65f); t.Taiko(2f, .55f, 60f);
        t.Brass(new[] { 48, 55, 60, 64 }, 0f, .35f, .08f);
        t.Brass(new[] { 53, 57, 60, 65 }, .5f, .35f, .08f);
        t.Brass(new[] { 55, 59, 62, 67 }, 1f, .55f, .08f);
        t.Brass(new[] { 48, 55, 60, 64, 72 }, 2f, 1.8f, .08f);
        t.Choir(new[] { 60, 64, 67, 72 }, 2f, 3.5f, .04f, .3f, 1.5f);
        int[] sparkle = { 72, 76, 79, 84 };
        for (int i = 0; i < sparkle.Length; i++) t.Bell(sparkle[i], 2f + i * .25f, .08f, i % 2 == 0 ? -.4f : .4f);
        t.Gong(2f, .12f, 90f, 4f);
        t.reverbMix = .35f;
        return t;
    }

    /// <summary>A secret animal found: a quick, glittering E major arpeggio.</summary>
    private static Track ComposeSecret()
    {
        var t = Track.OneShot(132f, 4f, 2.5f);
        int[] up = { 76, 80, 83, 88, 92, 95, 100 };
        for (int i = 0; i < up.Length; i++) t.Bell(up[i], i * .25f, .1f, (i % 3 - 1) * .5f);
        t.Pad(new[] { 64, 68, 71, 76 }, 0f, 2.5f, .03f, 3000f, attack: .2f, release: 1.5f);
        for (int i = 0; i < 4; i++) t.Pluck(88 + (i % 2) * 4, 2f + i * .25f, .06f, i % 2 == 0 ? .5f : -.5f, 1.5f, .8f);
        t.reverbMix = .5f; t.peak = .7f;
        return t;
    }

    /// <summary>The blood moon rises: a gong, a choir cluster swelling, three heavy taiko hits.</summary>
    private static Track ComposeBloodRises()
    {
        var t = Track.OneShot(60f, 6f, 4f);
        t.Gong(0f, .5f, 55f, 8f);
        t.Choir(new[] { 50, 51, 57, 62, 65 }, .5f, 4.5f, .06f, 2.5f, 2.5f);
        t.Sub(38, 0f, 6f, .18f);
        t.Taiko(3f, .6f, 55f); t.Taiko(3.5f, .55f, 55f); t.Taiko(4.5f, .75f, 50f);
        t.Brass(new[] { 38, 45, 50, 53 }, 4.5f, 1.5f, .07f);
        t.reverbMix = .45f; t.drive = 1.4f;
        return t;
    }

    /// <summary>The boss beaten: taiko roll into a triumphant D major brass and choir.</summary>
    private static Track ComposeVictory()
    {
        var t = Track.OneShot(110f, 10f, 3.5f);
        for (int i = 0; i < 8; i++) t.Taiko(i * .25f, .2f + i * .05f, 80f - i * 3f);
        t.Gong(2f, .3f, 70f, 6f);
        t.Brass(new[] { 50, 57, 62, 66 }, 2f, 1.6f, .08f);
        t.Brass(new[] { 46, 53, 58, 62 }, 4f, .8f, .08f);
        t.Brass(new[] { 48, 55, 60, 64 }, 5f, .8f, .08f);
        t.Brass(new[] { 50, 57, 62, 66, 74 }, 6f, 3.5f, .09f, swell: false);
        t.Choir(new[] { 62, 66, 69, 74 }, 6f, 4f, .05f, .4f, 2f);
        t.Taiko(2f, .6f, 60f); t.Taiko(4f, .5f, 65f); t.Taiko(5f, .5f, 65f); t.Taiko(6f, .7f, 55f);
        Melody(new float[,] { { 2, 74, 1 }, { 3, 78, 1 }, { 4, 81, .9f }, { 5, 79, .9f }, { 6, 86, 4 } },
            (note, beat, beats) => t.Lead(note, beat, beats, .09f));
        t.reverbMix = .35f; t.drive = 1.4f;
        return t;
    }

    // ============================================================================================== synthesis

    private sealed class Track
    {
        public readonly float[] left, right, sendL, sendR;
        public readonly int length;
        public readonly float beatSeconds;
        public readonly bool loop;
        public float reverbMix = .3f, drive = 1.2f;
        /// <summary>Peak level after normalising: quieter pieces (night, day) sit lower than the battle music.</summary>
        public float peak = .89f;
        private readonly System.Random noise = new System.Random(1234);

        /// <summary>A loop of whole bars: tails wrap round to the start.</summary>
        public Track(float bpm, int bars) : this(bpm, bars * 4f, 0f, true) { }

        /// <summary>A one-off piece (a sting): <paramref name="beats"/> long plus a tail for the last notes to ring.</summary>
        public static Track OneShot(float bpm, float beats, float tailSeconds) => new Track(bpm, beats, tailSeconds, false);

        private Track(float bpm, float beats, float tailSeconds, bool loop)
        {
            beatSeconds = 60f / bpm;
            this.loop = loop;
            length = Mathf.RoundToInt((beats * beatSeconds + tailSeconds) * Rate);
            left = new float[length]; right = new float[length];
            sendL = new float[length]; sendR = new float[length];
        }

        private int Start(float beat) => Mathf.RoundToInt(beat * beatSeconds * Rate);

        private void Put(int index, float value, float pan, float send)
        {
            if (!loop && (index < 0 || index >= length)) return;
            int i = ((index % length) + length) % length; // wraps: tails continue at the start, so it loops
            float l = value * Mathf.Sqrt(.5f * (1f - pan)), r = value * Mathf.Sqrt(.5f * (1f + pan));
            left[i] += l; right[i] += r;
            sendL[i] += l * send; sendR[i] += r * send;
        }

        private static float Hz(float midi) => 440f * Mathf.Pow(2f, (midi - 69f) / 12f);
        private static float Lp(float cutoff) => 1f - Mathf.Exp(-2f * Mathf.PI * cutoff / Rate);
        private float Noise() => (float)noise.NextDouble() * 2f - 1f;

        private static float Blep(float t, float dt)
        {
            if (t < dt) { t /= dt; return t + t - t * t - 1f; }
            if (t > 1f - dt) { t = (t - 1f) / dt; return t * t + t + t + 1f; }
            return 0f;
        }

        private static float Saw(ref float phase, float hz)
        {
            float dt = hz / Rate;
            float value = 2f * phase - 1f - Blep(phase, dt);
            phase += dt; if (phase >= 1f) phase -= 1f;
            return value;
        }

        private static float Envelope(float time, float duration, float attack, float release)
        {
            if (time < attack) return time / attack;
            if (time < duration) return 1f;
            return Mathf.Max(0f, 1f - (time - duration) / release);
        }

        /// <summary>Detuned saws, low-passed: a dark string/synth pad.</summary>
        public void Pad(int[] notes, float beat, float beats, float amp, float cutoff, float attack, float release)
        {
            int start = Start(beat);
            float duration = beats * beatSeconds;
            int samples = Mathf.CeilToInt((duration + release) * Rate);
            float a = Lp(cutoff);
            foreach (int note in notes)
                for (int v = 0; v < 3; v++)
                {
                    float hz = Hz(note + (v - 1) * .09f), phase = (float)noise.NextDouble(), y1 = 0f, y2 = 0f, pan = (v - 1) * .5f;
                    for (int s = 0; s < samples; s++)
                    {
                        float x = Saw(ref phase, hz);
                        y1 += a * (x - y1); y2 += a * (y1 - y2);
                        Put(start + s, y2 * amp * Envelope(s / (float)Rate, duration, attack, release) / 3f, pan, .7f);
                    }
                }
        }

        /// <summary>A long sine an octave under the chord.</summary>
        public void Sub(int note, float beat, float beats, float amp)
        {
            int start = Start(beat);
            float duration = beats * beatSeconds, hz = Hz(note);
            int samples = Mathf.CeilToInt((duration + 1f) * Rate);
            for (int s = 0; s < samples; s++)
            {
                float time = s / (float)Rate;
                Put(start + s, Mathf.Sin(2f * Mathf.PI * hz * time) * amp * Envelope(time, duration, .8f, 1f), 0f, .1f);
            }
        }

        /// <summary>A note held for the whole track, slowly breathing (a whole number of cycles, so it loops).</summary>
        public void Drone(int note, float amp)
        {
            float seconds = length / (float)Rate;
            float hz = Mathf.Round(Hz(note) * seconds) / seconds;
            float breath = Mathf.Round(seconds / 6.5f) / seconds;
            for (int s = 0; s < length; s++)
            {
                float time = s / (float)Rate;
                float tone = Mathf.Sin(2f * Mathf.PI * hz * time) + .25f * Mathf.Sin(4f * Mathf.PI * hz * time);
                Put(s, tone * amp * (.75f + .25f * Mathf.Sin(2f * Mathf.PI * breath * time)), 0f, .3f);
            }
        }

        /// <summary>FM bell (a music box when high, a dark chime when low).</summary>
        public void Bell(int note, float beat, float amp, float pan)
        {
            int start = Start(beat);
            float hz = Hz(note);
            int samples = (int)(2.8f * Rate);
            for (int s = 0; s < samples; s++)
            {
                float time = s / (float)Rate;
                float env = Mathf.Exp(-time * 2.2f) * Mathf.Min(1f, time * 400f);
                float mod = Mathf.Sin(2f * Mathf.PI * hz * 3.5f * time) * 2.2f * Mathf.Exp(-time * 6f);
                float tone = Mathf.Sin(2f * Mathf.PI * hz * time + mod) + .2f * Mathf.Sin(2f * Mathf.PI * hz * 2.01f * time) * Mathf.Exp(-time * 4f);
                Put(start + s, tone * env * amp, Mathf.Clamp(pan, -1f, 1f), .8f);
            }
        }

        public void Kick(float beat, float amp)
        {
            int start = Start(beat);
            int samples = (int)(.45f * Rate);
            float phase = 0f;
            for (int s = 0; s < samples; s++)
            {
                float time = s / (float)Rate;
                float hz = 45f + 110f * Mathf.Exp(-time * 28f);
                phase += hz / Rate;
                float click = time < .004f ? Noise() * (1f - time / .004f) * .5f : 0f;
                Put(start + s, (Mathf.Sin(2f * Mathf.PI * phase) * Mathf.Exp(-time * 7f) + click) * amp, 0f, .05f);
            }
        }

        public void Taiko(float beat, float amp, float hz)
        {
            int start = Start(beat);
            int samples = (int)(1.1f * Rate);
            float phase = 0f, lowNoise = 0f, a = Lp(400f);
            for (int s = 0; s < samples; s++)
            {
                float time = s / (float)Rate;
                phase += (hz + hz * .6f * Mathf.Exp(-time * 18f)) / Rate;
                lowNoise += a * (Noise() - lowNoise);
                float body = Mathf.Sin(2f * Mathf.PI * phase) * Mathf.Exp(-time * 4.5f);
                float skin = lowNoise * 2.5f * Mathf.Exp(-time * 30f);
                Put(start + s, (body + skin) * amp, 0f, .5f);
            }
        }

        public void Snare(float beat, float amp)
        {
            int start = Start(beat);
            int samples = (int)(.25f * Rate);
            float low = 0f, a = Lp(1800f);
            for (int s = 0; s < samples; s++)
            {
                float time = s / (float)Rate;
                float n = Noise(); low += a * (n - low);
                float tone = Mathf.Sin(2f * Mathf.PI * 185f * time) * Mathf.Exp(-time * 30f);
                Put(start + s, ((n - low * .6f) * Mathf.Exp(-time * 16f) + tone * .8f) * amp, .05f, .35f);
            }
        }

        public void Hat(float beat, float amp)
        {
            int start = Start(beat);
            int samples = (int)(.05f * Rate);
            float low = 0f, a = Lp(6000f);
            for (int s = 0; s < samples; s++)
            {
                float n = Noise(); low += a * (n - low);
                Put(start + s, (n - low) * Mathf.Exp(-s / (float)Rate * 80f) * amp, .3f, .1f);
            }
        }

        /// <summary>Palm-muted saw bass with a sub sine.</summary>
        public void Bass(int note, float beat, float seconds, float amp)
        {
            int start = Start(beat);
            float hz = Hz(note), phase = 0f, y1 = 0f, y2 = 0f;
            int samples = (int)((seconds + .05f) * Rate);
            for (int s = 0; s < samples; s++)
            {
                float time = s / (float)Rate;
                float a = Lp(250f + 1400f * Mathf.Exp(-time * 25f));
                float x = Saw(ref phase, hz);
                y1 += a * (x - y1); y2 += a * (y1 - y2);
                float sub = Mathf.Sin(2f * Mathf.PI * hz * time);
                float env = Envelope(time, seconds, .003f, .05f);
                Put(start + s, (y2 * .8f + sub * .6f) * env * amp, 0f, .05f);
            }
        }

        /// <summary>Brass-like stab: saws whose filter opens on the attack (or swells, for long chords).</summary>
        public void Brass(int[] notes, float beat, float seconds, float amp, bool swell = false)
        {
            int start = Start(beat);
            int samples = (int)((seconds + .25f) * Rate);
            foreach (int note in notes)
                for (int v = 0; v < 2; v++)
                {
                    float hz = Hz(note + (v == 0 ? -.06f : .06f)), phase = (float)noise.NextDouble(), y1 = 0f, y2 = 0f;
                    for (int s = 0; s < samples; s++)
                    {
                        float time = s / (float)Rate;
                        float open = swell ? Mathf.Clamp01(time / seconds) : Mathf.Exp(-time * 6f);
                        float a = Lp(500f + 2600f * open);
                        float x = Saw(ref phase, hz);
                        y1 += a * (x - y1); y2 += a * (y1 - y2);
                        float env = Envelope(time, seconds, swell ? seconds * .6f : .01f, .2f);
                        Put(start + s, y2 * env * amp * .5f, v == 0 ? -.35f : .35f, .45f);
                    }
                }
        }

        /// <summary>Saw lead with delayed vibrato, plus a dotted-eighth echo.</summary>
        public void Lead(int note, float beat, float beats, float amp)
        {
            for (int echo = 0; echo < 3; echo++)
            {
                int start = Start(beat + echo * .75f);
                float gain = amp * (echo == 0 ? 1f : echo == 1 ? .3f : .12f), pan = echo == 0 ? 0f : echo == 1 ? -.5f : .5f;
                float duration = beats * beatSeconds, phase = 0f, phase2 = .5f, y1 = 0f, y2 = 0f, a = Lp(3200f);
                int samples = (int)((duration + .15f) * Rate);
                for (int s = 0; s < samples; s++)
                {
                    float time = s / (float)Rate;
                    float vibrato = 1f + .006f * Mathf.Sin(2f * Mathf.PI * 5.5f * time) * Mathf.Clamp01((time - .18f) * 4f);
                    float hz = Hz(note) * vibrato;
                    float x = Saw(ref phase, hz) * .7f + Saw(ref phase2, hz * 1.004f) * .5f;
                    y1 += a * (x - y1); y2 += a * (y1 - y2);
                    Put(start + s, y2 * gain * Envelope(time, duration, .015f, .12f), pan, .5f);
                }
            }
        }

        /// <summary>Plucked string (Karplus-Strong): a nylon guitar or harp-like pluck.</summary>
        public void Pluck(int note, float beat, float amp, float pan, float seconds = 2.2f, float bright = .5f)
        {
            int start = Start(beat);
            int period = Mathf.Max(2, Mathf.RoundToInt(Rate / Hz(note)));
            var buffer = new float[period];
            float low = 0f;
            for (int i = 0; i < period; i++) { low += bright * (Noise() - low); buffer[i] = low; }
            int samples = (int)(seconds * Rate), index = 0;
            for (int s = 0; s < samples; s++)
            {
                float y = buffer[index];
                int next = (index + 1) % period;
                buffer[index] = .996f * .5f * (buffer[index] + buffer[next]);
                index = next;
                float tail = s > samples - 2000 ? (samples - s) / 2000f : 1f;
                Put(start + s, y * amp * 2.2f * tail, pan, .45f);
            }
        }

        /// <summary>Breathy wooden flute (or a whistle, an octave up): sine with breath noise and a delayed vibrato.</summary>
        public void Flute(int note, float beat, float beats, float amp, float pan = 0f)
        {
            int start = Start(beat);
            float duration = beats * beatSeconds, hz = Hz(note), phase = 0f, breath = 0f, a = Lp(2500f);
            int samples = (int)((duration + .3f) * Rate);
            for (int s = 0; s < samples; s++)
            {
                float time = s / (float)Rate;
                float vibrato = 1f + .007f * Mathf.Sin(2f * Mathf.PI * 5f * time) * Mathf.Clamp01((time - .25f) * 3f);
                phase += hz * vibrato / Rate; if (phase >= 1f) phase -= 1f;
                breath += a * (Noise() - breath);
                float tone = Mathf.Sin(2f * Mathf.PI * phase) + .12f * Mathf.Sin(4f * Mathf.PI * phase) + breath * .35f;
                Put(start + s, tone * amp * Envelope(time, duration, .07f, .25f), pan, .65f);
            }
        }

        /// <summary>Choir "ah": detuned saws through two vowel formants, with a slow vibrato.</summary>
        public void Choir(int[] notes, float beat, float beats, float amp, float attack = .6f, float release = 1.2f, bool ooh = false)
        {
            int start = Start(beat);
            float duration = beats * beatSeconds;
            int samples = Mathf.CeilToInt((duration + release) * Rate);
            float f1 = ooh ? 400f : 750f, f2 = ooh ? 800f : 1150f;
            float k1 = 2f * Mathf.Sin(Mathf.PI * f1 / Rate), k2 = 2f * Mathf.Sin(Mathf.PI * f2 / Rate);
            foreach (int note in notes)
                for (int v = 0; v < 3; v++)
                {
                    float hz = Hz(note + (v - 1) * .12f), phase = (float)noise.NextDouble(), wobble = (float)noise.NextDouble() * 6f;
                    float low1 = 0f, band1 = 0f, low2 = 0f, band2 = 0f, pan = (v - 1) * .6f;
                    for (int s = 0; s < samples; s++)
                    {
                        float time = s / (float)Rate;
                        float x = Saw(ref phase, hz * (1f + .005f * Mathf.Sin(2f * Mathf.PI * 4.6f * time + wobble)));
                        low1 += k1 * band1; float high1 = x - low1 - .25f * band1; band1 += k1 * high1;
                        low2 += k2 * band2; float high2 = x - low2 - .3f * band2; band2 += k2 * high2;
                        float voice = band1 + band2 * .6f;
                        Put(start + s, voice * amp * Envelope(time, duration, attack, release) / 3f, pan, .85f);
                    }
                }
        }

        /// <summary>Gong / tam-tam: inharmonic partials blooming and decaying, with a struck noise.</summary>
        public void Gong(float beat, float amp, float hz = 70f, float seconds = 7f)
        {
            int start = Start(beat);
            float[] ratios = { 1f, 1.42f, 1.93f, 2.51f, 2.97f, 3.62f, 4.21f, 5.4f };
            int samples = (int)(seconds * Rate);
            float low = 0f, a = Lp(900f);
            for (int s = 0; s < samples; s++)
            {
                float time = s / (float)Rate, sum = 0f;
                for (int p = 0; p < ratios.Length; p++)
                {
                    float bloom = Mathf.Clamp01(time * (2f + p));            // high partials swell in after the hit
                    sum += Mathf.Sin(2f * Mathf.PI * hz * ratios[p] * (1f - .01f * time) * time + p) * Mathf.Exp(-time * (.5f + p * .18f)) * bloom / (1f + p * .4f);
                }
                low += a * (Noise() - low);
                float strike = low * 3f * Mathf.Exp(-time * 18f);
                Put(start + s, (sum * .5f + strike) * amp, 0f, .9f);
            }
        }

        /// <summary>Reverb, master saturation and normalisation; returns interleaved stereo.</summary>
        public float[] Render()
        {
            float[] wetL = Reverb(sendL, 0), wetR = Reverb(sendR, 23);
            var output = new float[length * 2];
            float loudest = 0f;
            for (int i = 0; i < length; i++)
            {
                float l = (float)Math.Tanh((left[i] + wetL[i] * reverbMix) * drive);
                float r = (float)Math.Tanh((right[i] + wetR[i] * reverbMix) * drive);
                output[i * 2] = l; output[i * 2 + 1] = r;
                loudest = Mathf.Max(loudest, Mathf.Abs(l), Mathf.Abs(r));
            }
            float gain = loudest > 0f ? peak / loudest : 1f;
            if (!loop) // a sting fades out at its very end instead of stopping dead
                for (int i = 0, fadeLength = Mathf.Min(length, Rate / 2); i < fadeLength; i++)
                {
                    float f = i / (float)fadeLength;
                    output[(length - 1 - i) * 2] *= f; output[(length - 1 - i) * 2 + 1] *= f;
                }
            for (int i = 0; i < output.Length; i++) output[i] *= gain;
            return output;
        }

        /// <summary>Schroeder reverb, run twice around the loop so the tail at the end carries into the start.</summary>
        private float[] Reverb(float[] input, int spread)
        {
            int[] combs = { 1557 + spread, 1617 + spread, 1491 + spread, 1422 + spread, 1277 + spread, 1356 + spread };
            int[] allpasses = { 225 + spread, 556 + spread, 441 + spread };
            var combBuffers = new float[combs.Length][];
            var combIndex = new int[combs.Length];
            var combLow = new float[combs.Length];
            for (int c = 0; c < combs.Length; c++) combBuffers[c] = new float[combs[c] * 2];
            var allBuffers = new float[allpasses.Length][];
            var allIndex = new int[allpasses.Length];
            for (int a = 0; a < allpasses.Length; a++) allBuffers[a] = new float[allpasses[a]];
            var output = new float[length];
            int passes = loop ? 2 : 1;
            for (int pass = 0; pass < passes; pass++)
                for (int i = 0; i < length; i++)
                {
                    float x = input[i] * .12f, sum = 0f;
                    for (int c = 0; c < combs.Length; c++)
                    {
                        float[] buffer = combBuffers[c];
                        int n = combs[c] * 2;
                        float y = buffer[combIndex[c]];
                        combLow[c] = y * .7f + combLow[c] * .3f;
                        buffer[combIndex[c]] = x + combLow[c] * .84f;
                        combIndex[c] = (combIndex[c] + 1) % n;
                        sum += y;
                    }
                    for (int a = 0; a < allpasses.Length; a++)
                    {
                        float[] buffer = allBuffers[a];
                        float stored = buffer[allIndex[a]];
                        float y = stored - .5f * sum;           // standard allpass, g = 0.5
                        buffer[allIndex[a]] = sum + .5f * y;
                        allIndex[a] = (allIndex[a] + 1) % buffer.Length;
                        sum = y;
                    }
                    if (pass == passes - 1) output[i] = sum;
                }
            return output;
        }
    }

    private static void Write(string path, Track track)
    {
        if (!AssetDatabase.IsValidFolder(Folder)) AssetDatabase.CreateFolder("Assets/Audio", "Music");
        if (!AssetDatabase.IsValidFolder(StingFolder)) AssetDatabase.CreateFolder(Folder, "Stings");
        float[] samples = track.Render();
        using (var stream = new FileStream(path, FileMode.Create))
        using (var writer = new BinaryWriter(stream))
        {
            int bytes = samples.Length * 2;
            writer.Write(System.Text.Encoding.ASCII.GetBytes("RIFF")); writer.Write(36 + bytes);
            writer.Write(System.Text.Encoding.ASCII.GetBytes("WAVEfmt ")); writer.Write(16);
            writer.Write((short)1); writer.Write((short)2); writer.Write(Rate); writer.Write(Rate * 4);
            writer.Write((short)4); writer.Write((short)16);
            writer.Write(System.Text.Encoding.ASCII.GetBytes("data")); writer.Write(bytes);
            foreach (float sample in samples) writer.Write((short)Mathf.RoundToInt(Mathf.Clamp(sample, -1f, 1f) * short.MaxValue));
        }
    }
}
