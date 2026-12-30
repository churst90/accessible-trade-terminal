using System.Security.Cryptography;
using AccessibleTrader.Core.Services.Sharing;

namespace AccessibleTrader.WebHost.Services.Sharing
{
    /// <summary>
    /// What one side of a remote assistance session hears from the other. A browser session's
    /// attachment implements it and moves each call onto its own circuit.
    /// </summary>
    public interface IRemoteAssistSide
    {
        /// <summary>To the person asking for help: <paramref name="helperName"/> wants control, named with
        /// the end of their account id ("Cody (…7f3a)", <see cref="RemoteAssistHub.Named"/>). Answer with
        /// <see cref="RemoteAssistHub.Answer"/>.</summary>
        void AskedToAllow(string helperName);
        /// <summary>Both sides: the session is running with <paramref name="otherName"/> ("Sam (…4b2c)").</summary>
        void Connected(string otherName);
        /// <summary>A sentence for this side while the session goes on (the idle warning).</summary>
        void Notice(string said);
        /// <summary>The other side's chart changed: its form, and the key that did it (helper only).</summary>
        void FormArrived(string json, string? keyEcho);
        /// <summary>The other side's cursor is on the bar at <paramref name="barTimeUtc"/>.</summary>
        void CursorArrived(DateTime barTimeUtc);
        /// <summary>To the person helped: the helper asked for the next (+1) or previous (-1) tab.</summary>
        void TabStepAsked(int delta);
        /// <summary>To the helper: the other side's chart tabs by name, the one in front, and the last
        /// tab choice (<see cref="RemoteAssistHub.TabGo"/>) that side has answered.</summary>
        void TabsArrived(IReadOnlyList<string> names, int front, int answered) { }
        /// <summary>To the person helped: the helper chose tab <paramref name="index"/>, which they saw
        /// named <paramref name="name"/>; <paramref name="choice"/> counts the helper's choices.</summary>
        void TabGoAsked(int index, string name, int choice) { }
        /// <summary>The session is over, and the sentence that says why.</summary>
        void Ended(string why);
    }

    /// <summary>The answer to a helper's ID: refused, with the sentence, or waiting for Allow.</summary>
    public sealed record RemoteJoinResult(bool Waiting, string Said);

    /// <summary>
    /// <b>The server's side of remote assistance: one person asks, one helper connects, and only
    /// chart forms pass between them.</b>
    ///
    /// <para>Sam asks (<see cref="Ask"/>) and gets an ID of <see cref="IdLength"/> characters with no
    /// look-alikes, good for <see cref="IdLifetime"/> or one connection. Cody gives the ID
    /// (<see cref="Join"/>); Sam hears his name and must allow it (<see cref="Answer"/>). Then each
    /// side's chart form passes to the other through <see cref="Send"/>, read and cleaned the way a
    /// shared chart's is (<see cref="SharedChartHub.Clean"/>). Nothing else has a way across: there
    /// is no call here for an order, a key, a setting or an alert.</para>
    ///
    /// <para>Every call names the caller by the signed-in user id its own browser session holds, and
    /// is checked against the session: only Sam answers, only the connected helper drives, and a
    /// stranger who knows an ID that is already in use gets nothing. Ctrl+Alt+R from either side,
    /// either browser closing, or <see cref="IdleLimit"/> with nothing from the helper ends it.</para>
    ///
    /// <para>Names are shown with the last characters of the account id (<see cref="Named"/>), so two
    /// people who chose the same display name can be told apart before anyone presses Allow.</para>
    ///
    /// <para>Guessing: <see cref="WrongIdsPerMinute"/> wrong IDs a minute an account, and
    /// <see cref="WrongIdsPerMinuteServer"/> for the whole server, after which every ID is refused
    /// for the rest of the minute. 8 characters from 30 is about 6.6e11 IDs.</para>
    /// </summary>
    public sealed class RemoteAssistHub
    {
        /// <summary>No 0/O, 1/I/L, and no U (it reads like V on some voices and in braille).</summary>
        public const string Alphabet = "ABCDEFGHJKMNPQRSTVWXYZ23456789";
        public const int IdLength = 8;
        public static readonly TimeSpan IdLifetime = TimeSpan.FromMinutes(10);
        public static readonly TimeSpan AllowLifetime = TimeSpan.FromMinutes(2);
        public static readonly TimeSpan IdleLimit = TimeSpan.FromMinutes(30);
        public const int WrongIdsPerMinute = 5;
        public const int WrongIdsPerMinuteServer = 200;
        public const int MaxSendsPerWindow = 30;
        public static readonly TimeSpan SendWindow = TimeSpan.FromSeconds(10);
        /// <summary>Cursor moves and tab steps in a <see cref="SendWindow"/>; the page sends the bar
        /// the cursor rests on, so arrowing fast stays well under.</summary>
        public const int MaxMovesPerWindow = 100;
        /// <summary>The person helped hears this long before <see cref="IdleLimit"/> ends a quiet session.</summary>
        public static readonly TimeSpan IdleWarning = TimeSpan.FromMinutes(1);
        public const string Expired = "Request expired, no access was given.";

        private readonly TimeProvider _clock;
        private readonly ILogger<RemoteAssistHub> _log;
        private readonly object _gate = new();
        private readonly Dictionary<string, Session> _byId = new(StringComparer.Ordinal);
        private readonly Dictionary<string, (DateTimeOffset Start, int Count)> _wrong = new(StringComparer.Ordinal);
        private (DateTimeOffset Start, int Count) _wrongServer;

        public RemoteAssistHub(TimeProvider clock, ILogger<RemoteAssistHub> log)
        {
            _clock = clock;
            _log = log;
        }

        private enum Stage { Waiting, Asking, Connected }

        private sealed class Session
        {
            public required string Id { get; init; }
            public required string SamUserId { get; init; }
            public required string SamName { get; init; }
            public required IRemoteAssistSide Sam { get; init; }
            public required DateTimeOffset Created { get; init; }
            public Stage Stage { get; set; }
            public string? HelperUserId { get; set; }
            public string? HelperName { get; set; }
            public IRemoteAssistSide? Helper { get; set; }
            public DateTimeOffset AskedAt { get; set; }
            public DateTimeOffset ConnectedAt { get; set; }
            public DateTimeOffset LastFromHelper { get; set; }
            public bool Warned { get; set; }
            public DateTimeOffset SendWindowStart { get; set; }
            public int Sends { get; set; }
            public DateTimeOffset MoveWindowStart { get; set; }
            public int Moves { get; set; }
        }

        /// <summary>
        /// Sam asks for help: a new ID (shown "K7M4-QP2X"). Any earlier ID or session of Sam's ends
        /// first: one at a time. Null, with the reason, without a display name (the helper is told
        /// who they are helping).
        /// </summary>
        public string? Ask(string samUserId, string samName, IRemoteAssistSide sam, out string? why)
        {
            ArgumentException.ThrowIfNullOrEmpty(samUserId);
            why = null;
            if (LinkedTabForm.Plain(samName, 30).Trim().Length == 0)
            {
                why = "Choose a display name first, on your account page. Your helper is told it.";
                return null;
            }
            EndAsking(samUserId);
            var now = _clock.GetUtcNow();
            Session s;
            var later = new List<Action>();
            lock (_gate)
            {
                Sweep(now, later);
                string id;
                do id = NewId(); while (_byId.ContainsKey(id));
                s = new Session
                {
                    Id = id, SamUserId = samUserId, SamName = LinkedTabForm.Plain(samName, 30).Trim(), Sam = sam, Created = now,
                };
                _byId[id] = s;
            }
            later.ForEach(Tell);
            _log.LogInformation("Remote assistance {SessionId} asked by {UserId}", LogMark(s.Id), samUserId);
            return s.Id;
        }

        /// <summary>
        /// Cody gives Sam's ID. Spaces, dashes and case do not matter. Every refusal says the same
        /// thing whether the ID never existed, ran out or is in use, so the answer gives nothing away.
        /// </summary>
        public RemoteJoinResult Join(string helperUserId, string helperName, string typedId, IRemoteAssistSide helper)
        {
            ArgumentException.ThrowIfNullOrEmpty(helperUserId);
            const string Refused = "That ID did not work. Check it with the person you are helping; an ID lasts 10 minutes.";
            var now = _clock.GetUtcNow();
            if (LinkedTabForm.Plain(helperName, 30).Trim().Length == 0)
                return new(false, "Choose a display name first, on your account page. The person you help is told it.");
            string id = Normalize(typedId);
            Session? s = null;
            var later = new List<Action>();
            RemoteJoinResult? refused = null;
            lock (_gate)
            {
                Sweep(now, later);
                if (TooManyWrong(helperUserId, now))
                    refused = new(false, "Too many IDs that did not work. Wait a minute and try again.");
                else if (id.Length != IdLength || !_byId.TryGetValue(id, out s) || s.Stage != Stage.Waiting)
                {
                    CountWrong(helperUserId, now);
                    refused = new(false, Refused);
                }
                else if (s.SamUserId == helperUserId)
                    refused = new(false, "That is your own ID. Give it to the person helping you.");
                else
                {
                    s.Stage = Stage.Asking;
                    s.HelperUserId = helperUserId;
                    s.HelperName = LinkedTabForm.Plain(helperName, 30).Trim();
                    s.Helper = helper;
                    s.AskedAt = now;
                }
            }
            later.ForEach(Tell);
            if (refused != null) return refused;
            string helperNamed = Named(s!.HelperName!, helperUserId);
            Tell(() => s.Sam.AskedToAllow(helperNamed));
            return new(true, $"Waiting for {Named(s.SamName, s.SamUserId)} to allow it.");
        }

        /// <summary>Sam's Allow or Deny. Only Sam's own session can answer; one answer per request.</summary>
        public bool Answer(string samUserId, string id, bool allow)
        {
            var now = _clock.GetUtcNow();
            Session? s;
            lock (_gate)
            {
                if (!_byId.TryGetValue(id ?? "", out s) || s.SamUserId != samUserId || s.Stage != Stage.Asking)
                    return false;
                if (!allow || now - s.AskedAt > AllowLifetime)
                {
                    _byId.Remove(s.Id);
                }
                else
                {
                    s.Stage = Stage.Connected;
                    s.ConnectedAt = now;
                    s.LastFromHelper = now;
                }
            }
            if (s.Stage != Stage.Connected)
            {
                if (allow)
                {
                    Tell(() => s.Helper!.Ended(Expired));
                    Tell(() => s.Sam.Ended(Expired));
                }
                else Tell(() => s.Helper!.Ended($"{s.SamName} said no."));
                return true;
            }
            _log.LogInformation("Remote assistance {SessionId}: {HelperId} connected to {UserId}",
                LogMark(s.Id), s.HelperUserId, s.SamUserId);
            Tell(() => s.Helper!.Connected(Named(s.SamName, s.SamUserId)));
            Tell(() => s.Sam.Connected(Named(s.HelperName!, s.HelperUserId!)));
            return true;
        }

        /// <summary>
        /// One side's chart form to the other. False, with the reason, for anyone not in this running
        /// session, a refused form, or forms coming too fast. <paramref name="keyEcho"/> ("Alt+A, Add
        /// Indicator") is passed only from the helper to Sam, as plain text.
        /// </summary>
        public bool Send(string userId, string id, string json, string? keyEcho, out string? why)
        {
            why = null;
            if (!TryConnected(userId, id, out var s, out bool fromHelper))
            {
                why = "There is no remote assistance session.";
                return false;
            }
            if (!TakeSend(s))
            {
                why = "Changes are coming too fast. The last one was not sent.";
                return false;
            }
            if (!SharedChartHub.Clean(json, out var clean, out why)) return false;
            if (fromHelper)
            {
                string? echo = string.IsNullOrWhiteSpace(keyEcho) ? null : LinkedTabForm.Plain(keyEcho, 80);
                Tell(() => s.Sam.FormArrived(clean, echo));
            }
            else
            {
                Tell(() => s.Helper!.FormArrived(clean, null));
            }
            return true;
        }

        /// <summary>One side's cursor moved to a bar; the other side's cursor follows.</summary>
        public bool Cursor(string userId, string id, DateTime barTimeUtc)
        {
            if (!TryConnected(userId, id, out var s, out bool fromHelper) || !TakeMove(s)) return false;
            var other = fromHelper ? s.Sam : s.Helper!;
            Tell(() => other.CursorArrived(barTimeUtc));
            return true;
        }

        /// <summary>The most tabs a list from Sam carries, and the most characters a tab's name keeps.</summary>
        public const int MaxTabs = 50;
        public const int MaxTabName = 60;

        /// <summary>
        /// Sam's chart tabs, for the helper's tab bar (Ctrl+Alt+Shift+T on Sam's chart): each tab's
        /// name, the one in front, and the helper's last choice Sam has answered. Names only: a tab's
        /// chart crosses only when it comes to the front, as the form <see cref="Send"/> carries.
        /// </summary>
        public bool Tabs(string samUserId, string id, IReadOnlyList<string> names, int front, int answered)
        {
            if (!TryConnected(samUserId, id, out var s, out bool fromHelper) || fromHelper) return false;
            if (names.Count == 0 || names.Count > MaxTabs || front < 0 || front >= names.Count) return false;
            var clean = names.Select(n => LinkedTabForm.Plain(n, MaxTabName)).ToList();
            Tell(() => s.Helper!.TabsArrived(clean, front, answered));
            return true;
        }

        /// <summary>
        /// The helper chose one of Sam's tabs by number. The name they saw goes with it, so Sam's side
        /// brings that tab up only if it is still that chart: a tab Sam closed or opened in between
        /// never brings up a different one.
        /// </summary>
        public bool TabGo(string helperUserId, string id, int index, string name, int choice)
        {
            if (!TryConnected(helperUserId, id, out var s, out bool fromHelper) || !fromHelper) return false;
            if (index < 0 || index >= MaxTabs || !TakeMove(s)) return false;
            string named = LinkedTabForm.Plain(name, MaxTabName);
            Tell(() => s.Sam.TabGoAsked(index, named, choice));
            return true;
        }

        /// <summary>The helper's next or previous tab: Sam's tab in front changes, and Sam's form comes back.</summary>
        public bool TabStep(string helperUserId, string id, int delta)
        {
            if (!TryConnected(helperUserId, id, out var s, out bool fromHelper) || !fromHelper) return false;
            int step = Math.Sign(delta);
            if (step == 0 || !TakeMove(s)) return false;
            Tell(() => s.Sam.TabStepAsked(step));
            return true;
        }

        /// <summary>Either side ends it (Ctrl+Alt+R, signing out, closing the terminal). The other hears why.</summary>
        public bool End(string userId, string id)
        {
            Session? s;
            lock (_gate)
            {
                if (!_byId.TryGetValue(id ?? "", out s) || (s.SamUserId != userId && s.HelperUserId != userId))
                    return false;
                _byId.Remove(s.Id);
            }
            bool byHelper = s.HelperUserId == userId && s.SamUserId != userId;
            Finish(s, byHelper ? s.HelperName ?? "Your helper" : s.SamName, byHelper);
            return true;
        }

        /// <summary>A new request: this person's own earlier request ends first. The people they are
        /// helping stay: asking for help for themselves must not drop up to five others.</summary>
        public void EndAsking(string userId) =>
            EndWhere(s => s.SamUserId == userId, _ => false);

        /// <summary>Everything this person had running here, as asker or helper, ends.</summary>
        public void EndAllOf(string userId) =>
            EndWhere(s => s.SamUserId == userId || s.HelperUserId == userId, s => s.HelperUserId == userId);

        /// <summary>
        /// A browser session closed: the sessions it was a side of end. Only that page's, so a
        /// person with the terminal open twice keeps a session running in the other.
        /// </summary>
        public void EndSide(IRemoteAssistSide side) =>
            EndWhere(s => ReferenceEquals(s.Sam, side) || ReferenceEquals(s.Helper, side),
                s => ReferenceEquals(s.Helper, side));

        private void EndWhere(Func<Session, bool> which, Func<Session, bool> byHelper)
        {
            List<Session> gone;
            lock (_gate)
            {
                gone = _byId.Values.Where(which).ToList();
                foreach (var s in gone) _byId.Remove(s.Id);
            }
            foreach (var s in gone)
            {
                bool helper = byHelper(s);
                Finish(s, helper ? s.HelperName ?? "Your helper" : s.SamName, helper);
            }
        }

        /// <summary>
        /// Ends sessions whose helper has been quiet for <see cref="IdleLimit"/>, and stale IDs. The person
        /// helped is warned <see cref="IdleWarning"/> before; anything from the helper clears the warning.
        /// </summary>
        public void Sweep()
        {
            var now = _clock.GetUtcNow();
            List<Session> idle;
            var later = new List<Action>();
            lock (_gate)
            {
                Sweep(now, later);
                idle = _byId.Values.Where(s => s.Stage == Stage.Connected && now - s.LastFromHelper >= IdleLimit).ToList();
                foreach (var s in idle) _byId.Remove(s.Id);
                foreach (var s in _byId.Values.Where(s => s.Stage == Stage.Connected && !s.Warned
                                                          && now - s.LastFromHelper >= IdleLimit - IdleWarning))
                {
                    s.Warned = true;
                    var sam = s.Sam;
                    string said = $"Remote assistance ends in 1 minute. Nothing has come from {s.HelperName} for "
                                  + $"{(IdleLimit - IdleWarning).TotalMinutes:F0} minutes.";
                    later.Add(() => sam.Notice(said));
                    // The helper is the one who can stop it ending, so it hears too (naming whom it
                    // is about is the helper page's job when it helps several people).
                    var helper = s.Helper;
                    if (helper != null)
                    {
                        string toHelper = $"Remote assistance ends in 1 minute. Nothing has come from you for "
                                          + $"{(IdleLimit - IdleWarning).TotalMinutes:F0} minutes.";
                        later.Add(() => helper.Notice(toHelper));
                    }
                }
            }
            later.ForEach(Tell);
            foreach (var s in idle)
            {
                const string why = "Remote assistance ended after 30 minutes with nothing from the helper.";
                Tell(() => s.Sam.Ended(why));
                Tell(() => s.Helper!.Ended(why));
                Logged(s, now);
            }
        }

        /// <summary>Whether this user is in a running session, and which side (for the keys' gate).</summary>
        public bool IsConnected(string userId, string id) => TryConnected(userId, id, out _, out _, touch: false);

        // ── Inside ──────────────────────────────────────────────────────────────────────

        private bool TryConnected(string userId, string id, out Session s, out bool fromHelper, bool touch = true)
        {
            lock (_gate)
            {
                fromHelper = false;
                if (!_byId.TryGetValue(id ?? "", out s!) || s.Stage != Stage.Connected) return false;
                if (s.HelperUserId == userId && s.SamUserId != userId) fromHelper = true;
                else if (s.SamUserId != userId) return false;
                if (fromHelper && touch)
                {
                    s.LastFromHelper = _clock.GetUtcNow();
                    s.Warned = false;
                }
                return true;
            }
        }

        private bool TakeSend(Session s)
        {
            var now = _clock.GetUtcNow();
            lock (_gate)
            {
                if (now - s.SendWindowStart >= SendWindow) { s.SendWindowStart = now; s.Sends = 0; }
                if (s.Sends >= MaxSendsPerWindow) return false;
                s.Sends++;
                return true;
            }
        }

        private bool TakeMove(Session s)
        {
            var now = _clock.GetUtcNow();
            lock (_gate)
            {
                if (now - s.MoveWindowStart >= SendWindow) { s.MoveWindowStart = now; s.Moves = 0; }
                if (s.Moves >= MaxMovesPerWindow) return false;
                s.Moves++;
                return true;
            }
        }

        private void Finish(Session s, string whoEnded, bool byHelper)
        {
            if (s.Stage == Stage.Connected)
            {
                string said = $"{whoEnded} ended remote assistance.";
                Tell(() => (byHelper ? s.Sam : s.Helper!).Ended(said));
                Tell(() => (byHelper ? s.Helper! : s.Sam).Ended("Remote assistance ended."));
                Logged(s, _clock.GetUtcNow());
            }
            else if (byHelper)
            {
                // The helper gave up before Allow: Sam's ID is spent, so Sam is told to ask again.
                Tell(() => s.Helper!.Ended("Request cancelled."));
                Tell(() => s.Sam.Ended($"{whoEnded} cancelled. Press Ctrl+Alt+R to ask for help again."));
            }
            else
            {
                if (s.Helper != null) Tell(() => s.Helper.Ended($"{s.SamName} cancelled the request."));
                Tell(() => s.Sam.Ended("Request for help cancelled."));
            }
        }

        private void Logged(Session s, DateTimeOffset now) =>
            _log.LogInformation("Remote assistance {SessionId} ended: {HelperId} helped {UserId} for {Minutes:F0} minutes",
                LogMark(s.Id), s.HelperUserId, s.SamUserId, (now - s.ConnectedAt).TotalMinutes);

        /// <summary>
        /// An ID as the log names it: its first 3 characters, so a log line can be matched to a
        /// session but a reader of the log cannot type the ID within its 10 minutes.
        /// </summary>
        public static string LogMark(string id) => id.Length <= 3 ? "…" : id[..3] + "…";

        /// <summary>
        /// IDs that ran out, and requests nobody answered. Called under the lock; what each side is
        /// told goes in <paramref name="later"/>, said once the lock is let go.
        /// </summary>
        private void Sweep(DateTimeOffset now, List<Action> later)
        {
            foreach (var s in _byId.Values.ToList())
            {
                bool stale = (s.Stage == Stage.Waiting && now - s.Created > IdLifetime)
                             || (s.Stage == Stage.Asking && now - s.AskedAt > AllowLifetime);
                if (!stale) continue;
                _byId.Remove(s.Id);
                var helper = s.Helper;
                var sam = s.Sam;
                string said = s.Stage == Stage.Asking
                    ? Expired
                    : "Your assistance ID ran out. Press Ctrl+Alt+R to get a new one.";
                if (helper != null) later.Add(() => helper.Ended(Expired));
                later.Add(() => sam.Ended(said));
            }
            foreach (var key in _wrong.Where(kv => now - kv.Value.Start >= TimeSpan.FromMinutes(1)).Select(kv => kv.Key).ToList())
                _wrong.Remove(key);
        }

        private bool TooManyWrong(string userId, DateTimeOffset now)
        {
            if (now - _wrongServer.Start < TimeSpan.FromMinutes(1) && _wrongServer.Count >= WrongIdsPerMinuteServer)
                return true;
            return _wrong.TryGetValue(userId, out var w) && now - w.Start < TimeSpan.FromMinutes(1)
                   && w.Count >= WrongIdsPerMinute;
        }

        private void CountWrong(string userId, DateTimeOffset now)
        {
            _wrong[userId] = _wrong.TryGetValue(userId, out var w) && now - w.Start < TimeSpan.FromMinutes(1)
                ? (w.Start, w.Count + 1)
                : (now, 1);
            _wrongServer = now - _wrongServer.Start < TimeSpan.FromMinutes(1)
                ? (_wrongServer.Start, _wrongServer.Count + 1)
                : (now, 1);
        }

        /// <summary>What a person typed or pasted, as an ID: letters and digits only, upper case.</summary>
        public static string Normalize(string? typed) =>
            new((typed ?? "").Where(char.IsLetterOrDigit).Select(char.ToUpperInvariant).Take(IdLength + 1).ToArray());

        /// <summary>An ID as it is read out: two groups of four, letters spaced ("K 7 M 4, Q P 2 X").</summary>
        public static string Spoken(string id) =>
            id.Length == IdLength
                ? string.Join(' ', id[..4].ToCharArray()) + ", " + string.Join(' ', id[4..].ToCharArray())
                : id;

        /// <summary>
        /// A display name with the last four characters of the account id: "Cody (…7f3a)". The id is
        /// the server's, so a person who copies another's display name still ends with their own suffix.
        /// </summary>
        public static string Named(string name, string userId) =>
            $"{name} (…{(userId.Length <= 4 ? userId : userId[^4..])})";

        /// <summary>An ID as it is shown and copied: "K7M4-QP2X".</summary>
        public static string Shown(string id) => id.Length == IdLength ? id[..4] + "-" + id[4..] : id;

        private static string NewId()
        {
            Span<char> c = stackalloc char[IdLength];
            for (int i = 0; i < IdLength; i++) c[i] = Alphabet[RandomNumberGenerator.GetInt32(Alphabet.Length)];
            return new string(c);
        }

        private void Tell(Action a)
        {
            try { a(); }
            catch (Exception ex) { _log.LogWarning(ex, "A remote assistance side could not be told"); }
        }
    }
}

namespace AccessibleTrader.WebHost.Services.Sharing
{
    /// <summary>Every <see cref="Tick"/>: IDs that ran out, requests nobody answered, and helpers gone quiet (hosted only).</summary>
    public sealed class RemoteAssistSweeper(RemoteAssistHub hub, ILogger<RemoteAssistSweeper> log) : BackgroundService
    {
        /// <summary>Often enough that the 1-minute warning comes close to a minute before the end.</summary>
        public static readonly TimeSpan Tick = TimeSpan.FromSeconds(15);

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            using var timer = new PeriodicTimer(Tick);
            while (await timer.WaitForNextTickAsync(stoppingToken).ConfigureAwait(false))
            {
                try { hub.Sweep(); }
                catch (Exception ex) { log.LogWarning(ex, "Remote assistance sweep failed"); }
            }
        }
    }
}
