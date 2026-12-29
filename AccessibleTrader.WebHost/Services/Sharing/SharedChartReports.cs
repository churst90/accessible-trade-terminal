using System.Text;
using AccessibleTrader.WebHost.Account;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace AccessibleTrader.WebHost.Services.Sharing
{
    /// <summary>One report of a shared chart, as the Report dialog sends it.</summary>
    /// <param name="ShareId">The link reported.</param>
    /// <param name="OwnerUserId">Whose chart it is, so the site's owner can act on the account.</param>
    /// <param name="OwnerName">The name the chart is shared under.</param>
    /// <param name="Label">The chart, as its tab names it.</param>
    /// <param name="Reason">One of <see cref="SharedChartReports.Reasons"/>.</param>
    /// <param name="Details">What the person wrote, or null.</param>
    /// <param name="ReporterUserId">The account reporting, or null for a guest.</param>
    public sealed record SharedChartReport(string ShareId, string? OwnerUserId, string OwnerName, string Label,
        string Reason, string? Details, string? ReporterUserId);

    /// <summary>
    /// Reports of shared charts go to the site's owner by email (Accounts:SupportEmail), never to the
    /// chart's owner (shared charts piece 6, P6e). Limited site-wide to <see cref="PerDay"/> a day, so
    /// a flood of reports cannot become a flood of mail; each page has its own limit as well
    /// (<see cref="LinkedChartsAttachment"/>). The link is in the body, so the admin can open it and
    /// take it down; the subject has no link, and nothing about a report is logged but that one was sent.
    /// </summary>
    public sealed class SharedChartReports
    {
        public const int PerDay = 50;
        public const int MaxDetails = 1000;
        public static readonly IReadOnlyList<string> Reasons = new[] { "Spam", "Misleading", "Abusive", "Other" };

        public const string Sent = "Report sent. Thank you.";
        public const string TooMany = "Too many reports. Try again later.";
        public const string Failed = "The report could not be sent. Try again later.";

        private readonly IAccountEmailSender _mail;
        private readonly string _to;
        private readonly string _baseUrl;
        private readonly string _local;
        private readonly TimeProvider _clock;
        private readonly ILogger<SharedChartReports> _log;
        private readonly Queue<DateTimeOffset> _today = new();
        private readonly object _gate = new();

        public SharedChartReports(IAccountEmailSender mail, IConfiguration config, TimeProvider clock,
            ILogger<SharedChartReports> log)
        {
            _mail = mail;
            _to = config["Accounts:SupportEmail"] ?? "support@accessibletrader.com";
            _baseUrl = AccountLinks.PublicBaseUrl(config);
            // The takedown endpoint answers on the server's own address only (behind nginx).
            _local = (config["Kestrel:Endpoints:Http:Url"] ?? "http://127.0.0.1:5150").TrimEnd('/');
            _clock = clock;
            _log = log;
        }

        /// <summary>Takes one of the day's places, or says there is none left.</summary>
        private bool TryTake()
        {
            var now = _clock.GetUtcNow();
            lock (_gate)
            {
                while (_today.Count > 0 && now - _today.Peek() >= TimeSpan.FromDays(1)) _today.Dequeue();
                if (_today.Count >= PerDay) return false;
                _today.Enqueue(now);
                return true;
            }
        }

        /// <summary>Sends it; the sentence to say and show, and whether it went.</summary>
        public async Task<(bool Sent, string Said)> SendAsync(SharedChartReport report)
        {
            if (!Reasons.Contains(report.Reason)) return (false, "Choose a reason.");
            if (!TryTake()) return (false, TooMany);

            string details = Clean(report.Details);
            var body = new StringBuilder()
                .AppendLine("A shared chart was reported.")
                .AppendLine()
                .AppendLine($"Reason: {report.Reason}")
                .AppendLine($"Details: {(details.Length == 0 ? "(none)" : details)}")
                .AppendLine()
                .AppendLine($"Chart: {Clean(report.Label)}, shared by {Clean(report.OwnerName)} (account {report.OwnerUserId ?? "unknown"})")
                .AppendLine($"Link: {_baseUrl}/s/{report.ShareId}")
                .AppendLine($"Reported by: {(report.ReporterUserId is { } who ? $"account {who}" : "a guest")}")
                .AppendLine($"At: {_clock.GetUtcNow():yyyy-MM-dd HH:mm} UTC")
                .AppendLine()
                .AppendLine("To take it down, on the server:")
                .AppendLine($"curl -X POST {_local}/admin/shares/{report.ShareId}/takedown")
                .ToString();

            bool sent = await _mail.SendAsync(_to, $"Shared chart reported: {report.Reason}", body).ConfigureAwait(false);
            _log.LogInformation("Shared chart {ShareId} reported ({Reason}), mail {Outcome}",
                SharedChartHub.LogMark(report.ShareId), report.Reason, sent ? "sent" : "failed");
            return sent ? (true, Sent) : (false, Failed);
        }

        /// <summary>Plain text, one paragraph, at most <see cref="MaxDetails"/> characters.</summary>
        private static string Clean(string? text)
        {
            if (string.IsNullOrWhiteSpace(text)) return "";
            var kept = new StringBuilder(Math.Min(text.Length, MaxDetails));
            foreach (char c in text)
            {
                if (kept.Length >= MaxDetails) break;
                kept.Append(c is '\n' or '\r' or '\t' ? ' ' : char.IsControl(c) ? '�' : c);
            }
            return kept.ToString().Trim();
        }
    }
}
