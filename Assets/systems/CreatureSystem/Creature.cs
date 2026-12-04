using System;
using System.Collections;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;

public class Creature : MonoBehaviour, IDamageable
{
    public CreatureData creatureData;
    [Tooltip("Optional death animation, played on the model's own Animator while the body tips over. " +
             "Works with the monsters' generic clips (e.g. Monster38_Die01).")]
    public AnimationClip deathClip;
    private PlayableGraph deathGraph;

    [Tooltip("Testing: always apply this secret (index into Creature Data > Secrets). -1 = roll normally.")]
    public int forceSecretIndex = -1;

    public CreatureAudio Sounds { get; private set; }
    /// <summary>The secret rolled at spawn, or null.</summary>
    public CreatureSecret ActiveSecret { get; private set; }
    public float CurrentHealth => currentHealth;
    public float MaxHealth { get; private set; }
    public float HealthFraction => MaxHealth > 0f ? currentHealth / MaxHealth : 0f;
    public bool IsAlive => creatureData != null && currentHealth > 0f;
    /// <summary>Seconds the body stays after death before it's removed (set by EnemyBrain for its own death).</summary>
    public float CorpseDuration { get; set; }
    /// <summary>
    /// True when Creature plays the death itself (death clip + fall). False when an EnemyBrain without a death
    /// clip handles it (its stagger pose + sink).
    /// </summary>
    public bool PlaysOwnDeath => deathClip != null || GetComponent<EnemyBrain>() == null;
    /// <summary>Species temperament, or the secret's when one is active.</summary>
    public CreatureTemperament Temperament =>
        ActiveSecret != null ? ActiveSecret.temperament : creatureData != null ? creatureData.temperament : CreatureTemperament.Passive;

    /// <summary>Raised after health is reduced (also on the killing blow, before Died).</summary>
    public event Action<Creature, DamageInfo> Damaged;
    public event Action<Creature> Died;

    private float currentHealth;

    // Damage flash uses a property block instead of renderer.material, which would copy every material of every
    // creature at spawn (extra memory, and the copies can't batch with the originals).
    private static readonly int ColorId = Shader.PropertyToID("_Color");
    private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
    private static MaterialPropertyBlock flashBlock;
    private Renderer[] renderers;

    private Coroutine flashCoroutine;

    void Awake()
    {
        if (creatureData == null)
        {
            Debug.LogWarning("Creature Data is missing on " + name + "!", this);
            return;
        }

        RollSecret();
        MaxHealth = creatureData.maxHealth * (ActiveSecret != null ? ActiveSecret.healthMultiplier : 1f);
        currentHealth = MaxHealth;
    }

    void Start()
    {
        if (creatureData == null) return;

        if (creatureData.call != null)
        {
            // Reuse an existing one: a copy of a live creature (e.g. from a spawner) already carries it.
            Sounds = GetComponent<CreatureAudio>();
            if (Sounds == null) Sounds = gameObject.AddComponent<CreatureAudio>();
            Sounds.Initialize(creatureData);
        }

        // Only the body: not telegraph lines, particles or a carried gun added later.
        var bodies = new System.Collections.Generic.List<Renderer>();
        foreach (Renderer candidate in GetComponentsInChildren<Renderer>())
            if (candidate is SkinnedMeshRenderer || candidate is MeshRenderer) bodies.Add(candidate);
        renderers = bodies.ToArray();

        Debug.Log(
            creatureData.creatureName +
            (ActiveSecret != null ? " [" + ActiveSecret.label + "]" : "") +
            " spawned with " +
            currentHealth +
            " health."
        );
    }

    private void RollSecret()
    {
        CreatureSecret[] secrets = creatureData.secrets;
        if (secrets == null || secrets.Length == 0) return;

        if (forceSecretIndex >= 0 && forceSecretIndex < secrets.Length)
            ActiveSecret = secrets[forceSecretIndex];
        else
            foreach (CreatureSecret secret in secrets)
                if (secret != null && UnityEngine.Random.value < secret.chance) { ActiveSecret = secret; break; }

        if (ActiveSecret != null && ActiveSecret.weapon != null)
            gameObject.AddComponent<ArmedCreature>().Setup(ActiveSecret);
    }

    public void ApplyDamage(in DamageInfo info) => TakeDamage(info.Amount, info.Direction, info.Source);

    public void TakeDamage(float damage, Vector3 damageDirection) => TakeDamage(damage, damageDirection, null);

    /// <param name="source">Who dealt the damage. Null is treated as the player by animal AI.</param>
    public void TakeDamage(float damage, Vector3 damageDirection, GameObject source)
    {
        if (creatureData == null || currentHealth <= 0)
            return;

        float actualDamage = Mathf.Max(
            damage - creatureData.defense,
            0f
        );

        currentHealth -= actualDamage;
        MonsterAI monsterAI = GetComponent<MonsterAI>();
        if (monsterAI != null)
        {
            monsterAI.Provoke();
        }
        if (currentHealth > 0f && actualDamage > 0f && TryGetComponent(out BossAI boss)) boss.AlertToHit();
        currentHealth = Mathf.Max(currentHealth, 0f);

        Debug.Log(
            creatureData.creatureName +
            " took " +
            actualDamage +
            " damage. Health: " +
            currentHealth +
            "/" +
            MaxHealth
        );

        if (renderers != null)
        {
            if (flashCoroutine != null)
                StopCoroutine(flashCoroutine);

            flashCoroutine = StartCoroutine(DamageFlash());
        }

        // CreatureAI listens here and decides whether to flee or fight back.
        Damaged?.Invoke(this, new DamageInfo(actualDamage, damageDirection, source));

        if (currentHealth <= 0)
        {
            Die();
        }
        else if (actualDamage > 0f && Sounds != null)
        {
            Sounds.Signal(creatureData.hurt);
        }
    }

    IEnumerator DamageFlash()
    {
        if (flashBlock == null) flashBlock = new MaterialPropertyBlock();
        flashBlock.Clear();
        flashBlock.SetColor(ColorId, creatureData.damageFlashColor);
        flashBlock.SetColor(BaseColorId, creatureData.damageFlashColor);
        for (int i = 0; i < renderers.Length; i++)
        {
            if (renderers[i] != null) renderers[i].SetPropertyBlock(flashBlock);
        }

        yield return new WaitForSeconds(
            creatureData.damageFlashDuration
        );

        // Clearing the block puts the shared materials' own colours back.
        for (int i = 0; i < renderers.Length; i++)
        {
            if (renderers[i] != null) renderers[i].SetPropertyBlock(null);
        }

        flashCoroutine = null;
    }

    void Die()
    {
        Debug.Log(creatureData.creatureName + " died!");

        Died?.Invoke(this);
        if (Sounds != null) Sounds.Die();
        if (TryGetComponent(out ArmedCreature armed)) armed.DropWeapon();
        if (creatureData.meatDrop != null && creatureData.lootAmount > 0)
        {
            Vector3 position = transform.position;
            var terrain = Terrain.activeTerrain;
            if (terrain != null) position.y = terrain.transform.position.y + terrain.SampleHeight(position);
            var drop = Instantiate(creatureData.meatDrop, position, transform.rotation);
            drop.SetYield(creatureData.lootAmount);
        }

        if (!PlaysOwnDeath)
        {
            Destroy(gameObject, CorpseDuration); // EnemyBrain animates and sinks the body itself
            return;
        }

        foreach (var behaviour in GetComponentsInChildren<MonoBehaviour>())
        {
            if (behaviour != this) behaviour.enabled = false;
        }
        foreach (var collider in GetComponentsInChildren<Collider>()) collider.enabled = false;
        StartCoroutine(Fall());
    }

    private IEnumerator Fall()
    {
        var skin = GetComponentInChildren<SkinnedMeshRenderer>();
        var animator = skin != null && skin.rootBone != null ? skin.rootBone.GetComponentInParent<Animator>() : null;
        // Imported island monsters have an outer gameplay Animator and an inner model rig.
        // The death clip paths start at the model, so give only that Animator the pose.
        foreach (var other in GetComponentsInChildren<Animator>())
            if (other != animator || deathClip == null) other.enabled = false;
        float duration = .8f;
        if (animator != null && deathClip != null)
        {
            animator.applyRootMotion = false;
            deathGraph = PlayableGraph.Create("Creature death");
            deathGraph.SetTimeUpdateMode(DirectorUpdateMode.GameTime);
            var clip = AnimationClipPlayable.Create(deathGraph, deathClip);
            var output = AnimationPlayableOutput.Create(deathGraph, "Death", animator);
            output.SetSourcePlayable(clip);
            duration = Mathf.Clamp(deathClip.length, .52f, 1.15f);
            clip.SetSpeed(deathClip.length / duration);
            deathGraph.Play();
        }
        // Tip around the grounded root immediately, including clips with a long upright lead-in.
        var upright = transform.rotation;
        var fallen = upright * Quaternion.Euler(4f, 0f, 82f);
        for (float t = 0f; t < .45f; t += Time.deltaTime)
        {
            transform.rotation = Quaternion.Slerp(upright, fallen, Mathf.SmoothStep(0f, 1f, t / .45f));
            yield return null;
        }
        transform.rotation = fallen;
        yield return new WaitForSeconds(duration - .45f);
        Destroy(gameObject);
    }

    private void OnDestroy()
    {
        if (deathGraph.IsValid()) deathGraph.Destroy();
    }
}
