using UnityEngine;

/// <summary>
/// Now and then plays an extra idle animation (a horse grazing, a tiger stretching) while the animal stands
/// still and is calm. The clip is a state on the Animator's base layer, next to the walk/run blend tree; this
/// script cross-fades into it and back, so the state needs no transitions.
/// </summary>
[RequireComponent(typeof(Animator))]
public sealed class CreatureIdleVariant : MonoBehaviour
{
    [Tooltip("Animator state to play, on the base layer of the controller (e.g. Graze).")]
    [SerializeField] private string stateName = "Graze";
    [Tooltip("Seconds the animal must have stood still before the variant can start.")]
    [Min(0f)] [SerializeField] private float minStillTime = 1f;
    [Tooltip("Chance per second of starting it once the animal has stood still long enough.")]
    [Range(0f, 1f)] [SerializeField] private float chancePerSecond = .35f;
    [Tooltip("How long it plays (random between x and y). The clip loops if this is longer than the clip.")]
    [SerializeField] private Vector2 playTime = new Vector2(4f, 9f);
    [Min(0f)] [SerializeField] private float fadeTime = .35f;

    private static readonly int VertHash = Animator.StringToHash("Vert");

    private Animator animator;
    private CreatureAI brain;
    private int variantHash;
    private int baseHash;
    private bool playing;
    private float stillSince;
    private float endAt;

    /// <summary>True while the variant is playing.</summary>
    public bool IsPlaying => playing;

    private void Awake()
    {
        animator = GetComponent<Animator>();
        brain = GetComponent<CreatureAI>();
        variantHash = Animator.StringToHash(stateName);
    }

    private void Start()
    {
        if (animator.runtimeAnimatorController == null || !animator.HasState(0, variantHash))
        {
            Debug.LogWarning($"{name}: Animator has no '{stateName}' state on its base layer; idle variant disabled.", this);
            enabled = false;
            return;
        }
        baseHash = animator.GetCurrentAnimatorStateInfo(0).shortNameHash;
        stillSince = Time.time;
    }

    private void OnDisable() => playing = false;

    private void Update()
    {
        if (!animator.isActiveAndEnabled) return;
        // CreatureMover eases Vert toward 0 in fixed steps, so a standing animal jitters around 0 by roughly
        // 4.5 x deltaTime (0.15 at 30 fps). The AI's Idle state is the real "standing" signal; the loose Vert
        // check only waits for the walk to wind down.
        bool calm = brain == null || brain.CurrentState == CreatureAI.State.Idle;
        bool still = calm && animator.GetFloat(VertHash) < .3f;

        if (playing)
        {
            if (!still || Time.time >= endAt) Stop();
            return;
        }

        if (!still) { stillSince = Time.time; return; }
        if (Time.time - stillSince < minStillTime || Random.value > chancePerSecond * Time.deltaTime) return;

        playing = true;
        endAt = Time.time + Random.Range(playTime.x, Mathf.Max(playTime.x, playTime.y));
        animator.CrossFadeInFixedTime(variantHash, fadeTime, 0);
    }

    private void Stop()
    {
        playing = false;
        stillSince = Time.time;
        animator.CrossFadeInFixedTime(baseHash, fadeTime, 0);
    }
}
