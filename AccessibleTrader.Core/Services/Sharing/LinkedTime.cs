using System.Globalization;

namespace AccessibleTrader.Core.Services.Sharing;

/// <summary>
/// When a shared chart last changed, or a log line happened, in the words the accessibility lead set
/// (docs/SHARED_CHARTS_DESIGN.md): relative and absolute together, so the time means something both
/// to someone who was away and to someone comparing it with a clock. Said on request, never on a timer.
/// </summary>
public static class LinkedTime
{
    /// <summary>
    /// "just now"; "12 minutes ago, at 14:05 UTC"; "3 hours ago, at 14:05 UTC"; "yesterday at 14:05 UTC";
    /// "last Monday at 14:05 UTC" within a week; "on 22 December 2026 at 14:05 UTC" after that.
    /// </summary>
    public static string Said(DateTimeOffset at, DateTimeOffset now)
    {
        var utc = at.ToUniversalTime();
        var today = now.ToUniversalTime();
        var gap = today - utc;
        string clock = utc.ToString("HH:mm", CultureInfo.InvariantCulture) + " UTC";

        if (gap < TimeSpan.FromMinutes(1)) return "just now";
        if (gap < TimeSpan.FromHours(1))
        {
            int minutes = (int)gap.TotalMinutes;
            return $"{Count(minutes, "minute")} ago, at {clock}";
        }

        int days = (today.Date - utc.Date).Days;
        if (days == 0) return $"{Count((int)gap.TotalHours, "hour")} ago, at {clock}";
        if (days == 1) return $"yesterday at {clock}";
        if (days < 7) return $"last {utc.ToString("dddd", CultureInfo.InvariantCulture)} at {clock}";
        return $"on {utc.ToString("d MMMM yyyy", CultureInfo.InvariantCulture)} at {clock}";
    }

    /// <summary>The machine-readable form for a <c>&lt;time datetime&gt;</c>.</summary>
    public static string Machine(DateTimeOffset at) =>
        at.ToUniversalTime().ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture);

    private static string Count(int n, string unit) =>
        n == 1 ? $"1 {unit}" : $"{n.ToString(CultureInfo.InvariantCulture)} {unit}s";
}
