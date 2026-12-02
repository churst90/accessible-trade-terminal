namespace AccessibleTrader.Core.Services.Accessibility
{
    /// <summary>
    /// One signal painted on the bar still forming. <paramref name="Key"/> is series and
    /// component; <paramref name="Look"/> is "Large red cross." when Settings &gt; Speech
    /// describes looks, else empty.
    /// </summary>
    internal sealed record FormingSignal(string Key, string Series, string Name, string Message, string Look = "");

    /// <summary>
    /// The heads-up for a signal that has not confirmed yet (Settings &gt; Narration, "Narrate
    /// indicator signals as they form", off by default). Cody, 2026-12-02: <i>"when a large
    /// green dot or red x appears, it is spoken, if it disappears it should be spoken and it's
    /// already included in the narration ladder anyway so it'll be read at close time."</i>
    ///
    /// <para>
    /// A signal on the live bar can flicker on and off with every tick, so nothing is said until
    /// it has stayed <see cref="Hold"/>; one that comes and goes inside that is never heard. Once
    /// said, it is "gone" only after it has stayed away <see cref="Hold"/> too. At the close the
    /// ladder reads the ones that confirmed, as it always has; this adds "did not confirm" for a
    /// signal the user was told about that is not on the closed bar — unless "gone" already said
    /// so. Nothing is carried into the next bar.
    /// </para>
    ///
    /// <para>
    /// Time is read on each update the chart already makes (every tick), not from a timer of its
    /// own, so on a quiet market the words can come a little after the 3 seconds.
    /// </para>
    ///
    /// <para>
    /// What this returns names the indicator, not the chart; the caller leads it with the chart
    /// ("BTCUSDT 1h, ..."), see <c>AutoNarrationService.OnChart</c>.
    /// </para>
    /// </summary>
    internal sealed class FormingSignalWatcher
    {
        /// <summary>How long a signal must stay — or stay away — before it is spoken.</summary>
        public static readonly TimeSpan Hold = TimeSpan.FromSeconds(3);

        private sealed class Seen
        {
            public required FormingSignal Signal;
            public DateTime FirstSeen;
            public DateTime? AwaySince;
            public bool Spoken;
        }

        private readonly Dictionary<string, Seen> _seen = new();
        private int _bar = -1;

        /// <summary>
        /// The signals on the forming bar <paramref name="bar"/> at <paramref name="now"/>; returns
        /// what to say about them, or null. A different bar than last time, without a
        /// <see cref="Close"/> between (another chart, a reload), starts over silently.
        /// </summary>
        public string? Update(IReadOnlyList<FormingSignal> present, int bar, DateTime now)
        {
            if (bar != _bar) { _seen.Clear(); _bar = bar; }

            var words = new List<string>();
            var here = new HashSet<string>();
            foreach (var signal in present)
            {
                here.Add(signal.Key);
                if (!_seen.TryGetValue(signal.Key, out var seen))
                    _seen[signal.Key] = seen = new Seen { Signal = signal, FirstSeen = now };
                seen.Signal = signal;
                seen.AwaySince = null;
                if (!seen.Spoken && now - seen.FirstSeen >= Hold)
                {
                    seen.Spoken = true;
                    words.Add($"{signal.Series} forming: {Sentence(signal.Message)}{LookAfter(signal)}");
                }
            }

            foreach (var (key, seen) in _seen.ToList())
            {
                if (here.Contains(key)) continue;
                // Never said: it flickered. Forget it, so coming back starts the hold again.
                if (!seen.Spoken) { _seen.Remove(key); continue; }
                seen.AwaySince ??= now;
                if (now - seen.AwaySince.Value >= Hold)
                {
                    words.Add($"{seen.Signal.Series} {seen.Signal.Name} gone.{LookAfter(seen.Signal)}");
                    _seen.Remove(key);
                }
            }

            return words.Count == 0 ? null : string.Join(" ", words);
        }

        /// <summary>
        /// The forming bar closed. <paramref name="onClosedBar"/> is what is painted on it now;
        /// returns "did not confirm" for each signal that was said forming and is not there, or
        /// null. Forgets everything either way.
        /// </summary>
        public string? Close(IReadOnlyList<FormingSignal> onClosedBar)
        {
            var confirmed = onClosedBar.Select(s => s.Key).ToHashSet();
            var words = _seen.Values
                .Where(s => s.Spoken && !confirmed.Contains(s.Signal.Key))
                .Select(s => $"{s.Signal.Series} {s.Signal.Name} did not confirm.{LookAfter(s.Signal)}")
                .ToList();
            _seen.Clear();
            _bar = -1;
            return words.Count == 0 ? null : string.Join(" ", words);
        }

        /// <summary>Forget everything without a word (the setting was switched off).</summary>
        public void Reset() { _seen.Clear(); _bar = -1; }

        /// <summary>
        /// " Large red cross." after the line, as the ladder adds it. A gone or unconfirmed
        /// signal is no longer drawn, so it says the look it had when last seen.
        /// </summary>
        private static string LookAfter(FormingSignal signal)
            => string.IsNullOrWhiteSpace(signal.Look) ? "" : " " + signal.Look.Trim();

        private static string Sentence(string text)
        {
            string t = text.Trim();
            return t.Length > 0 && ".!?".Contains(t[^1]) ? t : t + ".";
        }
    }
}
