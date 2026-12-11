using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// A European roulette wheel: 37 pockets in the real order (one green 0, eighteen red, eighteen black).
///
/// A spin is simulated, not scripted: the ball is launched round the bowl's track against the wheel's turn, loses
/// speed, glances off the deflectors, spirals down onto the turning wheel, skips across frets and settles in a
/// pocket. The pocket it ends up in is the result. <see cref="Plan"/> runs that simulation (from a seed) the moment
/// a bet is placed, so the outcome can be paid and saved right away; <see cref="Play"/> then shows exactly that run.
///
/// The head mesh (built by Tools ▸ Devils Harvest ▸ Build Roulette Table) has pocket i centred on
/// <see cref="PocketAngle"/>(i) about the wheel's Y axis; the bowl (track, deflectors) doesn't turn.
/// </summary>
public sealed class RouletteWheel : MonoBehaviour
{
    public enum Pocket { Red, Black, Green }

    /// <summary>The numbers round a European wheel, clockwise from 0.</summary>
    public static readonly int[] Numbers =
    {
        0, 32, 15, 19, 4, 21, 2, 25, 17, 34, 6, 27, 13, 36, 11, 30, 8, 23, 10,
        5, 24, 16, 33, 1, 20, 14, 31, 9, 22, 18, 29, 7, 28, 12, 35, 3, 26,
    };

    private static readonly HashSet<int> RedNumbers = new HashSet<int> { 1, 3, 5, 7, 9, 12, 14, 16, 18, 19, 21, 23, 25, 27, 30, 32, 34, 36 };

    public static Pocket ColourOf(int number) => number == 0 ? Pocket.Green : RedNumbers.Contains(number) ? Pocket.Red : Pocket.Black;

    /// <summary>The pockets' colours in wheel order.</summary>
    public static readonly Pocket[] Pockets = Array.ConvertAll(Numbers, ColourOf);

    /// <summary>What a winning bet on this colour pays, as a multiple of the stake.</summary>
    public static int Payout(Pocket colour) => colour == Pocket.Green ? 6 : 2;

    public static float Step => 360f / Numbers.Length;
    public static float PocketAngle(int pocket) => pocket * Step;
    /// <summary>The pocket under an angle measured on the wheel (relative to its own rotation).</summary>
    public static int PocketAt(float wheelAngle) => Mathf.RoundToInt(Mathf.Repeat(wheelAngle, 360f) / Step) % Numbers.Length;

    [Tooltip("The turning head (pockets, numbers, turret).")]
    public Transform wheel;
    [Tooltip("The ball: a sibling of the wheel (its parent doesn't turn).")]
    public Transform ball;
    [Tooltip("Ball distance from the centre on the track, on the number ring, and in a pocket (m).")]
    public float trackRadius = .425f, ringRadius = .325f, pocketRadius = .245f;
    [Tooltip("Ball centre height on the track, on the number ring, and in a pocket (m).")]
    public float trackHeight = .044f, ringHeight = .016f, pocketHeight = .006f;
    [Tooltip("Radius of the deflectors on the track (the ball can glance off them as it drops).")]
    public float deflectorRadius = .395f;
    public int deflectors = 8;

    [Header("Sound")]
    public AudioSource rollAudio;
    [Tooltip("The ball rolling round the track (loops while it runs).")]
    public AudioClip rollClip;
    [Tooltip("The ball dropping and rattling into a pocket.")]
    public AudioClip dropClip;

    public bool Spinning { get; private set; }
    /// <summary>Length of the planned spin, and when in it the ball comes to rest (seconds).</summary>
    public float Duration => frames.Count * Dt;
    public float SettlesAt => settledFrame * Dt;

    private struct Frame
    {
        public float wheel, ball, radius, height;
        public byte phase; // 0 launch/track, 1 dropping, 2 in the pockets, 3 settled
    }

    private const float Dt = 1f / 90f;
    private readonly List<Frame> frames = new List<Frame>();
    private int settledFrame;
    private float wheelAngle, ballAngle;
    private int restingPocket;

    private void Start()
    {
        if (rollAudio != null) SettingsManager.Route(rollAudio, AudioChannel.SFX);
        ballAngle = wheelAngle + PocketAngle(restingPocket);
        Pose(wheelAngle, ballAngle, pocketRadius, pocketHeight);
    }

    /// <summary>Simulates a spin from <paramref name="seed"/>; returns the pocket the ball comes to rest in.</summary>
    public int Plan(int seed)
    {
        var random = new System.Random(seed);
        float R() => (float)random.NextDouble();
        frames.Clear();

        float w = wheelAngle, ww = 55f + R() * 25f;               // the wheel turns one way…
        float b = ballAngle, wb = -(520f + R() * 300f);           // …the ball is launched the other
        float carry = (R() * 2f - 1f) * 600f;                     // how far the croupier's hand carries it before letting go
        float dropSpeed = 140f + R() * 50f;
        float radius = pocketRadius, height = pocketHeight;
        float hop = 0f, hopSpeed = 0f, phaseTime = 0f, rel = 0f, vrel = 0f, settleFrom = 0f, settleTo = 0f;
        int phase = -1, lastFret = 0, lastDeflector = int.MinValue;
        settledFrame = -1;

        for (int step = 0; step < 90 * 25; step++)
        {
            phaseTime += Dt;
            // the wheel coasts; once the ball has settled it slows to a stop
            ww = Mathf.Max(0f, ww - (phase == 3 ? ww * 1.1f + 4f : ww * .05f + 1.5f) * Dt);
            w += ww * Dt;

            switch (phase)
            {
                case -1: // lifted out of its pocket and onto the track
                {
                    float f = Mathf.SmoothStep(0f, 1f, phaseTime / .35f);
                    radius = Mathf.Lerp(pocketRadius, trackRadius, f);
                    height = Mathf.Lerp(pocketHeight, trackHeight, f);
                    b += (wb * f + carry * (1f - f)) * Dt;
                    if (phaseTime >= .35f) { phase = 0; phaseTime = 0f; }
                    break;
                }
                case 0: // round the track, slowing
                    wb -= (wb * .3f - 22f) * Dt;                       // wb is negative: drag plus rolling friction
                    b += wb * Dt;
                    radius = trackRadius; height = trackHeight;
                    if (-wb < dropSpeed) { phase = 1; phaseTime = 0f; }
                    break;
                case 1: // falling off the track, spiralling down to the number ring
                {
                    wb *= 1f - .5f * Dt;
                    b += wb * Dt;
                    float f = Mathf.SmoothStep(0f, 1f, phaseTime / .7f);
                    radius = Mathf.Lerp(trackRadius, ringRadius, f);
                    height = Mathf.Lerp(trackHeight, ringHeight, f);
                    // passing a deflector while still up on the slope: sometimes it glances off and hops
                    int deflector = Mathf.FloorToInt(Mathf.Repeat(b, 360f) / (360f / deflectors));
                    if (deflector != lastDeflector && radius > deflectorRadius - .02f)
                    {
                        if (lastDeflector != int.MinValue && R() < .55f) { hopSpeed = .25f + R() * .25f; wb *= .75f; }
                        lastDeflector = deflector;
                    }
                    if (phaseTime >= .7f)
                    {
                        phase = 2; phaseTime = 0f;
                        rel = b - w; vrel = wb - ww;
                        lastFret = Mathf.FloorToInt((rel + Step / 2f) / Step);
                    }
                    break;
                }
                case 2: // on the turning wheel: skipping over frets, losing speed against it
                {
                    float f = Mathf.SmoothStep(0f, 1f, phaseTime / .3f);
                    radius = Mathf.Lerp(ringRadius, pocketRadius, f);
                    height = Mathf.Lerp(ringHeight, pocketHeight, f);
                    float slow = vrel * 1.8f * Dt + Mathf.Sign(vrel) * 35f * Dt;
                    vrel = Mathf.Abs(slow) >= Mathf.Abs(vrel) ? 0f : vrel - slow;
                    rel += vrel * Dt;
                    int fret = Mathf.FloorToInt((rel + Step / 2f) / Step);
                    if (fret != lastFret && f >= 1f)
                    {
                        if (Mathf.Abs(vrel) > 30f && R() < .3f)
                        {   // struck a fret: thrown back the way it came
                            vrel = -vrel * (.3f + R() * .2f);
                            rel = (Mathf.Max(fret, lastFret) - .5f) * Step + Mathf.Sign(vrel) * .5f;
                            hopSpeed = Mathf.Min(.45f, Mathf.Abs(vrel) / 300f + .08f);
                            fret = lastFret;
                        }
                        else { vrel *= .93f; hopSpeed = Mathf.Max(hopSpeed, .05f); }
                        lastFret = fret;
                    }
                    if (Mathf.Abs(vrel) < 5f && hop <= 0f && f >= 1f)
                    {
                        phase = 3; phaseTime = 0f;
                        settleFrom = rel;
                        settleTo = Mathf.Round(rel / Step) * Step; // the pocket it's in: roll to the bottom of it
                    }
                    b = w + rel;
                    break;
                }
                case 3: // settled: rides round with the wheel
                    rel = Mathf.Lerp(settleFrom, settleTo, Mathf.SmoothStep(0f, 1f, phaseTime / .3f));
                    b = w + rel;
                    radius = pocketRadius; height = pocketHeight;
                    if (settledFrame < 0 && phaseTime >= .3f) settledFrame = frames.Count;
                    break;
            }

            // little hops (deflectors, frets) under gravity
            if (hopSpeed > 0f || hop > 0f)
            {
                hopSpeed -= 9.81f * Dt;
                hop += hopSpeed * Dt;
                if (hop <= 0f) { hop = 0f; hopSpeed = 0f; }
            }

            frames.Add(new Frame { wheel = w, ball = b, radius = radius, height = height + hop, phase = (byte)Mathf.Max(0, phase) });
            if (phase == 3 && phaseTime > .3f && (ww <= .5f || phaseTime > 3f)) break;
        }
        if (settledFrame < 0) settledFrame = frames.Count - 1;
        var last = frames[frames.Count - 1];
        return PocketAt(last.ball - last.wheel);
    }

    /// <summary>
    /// Shows the planned spin. <paramref name="settled"/> runs the moment the ball comes to rest in its pocket;
    /// <see cref="Spinning"/> stays true until the wheel has stopped.
    /// </summary>
    public IEnumerator Play(Action settled)
    {
        if (frames.Count == 0) yield break;
        Spinning = true;
        bool rolling = false, dropped = false, told = false;
        for (float t = 0f; ; t += Time.deltaTime)
        {
            float at = t / Dt;
            int i = Mathf.Min(frames.Count - 1, Mathf.FloorToInt(at));
            int j = Mathf.Min(frames.Count - 1, i + 1);
            float k = at - i;
            Frame a = frames[i], c = frames[j];
            Pose(Mathf.Lerp(a.wheel, c.wheel, k), Mathf.Lerp(a.ball, c.ball, k), Mathf.Lerp(a.radius, c.radius, k), Mathf.Lerp(a.height, c.height, k));

            if (rollAudio != null)
            {
                if (!rolling && a.phase <= 1 && rollClip != null) { rolling = true; rollAudio.clip = rollClip; rollAudio.loop = true; rollAudio.Play(); }
                if (rolling)
                {
                    float speed = i > 0 ? Mathf.Abs(Mathf.DeltaAngle(frames[i - 1].ball, a.ball)) / Dt : 0f;
                    rollAudio.pitch = Mathf.Clamp(.45f + speed / 700f, .45f, 1.3f);
                    rollAudio.volume = a.phase == 0 ? 1f : .6f;
                }
                if (!dropped && a.phase >= 2)
                {
                    dropped = true;
                    if (rolling) { rollAudio.Stop(); rolling = false; }
                    if (dropClip != null) rollAudio.PlayOneShot(dropClip);
                }
            }
            if (!told && i >= settledFrame) { told = true; settled?.Invoke(); }
            if (i >= frames.Count - 1) break;
            yield return null;
        }
        var end = frames[frames.Count - 1];
        wheelAngle = Mathf.Repeat(end.wheel, 360f);
        restingPocket = PocketAt(end.ball - end.wheel);
        ballAngle = wheelAngle + PocketAngle(restingPocket);
        if (rollAudio != null && rolling) rollAudio.Stop();
        if (!told) settled?.Invoke();
        Spinning = false;
    }

    private void Pose(float wheelAt, float ballAt, float radius, float height)
    {
        if (wheel != null) wheel.localRotation = Quaternion.Euler(0f, wheelAt, 0f);
        if (ball != null) ball.localPosition = (wheel != null ? wheel.localPosition : Vector3.zero) +
                                              Quaternion.Euler(0f, ballAt, 0f) * Vector3.forward * radius + Vector3.up * height;
    }
}
