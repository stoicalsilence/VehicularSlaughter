using TMPro;
using UnityEngine;
using UnityEngine.UI;
using static SalvageMenuLayout;

internal sealed class RunTokenPayout
{
    private readonly RunReport report;
    private readonly TextMeshProUGUI remaining, tokens, note;
    private readonly RectTransform flying, receiver;
    private readonly Image[] sparks = new Image[10];
    private readonly Vector2[] directions = new Vector2[10];
    private readonly AudioSource sound;
    private readonly AudioClip tick, victory;
    private readonly float flightTime;
    private readonly Vector2 departure = new Vector2(231, -128);
    private readonly Vector2 arrival = new Vector2(443, -128);
    private long paid;
    private bool inFlight, bonusShown;
    private float elapsed, burstAge = 1f;

    internal RunTokenPayout(SalvageMenuLayout ui, RunReport report, AudioSource sound, AudioClip victory)
    {
        this.report = report;
        this.sound = sound;
        this.victory = victory;
        tick = Resources.Load<AudioClip>("vstokencime2");
        flightTime = Mathf.Lerp(.38f, .14f, Mathf.InverseLerp(2f, 20f, report.KillTokens));
        ui.Begin(700, 224);
        var card = Plate(ui.Sheet, "Token payout", 0, 0, 700, 224, Ink, Edge, Gold).rectTransform;
        ui.Label(card, "KILL PAYOUT", 30, 12, 300, 41, 24, Paper, true);
        ui.Label(card, VSTokens.KillsPerToken + " kills / token", 365, 12, 304, 41, 20, Muted, false, TextAlignmentOptions.MidlineRight);
        Block(card, "Divider", 30, 59, 640, 1, Edge);
        ui.Label(card, "KILLS", 30, 72, 196, 30, 18, Muted, true);
        remaining = ui.Label(card, report.Kills.ToString("N0"), 30, 95, 209, 66, 49, Paper, true);
        ui.Label(card, "VS TOKENS", 482, 72, 193, 30, 18, Muted, true);
        tokens = ui.Label(card, "+0", 482, 95, 193, 66, 49, Gold, true);
        Block(card, "Transfer path", 231, 127, 212, 2, Edge);
        receiver = CenterIcon(card, 50, arrival);
        flying = CenterIcon(card, 30, departure);
        flying.gameObject.SetActive(false);
        note = ui.Label(card, "", 30, 169, 640, 35, 20, Muted);
        for (int i = 0; i < sparks.Length; i++)
        {
            float angle = (i + .3f) * 2f * Mathf.PI / sparks.Length;
            directions[i] = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
            sparks[i] = Block(card, "Token spark", 0, 0, 7f + i % 3 * 2f, 3f, Color.clear);
            sparks[i].rectTransform.pivot = Vector2.one * .5f;
            sparks[i].rectTransform.localRotation = Quaternion.Euler(0, 0, angle * Mathf.Rad2Deg);
        }
        elapsed = -.28f;
    }

    private static RectTransform CenterIcon(RectTransform parent, float size, Vector2 position)
    {
        var icon = VSTokens.Icon(parent, 0, 0, size);
        icon.pivot = Vector2.one * .5f;
        icon.anchoredPosition = position;
        return icon;
    }

    internal bool Advance(float dt)
    {
        // Speed up the animation only. End-of-payout and victory beats stay readable.
        float ramp = Mathf.Clamp01(paid / 30f);
        elapsed += paid < report.KillTokens ? dt * Mathf.Lerp(1f, 5f, ramp) : dt;
        burstAge += dt;
        if (inFlight)
        {
            float t = Mathf.Clamp01(elapsed / flightTime);
            flying.anchoredPosition = Vector2.Lerp(departure, arrival, t) + Vector2.up * (96f * t * (1f - t));
            flying.localRotation = Quaternion.Euler(0, 0, -180f * t);
            if (t >= 1f)
            {
                inFlight = false;
                flying.gameObject.SetActive(false);
                paid++;
                Land(paid, tick);
            }
        }
        else if (paid < report.KillTokens && elapsed >= .09f)
        {
            elapsed = 0f;
            remaining.text = (report.Kills - (paid + 1) * VSTokens.KillsPerToken).ToString("N0");
            flying.anchoredPosition = departure;
            flying.localRotation = Quaternion.identity;
            flying.gameObject.SetActive(true);
            inFlight = true;
        }
        else if (paid == report.KillTokens && report.Won && !bonusShown && elapsed >= .45f)
        {
            bonusShown = true;
            note.text = "Boss defeated   +10 VS Tokens";
            Land(paid + VSTokens.VictoryBonus, victory);
        }
        float fade = Mathf.Clamp01(burstAge / .22f);
        receiver.localScale = Vector3.one * (1f + .3f * (1f - fade));
        for (int i = 0; i < sparks.Length; i++)
        {
            sparks[i].rectTransform.anchoredPosition = arrival + directions[i] * Mathf.Lerp(15f, 33f + i % 3 * 4f, fade);
            var color = i % 3 == 0 ? Paper : Gold;
            color.a = 1f - fade;
            sparks[i].color = color;
        }
        return paid == report.KillTokens && (!report.Won || bonusShown) && elapsed >= .95f;
    }

    private void Land(long total, AudioClip clip)
    {
        elapsed = burstAge = 0f;
        tokens.text = "+" + total.ToString("N0");
        if (clip != null) sound.PlayOneShot(clip, .55f);
    }
}
