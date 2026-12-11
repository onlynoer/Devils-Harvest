using System.Collections;
using UnityEngine;
using UnityEngine.AI;

/// <summary>
/// The Lurker's hunting behaviour, layered over <see cref="EnemyBrain"/> (which only fights).
///
/// It <b>stalks</b>: watches the player from a distance, out of their sight; relocates; leaves twig snaps,
/// footsteps and breathing behind them; sometimes <b>peeks</b> from the edge of their view. Look straight at it,
/// walk up to it or shoot it and it <b>vanishes</b> in a flicker of smoke, to reappear somewhere you're not looking.
/// Every so often it <b>strikes</b>: appears behind the player, roars, and fights through the EnemyBrain until it has
/// landed a couple of hits or taken a beating, then <b>retreats</b> and vanishes to stalk again.
///
/// <see cref="Aggression"/> (0 dusk – 1 deep night, set by <see cref="LurkerDirector"/>) makes it bolder: closer,
/// more spooks, more frequent strikes.
/// </summary>
[DefaultExecutionOrder(50)] // after EnemyBrain.Start, which sets up the motor
[RequireComponent(typeof(EnemyBrain))]
[DisallowMultipleComponent]
public sealed class LurkerStalker : MonoBehaviour
{
    public enum Mode { Hidden, Stalking, Peeking, Ambush, Striking, Retreating, Dead }

    [Header("Stalking")]
    [Tooltip("How far from the player it watches from (m), at Aggression 0. It comes about a third closer at full night.")]
    public Vector2 watchDistance = new Vector2(26f, 42f);
    [Tooltip("Getting this close while it stalks makes it vanish (m).")]
    [Min(1f)] public float personalSpace = 12f;
    [Tooltip("Seconds the player can look straight at it before it vanishes (less at night).")]
    [Min(.05f)] public float spottedTime = .7f;
    [Tooltip("Seconds between picking a new place to watch from.")]
    public Vector2 relocateEvery = new Vector2(7f, 14f);
    [Tooltip("Walking speed while creeping between hiding places (m/s).")]
    [Min(.1f)] public float creepSpeed = 2.4f;
    [Tooltip("Speed when it has far to go or is slipping away (m/s).")]
    [Min(.1f)] public float slinkSpeed = 7.5f;
    [Tooltip("Seconds it stays gone after vanishing.")]
    public Vector2 hiddenTime = new Vector2(3f, 8f);
    [Tooltip("Past this distance it can't be made out at all (darkness, fog) (m).")]
    [Min(5f)] public float visibilityRange = 65f;

    [Header("Spooks")]
    [Tooltip("Seconds between spooks (twig snaps, footsteps, breathing, howls, peeks), at Aggression 0.")]
    public Vector2 spookEvery = new Vector2(10f, 22f);
    [Tooltip("Chance that a spook is a peek from the edge of the player's view.")]
    [Range(0f, 1f)] public float peekChance = .3f;
    [Tooltip("Seconds it stands at the edge of view when peeking (if not spotted first).")]
    public Vector2 peekTime = new Vector2(2.5f, 4.5f);
    public SoundEffect twigSnap = new SoundEffect();
    public SoundEffect footstep = new SoundEffect();
    public SoundEffect closeBreath = new SoundEffect();
    public SoundEffect distantHowl = new SoundEffect();
    [Tooltip("Played at the player when it's caught in view and vanishes, and when it ambushes.")]
    public SoundEffect stinger = new SoundEffect();
    public SoundEffect vanishSound = new SoundEffect();

    [Header("Striking")]
    [Tooltip("Seconds of stalking between attacks at dusk (Aggression 0).")]
    public Vector2 strikeEveryDusk = new Vector2(50f, 80f);
    [Tooltip("Seconds of stalking between attacks at full night (Aggression 1).")]
    public Vector2 strikeEveryNight = new Vector2(22f, 40f);
    [Tooltip("How far behind the player it appears for an ambush (m).")]
    [Min(3f)] public float ambushDistance = 13f;
    [Tooltip("Animator state played as it reveals itself before attacking.")]
    public string ambushState = "Roar";
    [Tooltip("Seconds it stands and roars before the fight (skipped sometimes at night).")]
    [Min(0f)] public float ambushRoarTime = 1.3f;
    public SoundEffect ambushRoar = new SoundEffect();
    [Tooltip("Longest a strike lasts before it breaks off (s).")]
    [Min(1f)] public float strikeTime = 14f;
    [Tooltip("Breaks off after landing this many hits.")]
    [Min(1)] public int hitsBeforeRetreat = 2;
    [Tooltip("Breaks off after losing this fraction of its max health in one strike.")]
    [Range(.01f, 1f)] public float retreatAfterDamage = .15f;
    [Tooltip("Shot while stalking: chance it charges straight at you instead of vanishing (more at night).")]
    [Range(0f, 1f)] public float provokeChance = .5f;

    [Header("Vanish")]
    [Tooltip("Dark smoke burst played where it vanishes or appears in view.")]
    public ParticleSystem vanishSmoke;
    [Tooltip("Seconds of flickering in and out before it's gone.")]
    [Min(0f)] public float flickerTime = .35f;

    [Header("Dread (heard only by the player)")]
    [Tooltip("2D looping low drone that swells as it gets near.")]
    public AudioSource dreadDrone;
    [Tooltip("2D looping heartbeat that kicks in when it's close or attacking.")]
    public AudioSource heartbeat;
    [Tooltip("The drone starts to swell inside this distance (m).")]
    [Min(5f)] public float dreadRange = 45f;
    [Range(0f, 1f)] public float droneVolume = .5f;
    [Range(0f, 1f)] public float heartbeatVolume = .7f;

    [Header("Debug")]
    public bool logDecisions;

    /// <summary>0 at dusk – 1 at full night. Bolder, closer and quicker to strike as it rises.</summary>
    public float Aggression { get => aggression; set => aggression = Mathf.Clamp01(value); }
    public Mode CurrentMode => mode;
    public bool IsHidden => hidden;
    /// <summary>Seconds until the next strike (while stalking).</summary>
    public float NextStrikeIn => Mathf.Max(0f, nextStrikeAt - Time.time);

    /// <summary>Makes it strike as soon as it can (testing, or story events).</summary>
    [ContextMenu("Strike Now")]
    public void StrikeNow() => nextStrikeAt = Time.time;

    private float aggression = .3f;
    private EnemyBrain brain;
    private EnemyMotor motor;
    private Creature creature;
    private CharacterController body;
    private Animator animator;
    private Renderer[] bodyRenderers;
    private Player player;
    private Transform playerRoot;
    private Camera view;
    private readonly RaycastHit[] lineHits = new RaycastHit[16];

    private Mode mode = Mode.Hidden;
    private bool hidden;
    private float modeUntil;
    private float nextStrikeAt, nextSpookAt, nextRelocateAt;
    private float seenFor;
    private Vector3 watchSpot;
    private bool hasWatchSpot;
    private int strikeHits;
    private float strikeDamage, strikeStarted;
    private Coroutine flicker, footsteps;
    private float droneLevel, beatLevel;
    private bool navMeshHere;

    // ------------------------------------------------------------------ Setup

    private void Awake()
    {
        brain = GetComponent<EnemyBrain>();
        motor = GetComponent<EnemyMotor>();
        creature = GetComponent<Creature>();
        body = GetComponent<CharacterController>();
        animator = GetComponent<Animator>();
        var found = new System.Collections.Generic.List<Renderer>();
        foreach (Renderer r in GetComponentsInChildren<Renderer>(true))
            if (r is SkinnedMeshRenderer || r is MeshRenderer) found.Add(r);
        bodyRenderers = found.ToArray();
    }

    private void OnEnable()
    {
        creature.Damaged += OnDamaged;
        creature.Died += OnDied;
    }

    private void OnDisable()
    {
        creature.Damaged -= OnDamaged;
        creature.Died -= OnDied;
        if (player != null) player.Damaged -= OnPlayerDamaged;
    }

    private void Start()
    {
        player = FindAnyObjectByType<Player>();
        if (player != null)
        {
            playerRoot = player.transform;
            player.Damaged += OnPlayerDamaged;
        }
        navMeshHere = NavMesh.SamplePosition(transform.position, out _, 200f, motor.NavFilter);
        StartDread(dreadDrone);
        StartDread(heartbeat);

        // Starts gone: it slips in from somewhere the player isn't looking.
        brain.Disengage();
        brain.enabled = false;
        SetHidden(true);
        Enter(Mode.Hidden, Random.Range(1.5f, 3f));
        ScheduleStrike();
        ScheduleSpook();
    }

    private static void StartDread(AudioSource source)
    {
        if (source == null) return;
        source.loop = true;
        source.spatialBlend = 0f;
        source.volume = 0f;
        SettingsManager.Route(source, AudioChannel.SFX);
        if (source.clip != null && !source.isPlaying) source.Play();
    }

    // ------------------------------------------------------------------ Main loop

    private void Update()
    {
        if (mode == Mode.Dead) return;
        float dt = Time.deltaTime;
        if (view == null || !view.isActiveAndEnabled) view = Camera.main;

        bool playerAlive = player != null && !player.IsDead;
        if (!playerAlive && mode != Mode.Hidden && mode != Mode.Retreating) BeginRetreat("player down");

        switch (mode)
        {
            case Mode.Hidden: UpdateHidden(playerAlive); break;
            case Mode.Stalking: UpdateStalking(dt); break;
            case Mode.Peeking: UpdatePeeking(dt); break;
            case Mode.Ambush: UpdateAmbush(); break;
            case Mode.Striking: UpdateStriking(); break;
            case Mode.Retreating: UpdateRetreating(); break;
        }

        if (playerAlive && (mode == Mode.Hidden || mode == Mode.Stalking) && Time.time >= nextSpookAt) Spook();

        // The brain steps the motor while it's fighting; otherwise we do.
        if (!brain.enabled && body.enabled) motor.Step(dt);
        UpdateDread(dt);
    }

    private void Enter(Mode next, float duration = 0f)
    {
        if (logDecisions && next != mode) Debug.Log("[Lurker " + Time.time.ToString("F1") + "s] " + mode + " -> " + next, this);
        mode = next;
        modeUntil = Time.time + duration;
        seenFor = 0f;
    }

    // ------------------------------------------------------------------ Modes

    private void UpdateHidden(bool playerAlive)
    {
        if (!playerAlive || Time.time < modeUntil) return;
        if (Time.time >= nextStrikeAt) { BeginAmbush(); return; }

        // Come back somewhere out of view and start watching.
        if (!FindWatchSpot(out Vector3 spot, outOfView: true)) { modeUntil = Time.time + 1f; return; }
        Appear(spot, inView: false);
        watchSpot = spot;
        hasWatchSpot = true;
        nextRelocateAt = Time.time + Random.Range(relocateEvery.x, relocateEvery.y);
        Enter(Mode.Stalking);
    }

    private void UpdateStalking(float dt)
    {
        Vector3 toPlayer = Flat(playerRoot.position - transform.position);
        float distance = toPlayer.magnitude;

        // Caught looking at it, or the player walked right up to it.
        if (Watched(dt, spottedTime * Mathf.Lerp(1f, .55f, aggression)) || distance < personalSpace)
        {
            if (Random.value < .15f + .3f * aggression && Time.time >= nextStrikeAt - 15f) BeginAmbush(fromHere: true);
            else Vanish(caught: true);
            return;
        }

        // Time to strike: slip out of sight first, then ambush from behind.
        if (Time.time >= nextStrikeAt) { Vanish(caught: false); modeUntil = Time.time + Random.Range(.8f, 2f); return; }

        if (Time.time >= nextRelocateAt || !hasWatchSpot || Flat(watchSpot - playerRoot.position).magnitude < personalSpace)
        {
            hasWatchSpot = FindWatchSpot(out watchSpot, outOfView: true);
            nextRelocateAt = Time.time + Random.Range(relocateEvery.x, relocateEvery.y);
        }

        float toSpot = Flat(watchSpot - transform.position).magnitude;
        if (hasWatchSpot && toSpot > 1.2f)
            motor.MoveTo(watchSpot, toSpot > 20f ? slinkSpeed : creepSpeed);
        else
        {
            motor.Stop();
            motor.Face(playerRoot.position);
        }
    }

    private void BeginPeek()
    {
        if (!FindPeekSpot(out Vector3 spot)) { SpookSound(); return; }
        if (!hidden) SetHidden(true);
        Appear(spot, inView: false); // it's at the edge of view: no flicker, it's just *there*
        motor.Halt();
        Enter(Mode.Peeking, Random.Range(peekTime.x, peekTime.y));
        PlayState("Watch", .1f);
    }

    private void UpdatePeeking(float dt)
    {
        motor.Stop();
        motor.Face(playerRoot.position);
        // Turn to look and it's gone, with a sting.
        if (Watched(dt, .3f)) { Vanish(caught: true); return; }
        if (Time.time >= modeUntil) Vanish(caught: false);
    }

    private void BeginAmbush(bool fromHere = false)
    {
        if (!fromHere)
        {
            if (!FindAmbushSpot(out Vector3 spot)) { Enter(Mode.Hidden, 1f); return; }
            if (!hidden) SetHidden(true);
            Appear(spot, inView: false);
        }
        motor.Halt();
        strikeHits = 0;
        strikeDamage = 0f;
        strikeStarted = Time.time;

        bool roar = ambushRoarTime > 0f && (fromHere || Random.value > aggression * .5f);
        PlayAtPlayer(stinger, .6f);
        if (roar)
        {
            CombatFeedback.PlayAt(ambushRoar, transform.position, .75f, 60f);
            PlayState(ambushState, .15f);
            CameraShake.Shake(transform.position, .35f, 25f);
            Enter(Mode.Ambush, ambushRoarTime);
        }
        else
        {
            CombatFeedback.PlayAt(ambushRoar, transform.position, .9f, 40f);
            Enter(Mode.Ambush, 0f);
        }
    }

    private void UpdateAmbush()
    {
        motor.Stop();
        motor.Face(playerRoot.position);
        if (Time.time < modeUntil) return;
        brain.enabled = true;
        brain.ForceEngage(playerRoot, relentless: true);
        Enter(Mode.Striking);
    }

    private void UpdateStriking()
    {
        float elapsed = Time.time - strikeStarted;
        if (strikeHits >= hitsBeforeRetreat) { BeginRetreat("landed " + strikeHits + " hits"); return; }
        if (strikeDamage >= creature.MaxHealth * retreatAfterDamage) { BeginRetreat("took " + strikeDamage.ToString("F0")); return; }
        if (elapsed > strikeTime * Mathf.Lerp(1f, 1.4f, aggression) && brain.CurrentState != EnemyBrain.State.Move)
            BeginRetreat("strike over");
    }

    private void BeginRetreat(string why)
    {
        if (logDecisions) Debug.Log("[Lurker] retreat: " + why, this);
        brain.Disengage();
        brain.enabled = false;
        if (hidden) { Enter(Mode.Hidden, Random.Range(hiddenTime.x, hiddenTime.y)); ScheduleStrike(); return; }
        Enter(Mode.Retreating, Random.Range(2f, 3.5f));
        ScheduleStrike();
    }

    private void UpdateRetreating()
    {
        if (playerRoot == null) { Vanish(caught: false); return; }
        Vector3 away = Flat(transform.position - playerRoot.position).normalized;
        if (away == Vector3.zero) away = -transform.forward;
        motor.MoveTo(transform.position + away * 12f, slinkSpeed);
        // Once out of view (or after a moment anyway) it melts away.
        if (!SeenByPlayer(Chest) || Time.time >= modeUntil) Vanish(caught: SeenByPlayer(Chest));
    }

    // ------------------------------------------------------------------ Vanishing

    private void Vanish(bool caught)
    {
        if (hidden && mode == Mode.Hidden) return;
        if (caught) PlayAtPlayer(stinger, Random.Range(.45f, .7f));
        CombatFeedback.PlayAt(vanishSound, Chest, 1f, 35f);
        if (vanishSmoke != null && !hidden)
        {
            vanishSmoke.transform.position = Chest;
            vanishSmoke.Play(true);
        }
        motor.Halt();
        if (flicker != null) StopCoroutine(flicker);
        flicker = StartCoroutine(FlickerOut());
        float gone = Random.Range(hiddenTime.x, hiddenTime.y) * Mathf.Lerp(1f, .6f, aggression);
        Enter(Mode.Hidden, gone);
        hasWatchSpot = false;
    }

    private IEnumerator FlickerOut()
    {
        // Stutters in and out a few times, like a bad signal, then it's gone.
        body.enabled = false;
        float end = Time.time + flickerTime;
        bool on = true;
        while (Time.time < end && creature.IsAlive)
        {
            on = !on;
            SetRenderers(on);
            yield return new WaitForSeconds(Random.Range(.03f, .08f));
        }
        if (creature.IsAlive) SetHidden(true);
        flicker = null;
    }

    private void Appear(Vector3 at, bool inView)
    {
        if (flicker != null) { StopCoroutine(flicker); flicker = null; }
        body.enabled = false;
        transform.position = at;
        if (playerRoot != null)
        {
            Vector3 face = Flat(playerRoot.position - at);
            if (face != Vector3.zero) transform.rotation = Quaternion.LookRotation(face);
        }
        SetHidden(false);
        motor.Halt();
        if (inView && vanishSmoke != null) { vanishSmoke.transform.position = Chest; vanishSmoke.Play(true); }
        PlayState(brainLocomotion, .05f);
    }

    private void SetHidden(bool value)
    {
        hidden = value;
        SetRenderers(!value);
        body.enabled = !value;
        if (value) motor.Halt();
    }

    private void SetRenderers(bool visible)
    {
        foreach (Renderer r in bodyRenderers) if (r != null) r.enabled = visible;
    }

    // ------------------------------------------------------------------ Spooks

    private void ScheduleSpook() =>
        nextSpookAt = Time.time + Random.Range(spookEvery.x, spookEvery.y) * Mathf.Lerp(1f, .55f, aggression);

    private void ScheduleStrike()
    {
        Vector2 dusk = strikeEveryDusk, night = strikeEveryNight;
        nextStrikeAt = Time.time + Mathf.Lerp(Random.Range(dusk.x, dusk.y), Random.Range(night.x, night.y), aggression);
    }

    private void Spook()
    {
        ScheduleSpook();
        // A peek needs it out of sight first; while it's watching visibly the other spooks play instead.
        if (Random.value < peekChance * Mathf.Lerp(.8f, 1.3f, aggression) && (hidden || !SeenByPlayer(Chest)))
        {
            BeginPeek();
            return;
        }
        SpookSound();
    }

    private void SpookSound()
    {
        Vector3 behind = BehindPlayer();
        float roll = Random.value;
        if (hidden && roll < .3f)
        {
            // Breathing right behind your head.
            PlayAt(closeBreath, view != null ? view.transform.position + behind * 1.6f : playerRoot.position + behind * 1.6f, .9f, 8f);
        }
        else if (roll < .6f)
        {
            PlayAt(twigSnap, playerRoot.position + behind * Random.Range(6f, 11f) + Side() * Random.Range(-4f, 4f), Random.Range(.85f, 1.15f), 25f);
        }
        else if (roll < .82f)
        {
            if (footsteps != null) StopCoroutine(footsteps);
            footsteps = StartCoroutine(Footsteps(behind));
        }
        else
        {
            // A howl from somewhere out there (from the Lurker itself if it's visible).
            Vector3 from = hidden ? playerRoot.position + Random.onUnitSphere.normalized * 45f : transform.position;
            from.y = playerRoot.position.y + 4f;
            PlayAt(distantHowl, from, Random.Range(.85f, 1f), 90f);
        }
    }

    private IEnumerator Footsteps(Vector3 behind)
    {
        // Heavy steps circling behind the player, getting closer, then stopping dead.
        Vector3 side = Side() * (Random.value < .5f ? -1f : 1f);
        int count = Random.Range(3, 6);
        for (int i = 0; i < count && playerRoot != null; i++)
        {
            float distance = Mathf.Lerp(15f, 8f, i / (float)Mathf.Max(1, count - 1));
            Vector3 at = playerRoot.position + behind * distance + side * Mathf.Lerp(5f, 0f, i / (float)count);
            PlayAt(footstep, at, .8f, 30f);
            yield return new WaitForSeconds(Random.Range(.42f, .55f));
        }
        footsteps = null;
    }

    // ------------------------------------------------------------------ Being seen

    private Vector3 Chest => transform.position + Vector3.up * (body != null ? body.height * transform.lossyScale.y * .65f : 1.8f);

    /// <summary>Accumulates time spent in the player's view; true once that passes <paramref name="limit"/>.</summary>
    private bool Watched(float dt, float limit)
    {
        if (hidden) { seenFor = 0f; return false; }
        if (SeenByPlayer(Chest, out float centred))
            seenFor += dt * Mathf.Lerp(.5f, 1.4f, centred); // dead centre counts more than the corner of the eye
        else
            seenFor = Mathf.Max(0f, seenFor - dt * .5f);
        return seenFor >= limit;
    }

    private bool SeenByPlayer(Vector3 point) => SeenByPlayer(point, out _);

    /// <param name="centred">1 at the middle of the screen, 0 at its edge.</param>
    private bool SeenByPlayer(Vector3 point, out float centred, float margin = 0f)
    {
        centred = 0f;
        if (view == null) return false;
        Vector3 eye = view.transform.position;
        if ((point - eye).sqrMagnitude > visibilityRange * visibilityRange) return false;
        Vector3 vp = view.WorldToViewportPoint(point);
        if (vp.z <= 0f || vp.x < -margin || vp.x > 1f + margin || vp.y < -margin || vp.y > 1f + margin) return false;
        if (!ClearLine(eye, point)) return false;
        centred = 1f - Mathf.Clamp01(new Vector2(vp.x - .5f, vp.y - .5f).magnitude * 2f);
        return true;
    }

    /// <summary>Nothing solid between the two points, ignoring the Lurker and the player.</summary>
    private bool ClearLine(Vector3 from, Vector3 to)
    {
        Vector3 d = to - from;
        int count = Physics.RaycastNonAlloc(from, d.normalized, lineHits, d.magnitude, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < count; i++)
        {
            Transform t = lineHits[i].transform;
            if (t.IsChildOf(transform) || (playerRoot != null && t.IsChildOf(playerRoot))) continue;
            return false;
        }
        return true;
    }

    // ------------------------------------------------------------------ Picking places

    private bool FindWatchSpot(out Vector3 spot, bool outOfView)
    {
        float shrink = Mathf.Lerp(1f, .68f, aggression);
        Vector2 range = watchDistance * shrink;
        Vector3 back = BehindPlayer();
        for (int i = 0; i < 30; i++)
        {
            // Mostly behind and to the sides of where the player is looking.
            float angle = Random.Range(-120f, 120f) * (i < 15 ? .8f : 1.5f);
            Vector3 dir = Quaternion.Euler(0f, angle, 0f) * back;
            if (!OnGround(playerRoot.position + dir * Random.Range(range.x, range.y), out spot)) continue;
            if (outOfView && SeenByPlayer(spot + Vector3.up * 1.8f, out _, .2f)) continue;
            return true;
        }
        spot = default;
        return false;
    }

    private bool FindPeekSpot(out Vector3 spot)
    {
        spot = default;
        if (view == null) return false;
        for (int i = 0; i < 24; i++)
        {
            // Just inside the edge of the screen, far enough to be a shape, not a face.
            float x = Random.value < .5f ? Random.Range(.04f, .16f) : Random.Range(.84f, .96f);
            Ray ray = view.ViewportPointToRay(new Vector3(x, .45f, 0f));
            Vector3 dir = Flat(ray.direction).normalized;
            if (!OnGround(playerRoot.position + dir * Random.Range(22f, 34f) * Mathf.Lerp(1f, .75f, aggression), out spot)) continue;
            if (SeenByPlayer(spot + Vector3.up * 1.8f, out float centred) && centred < .5f) return true;
        }
        return false;
    }

    private bool FindAmbushSpot(out Vector3 spot)
    {
        Vector3 back = BehindPlayer();
        for (int i = 0; i < 30; i++)
        {
            Vector3 dir = Quaternion.Euler(0f, Random.Range(-60f, 60f) * (i < 15 ? 1f : 2f), 0f) * back;
            if (!OnGround(playerRoot.position + dir * ambushDistance * Random.Range(.85f, 1.2f), out spot)) continue;
            if (SeenByPlayer(spot + Vector3.up * 1.8f, out _, .1f)) continue;
            // It has to be able to reach the player from there.
            if (!Reachable(spot)) continue;
            return true;
        }
        spot = default;
        return false;
    }

    private bool OnGround(Vector3 point, out Vector3 ground)
    {
        NavMeshQueryFilter filter = motor.NavFilter;
        if (NavMesh.SamplePosition(point, out NavMeshHit hit, 4f, filter)) { ground = hit.position; return true; }
        if (Physics.Raycast(point + Vector3.up * 30f, Vector3.down, out RaycastHit floor, 80f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) &&
            floor.normal.y > .7f && !floor.transform.IsChildOf(transform))
        {
            ground = floor.point;
            return !navMeshHere; // only trust raw ground in scenes without a NavMesh
        }
        ground = default;
        return false;
    }

    private bool Reachable(Vector3 from)
    {
        NavMeshQueryFilter filter = motor.NavFilter;
        if (!NavMesh.SamplePosition(playerRoot.position, out NavMeshHit to, 4f, filter)) return true; // no NavMesh: assume so
        var path = new NavMeshPath();
        return NavMesh.CalculatePath(from, to.position, filter, path) && path.status == NavMeshPathStatus.PathComplete;
    }

    private Vector3 BehindPlayer()
    {
        Vector3 forward = view != null ? view.transform.forward : playerRoot.forward;
        Vector3 back = -Flat(forward).normalized;
        return back == Vector3.zero ? -playerRoot.forward : back;
    }

    private Vector3 Side()
    {
        Vector3 forward = view != null ? view.transform.forward : playerRoot.forward;
        return Vector3.Cross(Vector3.up, Flat(forward).normalized);
    }

    private static Vector3 Flat(Vector3 v) => new Vector3(v.x, 0f, v.z);

    // ------------------------------------------------------------------ Reactions

    private void OnDamaged(Creature _, DamageInfo info)
    {
        if (!creature.IsAlive) return;
        switch (mode)
        {
            case Mode.Striking:
            case Mode.Ambush:
                strikeDamage += info.Amount;
                break;
            case Mode.Stalking:
            case Mode.Peeking:
                // Shoot at it and it either comes for you or it's gone.
                if (Random.value < provokeChance * Mathf.Lerp(.7f, 1.3f, aggression)) BeginAmbush(fromHere: true);
                else Vanish(caught: true);
                break;
        }
    }

    private void OnPlayerDamaged(DamageInfo info)
    {
        if (info.Source == gameObject && mode == Mode.Striking) strikeHits++;
    }

    private void OnDied(Creature _)
    {
        mode = Mode.Dead;
        if (flicker != null) { StopCoroutine(flicker); flicker = null; }
        if (footsteps != null) { StopCoroutine(footsteps); footsteps = null; }
        SetRenderers(true);
        PlayAtPlayer(stinger, .5f);
    }

    // ------------------------------------------------------------------ Dread

    private void UpdateDread(float dt)
    {
        float drone = 0f, beat = 0f;
        if (mode != Mode.Dead && playerRoot != null && player != null && !player.IsDead)
        {
            float distance = Vector3.Distance(transform.position, playerRoot.position);
            float near = 1f - Mathf.Clamp01(distance / dreadRange);
            // Always a faint unease while it's out there; it swells as it gets close, and peaks in a fight.
            drone = Mathf.Max(.18f, near);
            beat = Mathf.Clamp01((near - .35f) / .5f);
            if (mode == Mode.Ambush || mode == Mode.Striking) { drone = 1f; beat = 1f; }
            else if (!hidden && seenFor > 0f) drone = Mathf.Max(drone, .7f);
        }
        droneLevel = Mathf.MoveTowards(droneLevel, drone, dt * (drone > droneLevel ? .8f : .25f));
        beatLevel = Mathf.MoveTowards(beatLevel, beat, dt * (beat > beatLevel ? 1.2f : .3f));
        if (dreadDrone != null) dreadDrone.volume = droneLevel * droneVolume;
        if (heartbeat != null)
        {
            heartbeat.volume = beatLevel * heartbeatVolume;
            heartbeat.pitch = 1f + beatLevel * .35f;
        }
    }

    // ------------------------------------------------------------------ Helpers

    private const string brainLocomotion = "Movement";

    private void PlayState(string state, float fade)
    {
        if (animator == null || string.IsNullOrEmpty(state)) return;
        int hash = Animator.StringToHash(state);
        if (animator.HasState(0, hash)) animator.CrossFadeInFixedTime(hash, fade, 0);
    }

    private static void PlayAt(SoundEffect sound, Vector3 at, float pitch, float range) =>
        CombatFeedback.PlayAt(sound, at, pitch, range);

    /// <summary>Plays a sound right at the player's ears (stingers): positioned on the camera so it isn't panned.</summary>
    private void PlayAtPlayer(SoundEffect sound, float volumeScale)
    {
        if (sound == null || !sound.HasClip) return;
        Vector3 at = view != null ? view.transform.position : playerRoot != null ? playerRoot.position : transform.position;
        float keep = sound.volume;
        sound.volume = keep * volumeScale;
        CombatFeedback.PlayAt(sound, at, 1f, 20f);
        sound.volume = keep;
    }
}
