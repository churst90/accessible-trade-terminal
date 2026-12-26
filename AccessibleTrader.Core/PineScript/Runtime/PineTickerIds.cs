using System.Globalization;
using System.Text;
using System.Text.Json;

namespace AccessibleTrader.Core.PineScript.Runtime;

// A ticker id as the ticker.* functions build it and request.security reads it. TradingView's spelling,
// probed 2026-12-25 on BITSTAMP:BTCUSD: a plain symbol stays "PREFIX:TICKER"; modifiers give
// ={"adjustment":"splits","backadjustment":"default","session":"extended","settlement-as-close":true,
// "symbol":"PREFIX:TICKER"} with the keys sorted and the defaults (regular session, backadjustment off,
// inherited values) left out; Heikin Ashi wraps that as {"inputs":{},"symbol":...,"type":...}, the symbol
// being the plain string or the modifier object. Renko, Kagi, Line Break and Point & Figure ids are
// spelled the same way with our own type names and inputs, which are not TradingView's.
internal sealed record PineTickerId
{
    public const string HeikinAshiType = "BarSetHeikenAshi@tv-basicstudies-60!";

    public required string Symbol { get; init; }
    public string? Session { get; init; }
    public string? Adjustment { get; init; }
    public string? Backadjustment { get; init; }
    public bool? SettlementAsClose { get; init; }
    public string? Type { get; init; }
    public string Inputs { get; init; } = "{}";

    public bool IsHeikinAshi => Type == HeikinAshiType;
    public bool HasModifiers => Session is not null || Adjustment is not null || Backadjustment is not null ||
        SettlementAsClose is not null;

    public static PineTickerId Parse(string text)
    {
        if (!text.StartsWith("={", StringComparison.Ordinal)) return new PineTickerId { Symbol = text };
        try
        {
            using var doc = JsonDocument.Parse(text.AsMemory(1));
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object) return new PineTickerId { Symbol = text };
            if (root.TryGetProperty("type", out var type) && type.ValueKind == JsonValueKind.String)
            {
                var inner = root.TryGetProperty("symbol", out var symbol) ? symbol : default;
                var id = inner.ValueKind == JsonValueKind.Object ? Modifiers(inner)
                    : new PineTickerId { Symbol = inner.ValueKind == JsonValueKind.String ? inner.GetString()! : "" };
                return id with
                {
                    Type = type.GetString(),
                    Inputs = root.TryGetProperty("inputs", out var inputs) ? inputs.GetRawText() : "{}",
                };
            }
            return Modifiers(root);
        }
        catch (JsonException)
        {
            return new PineTickerId { Symbol = text };
        }
    }

    private static PineTickerId Modifiers(JsonElement obj) => new()
    {
        Symbol = Text(obj, "symbol") ?? "",
        Session = Text(obj, "session"),
        Adjustment = Text(obj, "adjustment"),
        Backadjustment = Text(obj, "backadjustment"),
        SettlementAsClose = obj.TryGetProperty("settlement-as-close", out var settle) &&
            settle.ValueKind is JsonValueKind.True or JsonValueKind.False ? settle.GetBoolean() : null,
    };

    private static string? Text(JsonElement obj, string name) =>
        obj.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    public override string ToString()
    {
        if (Type is null) return HasModifiers ? "=" + ModifierObject() : Symbol;
        string inner = HasModifiers ? ModifierObject() : Quote(Symbol);
        return "={\"inputs\":" + Inputs + ",\"symbol\":" + inner + ",\"type\":" + Quote(Type) + "}";
    }

    private string ModifierObject()
    {
        var sb = new StringBuilder("{");
        void Add(string key, string json)
        {
            if (sb.Length > 1) sb.Append(',');
            sb.Append(Quote(key)).Append(':').Append(json);
        }
        if (Adjustment is not null) Add("adjustment", Quote(Adjustment));
        if (Backadjustment is not null) Add("backadjustment", Quote(Backadjustment));
        if (Session is not null) Add("session", Quote(Session));
        if (SettlementAsClose is { } settle) Add("settlement-as-close", settle ? "true" : "false");
        Add("symbol", Quote(Symbol));
        return sb.Append('}').ToString();
    }

    private static string Quote(string text) => JsonSerializer.Serialize(text);

    // ticker.modify's rules: na leaves a modifier as it was; the regular (or an empty) session, and
    // backadjustment.off, are TradingView's defaults and so are left out.
    public PineTickerId Modify(string? session, string? adjustment, string? backadjustment, string? settlement)
    {
        var id = this;
        if (session is not null)
            id = id with { Session = session is "" or "regular" ? null : session };
        if (adjustment is not null) id = id with { Adjustment = adjustment };
        id = backadjustment switch
        {
            "on" => id with { Backadjustment = "default" },
            "off" => id with { Backadjustment = null },
            _ => id,
        };
        id = settlement switch
        {
            "on" => id with { SettlementAsClose = true },
            "off" => id with { SettlementAsClose = false },
            _ => id,
        };
        return id;
    }

    internal static string Number(double value) => value.ToString("R", CultureInfo.InvariantCulture);
}
