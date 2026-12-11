using UnityEngine;

/// <summary>Shared helpers for saving and restoring creatures (used by the spawners and WorldSave).</summary>
public static class SaveUtil
{
    /// <summary>Spawns a saved creature as it was: same spot, facing, health and secret variant.</summary>
    internal static T Respawn<T>(T prefab, SavedCreature saved, Transform parent) where T : Object
    {
        T made;
        Creature.RestoringSecret = saved.secret;
        try { made = Object.Instantiate(prefab, saved.position, Quaternion.Euler(0f, saved.yaw, 0f), parent); }
        finally { Creature.RestoringSecret = Creature.NoRestore; }
        GameObject go = made is Component c ? c.gameObject : made as GameObject;
        if (go != null && go.GetComponentInChildren<Creature>() is Creature creature) creature.RestoreHealth(saved.health);
        return made;
    }

    /// <summary>A living creature as saved data, or null if it's dead or gone.</summary>
    internal static SavedCreature Record(Creature creature, int group)
    {
        if (creature == null || !creature.IsAlive) return null;
        Transform t = creature.transform;
        return new SavedCreature { group = group, position = t.position, yaw = t.eulerAngles.y, health = creature.CurrentHealth, secret = creature.SecretIndex };
    }
}
