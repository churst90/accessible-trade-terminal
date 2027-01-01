using System.Text;
using System.Text.Json;

namespace AccessibleTrader.Sharing.Contracts
{
    /// <summary>
    /// <b>A ShareDocument as text, and back.</b> <see cref="TryRead"/> is the only way a document from
    /// somewhere else is accepted: size and depth first, then the JSON, then the text cleaned, then
    /// <see cref="ShareDocumentValidator.Validate"/>. <see cref="TryWrite"/> validates before it
    /// writes, so the app never sends what it would itself refuse.
    /// </summary>
    public static class ShareDocumentCodec
    {
        private static readonly JsonSerializerOptions Options = new()
        {
            MaxDepth = ShareWords.MaxDepth,
            // A number that is not finite is refused, never written or read as a word.
            NumberHandling = System.Text.Json.Serialization.JsonNumberHandling.Strict,
            DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull,
            WriteIndented = false,
        };

        public static bool TryWrite(ShareDocument doc, out string json, out string why)
        {
            json = "";
            // Clean first: a name typed with a stray control character is fixed, not refused.
            Clean(doc);
            if (!ShareDocumentValidator.Validate(doc, out why)) return false;
            try
            {
                json = JsonSerializer.Serialize(doc, Options);
            }
            catch (Exception e) when (e is JsonException or ArgumentException or NotSupportedException)
            {
                why = "The chart could not be written.";
                return false;
            }
            if (Encoding.UTF8.GetByteCount(json) > ShareWords.MaxBytes)
            {
                json = "";
                why = "The chart is too large to share.";
                return false;
            }
            return true;
        }

        public static bool TryRead(string? json, out ShareDocument doc, out string why)
        {
            doc = new ShareDocument();
            why = "";
            if (string.IsNullOrWhiteSpace(json)) { why = "The chart was empty."; return false; }
            if (Encoding.UTF8.GetByteCount(json) > ShareWords.MaxBytes) { why = "The chart was too large."; return false; }
            ShareDocument? read;
            try
            {
                read = JsonSerializer.Deserialize<ShareDocument>(json, Options);
            }
            catch (Exception e) when (e is JsonException or ArgumentException or NotSupportedException or InvalidOperationException or FormatException)
            {
                why = "The chart was not readable.";
                return false;
            }
            if (read == null) { why = "The chart was empty."; return false; }
            Clean(read);
            if (!ShareDocumentValidator.Validate(read, out why)) return false;
            doc = read;
            return true;
        }

        /// <summary>Makes every text field plain, in place. Numbers and words are the validator's business.</summary>
        internal static void Clean(ShareDocument d)
        {
            if (d.Owner != null) d.Owner.Name = ShareText.Plain(d.Owner.Name, ShareWords.MaxOwnerName);
            if (d.Source != null) d.Source.AppVersion = ShareText.Plain(d.Source.AppVersion, ShareWords.MaxKey);
            if (d.Instrument is { } i)
            {
                i.Market = ShareText.Plain(i.Market, ShareWords.MaxKey);
                i.Provider = ShareText.Plain(i.Provider, ShareWords.MaxKey);
                i.Symbol = ShareText.Plain(i.Symbol, ShareWords.MaxKey);
                i.Timeframe = ShareText.Plain(i.Timeframe, ShareWords.MaxKey);
            }
            foreach (var s in d.Series ?? [])
            {
                if (s == null) continue;
                s.Name = ShareText.Plain(s.Name, ShareWords.MaxLabel);
                foreach (var o in s.Outputs ?? [])
                    if (o != null) o.Name = ShareText.Plain(o.Name, ShareWords.MaxLabel);
            }
            foreach (var g in d.Drawings ?? [])
                if (g is { Label: not null }) g.Label = ShareText.Plain(g.Label, ShareWords.MaxText);
        }
    }
}
