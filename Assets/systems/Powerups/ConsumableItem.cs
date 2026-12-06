using UnityEngine;

/// <summary>
/// A drinkable powerup in the hotbar (potion, bottle...). Select it and hold Interact (E) to drink: the bottle is
/// raised to your mouth and tipped back, and after <see cref="drinkTime"/> it's gone and <see cref="effect"/> starts.
/// Picked up from a <see cref="PowerupPickup"/> (or dropped/picked up again like any item). Lives in
/// <c>Assets/Resources/Consumables/</c> so saved games can find it again by name.
/// </summary>
[CreateAssetMenu(fileName = "NewConsumable", menuName = "Powerups/Consumable Item")]
public sealed class ConsumableItem : InventoryItemData
{
    public const string ResourcesFolder = "Consumables";

    [Header("Effect")]
    [Tooltip("The powerup started when it's drunk.")]
    public PowerupData effect;
    [Tooltip("Seconds Interact must be held, once the bottle is at your mouth.")]
    [Min(.1f)] public float drinkTime = 1.3f;
    [Tooltip("Word used in the prompt, e.g. \"Hold [E] to drink Speed Potion\".")]
    public string verb = "drink";

    [Header("Held (when selected in the hotbar)")]
    [Tooltip("Offset from the player's Hand (m). Updates live in Play Mode.")]
    public Vector3 heldPosition = new Vector3(-.2f, -.05f, -.15f);
    [Tooltip("Rotation in degrees, relative to the Hand.")]
    public Vector3 heldRotation = new Vector3(-6f, -20f, 10f);
    [Tooltip("The model is scaled to this height (m) in the hand, whatever its original size.")]
    [Min(.01f)] public float heldHeight = .2f;

    [Header("Drinking")]
    [Tooltip("Where the bottle's neck goes while drinking, relative to the camera (x right, y up, z forward).")]
    public Vector3 mouthOffset = new Vector3(.015f, -.085f, .13f);
    [Tooltip("How far the bottle is tipped back at the end of drinking (degrees; 90 = level).")]
    [Range(60f, 170f)] public float drinkTilt = 125f;

    [Header("World")]
    [Tooltip("Size of the model when dropped in the world (1 = the model's own size).")]
    [Min(.01f)] public float worldScale = 1f;

    [Header("Sounds (play through the SFX volume slider)")]
    [Tooltip("When the bottle reaches your mouth (e.g. a cork pop).")]
    public SoundEffect openSound = new SoundEffect();
    [Tooltip("Repeats while drinking.")]
    public SoundEffect gulpSound = new SoundEffect();
    [Min(.1f)] public float gulpInterval = .42f;

    public string Prompt => (string.IsNullOrEmpty(verb) ? "drink" : verb) + " " + DisplayName;
}
