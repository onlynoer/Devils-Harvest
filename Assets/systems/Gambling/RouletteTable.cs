using System.Collections.Generic;
using TMPro;
using UnityEngine;

/// <summary>
/// The Devil's Roulette in the Gambling Den. Throw creature bodies onto the felt (drop them from the hotbar), then
/// press the red, black or green button on the table's rail. Win on red or black (18 pockets each) and every body
/// on the table comes back worth 2x as much (meat at the altar and coins at the dealer), on green (the single 0) 6x.
/// Lose and the bodies sink into the table. The stake shown is what the dealer would pay for them today.
///
/// The spin is simulated the moment a button is pressed (see <see cref="RouletteWheel"/>): where the ball comes to
/// rest is the result, settled and saved right then, and the wheel then plays that very spin.
/// A floating label over the felt shows what's on the table, then the spin and its result.
/// </summary>
[DisallowMultipleComponent]
public sealed class RouletteTable : MonoBehaviour
{
    public RouletteWheel wheel;
    [Tooltip("Played when a bet wins / loses.")]
    public AudioClip winSting, loseSting;
    public AudioSource stingAudio;
    [Tooltip("Played when a bet button is pressed.")]
    public AudioClip buttonClick;

    [Header("Betting area (table space)")]
    [Tooltip("Centre of the felt, at its surface.")]
    public Vector3 feltCentre = new Vector3(0f, .86f, 0f);
    [Tooltip("Half the felt's size inside the rails (x along the table, y across it).")]
    public Vector2 feltHalfSize = new Vector2(1.3f, .6f);
    [Tooltip("Bodies within this distance of the wheel's centre (in the bowl) don't count as bets.")]
    public float wheelClearance = .6f;

    [Header("Floating label")]
    public TMP_Text label;
    [Tooltip("Seconds the result stays up before the label goes back to showing the stake.")]
    public float resultSeconds = 6f;

    public bool Spinning => wheel != null && wheel.Spinning;

    /// <summary>Raised when the ball settles: true if the bet won. (The den's lights flash with it.)</summary>
    public event System.Action<bool> Settled;

    private readonly List<CreatureBody> onFelt = new List<CreatureBody>();
    private float nextScan, showStakeAt;
    private string shownStake;

    private void Start()
    {
        if (stingAudio != null) SettingsManager.Route(stingAudio, AudioChannel.SFX);
        Scan();
        ShowStake(true);
    }

    /// <summary>What a body is worth on the table (the dealer's price today, with any earlier winnings).</summary>
    public static int Worth(CreatureBody body) => body != null ? body.CoinWorth : 0;

    /// <summary>The bodies lying on the felt that aren't already riding on a spin.</summary>
    public IReadOnlyList<CreatureBody> OnFelt => onFelt;

    public int StakeValue
    {
        get
        {
            int total = 0;
            foreach (var body in onFelt) total += Worth(body);
            return total;
        }
    }

    private bool IsOnFelt(CreatureBody body)
    {
        if (body == null || body.Item == null || body.Staked || body.Forfeit || !body.AtRest) return false;
        Vector3 local = transform.InverseTransformPoint(body.LyingAt) - feltCentre;
        // a body resting on the rail counts too (the rails are .1 m wide)
        if (Mathf.Abs(local.x) > feltHalfSize.x + .12f || Mathf.Abs(local.z) > feltHalfSize.y + .12f || local.y < -.12f || local.y > .9f) return false;
        if (wheel != null && wheel.wheel != null)
        {
            Vector3 fromWheel = body.LyingAt - wheel.wheel.position;
            fromWheel.y = 0f;
            if (fromWheel.magnitude < wheelClearance * transform.lossyScale.x) return false; // the table may be scaled
        }
        return true;
    }

    private void Scan()
    {
        onFelt.Clear();
        foreach (var body in CreatureBody.All)
            if (IsOnFelt(body)) onFelt.Add(body);
    }

    // ---------------------------------------------------------------- buttons

    public bool CanBet => !Spinning && onFelt.Count > 0;

    public string ButtonPrompt(RouletteWheel.Pocket colour)
    {
        if (Spinning) return "the wheel is spinning...";
        if (onFelt.Count == 0) return "throw creatures onto the felt to bet (" + GameInput.GetBindingText(GameAction.Drop) + ")";
        int stake = StakeValue;
        return "bet on " + colour.ToString().ToUpper() + ": win and your creatures are worth x" + RouletteWheel.Payout(colour) + " (" + stake * RouletteWheel.Payout(colour) + " coins)";
    }

    /// <summary>
    /// Bets everything on the felt on <paramref name="colour"/> for <paramref name="player"/>. The spin is simulated
    /// now and settled (paid, or the bodies forfeited) and saved before the wheel plays it.
    /// </summary>
    public bool Bet(RouletteWheel.Pocket colour, WeaponSystem player)
    {
        Scan();
        if (!CanBet || wheel == null) return false;
        if (stingAudio != null && buttonClick != null) stingAudio.PlayOneShot(buttonClick);

        int stake = 0;
        var riding = new List<CreatureBody>();
        foreach (var body in onFelt)
        {
            if (body == null) continue;
            stake += Worth(body);
            body.Staked = true; // can't be picked up off a spinning bet
            riding.Add(body);
        }
        onFelt.Clear();

        int pocket = wheel.Plan(Random.Range(int.MinValue, int.MaxValue));
        RouletteWheel.Pocket landed = RouletteWheel.Pockets[pocket];
        int number = RouletteWheel.Numbers[pocket];
        int payout = landed == colour ? RouletteWheel.Payout(colour) : 0;
        int won = stake * payout;
        foreach (var body in riding)
        {
            if (payout > 0) body.ValueMultiplier *= payout; // each body is now worth that many times more (meat and coins)
            else body.Forfeit = true;                       // gone as far as saving is concerned
        }
        SaveGameService.SaveActive(); // settled now: quitting mid-spin changes nothing

        SetLabel("No more bets!", stake + " coins on " + Colour(colour, colour.ToString().ToUpper()));
        showStakeAt = float.PositiveInfinity;
        StartCoroutine(wheel.Play(() => Settle(number, landed, payout, won, riding)));
        return true;
    }

    private void Settle(int number, RouletteWheel.Pocket landed, int payout, int won, List<CreatureBody> bodies)
    {
        if (stingAudio != null)
        {
            var clip = won > 0 ? winSting : loseSting;
            if (clip != null) stingAudio.PlayOneShot(clip);
        }
        string pocket = Colour(landed, number + " " + landed.ToString().ToUpper());
        if (won > 0)
        {
            foreach (var body in bodies) if (body != null) body.Staked = false; // yours again: pick them up
            SetLabel(pocket + "  ·  YOU WIN", "your creatures are worth <color=#ffd27a>x" + payout + "</color>  ·  now " + won + " coins  ·  take them back");
        }
        else
        {
            var names = new List<string>();
            foreach (var body in bodies) if (body != null) { names.Add(body.DisplayName); body.SinkAway(1.2f); }
            SetLabel(pocket, "the house keeps your " + JoinNames(names));
        }
        showStakeAt = Time.time + resultSeconds;
        Settled?.Invoke(won > 0);
    }

    // ---------------------------------------------------------------- catching thrown bodies

    [Tooltip("How hard the felt catches a body thrown over it (horizontal speed lost per second), so it lands on the table instead of sailing past.")]
    public float catchStrength = 14f;
    [Tooltip("Pull (m/s²) drawing a body over or hanging off the felt in towards the betting layout, so long bodies don't drape over the rail and slide off.")]
    public float gather = 9f;
    [Tooltip("Where on the felt (table space) thrown bodies are drawn to.")]
    public Vector3 gatherPoint = new Vector3(.45f, .86f, 0f);

    private void FixedUpdate()
    {
        float keep = Mathf.Exp(-catchStrength * Time.fixedDeltaTime);
        foreach (var body in CreatureBody.All)
        {
            if (body == null || body.Forfeit || body.Parts == null) continue;
            if ((body.LyingAt - transform.position).sqrMagnitude > 25f) continue;
            foreach (var rb in body.Parts)
            {
                if (rb == null || rb.isKinematic) continue;
                Vector3 local = transform.InverseTransformPoint(rb.position) - feltCentre;
                if (Mathf.Abs(local.x) > feltHalfSize.x + .5f || Mathf.Abs(local.z) > feltHalfSize.y + .5f || local.y < -.5f || local.y > 1.6f) continue;
                Vector3 v = rb.linearVelocity;
                Vector3 toward = transform.TransformPoint(gatherPoint) - rb.position;
                toward.y = 0f;
                // only bodies still in the air or hanging past the rail are drawn in: one lying on the felt stays put
                bool loose = local.y > .35f || Mathf.Abs(local.x) > feltHalfSize.x - .05f || Mathf.Abs(local.z) > feltHalfSize.y - .05f;
                Vector3 pull = loose && toward.sqrMagnitude > .0025f ? toward.normalized * gather * Mathf.Clamp01(toward.magnitude / .4f) * Time.fixedDeltaTime : Vector3.zero;
                rb.linearVelocity = new Vector3(v.x * keep + pull.x, v.y, v.z * keep + pull.z);
                rb.angularVelocity *= keep;
            }
        }
    }

    // ---------------------------------------------------------------- label

    private void Update()
    {
        if (Time.time >= nextScan)
        {
            nextScan = Time.time + .25f;
            if (!Spinning) Scan();
        }
        if (!Spinning && Time.time >= showStakeAt) ShowStake(false);
        FaceCamera();
    }

    private void ShowStake(bool force)
    {
        int stake = StakeValue;
        string key = onFelt.Count + ":" + stake;
        if (!force && key == shownStake && showStakeAt == 0f) return; // already showing this, live
        shownStake = key;
        showStakeAt = 0f; // keep following the felt
        if (onFelt.Count == 0)
            SetLabel("Devil's Roulette", "throw creatures onto the felt, then press a colour");
        else
            SetLabel("<color=#ffd27a>" + stake + " coins</color> on the table",
                onFelt.Count + (onFelt.Count == 1 ? " creature" : " creatures") + "  ·  red / black: worth x2 (" + stake * 2 + ")  ·  green: x6 (" + stake * 6 + ")");
    }

    private void SetLabel(string heading, string line)
    {
        if (label != null) label.text = heading + "\n<size=55%>" + line + "</size>";
    }

    private void FaceCamera()
    {
        if (label == null) return;
        var camera = Camera.main;
        if (camera == null) return;
        Vector3 away = label.transform.position - camera.transform.position;
        away.y = 0f;
        if (away.sqrMagnitude > .001f) label.transform.rotation = Quaternion.LookRotation(away);
    }

    private static string Colour(RouletteWheel.Pocket pocket, string text)
    {
        string hex = pocket == RouletteWheel.Pocket.Red ? "#ff4a3d" : pocket == RouletteWheel.Pocket.Green ? "#3fd46f" : "#c9c4bc";
        return "<color=" + hex + ">" + text + "</color>";
    }

    private static string JoinNames(List<string> names)
    {
        if (names.Count == 0) return "bet";
        if (names.Count == 1) return names[0];
        return string.Join(", ", names.GetRange(0, names.Count - 1)) + " and " + names[names.Count - 1];
    }
}
