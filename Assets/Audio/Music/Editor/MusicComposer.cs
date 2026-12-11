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

    [MenuItem("Tools/Devils Harvest/Compose Music")]
    public static void ComposeAll()
    {
        Write(MenuPath, ComposeMenu());
        Write(BossPath, ComposeBoss());
        AssetDatabase.Refresh();
        foreach (string path in new[] { MenuPath, BossPath })
        {
            var importer = (AudioImporter)AssetImporter.GetAtPath(path);
            var settings = importer.defaultSampleSettings;
            settings.loadType = AudioClipLoadType.Streaming; // long music: streamed, not held decoded in memory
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

    // ============================================================================================== synthesis

    private sealed class Track
    {
        public readonly float[] left, right, sendL, sendR;
        public readonly int length;
        public readonly float beatSeconds;
        public float reverbMix = .3f, drive = 1.2f;
        private readonly System.Random noise = new System.Random(1234);

        public Track(float bpm, int bars)
        {
            beatSeconds = 60f / bpm;
            length = Mathf.RoundToInt(bars * 4 * beatSeconds * Rate);
            left = new float[length]; right = new float[length];
            sendL = new float[length]; sendR = new float[length];
        }

        private int Start(float beat) => Mathf.RoundToInt(beat * beatSeconds * Rate);

        private void Put(int index, float value, float pan, float send)
        {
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

        /// <summary>Reverb, master saturation and normalisation; returns interleaved stereo.</summary>
        public float[] Render()
        {
            float[] wetL = Reverb(sendL, 0), wetR = Reverb(sendR, 23);
            var output = new float[length * 2];
            float peak = 0f;
            for (int i = 0; i < length; i++)
            {
                float l = (float)Math.Tanh((left[i] + wetL[i] * reverbMix) * drive);
                float r = (float)Math.Tanh((right[i] + wetR[i] * reverbMix) * drive);
                output[i * 2] = l; output[i * 2 + 1] = r;
                peak = Mathf.Max(peak, Mathf.Abs(l), Mathf.Abs(r));
            }
            float gain = peak > 0f ? .89f / peak : 1f;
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
            for (int pass = 0; pass < 2; pass++)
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
                    if (pass == 1) output[i] = sum;
                }
            return output;
        }
    }

    private static void Write(string path, Track track)
    {
        if (!AssetDatabase.IsValidFolder(Folder)) AssetDatabase.CreateFolder("Assets/Audio", "Music");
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
