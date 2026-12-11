using System;
using UnityEngine;

/// <summary>
/// Blood Moon days. From day <see cref="FirstDay"/>, every 7th day, plus now and then a random one (never two in a
/// row), the whole day turns: a red haze by day, a blood-red moon at night. It's dangerous and it pays:
/// <list type="bullet">
/// <item>night enemies come in greater numbers, faster, and more of them hunt; an extra Lurker stalks;</item>
/// <item>secret animal variants turn up twice as often;</item>
/// <item>bodies are worth <see cref="PayBonus"/>x the meat and coins.</item>
/// </list>
/// Which days are blood days is fixed for each save (worked out from its id), so nothing extra is saved and a
/// reload never changes it. <see cref="BloodMoonEffects"/> does the sky, banners and the moonrise event.
/// </summary>
public static class BloodMoon
{
    public const int FirstDay = 3;
    public const int EveryDays = 7;
    /// <summary>Chance of a blood moon on any other day.</summary>
    public const float RandomChance = .12f;
    public const float PayBonus = 1.5f;
    public const float SecretChanceScale = 2f;
    public const float NightCrowdScale = 1.7f, NightRateScale = 1.5f, NightHuntBonus = .35f;

    /// <summary>Testing: makes every day a blood day (BloodMoonEffects ▸ Force Blood Moon).</summary>
    public static bool Forced { get; set; }

    /// <summary>0 normally; while a blood day runs, how far it has taken hold (some by day, fully at night).</summary>
    public static float Strength { get; internal set; }

    /// <summary>Raised when the blood moon rises at dusk.</summary>
    public static event Action Rose;
    internal static void RaiseRose() => Rose?.Invoke();

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics() { Forced = false; Strength = 0f; Rose = null; }

    /// <summary>True on a blood day (in the Island, with a day clock).</summary>
    public static bool Today => QuotaDays.Current != null && QuotaDays.Current.HasClock && IsBloodDay(QuotaDays.Current.Day);

    /// <summary>Whether <paramref name="day"/> is a blood day in the current save.</summary>
    public static bool IsBloodDay(int day)
    {
        if (Forced) return true;
        if (day < FirstDay) return false;
        if (day % EveryDays == 0) return true;
        if (Guaranteed(day - 1) || Guaranteed(day + 1)) return false; // keeps them apart
        return Roll(day) && !Roll(day - 1);
    }

    private static bool Guaranteed(int day) => day >= FirstDay && day % EveryDays == 0;
    private static bool Roll(int day) => day >= FirstDay && Hash(Seed, day) < RandomChance;

    private static string Seed => SaveGameService.ActiveSave?.id ?? "";

    /// <summary>A stable 0–1 value for this save and day (the same on every machine and every run).</summary>
    private static float Hash(string seed, int day)
    {
        uint h = 2166136261;
        foreach (char c in seed) { h ^= c; h *= 16777619; }
        h ^= (uint)day; h *= 16777619;
        h ^= h >> 15; h *= 0x2c1b3c6d; h ^= h >> 12;
        return (h & 0xFFFFFF) / (float)0x1000000;
    }

    /// <summary>A body's meat or coin value today.</summary>
    public static int Pay(int value) => Today ? Mathf.RoundToInt(value * PayBonus) : value;

    public static float SecretChance => Today ? SecretChanceScale : 1f;
    public static float NightCrowd => Today ? NightCrowdScale : 1f;
    public static float NightRate => Today ? NightRateScale : 1f;
    public static float NightHunt => Today ? NightHuntBonus : 0f;
    public static int ExtraLurkers => Today ? 1 : 0;
}
