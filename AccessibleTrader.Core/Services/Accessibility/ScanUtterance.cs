namespace AccessibleTrader.Core.Services.Accessibility
{
    /// <summary>
    /// Collects everything a single narration scan found and composes it into ONE phrase.
    ///
    /// <para>
    /// <b>Why.</b> The bar-close narrator used to make up to nine separate <c>Speak</c> calls
    /// inside a single <c>RedrawEvent</c> handler — a marker signal, a broken level, a level
    /// tested again, an approach, a cross, a cloud entry or exit, an oscillator zone change and
    /// an oscillator crossover. On the web head speech is delivered by assigning
    /// <c>MainLayout</c>'s <c>_latestSpeech</c> field, and Blazor batches an entire handler into
    /// one render, so the field was assigned nine times and only the last value ever reached the
    /// DOM. The other eight were never muted or filtered — they were overwritten before a screen
    /// reader could read any of them, and the one that survived was whichever happened to be
    /// last, not whichever mattered. On the desktop head the failure inverts: all nine queue and
    /// the listener cannot get out from under them.
    /// </para>
    ///
    /// <para>
    /// This is the same defect <c>NavigationFeedbackManager</c> was fixed for — its "ONE
    /// UTTERANCE PER BAR" comment describes it exactly — and the narrator was not fixed with it.
    /// Composing first and speaking once is the only arrangement correct on every head, and a
    /// single utterance cannot cut itself off half way through.
    /// </para>
    ///
    /// <para>
    /// <b>The order.</b> One indicator at a time, in the order the scan reached them (the
    /// chart's series order), and inside one indicator the most consequential thing first: a
    /// level that has ceased to exist, then price changing side of one, then the indicator's own
    /// discrete signal, then a level tested again, then an approach to something that has not
    /// happened yet, and last the oscillator commentary and the plain reading.
    /// </para>
    ///
    /// <para>
    /// Until 2026-12-02 the tiers ran ACROSS indicators: every indicator's signals, then every
    /// indicator's crosses, and so on, so one indicator was heard in pieces. Cody: <i>"it'll
    /// read signals for dbsi for example then cipher a then it'll read crossed above dbsi, then
    /// cipher b"</i> and <i>"everything of 1 indicator should be read, not split up."</i>
    /// </para>
    ///
    /// <para>
    /// <b>The series name.</b> Every clause is built already carrying "<c>{series}: </c>", which
    /// read correctly when each was its own utterance and reads as a stutter once they are
    /// joined. The prefix is dropped from a clause whose series is the same as the previous
    /// clause's, so a name is spoken once per run of clauses about that series and again whenever
    /// the utterance moves to another one. Clauses from a user-authored
    /// <c>SignalSpeechTemplate</c> simply do not match the prefix and are left alone.
    /// </para>
    ///
    /// <para>
    /// Lifted out of <c>AutoNarrationService</c> on 2026-09-11 so the same ladder can be composed
    /// with no browser attached (<see cref="HeadlessChart"/>): one composer, one order,
    /// whichever process is speaking.
    /// </para>
    /// </summary>
    internal sealed class ScanUtterance
    {
        /// <summary>A level ceased to exist. The most consequential thing this narrator says.</summary>
        public const int TierBreak = 1;
        /// <summary>
        /// The indicator printed one of its own discrete signals — an entry trigger, a
        /// divergence, a break of structure. Ahead of a cross because this is the call the
        /// indicator was added to the chart to make, while any plotted line gets crossed
        /// routinely.
        /// </summary>
        public const int TierSignal = 2;
        /// <summary>Price changed side of a level or a cloud.</summary>
        public const int TierCross = 3;
        /// <summary>A level was tested again and held.</summary>
        public const int TierTouch = 4;
        /// <summary>Price came within the proximity band of a level. Has not happened yet.</summary>
        public const int TierApproach = 5;
        /// <summary>Oscillator zone changes and crossovers — the most repetitive commentary.</summary>
        public const int TierOscillator = 6;
        /// <summary>
        /// The plain value of a series that narrates by reading rather than by signal — a
        /// volume bar at the close. Last, because it is said on EVERY bar: it is the thing
        /// the cap should drop first when a bar has real news, and the thing that fills the
        /// silence when it does not. See <see cref="SeriesNarrationScope.ReadingComponent"/>.
        /// </summary>
        public const int TierReading = 7;

        /// <summary>
        /// Ceiling on clauses in a desktop NOTIFICATION's ladder, which then ends "And 3 more
        /// items." Speech has no ceiling: Cody, 2026-12-02, <i>"while the chart is open have it
        /// read everything"</i>. Until then speech was capped at five too and the rest were
        /// dropped without a word, which could be heard as a signal gone missing. A long
        /// utterance no longer locks out the arrow keys: the speech router protects an in-flight
        /// utterance for at most <c>SpeechFeedbackRouter.MaxProtectedSpeech</c>.
        ///
        /// <para>
        /// A notification is different: it is read whole by the screen reader as it pops up and
        /// cannot be stopped part way by the trader's next key, and it is shown on screen, so it
        /// keeps the first five and says how many it left out.
        /// </para>
        /// </summary>
        internal const int NotificationMaxClauses = 5;

        private readonly List<(int Tier, int Order, string Series, string Key, string Text, string? Component)> _clauses = new();
        private readonly HashSet<string> _approachSuppressed = new();
        private int _next;

        /// <param name="key">
        /// "{seriesId}:{componentName}" — the key convention used by the scanner's tracking
        /// dictionaries. Identifies which component a clause is about, so two clauses about
        /// the same one can be reconciled.
        /// </param>
        /// <param name="componentName">
        /// The spoken name of the component a SIGNAL clause is about. Given only for clauses
        /// built from a component's own template, which is the kind that may name nothing;
        /// see <see cref="Compose"/> for what it is used for.
        /// </param>
        public void Add(int tier, string seriesName, string key, string? text, string? componentName = null)
        {
            if (string.IsNullOrWhiteSpace(text)) return;
            _clauses.Add((tier, _next++, seriesName, key, text.Trim(), componentName));
        }

        /// <summary>
        /// Price has just crossed this component, so anything said about approaching it is
        /// stale. Separate utterances could get away with the pair — they were minutes apart
        /// in the ordinary case and, on the web head, seven of eight never arrived at all.
        /// In one breath — <i>price crossed above R1 at 103.50, approaching R1 at 103.50</i> —
        /// it is a contradiction: you are not approaching a level you are already past.
        /// </summary>
        public void SuppressApproachFor(string key) => _approachSuppressed.Add(key);

        /// <summary>Whether a clause at this tier has already been added for this series in the current scan.</summary>
        public bool HasClauseAtTier(string seriesName, int tier)
            => _clauses.Any(c => c.Series == seriesName && c.Tier == tier);

        /// <summary>The whole ladder for speech, and the shortened one for a notification.</summary>
        public NarrationLadder? ComposeLadder()
        {
            string spoken = Compose();
            if (spoken.Length == 0) return null;
            return new NarrationLadder(spoken, Compose(NotificationMaxClauses));
        }

        /// <summary>
        /// Indicator by indicator in the order the scan reached them; inside one, tier first and
        /// then the order the scan found them in. With <paramref name="maxClauses"/>, the first
        /// that many and "And N more items." for the rest.
        /// </summary>
        public string Compose(int? maxClauses = null)
        {
            var all = _clauses
                .Where(c => c.Tier != TierApproach || !_approachSuppressed.Contains(c.Key))
                .GroupBy(c => c.Series)
                .OrderBy(g => g.Min(c => c.Order))
                .SelectMany(g => g.OrderBy(c => c.Tier).ThenBy(c => c.Order))
                .ToList();
            int left = maxClauses is int max && all.Count > max ? all.Count - max : 0;
            var kept = left > 0 ? all.Take(maxClauses!.Value).ToList() : all;

            var parts = new List<string>(kept.Count);
            string? prevSeries = null;

            foreach (var clause in kept)
            {
                string text = clause.Text;
                string prefix = clause.Series + ": ";
                bool carriesName = text.StartsWith(prefix, StringComparison.Ordinal);

                if (carriesName)
                {
                    // A level, cross or zone clause is built "{series}: …" because the
                    // series IS the thing it is about ("EMA 50: price crossed above"). The
                    // name is spoken once per run of clauses about that series.
                    if (prevSeries == clause.Series) text = text[prefix.Length..];
                }
                else
                {
                    // ── A SIGNAL IS INTRODUCED BY ITS COMPONENT, NEVER BY ITS SERIES ─────
                    //
                    // Until 2026-09-05 a template clause joined behind another series' clause
                    // was prefixed with the SERIES name, so it would not be heard as the
                    // other series' signal. Cody: "hearing only the component name before the
                    // signal is all that is needed, not the series name, as the user probably
                    // knows what they enabled for narration". He is right about what the
                    // listener already knows — narration is opt-in per series, the person
                    // chose the two or three series that speak — and the component name is
                    // the fact they do NOT have: WHICH of Cipher B's eleven markers fired.
                    //
                    // The component leads only when the template has not already said it.
                    // Most of the shipped templates are the component's own name in a
                    // sentence ("Bullish divergence", "Triple confluence buy, strong
                    // confirmation"), and "Bullish Divergence: Bullish divergence" is the
                    // stutter this replaces.
                    text = SignalClauseSpeech.WithComponentName(text, clause.Component);
                }

                // 47 of those 61 templates also end without a full stop, which read fine as
                // whole utterances and run into the next clause once they are joined.
                if (!".!?".Contains(text[^1])) text += ".";

                parts.Add(text);
                prevSeries = clause.Series;
            }

            if (left > 0) parts.Add(left == 1 ? "And 1 more item." : $"And {left} more items.");
            return string.Join(" ", parts);
        }
    }

    /// <summary>
    /// One bar's ladder two ways: <paramref name="Spoken"/> whole, for speech, and
    /// <paramref name="Brief"/> for a desktop notification — the first
    /// <see cref="ScanUtterance.NotificationMaxClauses"/> and how many more there were. The two
    /// are the same text when the ladder is short.
    /// </summary>
    public sealed record NarrationLadder(string Spoken, string Brief);
}
