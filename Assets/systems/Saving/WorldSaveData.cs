using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Everything lying around in one scene when the game was saved: where the player stood, every living animal and
/// enemy, every body on the ground, every item dropped, and which of the scene's own pickups are gone.
/// Captured and restored by <see cref="WorldSave"/>.
/// </summary>
[Serializable]
public sealed class SceneWorldSave
{
    public string scene;

    public bool hasPlayer;
    public Vector3 playerPosition;
    public float playerYaw, lookPitch, playerHealth;

    /// <summary>Animals from the WildlifeSpawner (group = species index).</summary>
    public List<SavedCreature> wildlife = new List<SavedCreature>();
    /// <summary>Area keepers from EnemyAreaSpawners (group = spawner index * 100 + keeper index).</summary>
    public List<SavedCreature> keepers = new List<SavedCreature>();
    /// <summary>Night enemies from the NightSpawner (group = index in its enemies list).</summary>
    public List<SavedCreature> night = new List<SavedCreature>();

    public List<SavedBody> bodies = new List<SavedBody>();
    public List<SavedDrop> drops = new List<SavedDrop>();
    public List<SavedDrop> crates = new List<SavedDrop>();
    /// <summary>Scene keys (WeaponPickup.SceneKey) of pickups placed in the scene that have been taken.</summary>
    public List<string> taken = new List<string>();
}

[Serializable]
public sealed class SavedCreature
{
    public int group;
    public Vector3 position;
    public float yaw;
    public float health;
    /// <summary>Index into its CreatureData's secrets; -1 = an ordinary one.</summary>
    public int secret = -1;
}

[Serializable]
public sealed class SavedBody
{
    public string item;
    public Vector3 position;
    public float yaw;
    /// <summary>Its worth multiplier (roulette winnings).</summary>
    public int multiplier = 1;
}

[Serializable]
public sealed class SavedDrop
{
    public string item;
    public Vector3 position;
    public Quaternion rotation;
    public int ammo = -1, reserve = -1;
    public string origin;
}

/// <summary>A hotbar item the other save lists don't cover (weapons found on the island, loot guns).</summary>
[Serializable]
public sealed class CarriedItemSave
{
    public string item;
    public int slot;
    public int ammo = -1, reserve = -1;
    public string origin;
}
