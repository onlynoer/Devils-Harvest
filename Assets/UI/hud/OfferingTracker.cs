using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// The offering card (top right): the day, what to do, a bar filling as today's quota is fed to the altar, and the
/// meat being carried. At the start of a harvest and each new day it opens large in the middle of the screen
/// (the day's demand) and then settles into the corner. A new day also fades in from black.
/// </summary>
public sealed class OfferingTracker : MonoBehaviour
{
    private QuotaDays day;
    [Header("Built (Bake in the editor; made at runtime if empty)")]
    [SerializeField] private RectTransform card, fill;
    [SerializeField] private TMP_Text heading, demand, barLabel, carrying, coins;
    [SerializeField] private Image border, barBack, barFill, dawn;
    [SerializeField] private OfferingSeal seal;
    [SerializeField] private AudioSource voice;
    private float revealTime, payoffTime, dawnTime, shownFill = -1f;
    private bool lastMet, lastExpanded, lastDeep, lastBlood;
    private int lastOffered = -1, lastCarried = -1, lastCoins = -1, lastDay = -1;

    private const float RevealSeconds = 2.65f, DawnSeconds = 1.6f, Width = 748f;
    private static readonly Color Gold = new Color(.97f, .78f, .53f);
    private static readonly Color Red = new Color(.93f, .27f, .19f);
    private static readonly Color Blood = new Color(.58f, .20f, .16f);

    public void Bind(QuotaDays source, bool fresh)
    {
        day = source;
        day.NewDay += OnNewDay;
        lastMet = day.Met;
        if (card == null || barFill == null || dawn == null) Build(source);

        if (fresh && day.Accepting) Reveal();
        Render();
    }

    /// <summary>Editor bake: builds the card now so the scene carries it.</summary>
    public void BakeInEditor(QuotaDays source)
    {
        if (border != null) DestroyImmediate(border.gameObject);
        if (seal != null) DestroyImmediate(seal.gameObject);
        if (heading != null) DestroyImmediate(heading.gameObject);
        if (barBack != null) DestroyImmediate(barBack.gameObject);
        if (carrying != null) DestroyImmediate(carrying.gameObject);
        if (coins != null) DestroyImmediate(coins.gameObject);
        if (dawn != null) DestroyImmediate(dawn.gameObject);
        Build(source);
    }

    private void Build(QuotaDays source)
    {
        demand = source.objective;
        card = (RectTransform)demand.transform.parent;
        card.sizeDelta = new Vector2(Width, 128);
        var background = card.GetComponent<Image>();
        background.color = new Color(.085f, .038f, .054f, .96f);
        background.raycastTarget = false;
        border = Element("Ember rule", 0, 0, Width, 3).gameObject.AddComponent<Image>();
        border.raycastTarget = false;
        seal = Element("Red sun over the altar", 15, 10, 102, 108).gameObject.AddComponent<OfferingSeal>();
        seal.raycastTarget = false;

        heading = Text("Decree", 124, 10, 600, 24, 20);
        heading.fontStyle = FontStyles.Bold;
        heading.characterSpacing = 3;

        Position(demand.rectTransform, 124, 32, 600, 42);
        demand.enableAutoSizing = true;
        demand.fontSizeMin = 22; demand.fontSizeMax = 31;
        demand.textWrappingMode = TextWrappingModes.NoWrap;
        demand.alignment = TextAlignmentOptions.MidlineLeft;
        if (source.displayFont != null) demand.font = source.displayFont;
        demand.color = new Color(1, .95f, .83f);
        demand.raycastTarget = false;

        // the quota bar: a dark trough, an ember fill, the count on top
        barBack = Element("Quota bar", 125, 78, 600, 20).gameObject.AddComponent<Image>();
        barBack.color = new Color(.03f, .015f, .02f, 1f);
        barBack.raycastTarget = false;
        fill = (RectTransform)new GameObject("Offered", typeof(RectTransform)).transform;
        fill.SetParent(barBack.transform, false);
        fill.anchorMin = Vector2.zero; fill.anchorMax = new Vector2(0f, 1f);
        fill.offsetMin = new Vector2(2f, 2f); fill.offsetMax = new Vector2(-2f, -2f);
        barFill = fill.gameObject.AddComponent<Image>();
        barFill.raycastTarget = false;
        barLabel = Text("Quota count", 0, 0, 600, 20, 15);
        barLabel.rectTransform.SetParent(barBack.transform, false);
        Position(barLabel.rectTransform, 0, 0, 600, 20);
        barLabel.alignment = TextAlignmentOptions.Center;
        barLabel.fontStyle = FontStyles.Bold;
        barLabel.color = new Color(1f, .93f, .82f);

        carrying = Text("Carrying", 125, 100, 420, 24, 19);
        coins = Text("Coins", 545, 100, 180, 24, 17);
        coins.alignment = TextAlignmentOptions.MidlineRight;
        coins.color = new Color(.62f, .9f, .94f);

        // the curtain a new day rises from
        dawn = new GameObject("Dawn curtain", typeof(RectTransform)).AddComponent<Image>();
        var curtain = dawn.rectTransform;
        curtain.SetParent(card.parent, false);
        curtain.anchorMin = Vector2.zero; curtain.anchorMax = Vector2.one;
        curtain.offsetMin = curtain.offsetMax = Vector2.zero;
        dawn.color = Color.clear;
        dawn.raycastTarget = false;
        curtain.SetAsFirstSibling();

        if (voice == null) voice = gameObject.AddComponent<AudioSource>();
        voice.playOnAwake = false;
        voice.pitch = .76f;
    }

    private void OnDestroy()
    {
        if (day != null) day.NewDay -= OnNewDay;
    }

    private void OnNewDay(int number)
    {
        dawnTime = DawnSeconds;
        shownFill = 0f;
        Reveal();
    }

    private void Reveal()
    {
        revealTime = RevealSeconds;
        payoffTime = 0f;
        if (day.revealSound == null) return;
        if (voice == null) { voice = gameObject.AddComponent<AudioSource>(); voice.playOnAwake = false; voice.pitch = .76f; }
        SettingsManager.Route(voice, AudioChannel.SFX);
        voice.PlayOneShot(day.revealSound, .54f);
    }

    private static void Position(RectTransform rect, float x, float y, float w, float h)
    {
        rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0, 1);
        rect.anchoredPosition = new Vector2(x, -y);
        rect.sizeDelta = new Vector2(w, h);
    }

    private RectTransform Element(string name, float x, float y, float w, float h)
    {
        var rect = (RectTransform)new GameObject(name, typeof(RectTransform)).transform;
        rect.SetParent(card, false);
        Position(rect, x, y, w, h);
        return rect;
    }

    private TMP_Text Text(string name, float x, float y, float w, float h, float size)
    {
        var text = Element(name, x, y, w, h).gameObject.AddComponent<TextMeshProUGUI>();
        text.font = TMP_Settings.defaultFontAsset;
        text.fontSize = size;
        text.color = Gold;
        text.alignment = TextAlignmentOptions.MidlineLeft;
        text.raycastTarget = false;
        return text;
    }

    private void LateUpdate()
    {
        if (day == null) return;
        if (day.Met != lastMet)
        {
            if (day.Met) { revealTime = 0f; payoffTime = 1.9f; } // the quota was just paid: show it off
            lastMet = day.Met;
        }
        Render();
        revealTime = Mathf.Max(0, revealTime - Time.deltaTime);
        payoffTime = Mathf.Max(0, payoffTime - Time.deltaTime);
        dawnTime = Mathf.Max(0, dawnTime - Time.deltaTime);
    }

    private void Render()
    {
        // large in the middle while revealing, then into the corner
        float remaining = Mathf.Max(revealTime, payoffTime);
        float compact = 1 - Mathf.SmoothStep(0, 1, Mathf.Clamp01(remaining / .65f));
        card.anchorMin = card.anchorMax = Vector2.Lerp(new Vector2(.5f, .84f), Vector2.one, compact);
        card.pivot = Vector2.Lerp(new Vector2(.5f, 1), Vector2.one, compact);
        card.anchoredPosition = new Vector2(-20, -18) * compact;
        card.localScale = Vector3.one * Mathf.Lerp(1, .67f, compact);
        dawn.color = new Color(0f, 0f, 0f, Mathf.SmoothStep(0f, 1f, dawnTime / DawnSeconds));

        // the bar eases toward what's been offered
        float target = day.OfferedFraction;
        shownFill = shownFill < 0f ? target : Mathf.MoveTowards(shownFill, target, Time.deltaTime * 1.5f);
        fill.anchorMax = new Vector2(shownFill, 1f);
        fill.offsetMax = new Vector2(shownFill > 0f ? -2f : 0f, -2f);

        bool deep = day.DayOver && !day.Met;
        float beat = deep ? Mathf.Pow(Mathf.Abs(Mathf.Sin(Time.time * 2.4f)), 3f) : 0f;
        border.color = day.Met ? Gold : Color.Lerp(deep ? Red : Blood, Gold, beat * .5f);
        seal.color = day.Met ? Gold : Color.Lerp(Red, Gold, beat * .4f);
        barFill.color = day.Met ? Gold : Color.Lerp(new Color(.72f, .16f, .09f), new Color(.98f, .48f, .2f), shownFill);

        bool expanded = compact < .95f;
        if (lastOffered == day.Offered && lastCarried == day.Carried && lastCoins == day.Coins && lastDay == day.Day &&
            lastExpanded == expanded && lastDeep == deep && lastMet == day.Met && lastBlood == BloodMoon.Today) return;
        lastOffered = day.Offered; lastCarried = day.Carried; lastCoins = day.Coins; lastDay = day.Day;
        lastExpanded = expanded; lastDeep = deep; lastBlood = BloodMoon.Today;

        heading.text = day.Won ? "FIFTY DAYS" : lastBlood ? $"DAY {day.Day}  ·  BLOOD MOON" : $"DAY {day.Day}";
        heading.color = lastBlood ? new Color(1f, .28f, .22f) : deep ? new Color(1, .57f, .40f) : Gold;
        demand.text =
            day.Won ? "The devil is satisfied. You survived." :
            day.Met ? (expanded ? "The devil is satisfied" : $"Quota paid. Day {day.Day + 1} comes at dawn") :
            expanded ? $"The devil demands {day.Quota} meat" :
            "Meat offered";
        barLabel.text = $"{day.Offered} / {day.Quota} MEAT";
        carrying.text = day.Won ? "Esc for the menu" : $"Carrying {day.Carried} meat";
        coins.text = day.Coins + " coins";
    }
}
