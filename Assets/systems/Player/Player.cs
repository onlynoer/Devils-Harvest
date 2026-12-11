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

    private float currentHealth;
    private bool isDead;
    private Pose arrival;
    private bool resumeWeapons, resumeLook;
    private FirstPersonLook look;
    private float deathTime;
    private Quaternion viewAtDeath;
    public float CurrentHealth => currentHealth;
    public float MaxHealth => playerData != null ? playerData.maxHealth : 0f;
    public bool IsDead => isDead;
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

        float actualDamage = Mathf.Max(
            damage - playerData.defense,
            0f
        );

        currentHealth = Mathf.Max(currentHealth - actualDamage, 0f);
        if (actualDamage > 0f) LastHurtTime = Time.time;


        if (actualDamage > 0f) Damaged?.Invoke(new DamageInfo(actualDamage, direction, source));

        if (currentHealth <= 0)
        {
            KillAndRecover();
        }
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

    public void KillAndRecover(Transform checkpoint = null)
    {
        if (isDead || playerData == null) return;
        Kill();
        StartCoroutine(Recover(checkpoint));
    }

    private IEnumerator Recover(Transform checkpoint)
    {
        const float duration = 1.25f;
        while (Time.time - deathTime < duration)
        {
            if (look != null)
            {
                float fall = Mathf.SmoothStep(0f, 1f, (Time.time - deathTime) / .65f);
                look.transform.localRotation = viewAtDeath * Quaternion.Euler(15f * fall, 0f, 32f * fall);
            }
            yield return null;
        }
        if (look != null)
        {
            look.transform.localRotation = viewAtDeath;
            look.enabled = resumeLook;
        }

        var controller = GetComponent<CharacterController>();
        var movement = GetComponent<PlayerMovement>();
        Pose destination = checkpoint != null
            ? new Pose(checkpoint.position, checkpoint.rotation)
            : arrival;
        transform.SetPositionAndRotation(destination.position, destination.rotation);
        currentHealth = MaxHealth;
        isDead = false;

        if (controller != null) controller.enabled = true;
        if (resumeWeapons && TryGetComponent(out WeaponSystem weapons)) weapons.enabled = true;
        if (movement != null)
        {
            movement.ResetMotion();
            movement.enabled = true;
        }
    }

    /// <summary>
    /// The "Recovering" screen while dead. Its own component, enabled only while dead: an OnGUI on the player ran
    /// the IMGUI pass (and its allocations) every frame of play.
    /// </summary>
    private sealed class DeathVeil : MonoBehaviour
    {
        public Player player;
        private GUIStyle style;
        private int styledHeight;

        private void OnGUI()
        {
            if (player == null || !player.isDead) { enabled = false; return; }
            float fade = Mathf.SmoothStep(0f, .95f, (Time.time - player.deathTime) / .9f);
            var previous = GUI.color;
            GUI.depth = -50;
            GUI.color = new Color(.12f, .018f, .025f, fade);
            GUI.DrawTexture(new Rect(0f, 0f, Screen.width, Screen.height), Texture2D.whiteTexture);
            GUI.color = new Color(1f, .93f, .84f, fade);
            if (style == null || styledHeight != Screen.height)
            {
                styledHeight = Screen.height;
                style = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, fontSize = Mathf.Max(18, Screen.height / 25) };
            }
            GUI.Label(new Rect(0f, Screen.height * .42f, Screen.width, Screen.height * .15f), "Recovering", style);
            GUI.color = previous;
        }
    }
    private DeathVeil veil;

    void Die()
    {
        if (isDead)
        {
            return;
        }

        if (TryGetComponent(out HarvestTrade trade) && trade.IsOpen) trade.CloseForRespawn();
        isDead = true;
        deathTime = Time.time;
        if (veil == null) { veil = gameObject.AddComponent<DeathVeil>(); veil.player = this; }
        veil.enabled = true;
        if (TryGetComponent(out PlayerPowerups powerups)) powerups.ClearAll();
        if (TryGetComponent(out WeaponSystem weapons))
        {
            resumeWeapons = weapons.enabled;
            weapons.enabled = false;
        }
        if (look != null)
        {
            resumeLook = look.enabled;
            viewAtDeath = look.transform.localRotation;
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
