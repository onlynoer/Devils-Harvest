using UnityEngine;

/// <summary>
/// The main menu's camera: drifts slowly back and forth round a point of interest on the night island (the altar),
/// with a gentle rise and fall and a slight lean toward the mouse. Runs on unscaled time.
/// Placed and aimed by the MainMenu backdrop builder.
/// </summary>
public sealed class MenuBackdropCamera : MonoBehaviour
{
    [Tooltip("What the camera circles and looks toward.")]
    public Vector3 focus;
    [Tooltip("Where the camera looks, relative to the focus (shifts the subject off-centre, away from the menu).")]
    public Vector3 lookOffset;
    [Tooltip("Horizontal distance from the focus (m).")]
    public float distance = 26f;
    [Tooltip("Height above the focus (m).")]
    public float height = 6f;
    [Tooltip("Compass bearing of the camera from the focus at the middle of its sweep (degrees).")]
    public float baseYaw;
    [Tooltip("How far it swings either side of baseYaw (degrees).")]
    public float sweep = 9f;
    [Tooltip("Seconds for one full swing there and back.")]
    [Min(1f)] public float period = 70f;
    [Tooltip("Rise and fall (m).")]
    public float bob = .6f;
    [Tooltip("How far the view leans toward the mouse (degrees).")]
    public float mouseLean = 1.5f;

    private Vector2 lean;

    private void LateUpdate()
    {
        float t = Time.unscaledTime * Mathf.PI * 2f / period;
        float yaw = baseYaw + Mathf.Sin(t) * sweep;
        Vector3 from = Quaternion.Euler(0f, yaw, 0f) * Vector3.forward * distance;
        transform.position = focus + from + Vector3.up * (height + Mathf.Sin(t * 1.7f) * bob);

        Vector2 mouse = Vector2.zero;
        var pointer = UnityEngine.InputSystem.Mouse.current;
        if (pointer != null && Screen.width > 0 && Screen.height > 0)
        {
            Vector2 p = pointer.position.ReadValue();
            mouse = new Vector2(p.x / Screen.width - .5f, p.y / Screen.height - .5f) * 2f;
            mouse = Vector2.ClampMagnitude(mouse, 1f);
        }
        lean = Vector2.Lerp(lean, mouse, 1f - Mathf.Exp(-Time.unscaledDeltaTime * 2f));

        Quaternion look = Quaternion.LookRotation(focus + lookOffset - transform.position, Vector3.up);
        transform.rotation = look * Quaternion.Euler(-lean.y * mouseLean, lean.x * mouseLean, 0f);
    }
}
