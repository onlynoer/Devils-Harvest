using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Turns a creature's skeleton into a physics ragdoll when it dies. Works on any rig (humanoid monsters, four-legged
/// animals, the 4x giant) with no per-model setup:
///   1. take the bones the skin actually deforms with;
///   2. walk down from the hips, grouping chains of short bones into segments of a sensible length
///      (a deer's 5-bone spine becomes 1-2 torso pieces, each leg becomes thigh / shin / foot);
///   3. give each segment a capsule, a rigidbody and a joint to its parent segment.
///
/// Built at the moment of death on purpose: keeping ~15 physics bodies on every living creature would cost physics
/// time all game long, while building them once per death is cheap.
/// </summary>
public static class CreatureRagdoll
{
    private const int MaxParts = 20;
    private const float MinSegment = .14f;   // fraction of skeleton size
    private const float Density = 40f;       // kg per m³ of the body's bounding box (it includes air, antlers...)

    private sealed class Segment
    {
        public Transform start;
        public Vector3 end;
        public float length;
        public Segment parent;
        public readonly List<Segment> children = new List<Segment>();
    }

    /// <param name="velocity">Starting velocity of the whole body (the push of the killing blow), m/s.</param>
    /// <returns>The rigidbodies created (empty if the creature has no skinned skeleton).</returns>
    public static List<Rigidbody> Activate(GameObject root, Vector3 velocity)
    {
        var bodies = new List<Rigidbody>();
        var deform = new HashSet<Transform>();
        Transform skinRoot = null;
        int mostBones = -1;
        var meshBounds = new Bounds(root.transform.position, Vector3.zero);
        bool hasMesh = false;
        foreach (var skin in root.GetComponentsInChildren<SkinnedMeshRenderer>(true))
        {
            foreach (var bone in skin.bones) if (bone != null && bone.IsChildOf(root.transform)) deform.Add(bone);
            if (skin.rootBone != null && skin.bones.Length > mostBones) { skinRoot = skin.rootBone; mostBones = skin.bones.Length; }
            if (!hasMesh) { meshBounds = skin.bounds; hasMesh = true; } else meshBounds.Encapsulate(skin.bounds);
        }
        if (skinRoot == null || deform.Count == 0) return bodies;
        deform.Add(skinRoot);

        // Size from the skeleton itself (antlers, horns and capes don't count).
        var skeleton = new Bounds(skinRoot.position, Vector3.zero);
        foreach (var bone in deform) skeleton.Encapsulate(bone.position);
        float size = Mathf.Max(.2f, skeleton.size.magnitude);
        float minLength = size * MinSegment;

        // The hips: go down from the skin's root while it's a single chain (some rigs have a ground-level control bone).
        Transform hips = skinRoot;
        for (var kids = DeformChildren(hips, deform); kids.Count == 1; kids = DeformChildren(hips, deform)) hips = kids[0];

        // Grow segments down the skeleton.
        var all = new List<Segment>();
        var rootSegment = new Segment { start = hips, end = hips.position };
        all.Add(rootSegment);
        Grow(hips, rootSegment, deform, minLength, all);

        // The hips piece reaches toward its longest branch (usually the spine), so the torso has a body.
        Segment spine = null;
        foreach (var child in rootSegment.children) if (spine == null || child.length > spine.length) spine = child;
        if (rootSegment.length < minLength * .5f && spine != null)
        {
            rootSegment.end = Vector3.Lerp(hips.position, spine.start.position, .9f);
            rootSegment.length = Vector3.Distance(hips.position, rootSegment.end);
        }

        // Drop stubs (ears, toes, fingers) and keep the biggest pieces if there are too many.
        all.RemoveAll(s => s != rootSegment && s.length < minLength * .45f);
        if (all.Count > MaxParts)
        {
            all.Sort((a, b) => a == rootSegment ? -1 : b == rootSegment ? 1 : b.length.CompareTo(a.length));
            all.RemoveRange(MaxParts, all.Count - MaxParts);
        }
        all.Sort((a, b) => Depth(a.start, root.transform).CompareTo(Depth(b.start, root.transform)));
        var kept = new HashSet<Segment>(all);

        float totalLength = 0f;
        foreach (var s in all) totalLength += Mathf.Max(s.length, minLength * .5f);
        float totalMass = Mathf.Clamp(meshBounds.size.x * meshBounds.size.y * meshBounds.size.z * Density, 3f, 2000f);

        var made = new Dictionary<Segment, Rigidbody>();
        foreach (var segment in all)
        {
            Transform bone = segment.start;
            if (bone.GetComponent<Rigidbody>() != null) continue;
            float scale = Mathf.Max(1e-4f, MaxAbs(bone.lossyScale));
            Vector3 local = bone.InverseTransformPoint(segment.end);
            float worldRadius = segment == rootSegment
                ? size * .07f
                : Mathf.Clamp(segment.length * .22f, size * .02f, size * .06f);
            float radius = worldRadius / scale;

            var capsule = bone.gameObject.AddComponent<CapsuleCollider>();
            capsule.direction = DominantAxis(local);
            capsule.center = local * .5f;
            capsule.radius = radius;
            capsule.height = Mathf.Max(local.magnitude + radius * 2f, radius * 2f);

            var rb = bone.gameObject.AddComponent<Rigidbody>();
            rb.mass = Mathf.Max(.2f, totalMass * Mathf.Max(segment.length, minLength * .5f) / totalLength);
            rb.interpolation = RigidbodyInterpolation.Interpolate;
            rb.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
            rb.solverIterations = 12;
            rb.linearDamping = .05f;
            rb.angularDamping = .3f;
            rb.maxDepenetrationVelocity = 2f; // overlapping pieces separate gently instead of launching the body
            made[segment] = rb;
            bodies.Add(rb);

            Segment parent = segment.parent;
            while (parent != null && !kept.Contains(parent)) parent = parent.parent;
            if (parent != null && made.TryGetValue(parent, out var parentBody))
            {
                var joint = bone.gameObject.AddComponent<CharacterJoint>();
                joint.connectedBody = parentBody;
                joint.enableProjection = true;
                joint.lowTwistLimit = new SoftJointLimit { limit = -25f };
                joint.highTwistLimit = new SoftJointLimit { limit = 25f };
                joint.swing1Limit = new SoftJointLimit { limit = 40f };
                joint.swing2Limit = new SoftJointLimit { limit = 40f };
            }
        }

        // A body's own pieces don't collide with each other (thick limb and torso capsules overlap at the joints);
        // they still collide with the ground, walls, the player and other bodies.
        var colliders = new List<Collider>();
        foreach (var rb in bodies) colliders.Add(rb.GetComponent<Collider>());
        for (int i = 0; i < colliders.Count; i++)
            for (int j = i + 1; j < colliders.Count; j++)
                if (colliders[i] != null && colliders[j] != null) Physics.IgnoreCollision(colliders[i], colliders[j]);

        foreach (var rb in bodies)
        {
            rb.linearVelocity = velocity;
            rb.angularVelocity = Random.insideUnitSphere * .5f;
        }
        return bodies;
    }

    /// <summary>
    /// Follows the chain's main continuation: the segment spans bone → main child, and the main child keeps adding to
    /// this segment until it's long enough, then starts the next one. Side branches (arms off the chest, legs off
    /// the hips) start their own segments, but only if they reach far enough to be a limb: fingers, ears, toes and
    /// twist helpers just ride along with their parent.
    /// </summary>
    private static void Grow(Transform bone, Segment segment, HashSet<Transform> deform, float minLength, List<Segment> all)
    {
        var kids = DeformChildren(bone, deform);
        if (kids.Count == 0) return;
        Transform main = MainChild(bone, kids, deform);

        foreach (var child in kids)
        {
            if (child == main)
            {
                segment.end = child.position;
                segment.length += Vector3.Distance(bone.position, child.position);
                if (segment.length < minLength) Grow(child, segment, deform, minLength, all);
                else StartSegment(child, segment, deform, minLength, all);
            }
            else if (Reach(child, deform) >= minLength)
            {
                StartSegment(child, segment, deform, minLength, all);
            }
        }
    }

    private static void StartSegment(Transform bone, Segment parent, HashSet<Transform> deform, float minLength, List<Segment> all)
    {
        var next = new Segment { start = bone, end = bone.position, parent = parent };
        parent.children.Add(next);
        all.Add(next);
        Grow(bone, next, deform, minLength, all);
    }

    /// <summary>
    /// The child that continues the chain: the one most in line with how we arrived at this bone (so the spine
    /// carries on into the neck, not into an arm), ignoring zero-length helpers; at the top, the farthest-reaching.
    /// </summary>
    private static Transform MainChild(Transform bone, List<Transform> kids, HashSet<Transform> deform)
    {
        Vector3 incoming = bone.parent != null ? bone.position - bone.parent.position : Vector3.zero;
        Transform best = null;
        float bestScore = float.MinValue;
        foreach (var child in kids)
        {
            Vector3 step = child.position - bone.position;
            if (step.sqrMagnitude < 1e-6f) continue; // twist/helper bone sitting on its parent
            float reach = Reach(child, deform) + step.magnitude;
            float alignment = incoming.sqrMagnitude > 1e-6f ? Vector3.Dot(incoming.normalized, step.normalized) : 0f;
            float score = alignment * 2f + reach;
            if (score > bestScore) { bestScore = score; best = child; }
        }
        return best;
    }

    /// <summary>How far a bone's own branch extends: its distance to its farthest deforming descendant.</summary>
    private static float Reach(Transform bone, HashSet<Transform> deform)
    {
        float far = 0f;
        var stack = new Stack<Transform>();
        foreach (Transform c in bone) stack.Push(c);
        while (stack.Count > 0)
        {
            var t = stack.Pop();
            if (deform.Contains(t)) far = Mathf.Max(far, Vector3.Distance(bone.position, t.position));
            foreach (Transform c in t) stack.Push(c);
        }
        return far;
    }

    /// <summary>The nearest descendants that the skin deforms with (skipping helper transforms in between).</summary>
    private static List<Transform> DeformChildren(Transform bone, HashSet<Transform> deform)
    {
        var found = new List<Transform>();
        var stack = new Stack<Transform>();
        foreach (Transform c in bone) stack.Push(c);
        while (stack.Count > 0)
        {
            var t = stack.Pop();
            if (deform.Contains(t)) { found.Add(t); continue; }
            foreach (Transform c in t) stack.Push(c);
        }
        return found;
    }

    private static int Depth(Transform t, Transform root)
    {
        int depth = 0;
        for (; t != null && t != root; t = t.parent) depth++;
        return depth;
    }

    private static int DominantAxis(Vector3 v)
    {
        v = new Vector3(Mathf.Abs(v.x), Mathf.Abs(v.y), Mathf.Abs(v.z));
        return v.x >= v.y && v.x >= v.z ? 0 : v.y >= v.z ? 1 : 2;
    }

    private static float MaxAbs(Vector3 v) => Mathf.Max(Mathf.Abs(v.x), Mathf.Max(Mathf.Abs(v.y), Mathf.Abs(v.z)));
}
