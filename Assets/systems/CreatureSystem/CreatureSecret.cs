using System;
using UnityEngine;

/// <summary>
/// A rare variant rolled when a creature spawns. Listed on <see cref="CreatureData"/>; the first one whose
/// chance hits is applied. A secret with a weapon makes the creature carry and fire that weapon.
/// </summary>
[Serializable]
public sealed class CreatureSecret
{
    [Tooltip("Name shown in logs, e.g. \"Deer With A Gun\".")]
    public string label = "Armed";
    [Tooltip("Chance per spawn. 0.01 = 1 in 100.")]
    [Range(0f, 1f)] public float chance = .01f;
    [Tooltip("How the variant behaves. With a weapon: Aggressive hunts and shoots on sight, Defensive warns first, " +
             "Skittish snipes (runs to Min Range, shoots within Max Range), Passive snipes only after being hurt.")]
    public CreatureTemperament temperament = CreatureTemperament.Aggressive;
    [Tooltip("Max health multiplier for this variant.")]
    [Min(.01f)] public float healthMultiplier = 1f;

    [Header("Size and stats")]
    [Tooltip("Scales the whole creature (and its reach). 2 = twice as big.")]
    [Min(.1f)] public float sizeMultiplier = 1f;
    [Tooltip("Multiplies walk and run speed.")]
    [Min(.1f)] public float speedMultiplier = 1f;
    [Tooltip("Bite/kick damage. 0 = the species' Damage. Set it to give a harmless species an attack.")]
    [Min(0f)] public float meleeDamage = 0f;
    [Tooltip("Added to the species' Defense.")]
    public float defenseBonus = 0f;

    [Header("Looks")]
    [Tooltip("Recolours the creature's texture toward this colour (keeping its shading). White = no change at 0 strength.")]
    public Color coat = Color.white;
    [Tooltip("How far the texture is recoloured toward Coat. 0 = normal colours, 1 = fully that colour.")]
    [Range(0f, 1f)] public float coatStrength = 0f;
    [Tooltip("Self-lit glow on the body (black = none).")]
    [ColorUsage(false, true)] public Color glow = Color.black;
    [Tooltip("-1 = keep the material's. Raise for a shiny (e.g. golden) coat.")]
    [Range(-1f, 1f)] public float smoothness = -1f;
    [Range(-1f, 1f)] public float metallic = -1f;
    [Tooltip("Particles drifting off the creature.")]
    public CreatureAura aura = CreatureAura.None;
    [ColorUsage(false, true)] public Color auraColor = new Color(1f, .8f, .3f);
    [Tooltip("A small light that moves with it (in the Aura Colour), so it can be spotted at night.")]
    public bool glowLight;

    [Header("Abilities")]
    [Tooltip("Heals itself (per second, as a share of max health) after a few seconds without being hurt.")]
    [Range(0f, .2f)] public float regeneration = 0f;
    [Tooltip("Chance, each time it's hurt, to vanish in a puff and reappear some distance away.")]
    [Range(0f, 1f)] public float blinkChance = 0f;
    [Tooltip("Blows up like dynamite a moment after it dies.")]
    public bool explodesOnDeath;

    [Header("Body")]
    [Tooltip("What its body is worth: a body item of its own (name, coins, meat). Empty = the species' body.")]
    public CreatureBodyItem bodyItem;

    [Header("Weapon (leave empty for a non-armed secret)")]
    public WeaponData weapon;
    [Tooltip("Child bone the gun attaches to, e.g. spine.003. Empty = the creature's root.")]
    public string mountBone = "";
    public Vector3 mountOffset = new Vector3(0f, 1f, .3f);
    public Vector3 mountRotation = Vector3.zero;
    [Tooltip("Multiplies the weapon's Equipped Scale.")]
    [Min(.01f)] public float mountScale = 1f;

    [Header("Shooting")]
    [Tooltip("Multiplies the weapon's damage. Animals are bad shots, keep it low.")]
    [Min(0f)] public float damageMultiplier = .5f;
    [Tooltip("Random aim error in degrees.")]
    [Range(0f, 30f)] public float spreadDegrees = 4f;
    [Tooltip("Shots per burst.")]
    [Min(1)] public int burstCount = 3;
    [Tooltip("Multiplies the weapon's cooldown between shots in a burst.")]
    [Min(.1f)] public float shotIntervalMultiplier = 1.5f;
    [Tooltip("Seconds the creature aims before the first shot (the player's warning).")]
    [Min(0f)] public float aimTime = .5f;
    [Tooltip("Random pause between bursts, seconds.")]
    public Vector2 burstCooldown = new Vector2(1.5f, 3f);
    [Tooltip("Backs away when the player is closer than this. Skittish/Passive snipers sprint away to this distance.")]
    [Min(0f)] public float minRange = 4f;
    [Tooltip("Shoots when the player is within this distance. Must be larger than Min Range.")]
    [Min(1f)] public float maxRange = 20f;
    [Tooltip("Leaves the weapon as a pickup when killed.")]
    public bool dropWeaponOnDeath = true;

    /// <summary>
    /// The inspector fills a newly added list entry with zeros instead of the defaults above (0 health, 0 chance,
    /// Skittish...). An entry where every multiplier and count is still zero has never been edited, so
    /// CreatureData.OnValidate resets it to the defaults.
    /// </summary>
    public bool LooksUninitialized =>
        healthMultiplier == 0f && mountScale == 0f && burstCount == 0 && shotIntervalMultiplier == 0f && maxRange == 0f;

    /// <summary>True when the variant changes how the creature looks (so bodies and icons need it too).</summary>
    [Header("Baked look (Tools ▸ Devils Harvest ▸ Bake Runtime Content)")]
    [Tooltip("Materials this variant recolours, and their baked recoloured copies (same order). Missing pairs are made at runtime.")]
    public Material[] lookSources = new Material[0];
    public Material[] lookMaterials = new Material[0];

    public bool ChangesLooks => coatStrength > 0f || glow.maxColorComponent > 0f || smoothness >= 0f || metallic >= 0f;
}

/// <summary>Particles a secret variant gives off.</summary>
public enum CreatureAura
{
    None,
    Glitter,   // sparkles that fall
    Embers,    // sparks that rise
    Wisps,     // slow, floating motes
}
