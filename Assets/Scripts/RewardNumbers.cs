using System.Globalization;
using UnityEngine;

internal static class RewardNumbers
{
    public static string Percent(float points) =>
        (Mathf.Abs(points) >= 1f ? points.ToString("0", CultureInfo.InvariantCulture) : Number(points)) + "%";

    public static string Number(float value) =>
        value.ToString(FormatFor(value), CultureInfo.InvariantCulture);

    // Keep at least one significant digit for small changes such as 0.05 seconds.
    private static string FormatFor(float value)
    {
        float size = Mathf.Abs(value);
        if (size == 0f || size >= 0.1f) return "0.#";
        if (size >= 0.01f) return "0.##";
        if (size >= 0.001f) return "0.###";
        return "0.#######";
    }

    public static string Comparison(float before, float after, string suffix, string resultColor)
    {
        // Keep small changes visible even when both endpoints round to the same tenth.
        string format = FormatFor(after - before);
        string from = before.ToString(format, CultureInfo.InvariantCulture);
        string to = after.ToString(format, CultureInfo.InvariantCulture);
        if (from == "0") from = Number(before);
        if (to == "0") to = Number(after);
        string result = to + suffix;
        if (resultColor != null) result = $"<color=#{resultColor}>{result}</color>";
        return $"{from}{suffix} -> {result}";
    }
}
