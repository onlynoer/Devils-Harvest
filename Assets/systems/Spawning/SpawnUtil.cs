using UnityEngine;
using UnityEngine.AI;

/// <summary>Shared checks for the island's spawners: is a spot in the player's view, near a zone, on walkable ground.</summary>
public static class SpawnUtil
{
    /// <summary>NavMesh area mask for plain walkable ground (lava pools and other blocked areas excluded).</summary>
    public const int Walkable = 1 << 0;

    /// <summary>True if <paramref name="point"/> is on screen for <paramref name="view"/> (with a small margin).</summary>
    public static bool InView(Camera view, Vector3 point)
    {
        if (view == null) return false;
        Vector3 vp = view.WorldToViewportPoint(point);
        return vp.z > 0f && vp.x > -.05f && vp.x < 1.05f && vp.y > -.05f && vp.y < 1.05f;
    }

    /// <summary>True if <paramref name="at"/> is within <paramref name="radius"/> (flat distance) of any of the zones.</summary>
    public static bool Near(Transform[] zones, Vector3 at, float radius)
    {
        if (zones == null) return false;
        foreach (Transform z in zones)
            if (z != null && Flat(z.position - at).sqrMagnitude < radius * radius) return true;
        return false;
    }

    /// <summary>The vector with y removed (forward if that leaves nothing).</summary>
    public static Vector3 Flat(Vector3 v)
    {
        v.y = 0f;
        return v.sqrMagnitude < .0001f ? Vector3.forward : v;
    }

    /// <summary>The nearest walkable Humanoid NavMesh point within <paramref name="range"/> of <paramref name="probe"/>.</summary>
    public static bool Ground(Vector3 probe, float range, out Vector3 point)
    {
        var filter = new NavMeshQueryFilter { agentTypeID = 0, areaMask = Walkable };
        if (NavMesh.SamplePosition(probe, out NavMeshHit hit, range, filter))
        {
            point = hit.position;
            return true;
        }
        point = default;
        return false;
    }

    /// <summary>Off-screen, the spawned creature's animators keep their state but skip skinning and bone writes.</summary>
    public static void CullOffscreenAnimation(GameObject spawned)
    {
        foreach (Animator an in spawned.GetComponentsInChildren<Animator>()) an.cullingMode = AnimatorCullingMode.CullUpdateTransforms;
    }

    /// <summary>A random point in a flat circle.</summary>
    public static Vector3 InCircle(Vector3 centre, float radius)
    {
        Vector2 r = Random.insideUnitCircle * radius;
        return centre + new Vector3(r.x, 0f, r.y);
    }
}
