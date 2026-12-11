using System;
using TMPro;
using UnityEngine;

/// <summary>
/// The devil's calendar: 50 days, each <see cref="DaySeconds"/> long, each with a meat quota to offer at the altar.
/// The quota (and everything else, through <see cref="Difficulty"/>) grows day by day.
///
/// A day ends when its clock runs out. If the quota was met, the next day starts at sunrise. If not, the deep night
/// goes on (darker, more enemies, every one hunting) until the altar is fed, and then the next dawn comes.
/// Meeting day 50's quota wins the game.
/// </summary>
[DefaultExecutionOrder(-40)]
public sealed class QuotaDays : MonoBehaviour
{
    public const int DaySeconds = 480;
    public const int LastDay = 50;
    public const int FirstQuota = 10, LastQuota = 152;

    public TMP_Text objective;
    public TMP_FontAsset displayFont;
    public AudioClip revealSound;

    /// <summary>The calendar in the scene (null outside the Island).</summary>
    public static QuotaDays Current { get; private set; }
    /// <summary>0 on day 1, rising to 1 on the last day. Spawners scale with this. 0 without a calendar.</summary>
    public static float Difficulty => Current != null && Current.HasClock ? Current.DayDifficulty : 0f;
    /// <summary>Raised when a new day starts (the new day number).</summary>
    public event Action<int> NewDay;
    /// <summary>Raised when the day's quota is met at the altar.</summary>
    public event Action QuotaMet;

    private SaveProgress progress;
    private HarvestTrade trade;

    public bool HasClock => progress != null;
    public int Day => progress != null ? Mathf.Clamp(progress.day, 1, LastDay) : 1;
    public float DayDifficulty => (Day - 1) / (float)(LastDay - 1);
    public static int QuotaFor(int day) =>
        Mathf.RoundToInt(Mathf.Lerp(FirstQuota, LastQuota, (Mathf.Clamp(day, 1, LastDay) - 1) / (float)(LastDay - 1)));
    public int Quota => QuotaFor(Day);
    public int Offered => progress.meatOffered;
    public int Remaining => Mathf.Max(0, Quota - progress.meatOffered);
    public float OfferedFraction => Mathf.Clamp01(progress.meatOffered / (float)Quota);
    public bool Met => Remaining == 0;
    /// <summary>All 50 days survived.</summary>
    public bool Won => progress != null && progress.firstQuotaResult == WonResult;
    /// <summary>The altar takes meat until the day's quota is met (day or night).</summary>
    public bool Accepting => progress != null && !Met && !Won;
    public int SecondsLeft => Mathf.CeilToInt(Mathf.Max(0, DaySeconds - progress.firstDayElapsed));
    /// <summary>Meat on hand: the balance plus what the carried bodies are worth.</summary>
    public int Carried => progress.meat + (Trade != null ? Trade.CarriedBodyMeat : 0);
    public int Coins => progress.coins;
    public bool ReadyToOffer => Accepting && Carried >= Remaining;
    public float DayFraction => Mathf.Clamp01(progress.firstDayElapsed / DaySeconds);
    /// <summary>How dark it is: 0 in daylight, rising from dusk to 1 at full night (matches IslandDaylight).</summary>
    public float Night => HasClock ? NightAt(DayFraction) : 0f;
    /// <summary>Darkness for a point in the day: light until late afternoon, dusk round sunset (.8), full night at 1.</summary>
    public static float NightAt(float dayFraction) => Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.62f, .96f, dayFraction));
    /// <summary>True once the day's clock has run out: the deep night, until the quota is met.</summary>
    public bool DayOver => HasClock && DayFraction >= 1f;

    // SaveProgress.firstQuotaResult: 0 a day in progress, 1 today's quota met, 3 all days survived
    // (2 was the old one-day "expired"; such saves simply carry on)
    private const int MetResult = 1, WonResult = 3;

    private HarvestTrade Trade
    {
        get
        {
            if (trade == null) trade = GetComponent<HarvestTrade>();
            return trade;
        }
    }

    private void OnEnable() => Current = this;
    private void OnDisable() { if (Current == this) Current = null; }

    private void Start()
    {
        if (objective != null && progress != null)
        {
            Ensure<CarryBeacons>().Bind(this);
            Ensure<OfferingTracker>().Bind(this, SaveGameService.ConsumeNewHarvest());
        }
        Ensure<IslandDaylight>().Bind(this);
    }

    // the add-ons are normally already on this object (set up in the scene); added here only if missing
    private T Ensure<T>() where T : Component => TryGetComponent(out T found) ? found : gameObject.AddComponent<T>();

    public void Bind(SaveProgress world)
    {
        progress = world;
        if (progress.day < 1) progress.day = 1;
        if (progress.firstQuotaResult == 2) progress.firstQuotaResult = 0;
    }

    /// <summary>Jumps the day clock to a fraction of the day (testing, or a future rest/sleep feature).</summary>
    public void SkipTo(float dayFraction)
    {
        if (progress != null) progress.firstDayElapsed = Mathf.Clamp01(dayFraction) * DaySeconds;
    }

    /// <summary>Records meat offered at the altar; marks the day (or the whole game) done when the quota is met.</summary>
    public void Offer(int meat)
    {
        if (progress == null || meat <= 0) return;
        bool wasMet = Met;
        progress.meatOffered += meat;
        if (Met) progress.firstQuotaResult = Day >= LastDay ? WonResult : MetResult;
        SaveGameService.SaveActive();
        if (Met && !wasMet) QuotaMet?.Invoke();
    }

    /// <summary>Starts the next day at sunrise (also used by tests). Unspent meat, coins and bodies carry over.</summary>
    public void StartNextDay()
    {
        if (progress == null || Day >= LastDay) return;
        progress.day = Day + 1;
        progress.meatOffered = 0;
        progress.firstDayElapsed = 0f;
        progress.firstQuotaResult = 0;
        SaveGameService.SaveActive();
        NewDay?.Invoke(progress.day);
    }

    private void Update()
    {
        if (progress == null || GamePause.IsPaused) return;
        if (Won) return; // the game is won: the clock stops (the pause menu leads back to the main menu)
        progress.firstDayElapsed = Mathf.Min(DaySeconds, progress.firstDayElapsed + Time.deltaTime);
        if (Met && DayOver) StartNextDay();
    }
}
