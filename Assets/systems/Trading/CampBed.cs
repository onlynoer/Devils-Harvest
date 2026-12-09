using UnityEngine;

/// <summary>
/// The camp bed. Once today's quota is offered, hold Interact (E) on it to sleep: the screen fades out, the next
/// day starts at sunrise (as if the clock had run out), you wake rested at full health. Before the quota is met
/// the prompt says how much meat is still owed. Needs a Collider (on this object or a child).
/// </summary>
public sealed class CampBed : MonoBehaviour, IHoldInteractable
{
    [Tooltip("Seconds Interact must be held to lie down.")]
    [Min(.1f)] public float holdSeconds = 1f;
    [Tooltip("Where the player stands after waking (optional). Empty = where they were.")]
    public Transform wakePoint;

    private WeaponSystem sleeper;
    private float elapsed;
    private string cachedPrompt;
    private int cachedDay = -1, cachedRemaining = -1;
    private bool cachedMet;

    public float Progress => Mathf.Clamp01(elapsed / holdSeconds);

    private static QuotaDays Days => QuotaDays.Current;
    private static bool CanSleep => Days != null && Days.HasClock && Days.Met && !Days.Won && Days.Day < QuotaDays.LastDay && !SleepScreen.IsSleeping;

    public string GetPrompt(WeaponSystem user)
    {
        var days = Days;
        if (days == null || !days.HasClock) return null;
        if (days.Won) return "The devil's debt is paid";
        if (SleepScreen.IsSleeping) return null;
        if (days.Day != cachedDay || days.Met != cachedMet || days.Remaining != cachedRemaining || cachedPrompt == null)
        {
            cachedDay = days.Day;
            cachedMet = days.Met;
            cachedRemaining = days.Remaining;
            cachedPrompt = days.Met
                ? days.Day >= QuotaDays.LastDay ? "Rest" : "sleep until morning"
                : "Can't sleep yet  ·  offer more meat";
        }
        return cachedPrompt;
    }

    public bool CanInteract(WeaponSystem user) => CanSleep && user.TryGetComponent(out Player player) && player.IsAlive;

    public void Interact(WeaponSystem user)
    {
        if (sleeper == null && CanInteract(user)) sleeper = user;
    }

    private void OnDisable()
    {
        sleeper = null;
        elapsed = 0f;
    }

    private void Update()
    {
        if (sleeper == null) return;
        if (!GameInput.GameplayEnabled || !sleeper.isActiveAndEnabled || sleeper.CurrentInteractable != (IInteractable)this ||
            !GameInput.IsHeld(GameAction.Interact) || !CanInteract(sleeper))
        {
            sleeper = null;
            elapsed = 0f;
            return;
        }
        if ((elapsed += Time.deltaTime) < holdSeconds) return;

        WeaponSystem player = sleeper;
        sleeper = null;
        elapsed = 0f;
        SleepScreen.Sleep(Days.Day + 1, () => WakeUp(player));
    }

    /// <summary>Runs while the screen is black: the new day begins and the player is rested.</summary>
    private void WakeUp(WeaponSystem user)
    {
        var days = Days;
        if (days != null && days.Met && !days.Won) days.StartNextDay();
        if (user == null) return;
        if (user.TryGetComponent(out Player player) && player.IsAlive) player.Heal(player.MaxHealth);
        if (wakePoint != null && user.TryGetComponent(out CharacterController body))
        {
            body.enabled = false;
            user.transform.SetPositionAndRotation(wakePoint.position, Quaternion.Euler(0f, wakePoint.eulerAngles.y, 0f));
            body.enabled = true;
        }
    }
}
