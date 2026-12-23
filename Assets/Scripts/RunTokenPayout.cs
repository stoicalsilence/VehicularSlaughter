using TMPro;
using UnityEngine;
using UnityEngine.UI;
using static SalvageMenuLayout;

internal sealed class RunTokenPayout
{
    private readonly RunReport report;
    private readonly TextMeshProUGUI remaining, tokens, note;
    private readonly RectTransform flying, receiver;
    private readonly Image[] sparks;
    private readonly Vector2[] directions;
    private readonly AudioSource sound;
    private readonly AudioClip tick, victory;
    private readonly float flightTime;
    private readonly Vector2 departure, arrival;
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
        var view = ui.Begin(ui.Screens.payout);
        view.rate.text = report.KillTokenRate == 100
            ? VSTokens.KillsPerToken + " kills per token"
            : VSTokens.Multiplier(report.KillTokenRate) + " VS Tokens from kills";
        remaining = view.remaining;
        remaining.text = report.Kills.ToString("N0");
        tokens = view.tokens;
        receiver = view.receiver;
        flying = view.flying;
        departure = flying.anchoredPosition;
        arrival = receiver.anchoredPosition;
        note = view.note;
        sparks = view.sparks;
        directions = new Vector2[sparks.Length];
        for (int i = 0; i < sparks.Length; i++)
            directions[i] = sparks[i].rectTransform.localRotation * Vector3.right;
        elapsed = -.28f;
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
            remaining.text = (report.Kills - VSTokens.KillsForTokens(paid + 1, report.KillTokenRate)).ToString("N0");
            flying.anchoredPosition = departure;
            flying.localRotation = Quaternion.identity;
            flying.gameObject.SetActive(true);
            inFlight = true;
        }
        else if (paid == report.KillTokens && report.Won && !bonusShown && elapsed >= .45f)
        {
            bonusShown = true;
            note.text = report.ChallengeBonus > 0
                ? $"+{report.BossTokens} boss, +{report.ChallengeBonus} first clear"
                : $"Boss defeated   +{report.BossTokens} VS Tokens";
            Land(paid + report.BossTokens + report.ChallengeBonus, victory);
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
