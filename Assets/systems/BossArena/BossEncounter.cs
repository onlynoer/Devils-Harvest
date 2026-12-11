using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

/// <summary>
/// Runs the Boss Arena fight:
///   1. Waiting: the boss sleeps on its platform until the player comes within <see cref="wakeDistance"/>.
///   2. Fight: the boss hunts the player, eruptions start, and waves of devils crawl out of the lava vents.
///   3. Enraged (boss phase 1+): faster, bigger waves and eruptions.
///   4. Victory: the boss falls, the remaining devils burn up, the eruptions stop and the way home opens.
///   Defeat: if the player dies, they're dragged back to the Island after a few seconds (keeping their hotbar).
/// </summary>
public sealed class BossEncounter : MonoBehaviour
{
    public enum Stage { Waiting, Fight, Enraged, Victory, Defeat }

    [Header("Boss")]
    public EnemyBrain boss;
    [Tooltip("The fight starts when the player gets this close to the boss (m).")]
    [Min(1f)] public float wakeDistance = 30f;

    [Header("Devil waves")]
    [Tooltip("Lava vents the devils climb out of (each may have a ParticleSystem child that bursts on a spawn).")]
    public Transform[] vents = new Transform[0];
    [Tooltip("Devils that can spawn (e.g. Monster37_Melee, Monster38_Shooter).")]
    public GameObject[] devils = new GameObject[0];
    [Tooltip("Seconds between waves (random in this range).")]
    public Vector2 waveInterval = new Vector2(14f, 18f);
    public Vector2 enragedWaveInterval = new Vector2(8f, 11f);
    [Min(1)] public int devilsPerWave = 2;
    [Min(1)] public int enragedDevilsPerWave = 3;
    [Tooltip("No new devils while this many are still alive.")]
    [Min(1)] public int maxDevilsAlive = 4;
    [Min(1)] public int enragedMaxDevilsAlive = 6;
    [Tooltip("Seconds after the fight starts before the first wave.")]
    [Min(0f)] public float firstWaveDelay = 6f;
    [Tooltip("Played at a vent as a devil climbs out.")]
    public SoundEffect ventSound = new SoundEffect();

    [Header("Arena")]
    public ArenaEruptions eruptions;
    [Tooltip("The way home; opened on victory.")]
    public ScenePortal exitPortal;
    [Tooltip("Played when the boss wakes (e.g. a roar or rumble).")]
    public SoundEffect wakeSound = new SoundEffect();
    [Tooltip("Played on victory.")]
    public SoundEffect victorySound = new SoundEffect();
    [Tooltip("Lights that flare up when the fight starts and die down on victory (e.g. lava glow).")]
    public Light[] mood = new Light[0];

    [Header("Defeat")]
    [Tooltip("Scene to return to if the player dies here.")]
    public string retreatScene = "DevilsHarvest_Island";
    public string retreatArrival = "Arena Return Point";
    [Tooltip("Seconds into the death fall before the trip back. Kept under the player's 1.25 s respawn, so dying " +
             "here sends you home instead of respawning in the arena.")]
    [Range(0f, 1.1f)] public float retreatDelay = .9f;

    public Stage CurrentStage { get; private set; } = Stage.Waiting;
    public int DevilsAlive => devilsAlive.Count;
    public System.Action<Stage> StageChanged;

    private readonly List<Creature> devilsAlive = new List<Creature>();
    private Player player;
    private Creature bossCreature;
    private float nextWave;
    private float nextReengage;
    private float diedAt = -1f;
    private float[] moodBase = new float[0];

    private void Start()
    {
        player = FindAnyObjectByType<Player>();
        if (boss != null)
        {
            bossCreature = boss.GetComponent<Creature>();
            if (bossCreature != null) bossCreature.Died += OnBossDied;
        }
        if (eruptions != null)
        {
            eruptions.Intensity = 0;
            if (boss != null) eruptions.Spare(boss);
        }
        moodBase = new float[mood.Length];
        for (int i = 0; i < mood.Length; i++) if (mood[i] != null) { moodBase[i] = mood[i].intensity; mood[i].intensity *= .55f; }
        HellFire.Rage = 0f;
    }

    /// <summary>How fierce the arena's fires and lava get in each stage (see <see cref="HellFire.Rage"/>).</summary>
    private float RageFor(Stage stage) => stage == Stage.Fight ? .4f : stage == Stage.Enraged ? 1f : 0f;

    private void OnDestroy()
    {
        if (bossCreature != null) bossCreature.Died -= OnBossDied;
        HellFire.Rage = 0f;
    }

    /// <summary>The boss's Creature (health, name), for the boss bar.</summary>
    public Creature BossCreature => bossCreature != null ? bossCreature : boss != null ? boss.GetComponent<Creature>() : null;

    private void Update()
    {
        if (player == null) return;
        devilsAlive.RemoveAll(d => d == null || !d.IsAlive);
        HellFire.Rage = Mathf.MoveTowards(HellFire.Rage, RageFor(CurrentStage), Time.deltaTime * (CurrentStage == Stage.Victory ? .25f : .6f));

        if (player.IsDead && CurrentStage != Stage.Victory && CurrentStage != Stage.Defeat)
        {
            if (diedAt < 0f) diedAt = Time.time;
            if (Time.time - diedAt >= Mathf.Min(retreatDelay, 1.1f)) Retreat();
            return;
        }
        diedAt = -1f;

        switch (CurrentStage)
        {
            case Stage.Waiting:
                if (boss == null || Vector3.Distance(player.transform.position, boss.transform.position) <= wakeDistance) Begin();
                break;
            case Stage.Fight:
            case Stage.Enraged:
                if (CurrentStage == Stage.Fight && boss != null && boss.Phase >= 1) SetStage(Stage.Enraged);
                Waves();
                KeepHunting();
                break;
        }
    }

    private void SetStage(Stage stage)
    {
        CurrentStage = stage;
        if (eruptions != null) eruptions.Intensity = stage == Stage.Fight ? 1 : stage == Stage.Enraged ? 2 : 0;
        StageChanged?.Invoke(stage);
    }

    /// <summary>Starts the fight now (also called automatically when the player comes close).</summary>
    public void Begin()
    {
        if (CurrentStage != Stage.Waiting) return;
        SetStage(Stage.Fight);
        nextWave = Time.time + firstWaveDelay;
        if (boss != null) boss.ForceEngage(player.transform, relentless: true);
        CombatFeedback.PlayAt(wakeSound, boss != null ? boss.transform.position : transform.position, 1f, 200f);
        CameraShake.Shake(player.transform.position, .8f, 200f);
        StartCoroutine(FadeMood(1f, 1.5f));
    }

    // ------------------------------------------------------------------ waves

    private void Waves()
    {
        if (Time.time < nextWave || devils.Length == 0 || vents.Length == 0) return;
        bool enraged = CurrentStage == Stage.Enraged;
        Vector2 range = enraged ? enragedWaveInterval : waveInterval;
        nextWave = Time.time + Random.Range(range.x, range.y);

        int room = (enraged ? enragedMaxDevilsAlive : maxDevilsAlive) - devilsAlive.Count;
        int count = Mathf.Min(room, enraged ? enragedDevilsPerWave : devilsPerWave);
        for (int i = 0; i < count; i++) StartCoroutine(SpawnDevil(i * .6f));
    }

    private IEnumerator SpawnDevil(float delay)
    {
        if (delay > 0f) yield return new WaitForSeconds(delay);
        if (CurrentStage != Stage.Fight && CurrentStage != Stage.Enraged) yield break;

        Transform vent = PickVent();
        GameObject prefab = devils[Random.Range(0, devils.Length)];
        if (vent == null || prefab == null) yield break;

        // Burst first, then the devil steps out of the smoke.
        var burst = vent.GetComponentInChildren<ParticleSystem>();
        if (burst != null) burst.Play(true);
        CombatFeedback.PlayAt(ventSound, vent.position, Random.Range(.9f, 1.1f), 60f);
        CameraShake.Shake(vent.position, .2f, 25f);
        yield return new WaitForSeconds(.5f);

        Vector3 spot = vent.position;
        if (NavMesh.SamplePosition(spot, out NavMeshHit onMesh, 6f, NavMesh.AllAreas)) spot = onMesh.position;
        Vector3 look = player.transform.position - spot; look.y = 0f;
        var devil = Instantiate(prefab, spot, look.sqrMagnitude > .01f ? Quaternion.LookRotation(look) : vent.rotation);
        var creature = devil.GetComponent<Creature>();
        if (creature != null) devilsAlive.Add(creature);
        var brain = devil.GetComponent<EnemyBrain>();
        if (brain != null) brain.ForceEngage(player.transform, relentless: true);
    }

    /// <summary>A vent away from the player (so devils don't pop out on top of them), preferring ones in view.</summary>
    private Transform PickVent()
    {
        Transform best = null;
        float bestScore = float.MinValue;
        foreach (var vent in vents)
        {
            if (vent == null) continue;
            float distance = Vector3.Distance(vent.position, player.transform.position);
            float score = distance < 8f ? -100f : Random.value * 10f - Mathf.Abs(distance - 22f) * .3f;
            if (score > bestScore) { bestScore = score; best = vent; }
        }
        return best;
    }

    /// <summary>Enemies here never give up the hunt (they'd otherwise lose interest and walk home).</summary>
    private void KeepHunting()
    {
        if (Time.time < nextReengage) return;
        nextReengage = Time.time + 2f;
        bool bossLeaping = TryGetComponent(out BossPursuit pursuit) && pursuit.Leaping;
        if (boss != null && !bossLeaping && !boss.IsEngaged) boss.ForceEngage(player.transform, relentless: true);
        foreach (var devil in devilsAlive)
            if (devil != null && devil.TryGetComponent(out EnemyBrain brain) && !brain.IsEngaged) brain.ForceEngage(player.transform, relentless: true);
    }

    // ------------------------------------------------------------------ endings

    private void OnBossDied(Creature _)
    {
        if (CurrentStage == Stage.Victory) return;
        SetStage(Stage.Victory);
        StartCoroutine(Victory());
    }

    private IEnumerator Victory()
    {
        CameraShake.Shake(player.transform.position, 1f, 300f);
        CombatFeedback.PlayAt(victorySound, player.transform.position, 1f, 300f);
        // With their master gone, the devils burn up one by one.
        foreach (var devil in devilsAlive.ToArray())
        {
            yield return new WaitForSeconds(.35f);
            if (devil != null && devil.IsAlive) devil.TakeDamage(devil.MaxHealth * 10f, Vector3.up, gameObject);
        }
        StartCoroutine(FadeMood(.35f, 4f));
        yield return new WaitForSeconds(1.5f);
        if (exitPortal != null) exitPortal.Open();
    }

    private void Retreat()
    {
        SetStage(Stage.Defeat);
        SceneTravel.Go(retreatScene, retreatArrival, player.GetComponent<WeaponSystem>());
    }

    private IEnumerator FadeMood(float multiplier, float seconds)
    {
        var from = new float[mood.Length];
        for (int i = 0; i < mood.Length; i++) if (mood[i] != null) from[i] = mood[i].intensity;
        for (float t = 0f; t < 1f; t += Time.deltaTime / Mathf.Max(.01f, seconds))
        {
            for (int i = 0; i < mood.Length; i++) if (mood[i] != null) mood[i].intensity = Mathf.Lerp(from[i], moodBase[i] * multiplier, t);
            yield return null;
        }
    }
}
