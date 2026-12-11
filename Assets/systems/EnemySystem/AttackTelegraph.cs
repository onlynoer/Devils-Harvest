using UnityEngine;

/// <summary>
/// Ground warning for an incoming attack: an outline of the danger area plus a second outline that grows from the
/// centre and reaches the edge at the moment of impact. Drawn with LineRenderers that hug the ground.
/// One per enemy: put it on a child of the enemy prefab (assign it to EnemyBrain ▸ Telegraph) so nothing is created
/// mid-fight. If an enemy has none, EnemyBrain creates one the first time it's needed.
/// </summary>
public sealed class AttackTelegraph : MonoBehaviour
{
    private const int Segments = 48;
    private const float Lift = .06f;

    private static Material fallbackMaterial;

    [Tooltip("Material for the lines (a Sprites/Default material works). Empty = one is made at runtime.")]
    [SerializeField] private Material material;
    [SerializeField] private LineRenderer outline;
    [SerializeField] private LineRenderer fill;
    private readonly Vector3[] points = new Vector3[Segments + 4];

    private EnemyMove.TelegraphShape shape;
    private Vector3 origin;
    private Vector3 forward;
    private float size;      // circle/cone radius or lane length
    private float width;     // cone angle or lane width
    private float startTime;
    private float impactTime;
    private Color color;

    /// <summary>Runtime fallback for enemies without an embedded telegraph.</summary>
    public static AttackTelegraph Create(string ownerName)
    {
        var go = new GameObject(ownerName + " Telegraph");
        var telegraph = go.AddComponent<AttackTelegraph>();
        telegraph.EnsureLines();
        go.SetActive(false);
        return telegraph;
    }

    private void Awake() => EnsureLines();

    /// <summary>Builds the two lines if they aren't set up yet. Also used by the editor setup.</summary>
    public void EnsureLines()
    {
        if (outline == null) outline = MakeLine("Outline");
        if (fill == null) fill = MakeLine("Fill");
        Material lineMaterial = material != null ? material : FallbackMaterial();
        outline.sharedMaterial = lineMaterial;
        fill.sharedMaterial = lineMaterial;
    }

    public void SetMaterial(Material lineMaterial) => material = lineMaterial;

    private static Material FallbackMaterial()
    {
        if (fallbackMaterial != null) return fallbackMaterial;
        Shader shader = Shader.Find("Sprites/Default");
        fallbackMaterial = new Material(shader != null ? shader : Shader.Find("Hidden/Internal-Colored")) { name = "Telegraph (runtime)" };
        return fallbackMaterial;
    }

    private LineRenderer MakeLine(string lineName)
    {
        Transform existing = transform.Find(lineName);
        var child = existing != null ? existing.gameObject : new GameObject(lineName);
        child.transform.SetParent(transform, false);
        var line = child.GetComponent<LineRenderer>();
        if (line == null) line = child.AddComponent<LineRenderer>();
        line.positionCount = 0;
        line.useWorldSpace = true;
        line.loop = false;
        line.numCapVertices = 2;
        line.numCornerVertices = 2;
        line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        line.receiveShadows = false;
        return line;
    }

    /// <summary>Shows the warning. <paramref name="secondsToImpact"/> is when the fill reaches the edge.</summary>
    public void Show(EnemyMove.TelegraphShape telegraphShape, Vector3 at, Vector3 facing, float telegraphSize, float telegraphWidth,
        float secondsToImpact, Color tint)
    {
        if (telegraphShape == EnemyMove.TelegraphShape.None) { Hide(); return; }
        EnsureLines();
        shape = telegraphShape;
        size = telegraphSize;
        width = telegraphWidth;
        color = tint;
        startTime = Time.time;
        impactTime = Time.time + Mathf.Max(.05f, secondsToImpact);
        Move(at, facing);
        gameObject.SetActive(true);
        Redraw();
    }

    /// <summary>Updates the position while the enemy is still turning to aim.</summary>
    public void Move(Vector3 at, Vector3 facing)
    {
        origin = at;
        facing = Vector3.ProjectOnPlane(facing, Vector3.up);
        forward = facing.sqrMagnitude > .0001f ? facing.normalized : Vector3.forward;
    }

    public void Hide()
    {
        if (gameObject.activeSelf) gameObject.SetActive(false);
    }

    private void LateUpdate()
    {
        Redraw();
        if (Time.time > impactTime + .15f) Hide();
    }

    private void Redraw()
    {
        float progress = Mathf.InverseLerp(startTime, impactTime, Time.time);
        Color edge = color;
        Color inner = color;
        inner.a *= .35f + .65f * progress;
        Style(outline, edge, .09f);
        Style(fill, inner, .05f + .1f * progress);

        Draw(outline, 1f);
        Draw(fill, Mathf.Max(.02f, progress));
    }

    private static void Style(LineRenderer line, Color tint, float lineWidth)
    {
        line.startColor = line.endColor = tint;
        line.startWidth = line.endWidth = lineWidth;
    }

    private void Draw(LineRenderer line, float scale)
    {
        int count;
        Vector3 right = Vector3.Cross(Vector3.up, forward);
        switch (shape)
        {
            case EnemyMove.TelegraphShape.Circle:
                count = Segments + 1;
                for (int i = 0; i < count; i++)
                {
                    float a = i * Mathf.PI * 2f / Segments;
                    points[i] = origin + (forward * Mathf.Cos(a) + right * Mathf.Sin(a)) * size * scale;
                }
                break;

            case EnemyMove.TelegraphShape.Cone:
                count = Segments + 3;
                float half = Mathf.Min(width, 359f) * .5f;
                points[0] = origin;
                for (int i = 0; i <= Segments; i++)
                {
                    float a = Mathf.Lerp(-half, half, i / (float)Segments);
                    points[i + 1] = origin + Quaternion.AngleAxis(a, Vector3.up) * forward * size * scale;
                }
                points[Segments + 2] = origin;
                break;

            default: // Lane: fills along its length
                count = 5;
                float halfWidth = width * .5f;
                float length = size * scale;
                points[0] = origin - right * halfWidth;
                points[1] = origin - right * halfWidth + forward * length;
                points[2] = origin + right * halfWidth + forward * length;
                points[3] = origin + right * halfWidth;
                points[4] = points[0];
                break;
        }

        for (int i = 0; i < count; i++) points[i] = OnGround(points[i]);
        line.positionCount = count;
        line.SetPositions(points);
    }

    private Vector3 OnGround(Vector3 point)
    {
        Vector3 top = new Vector3(point.x, origin.y + 3f, point.z);
        if (Physics.Raycast(top, Vector3.down, out RaycastHit hit, 8f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
            return hit.point + Vector3.up * Lift;
        return new Vector3(point.x, origin.y + Lift, point.z);
    }
}
