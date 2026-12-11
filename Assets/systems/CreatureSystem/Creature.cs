using System;
using System.Collections;
using UnityEngine;

public class Creature : MonoBehaviour, IDamageable
{
    public CreatureData creatureData;
    [Tooltip("Body item for this creature when it differs from its Creature Data's (e.g. two monsters sharing one data asset). Empty = use the data's.")]
    public CreatureBodyItem bodyItem;

    [Tooltip("Testing: always apply this secret (index into Creature Data > Secrets). -1 = roll normally.")]
    public int forceSecretIndex = -1;

    /// <summary>Set while a dropped body item spawns its creature, so it starts dead instead of alive.</summary>
    public static bool SpawningBody { get; set; }
    /// <summary>Set while a saved creature is respawned: the secret it had (-1 none) instead of a fresh roll.</summary>
    public static int RestoringSecret { get; set; } = NoRestore;
    public const int NoRestore = int.MinValue;
    /// <summary>Index of <see cref="ActiveSecret"/> in its CreatureData's secrets, or -1.</summary>
    public int SecretIndex => ActiveSecret != null && creatureData != null ? System.Array.IndexOf(creatureData.secrets, ActiveSecret) : -1;

    public CreatureAudio Sounds { get; private set; }
    /// <summary>The secret rolled at spawn, or null.</summary>
    public CreatureSecret ActiveSecret { get; private set; }
    public float CurrentHealth => currentHealth;
    public float MaxHealth { get; private set; }
    public float HealthFraction => MaxHealth > 0f ? currentHealth / MaxHealth : 0f;
    public bool IsAlive => creatureData != null && currentHealth > 0f && !IsBody;
    /// <summary>True once this creature is a ragdoll body (killed, or dropped from the hotbar).</summary>
    public bool IsBody { get; private set; }
    /// <summary>What the player carries after picking this body up.</summary>
    public CreatureBodyItem BodyItem =>
        ActiveSecret?.bodyItem != null ? ActiveSecret.bodyItem : bodyItem != null ? bodyItem : creatureData != null ? creatureData.bodyItem : null;
    /// <summary>The variant's size (1 = normal).</summary>
    public float SizeMultiplier => ActiveSecret != null ? ActiveSecret.sizeMultiplier : 1f;
    /// <summary>Bite/kick damage: the variant's when it sets one, otherwise the species'.</summary>
    public float MeleeDamage => ActiveSecret != null && ActiveSecret.meleeDamage > 0f ? ActiveSecret.meleeDamage : creatureData != null ? creatureData.damage : 0f;
    /// <summary>Species temperament, or the secret's when one is active.</summary>
    public CreatureTemperament Temperament =>
        ActiveSecret != null ? ActiveSecret.temperament : creatureData != null ? creatureData.temperament : CreatureTemperament.Passive;

    /// <summary>Raised after health is reduced (also on the killing blow, before Died).</summary>
    public event Action<Creature, DamageInfo> Damaged;
    public event Action<Creature> Died;

    private float currentHealth;
    private Vector3 lastHitDirection;
    private float lastHitAmount;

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

        if (SpawningBody)
        {
            MaxHealth = creatureData.maxHealth;
            return; // a dropped body: no secret roll, no health; BecomeBody follows right away (its body item applies any variant look)
        }

        RollSecret();
        MaxHealth = creatureData.maxHealth * (ActiveSecret != null ? ActiveSecret.healthMultiplier : 1f);
        currentHealth = MaxHealth;
    }

    void Start()
    {
        if (creatureData == null || IsBody) return;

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

        if (ActiveSecret != null && !Mathf.Approximately(ActiveSecret.speedMultiplier, 1f))
        {
            if (TryGetComponent(out ithappy.Animals_FREE.CreatureMover mover)) mover.SetSpeedMultiplier(ActiveSecret.speedMultiplier);
            // legs keep pace with the ground: a big animal strides slower, a fast one quicker
            if (TryGetComponent(out Animator animator)) animator.speed = Mathf.Clamp(ActiveSecret.speedMultiplier / Mathf.Sqrt(SizeMultiplier), .5f, 2f);
        }

    }

    private void RollSecret()
    {
        CreatureSecret[] secrets = creatureData.secrets;
        if (secrets == null || secrets.Length == 0) return;

        if (RestoringSecret != NoRestore)
        {
            if (RestoringSecret >= 0 && RestoringSecret < secrets.Length) ActiveSecret = secrets[RestoringSecret];
        }
        else if (forceSecretIndex >= 0 && forceSecretIndex < secrets.Length)
            ActiveSecret = secrets[forceSecretIndex];
        else
            foreach (CreatureSecret secret in secrets)
                if (secret != null && UnityEngine.Random.value < secret.chance * BloodMoon.SecretChance) { ActiveSecret = secret; break; }

        if (ActiveSecret == null) return;
        // looks first, so a carried gun keeps its own
        CreatureVariantLook.Apply(gameObject, ActiveSecret, scale: true);
        if (ActiveSecret.aura != CreatureAura.None || ActiveSecret.glowLight || ActiveSecret.regeneration > 0f ||
            ActiveSecret.blinkChance > 0f || ActiveSecret.explodesOnDeath || ActiveSecret.bodyItem != null)
            gameObject.AddComponent<CreatureVariantAbilities>().Setup(this, ActiveSecret);
        if (ActiveSecret.weapon != null)
            gameObject.AddComponent<ArmedCreature>().Setup(ActiveSecret);
    }

    /// <summary>Sets health straight to a saved value (loading a game).</summary>
    public void RestoreHealth(float health)
    {
        if (IsAlive) currentHealth = Mathf.Clamp(health, 1f, MaxHealth);
    }

    /// <summary>Restores health (never past the maximum). Does nothing to a dead creature.</summary>
    public void Heal(float amount)
    {
        if (!IsAlive || amount <= 0f) return;
        currentHealth = Mathf.Min(MaxHealth, currentHealth + amount);
    }

    public void ApplyDamage(in DamageInfo info) => TakeDamage(info.Amount, info.Direction, info.Source);

    public void TakeDamage(float damage, Vector3 damageDirection) => TakeDamage(damage, damageDirection, null);

    /// <param name="source">Who dealt the damage. Null is treated as the player by animal AI.</param>
    public void TakeDamage(float damage, Vector3 damageDirection, GameObject source)
    {
        if (creatureData == null || currentHealth <= 0)
            return;

        float actualDamage = Mathf.Max(
            damage - creatureData.defense - (ActiveSecret != null ? ActiveSecret.defenseBonus : 0f),
            0f
        );

        currentHealth -= actualDamage;
        currentHealth = Mathf.Max(currentHealth, 0f);
        lastHitDirection = damageDirection;
        lastHitAmount = damage;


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

        Died?.Invoke(this);
        if (Sounds != null) Sounds.Die();
        if (TryGetComponent(out ArmedCreature armed)) armed.DropWeapon();

        // Knocked along the killing blow: harder hits throw the body further.
        Vector3 push = Vector3.ProjectOnPlane(lastHitDirection, Vector3.up);
        if (push.sqrMagnitude < .001f) push = -transform.forward;
        float speed = Mathf.Clamp(1.5f + lastHitAmount * .06f, 1.5f, 7f);
        BecomeBody(push.normalized * speed + Vector3.up * 1.2f, poseFirst: false);
    }

    /// <summary>
    /// Turns this creature into a ragdoll body the player can pick up: its AI, animation and movement stop and its
    /// skeleton goes limp. Used on death, and when a carried body is dropped (<paramref name="poseFirst"/> puts the
    /// skeleton in its idle pose before it goes limp, since a freshly spawned body was never animated).
    /// </summary>
    public void BecomeBody(Vector3 velocity, bool poseFirst)
    {
        if (IsBody) return;
        IsBody = true;
        currentHealth = 0f;

        if (flashCoroutine != null) StopCoroutine(flashCoroutine);
        if (renderers != null)
            foreach (var r in renderers) if (r != null) r.SetPropertyBlock(null);

        foreach (var animator in GetComponentsInChildren<Animator>(true))
        {
            if (poseFirst && animator.enabled && animator.runtimeAnimatorController != null) animator.Update(0f);
            animator.enabled = false;
        }
        foreach (var behaviour in GetComponentsInChildren<MonoBehaviour>(true))
            if (behaviour != this) behaviour.enabled = false;
        if (TryGetComponent(out CharacterController controller)) controller.enabled = false;

        var parts = CreatureRagdoll.Activate(gameObject, velocity);
        var body = gameObject.AddComponent<CreatureBody>();
        body.Setup(BodyItem, parts);
        if (BodyItem == null)
            Debug.LogWarning(name + " has no body item (set Creature Data ▸ Body Item), so its body can't be picked up.", this);
    }
}
