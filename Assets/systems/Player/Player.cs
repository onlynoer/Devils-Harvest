using System;
using System.Collections;
using UnityEngine;

public class Player : MonoBehaviour, IDamageable
{
    public PlayerData playerData;

    [Header("Regeneration")]
    [Tooltip("Seconds without taking damage before health starts coming back.")]
    [Min(0f)] public float regenDelay = 7f;
    [Tooltip("Health regained per second once regeneration starts (it eases in over the first couple of seconds).")]
    [Min(0f)] public float regenPerSecond = 3f;

    [Header("Death & Respawn")]
    [Tooltip("Seconds the fall to the ground takes (the screen darkens at the edges).")]
    [Min(.3f)] public float collapseTime = 1.6f;
    [Tooltip("Seconds in the dark, showing what killed you. You are moved back while it's dark.")]
    [Min(.2f)] public float darkTime = 4f;
    [Tooltip("Seconds to wake up: the eyes flutter open and you get back on your feet. You can't be hurt until it ends.")]
    [Min(.3f)] public float wakeTime = 3.6f;

    private float currentHealth;
    private bool isDead;
    private Pose arrival;
    private bool resumeWeapons, resumeLook;
    private FirstPersonLook look;
    private float deathTime;
    private Vector3 eyeAtDeath;
    private GameObject lastHurtBy;
    private float lastHurtByTime = -99f;
    private RespawnScreen screen;
    public float CurrentHealth => currentHealth;
    public float MaxHealth => playerData != null ? playerData.maxHealth : 0f;
    public bool IsDead => isDead;
    /// <summary>Dead but already back at the checkpoint with full health, getting up (can't be hurt or targeted yet).</summary>
    public bool IsWaking { get; private set; }
    public bool IsAlive => !isDead && playerData != null;
    /// <summary>Time.time of the last hit that took health (-1 if never hit).</summary>
    public float LastHurtTime { get; private set; } = -1f;
    /// <summary>True while health is coming back on its own.</summary>
    public bool IsRegenerating => IsAlive && currentHealth < MaxHealth && regenPerSecond > 0f &&
                                  (RegenBoost > 1.001f || Time.time - LastHurtTime >= regenDelay);

    private PlayerPowerups powerups;
    /// <summary>Regeneration speed multiplier from powerups (e.g. a Healing Draught). 1 = normal.</summary>
    public float RegenBoost
    {
        get
        {
            if (powerups == null) powerups = GetComponent<PlayerPowerups>();
            return powerups != null ? powerups.GetMultiplier(PowerupStat.HealthRegen) : 1f;
        }
    }

    /// <summary>
    /// Raised whenever the player loses health: amount after defense, the direction the hit travelled
    /// (zero if unknown) and who dealt it (null if unknown). Hook screen effects (hit kick, blood overlay) here.
    /// </summary>
    public event Action<DamageInfo> Damaged;

    public void ApplyDamage(in DamageInfo info) => TakeDamage(info.Amount, info.Direction, info.Source);

    public void TakeDamage(float damage) => TakeDamage(damage, Vector3.zero, null);

    void Start()
    {
        look = GetComponentInChildren<FirstPersonLook>();
        arrival = new Pose(transform.position, transform.rotation);
        if (look != null) eyeAtDeath = look.transform.localPosition; // where the eyes sit when standing
        if (playerData == null)
        {
            Debug.LogWarning("Player Data is missing!");
            return;
        }

        currentHealth = playerData.maxHealth;

    }

    public void TakeDamage(float damage, Vector3 direction, GameObject source)
    {
        if (isDead || playerData == null)
        {
            return;
        }

        Hurt(Mathf.Max(damage - playerData.defense, 0f), direction, source);
    }

    /// <summary>Damage that goes straight through defense (poison, sickness): it isn't a blow armour can soften.</summary>
    public void TakeDamageIgnoringDefense(float damage, GameObject source)
    {
        if (isDead || playerData == null) return;
        Hurt(Mathf.Max(damage, 0f), Vector3.zero, source);
    }

    private void Hurt(float actualDamage, Vector3 direction, GameObject source)
    {
        currentHealth = Mathf.Max(currentHealth - actualDamage, 0f);
        if (actualDamage > 0f) LastHurtTime = Time.time;
        if (actualDamage > 0f && source != null) { lastHurtBy = source; lastHurtByTime = Time.time; }


        if (actualDamage > 0f) Damaged?.Invoke(new DamageInfo(actualDamage, direction, source));

        if (currentHealth <= 0)
        {
            KillAndRecover(null, CauseFrom(source));
        }
    }

    /// <summary>"by a Chicken", "in the lava"... from what dealt the killing blow (or recently hurt you).</summary>
    private string CauseFrom(GameObject source)
    {
        if (source == null && Time.time - lastHurtByTime < 4f) source = lastHurtBy;
        if (source == null) return null;
        if (source.GetComponentInParent<LavaZone>() != null) return "the lava took you";
        if (source.GetComponentInParent<PoisonPool>() != null) return "the poison got you";
        if (source == gameObject) return "by your own hand";
        var creature = source.GetComponentInParent<Creature>();
        if (creature != null && creature.creatureData != null && !string.IsNullOrEmpty(creature.creatureData.creatureName))
            return "by " + Article(creature.creatureData.creatureName);
        if (source.GetComponentInParent<RocketProjectile>() != null || source.GetComponentInParent<DynamiteCharge>() != null)
            return "by your own explosives";
        return null;
    }

    private static string Article(string name)
    {
        if (name.StartsWith("The ", StringComparison.OrdinalIgnoreCase)) return name;
        return ("aeiouAEIOU".IndexOf(name[0]) >= 0 ? "an " : "a ") + name;
    }

    /// <summary>Sets health straight to a saved value (loading a game).</summary>
    public void RestoreHealth(float health)
    {
        if (IsAlive) currentHealth = Mathf.Clamp(health, 1f, MaxHealth);
    }

    /// <summary>Restores health (capped at max). Ignored while dead.</summary>
    public void Heal(float amount)
    {
        if (isDead || playerData == null || amount <= 0f) return;
        currentHealth = Mathf.Min(currentHealth + amount, MaxHealth);
    }

    private void Update()
    {
        if (!IsRegenerating) return;
        float boost = RegenBoost;
        // Boosted regeneration runs at full speed straight away; normal regeneration eases in after the delay.
        float ease = boost > 1.001f ? 1f : Mathf.Clamp01((Time.time - LastHurtTime - regenDelay) / 2f);
        Heal(regenPerSecond * boost * ease * Time.deltaTime);
    }

    public void Kill()
    {
        if (isDead)
        {
            return;
        }

        currentHealth = 0f;
        Die();
    }

    /// <summary>Kills the player and plays the fall / wake-up sequence, bringing them back at
    /// <paramref name="checkpoint"/> (or where they arrived in the scene). <paramref name="cause"/> is the line
    /// under "Slain" (e.g. "the sea took you"); null picks one from whatever last hurt them.</summary>
    public void KillAndRecover(Transform checkpoint = null, string cause = null)
    {
        if (isDead || playerData == null) return;
        if (cause == null) cause = CauseFrom(null) ?? "you fell";
        Kill();
        StartCoroutine(Recover(checkpoint, cause));
    }

    private IEnumerator Recover(Transform checkpoint, string cause)
    {
        if (screen == null && !TryGetComponent(out screen)) screen = gameObject.AddComponent<RespawnScreen>();
        screen.Play("Slain", cause, collapseTime, darkTime, wakeTime);

        Transform view = look != null ? look.transform : null;
        var hidden = HideViewModel(view);
        float side = UnityEngine.Random.value < .5f ? -1f : 1f;
        float pitchAtDeath = look != null ? look.Pitch : 0f;
        const float lyingHeight = .2f; // camera height (local) with your head on the ground

        // ---- 1. collapse: knees give, then you drop and roll onto your side; a bounce when you hit the ground
        bool landed = false;
        float t;
        while ((t = Time.time - deathTime) < collapseTime + darkTime)
        {
            if (view != null)
            {
                float k = Mathf.Clamp01(t / collapseTime);
                float buckle = Mathf.SmoothStep(0f, 1f, k / .28f);
                float fall = Mathf.Clamp01((k - .2f) / .5f);
                fall *= fall; // speeds up like falling
                float sinceLand = Mathf.Clamp01((k - .7f) / .3f);
                float bounce = k > .7f ? Mathf.Sin(sinceLand * Mathf.PI) * (1f - sinceLand) : 0f;
                if (!landed && k >= .7f)
                {
                    landed = true;
                    screen.Impact();
                    CameraShake.Shake(transform.position, .7f);
                }
                float breathe = Mathf.Sin(Mathf.Max(0f, t - collapseTime) * 2.4f) * .006f * Mathf.Clamp01(t - collapseTime);
                float y = eyeAtDeath.y - buckle * .22f - fall * (eyeAtDeath.y - .22f - lyingHeight) + bounce * .06f + breathe;
                float pitch = Mathf.Lerp(pitchAtDeath + buckle * 14f, -6f, fall) + bounce * 6f;
                float roll = side * (fall * 76f - bounce * 5f);
                float yaw = side * fall * 18f;
                view.localPosition = new Vector3(eyeAtDeath.x + side * fall * .12f, y, eyeAtDeath.z);
                view.localRotation = Quaternion.Euler(pitch, yaw, roll);
            }
            yield return null;
        }

        // ---- 2. in the dark: back to the checkpoint with full health
        Pose destination = checkpoint != null ? new Pose(checkpoint.position, checkpoint.rotation) : arrival;
        transform.SetPositionAndRotation(destination.position, destination.rotation);
        currentHealth = MaxHealth;
        LastHurtTime = -1f;
        lastHurtBy = null;
        if (TryGetComponent(out PlayerMovement resting)) resting.ResetMotion();

        // ---- 3. wake: lying on your back looking at the sky, sit up, then stand
        IsWaking = true;
        float wakeSide = UnityEngine.Random.value < .5f ? -1f : 1f;
        float started = Time.time;
        while ((t = Time.time - started) < wakeTime)
        {
            if (view != null)
            {
                float k = t / wakeTime;
                float sit = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.5f, .78f, k));
                float stand = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.74f, 1f, k));
                float sway = Mathf.Sin(t * 1.7f) * (1f - stand);
                float y = Mathf.Lerp(Mathf.Lerp(lyingHeight, .62f, sit), eyeAtDeath.y, stand) + Mathf.Sin(t * 2.2f) * .008f * (1f - sit);
                float pitch = Mathf.Lerp(Mathf.Lerp(-62f, 16f, sit), 0f, stand) + sway * 2f;
                float roll = wakeSide * Mathf.Lerp(Mathf.Lerp(24f, 9f, sit), 0f, stand) + sway * 1.5f;
                float yaw = wakeSide * Mathf.Lerp(Mathf.Lerp(-14f, -4f, sit), 0f, stand);
                view.localPosition = new Vector3(eyeAtDeath.x, y, eyeAtDeath.z);
                view.localRotation = Quaternion.Euler(pitch, yaw, roll);
            }
            yield return null;
        }

        if (view != null) view.localPosition = eyeAtDeath;
        if (look != null)
        {
            look.Pitch = 0f;
            look.enabled = resumeLook;
        }
        foreach (var r in hidden) if (r != null) r.enabled = true;
        screen.Stop();

        var controller = GetComponent<CharacterController>();
        var movement = GetComponent<PlayerMovement>();
        isDead = false;
        IsWaking = false;
        if (controller != null) controller.enabled = true;
        if (resumeWeapons && TryGetComponent(out WeaponSystem weapons)) weapons.enabled = true;
        if (movement != null)
        {
            movement.ResetMotion();
            movement.enabled = true;
        }
    }

    /// <summary>Hides the arms and held item (everything drawn under the camera) while dead.</summary>
    private static System.Collections.Generic.List<Renderer> HideViewModel(Transform view)
    {
        var hidden = new System.Collections.Generic.List<Renderer>();
        if (view == null) return hidden;
        foreach (var r in view.GetComponentsInChildren<Renderer>())
        {
            if (!r.enabled) continue;
            r.enabled = false;
            hidden.Add(r);
        }
        return hidden;
    }

    void Die()
    {
        if (isDead)
        {
            return;
        }

        if (TryGetComponent(out HarvestTrade trade) && trade.IsOpen) trade.CloseForRespawn();
        isDead = true;
        deathTime = Time.time;
        if (TryGetComponent(out PlayerPowerups powerups)) powerups.ClearAll();
        if (TryGetComponent(out WeaponSystem weapons))
        {
            resumeWeapons = weapons.enabled;
            weapons.enabled = false;
        }
        if (look != null)
        {
            resumeLook = look.enabled;
            look.enabled = false;
        }
        var movement = GetComponent<PlayerMovement>();
        if (movement != null)
        {
            movement.enabled = false;
        }

        var controller = GetComponent<CharacterController>();
        if (controller != null)
        {
            controller.enabled = false;
        }

    }
}
