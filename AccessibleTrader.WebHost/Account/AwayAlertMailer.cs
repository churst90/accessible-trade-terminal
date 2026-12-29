using System.Text;
using System.Text.Json;

namespace AccessibleTrader.WebHost.Account
{
    /// <summary>One thing that happened while the user was away, for one email.</summary>
    /// <param name="Text">What happened, as the terminal would say it.</param>
    /// <param name="Critical">A liquidation: sent even past the day's limit.</param>
    /// <param name="StopLink">A link that turns the alert off, for alerts; null for trades.</param>
    public sealed record AwayNotice(string Text, bool Critical = false, string? StopLink = null);

    /// <summary>
    /// Emails what happened while a user was away (alerts that fired, paper orders that filled,
    /// liquidations) through the site's own relay, with a daily limit per account.
    ///
    /// <para>
    /// <b>The limit.</b> Cody, 2026-12-29: "I'd say 10 emails a day or maybe even 5 emails a
    /// day ... email limits count toward brevos restrictions so that's the real bottleneck."
    /// <c>AlertEmail:PerDay</c> sets it (default <see cref="DefaultPerDay"/>). Everything one look
    /// at the market found goes in ONE email, so a burst of alerts costs one, not ten. The email
    /// that reaches the limit says it is the last today; alerts after it are counted, not mailed,
    /// and the next email says how many there were. Browser notifications and the change log are
    /// not limited. A liquidation is always sent: it is rare and it is the one that matters most.
    /// </para>
    ///
    /// <para>
    /// The count lives in the user's own folder (<see cref="LedgerFile"/>), so a restart does not
    /// reset it and deleting the account deletes it. Days are UTC. Never logs a body or an
    /// address: the body holds the user's levels and a stop link.
    /// </para>
    /// </summary>
    public sealed class AwayAlertMailer
    {
        public const string PerDayKey = "AlertEmail:PerDay";
        public const int DefaultPerDay = 10;
        public const string LedgerFile = "alert-email-count.json";

        private readonly IAccountEmailSender _email;
        private readonly IConfiguration _config;
        private readonly TimeProvider _time;
        private readonly ILogger<AwayAlertMailer> _logger;
        private readonly object _gate = new();

        public AwayAlertMailer(IAccountEmailSender email, IConfiguration config, TimeProvider time, ILogger<AwayAlertMailer> logger)
        {
            _email = email;
            _config = config;
            _time = time;
            _logger = logger;
        }

        public enum Result { Sent, OverTheLimit, NotSent, Nothing }

        public int PerDay => Math.Max(1, _config.GetValue<int?>(PerDayKey) ?? DefaultPerDay);

        public bool CanSend => _email.IsConfigured;

        internal sealed record Ledger(string Day, int Sent, int Held);

        public async Task<Result> SendAsync(string userDir, string to, IReadOnlyList<AwayNotice> notices, CancellationToken ct)
        {
            if (notices.Count == 0) return Result.Nothing;
            if (!_email.IsConfigured || string.IsNullOrWhiteSpace(to)) return Result.NotSent;

            string today = _time.GetUtcNow().UtcDateTime.ToString("yyyy-MM-dd");
            int perDay = PerDay;
            Ledger ledger;
            lock (_gate)
            {
                ledger = Read(userDir);
                if (ledger.Day != today) ledger = ledger with { Day = today, Sent = 0 };
                if (ledger.Sent >= perDay && !notices.Any(n => n.Critical))
                {
                    Write(userDir, ledger with { Held = ledger.Held + notices.Count });
                    return Result.OverTheLimit;
                }
            }

            bool last = ledger.Sent + 1 == perDay;
            var (subject, body) = Compose(notices, ledger.Held, last, perDay);
            bool sent = await _email.SendAsync(to, subject, body, ct).ConfigureAwait(false);
            if (!sent)
            {
                _logger.LogWarning("An away-alert email could not be sent ({Count} item(s)).", notices.Count);
                return Result.NotSent;
            }

            lock (_gate)
            {
                var now = Read(userDir);
                if (now.Day != today) now = now with { Day = today, Sent = 0 };
                // Held was reported in this email; anything held while it was sending stays held.
                Write(userDir, now with { Sent = now.Sent + 1, Held = Math.Max(0, now.Held - ledger.Held) });
            }
            return Result.Sent;
        }

        /// <summary>The subject and body. Pure, for the tests.</summary>
        internal static (string Subject, string Body) Compose(
            IReadOnlyList<AwayNotice> notices, int heldBefore, bool lastToday, int perDay)
        {
            var first = notices.FirstOrDefault(n => n.Critical) ?? notices[0];
            // The news first: an inbox list reads the same prefix on every message before it.
            string subject = (notices.Count == 1
                ? Shorten(first.Text, 90)
                : $"{notices.Count} alerts and trades while you were away") + " - Accessible Trader";

            var nl = Environment.NewLine;
            var b = new StringBuilder();
            b.Append(notices.Count == 1 ? "While you were away:" : $"While you were away, {notices.Count} things happened:").Append(nl).Append(nl);
            foreach (var n in notices)
            {
                b.Append(n.Text).Append(nl);
                if (n.StopLink is { } stop)
                    b.Append("To stop this alert, open this link:").Append(nl).Append(stop).Append(nl);
                b.Append(nl);
            }
            if (heldBefore > 0)
                b.Append(heldBefore == 1
                        ? "Email limit reached: 1 more alert or paper trade was not emailed. It is in the change log in the terminal (Alt+U)."
                        : $"Email limit reached: {heldBefore} more alerts or paper trades were not emailed. They are in the change log in the terminal (Alt+U).")
                 .Append(nl).Append(nl);
            if (lastToday)
                b.Append($"This is your last alert email today: the limit is {perDay} a day. Alerts keep firing "
                       + "in the terminal and as browser notifications, and email starts again at midnight UTC.")
                 .Append(nl).Append(nl);
            b.Append("To stop these emails, open the alerts dialog in the terminal (Alt+J), choose "
                   + "Delivery settings, and uncheck \"Email me what happens while I am away\".");
            return (subject, b.ToString());
        }

        private static string Shorten(string text, int max)
        {
            var oneLine = text.ReplaceLineEndings(" ").Trim();
            return oneLine.Length <= max ? oneLine : oneLine[..(max - 3)].TrimEnd() + "...";
        }

        internal static Ledger Read(string userDir)
        {
            try
            {
                var path = Path.Combine(userDir, LedgerFile);
                if (File.Exists(path) && JsonSerializer.Deserialize<Ledger>(File.ReadAllText(path)) is { } l)
                    return l with { Day = l.Day ?? "" };
            }
            catch { /* a damaged count starts again: the limit is a courtesy, not a security boundary */ }
            return new Ledger("", 0, 0);
        }

        private void Write(string userDir, Ledger ledger)
        {
            try
            {
                Directory.CreateDirectory(userDir);
                var path = Path.Combine(userDir, LedgerFile);
                var temp = path + ".tmp";
                File.WriteAllText(temp, JsonSerializer.Serialize(ledger));
                File.Move(temp, path, overwrite: true);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Could not save an away-alert email count.");
            }
        }
    }
}
