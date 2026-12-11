using System.Collections;
using UnityEngine;

/// <summary>
/// One of the red / black / green buttons on the roulette table's rail. Look at it and press Interact to bet
/// everything on the felt on its colour (see <see cref="RouletteTable"/>).
/// </summary>
[DisallowMultipleComponent]
public sealed class RouletteBetButton : MonoBehaviour, IInteractable
{
    public RouletteTable table;
    public RouletteWheel.Pocket colour;
    [Tooltip("The part that sinks when pressed.")]
    public Transform cap;

    private Vector3 capRest;
    private Coroutine pressing;

    private void Awake()
    {
        if (cap != null) capRest = cap.localPosition;
    }

    public string GetPrompt(WeaponSystem user) => table != null ? table.ButtonPrompt(colour) : null;
    public bool CanInteract(WeaponSystem user) => table != null && table.CanBet;

    public void Interact(WeaponSystem user)
    {
        if (table == null || !table.Bet(colour, user)) return;
        if (cap != null)
        {
            if (pressing != null) StopCoroutine(pressing);
            pressing = StartCoroutine(Press());
        }
    }

    private IEnumerator Press()
    {
        for (float t = 0f; t < .35f; t += Time.deltaTime)
        {
            float down = t < .08f ? t / .08f : 1f - (t - .08f) / .27f;
            cap.localPosition = capRest - Vector3.up * .012f * Mathf.Clamp01(down);
            yield return null;
        }
        cap.localPosition = capRest;
        pressing = null;
    }
}
