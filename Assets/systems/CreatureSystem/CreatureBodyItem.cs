using UnityEngine;

/// <summary>
/// A carried body in the hotbar (one per slot). Picked up from a dead creature, dropped back into the world as a
/// ragdoll, laid on the altar for <see cref="meat"/> or sold to the dealer for <see cref="coins"/>. Lives in
/// <c>Assets/Resources/Creature Bodies/</c> so saved games can find it again by name.
/// </summary>
[CreateAssetMenu(fileName = "NewCreatureBody", menuName = "Creatures/Creature Body Item")]
public sealed class CreatureBodyItem : InventoryItemData
{
    public const string ResourcesFolder = "Creature Bodies";

    [Header("Body")]
    [Tooltip("The creature prefab spawned (already dead) when this body is dropped. Also used for the hotbar icon.")]
    public GameObject bodyPrefab;
    [Tooltip("Meat this body is worth when laid on the altar.")]
    [Min(0)] public int meat = 5;
    [Tooltip("Coins the Devil Dealer pays for this body.")]
    [Min(0)] public int coins = 6;

    [Header("Secret variant (leave empty for a normal body)")]
    [Tooltip("The species whose secret this body comes from.")]
    public CreatureData variantOf;
    [Tooltip("The secret's Label in that species' Secrets list. Dropped bodies, the held copy and the icon get its looks.")]
    public string variantLabel;

    /// <summary>The secret variant this body belongs to, or null.</summary>
    public CreatureSecret Variant
    {
        get
        {
            if (variantOf == null || string.IsNullOrEmpty(variantLabel) || variantOf.secrets == null) return null;
            foreach (var secret in variantOf.secrets)
                if (secret != null && secret.label == variantLabel) return secret;
            return null;
        }
    }

    [Header("Held (when selected in the hotbar)")]
    [Tooltip("Offset from the player's Hand (m). Updates live in Play Mode.")]
    public Vector3 heldPosition = new Vector3(-.15f, -.55f, .95f);
    [Tooltip("Rotation in degrees. Updates live in Play Mode.")]
    public Vector3 heldRotation = new Vector3(0f, 90f, 85f);
    [Tooltip("Size while held. Bodies are shrunk so they don't fill the screen.")]
    [Min(.01f)] public float heldScale = .45f;

    /// <summary>Meat this body gives at the altar today, times its <paramref name="multiplier"/> (roulette winnings).</summary>
    public int MeatWorth(int multiplier = 1) => BloodMoon.Pay(meat * Mathf.Max(1, multiplier));
    /// <summary>Coins the dealer pays for this body today, times its <paramref name="multiplier"/>.</summary>
    public int CoinWorth(int multiplier = 1) => BloodMoon.Pay(coins * Mathf.Max(1, multiplier));

    public override GameObject ModelPrefab => bodyPrefab != null ? bodyPrefab : base.ModelPrefab;

    public override void PrepareIconModel(GameObject model) => CreatureVariantLook.Apply(model, Variant, scale: false);

    /// <summary>Spawns this body as a ragdoll at the given spot (e.g. when the player drops it).</summary>
    public Creature SpawnBody(Vector3 position, Quaternion rotation, Vector3 throwVelocity, int valueMultiplier = 1)
    {
        if (bodyPrefab == null) return null;
        GameObject spawned;
        Creature.SpawningBody = true;
        try { spawned = Instantiate(bodyPrefab, position, rotation); }
        finally { Creature.SpawningBody = false; }
        spawned.name = DisplayName;

        var creature = spawned.GetComponent<Creature>();
        if (creature == null) { Debug.LogWarning(name + ": body prefab has no Creature.", this); return null; }
        creature.bodyItem = this; // picking it up again gives this body back (a variant's, not the species')
        CreatureSecret variant = Variant;
        if (variant != null)
        {
            CreatureVariantLook.Apply(spawned, variant, scale: true);
            if (variant.aura != CreatureAura.None) CreatureVariantAbilities.BuildAura(spawned.transform, variant);
        }
        creature.BecomeBody(throwVelocity, poseFirst: true);
        if (creature.TryGetComponent(out CreatureBody body)) body.ValueMultiplier = valueMultiplier;
        return creature;
    }
}
