using System.Globalization;
using System.Text;

namespace AccessibleTrader.Core.PineScript.Host;

/// <summary>
/// What one website visitor keeps and runs (Cody, 2026-12-27): at most <see cref="MaxSaved"/> saved
/// scripts, libraries and strategies of each kind, each at most <see cref="MaxSourceBytes"/> long, and at
/// most <see cref="MaxRunning"/> Pine scripts on their charts at once, across every tab. A guest
/// (<see cref="Keeps"/> false) can add and run scripts, but they are kept only for the visit: they are written
/// to the guest's own folder and deleted with the rest of their setup, and keeping them needs an account.
/// The desktop has none of these limits (no instance).
/// </summary>
public sealed class PineAccountLimits
{
    private readonly Func<bool> _keeps;

    /// <param name="keeps">Asked at each save, because a visitor is known to be a guest only once their
    /// page has connected.</param>
    public PineAccountLimits(int maxSaved = 50, int maxSourceBytes = 200 * 1024, int maxRunning = 5, Func<bool>? keeps = null)
    {
        MaxSaved = Math.Max(1, maxSaved);
        MaxSourceBytes = Math.Max(1024, maxSourceBytes);
        MaxRunning = Math.Max(1, maxRunning);
        _keeps = keeps ?? (() => true);
    }

    public int MaxSaved { get; }
    public int MaxSourceBytes { get; }
    public int MaxRunning { get; }

    /// <summary>False for a guest: what they add is kept for the visit only, and they are told so once.</summary>
    public bool Keeps => _keeps();

    /// <summary>Why another cannot be added when <paramref name="saved"/> are kept already, or null.</summary>
    public string? RefuseAnother(int saved, string kind = "scripts and libraries") => saved >= MaxSaved
        ? $"You have {Count(MaxSaved)} saved {kind}, the most the website keeps. Delete one to add another."
        : null;

    /// <summary>Why <paramref name="source"/> is too long to keep, or null.</summary>
    public string? RefuseSource(string source)
    {
        int bytes = Encoding.UTF8.GetByteCount(source);
        if (bytes <= MaxSourceBytes) return null;
        return $"This script is {Kb(bytes)} kilobytes. The website accepts scripts up to {Kb(MaxSourceBytes)} kilobytes. Shorten it and try again.";
    }

    /// <summary>Why another Pine script cannot go on a chart when <paramref name="running"/> are on the
    /// visitor's charts already, or null.</summary>
    public string? RefuseRunning(int running) => running >= MaxRunning
        ? $"You have {Count(MaxRunning)} Pine scripts on your charts, the most the website runs at once. Remove one from a chart to add another."
        : null;

    private static string Count(int n) => n.ToString(CultureInfo.InvariantCulture);

    private static string Kb(int bytes) => ((bytes + 1023) / 1024).ToString(CultureInfo.InvariantCulture);
}

/// <summary>A Pine script refused a place on the chart by <see cref="PineAccountLimits.RefuseRunning"/>;
/// the message is the sentence to say.</summary>
public sealed class PineLimitException(string message) : InvalidOperationException(message);
