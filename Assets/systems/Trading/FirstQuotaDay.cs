using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

[DefaultExecutionOrder(-40)]
public sealed class FirstQuotaDay : MonoBehaviour
{
    public const int RequiredMeat = 10;
    public const int DaySeconds = 480;
    public TMP_Text objective;
    public TMP_FontAsset displayFont;
    public AudioClip revealSound;
    private SaveProgress progress;
    public int Result => progress.firstQuotaResult;
    public bool Accepting => progress != null && Result == 0 && SecondsLeft > 0;
    public int Remaining => Mathf.Max(0, RequiredMeat - progress.meatOffered);
    public int SecondsLeft => Mathf.CeilToInt(Mathf.Max(0, DaySeconds - progress.firstDayElapsed));
    /// <summary>Meat on hand: the balance plus what the carried bodies are worth.</summary>
    public int Carried => progress.meat + (Trade != null ? Trade.CarriedBodyMeat : 0);
    private HarvestTrade trade;
    private HarvestTrade Trade
    {
        get
        {
            if (trade == null) trade = GetComponent<HarvestTrade>();
            return trade;
        }
    }
    public bool ReadyToOffer => Accepting && Remaining > 0 && Carried >= Remaining;
    public float DayFraction => Mathf.Clamp01(progress.firstDayElapsed / DaySeconds);
    /// <summary>True once a save is bound, so <see cref="DayFraction"/> can be read.</summary>
    public bool HasClock => progress != null;
    /// <summary>How dark it is: 0 in daylight, rising from dusk to 1 at full night (matches IslandDaylight).</summary>
    public float Night => HasClock ? Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.52f, .93f, DayFraction)) : 0f;

    private void Start()
    {
        if (objective != null && progress != null)
        {
            gameObject.AddComponent<QuotaCompass>().Bind(this, objective);
            gameObject.AddComponent<OfferingTracker>().Bind(this, SaveGameService.ConsumeNewHarvest());
        }
        gameObject.AddComponent<IslandDaylight>().Bind(this);
    }

    public void Bind(SaveProgress world) => progress = world;

    /// <summary>Jumps the day clock to a fraction of the day (testing, or a future rest/sleep feature).</summary>
    public void SkipTo(float dayFraction)
    {
        if (progress != null) progress.firstDayElapsed = Mathf.Clamp01(dayFraction) * DaySeconds;
    }

    private void Update()
    {
        if (progress == null || GamePause.IsPaused) return;
        if (Result == 0)
        {
            progress.firstDayElapsed = Mathf.Min(DaySeconds, progress.firstDayElapsed + Time.deltaTime);
            if (Remaining == 0 || SecondsLeft == 0)
            {
                progress.firstQuotaResult = Remaining == 0 ? 1 : 2;
                SaveGameService.SaveActive();
            }
        }
        else if (GameInput.WasPressed(GameAction.ReturnToMenu) && !GetComponent<HarvestTrade>().IsOpen)
        {
            SaveGameService.SaveActive();
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
            SceneManager.LoadScene("MainMenu");
        }
    }
}
