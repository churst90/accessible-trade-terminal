using System.Globalization;
using System.Text;
using System.Text.Json;
using AccessibleTrader.Sdk.Strategies;

namespace AccessibleTrader.Tests.StrategyGolden;

internal static class GoldenRecorder
{
    private const int MaxFileBytes = 200_000;

    public static string Record(string caseName, BacktestResult result)
    {
        string full = Build(caseName, result, 1);
        if (Encoding.UTF8.GetByteCount(full) <= MaxFileBytes) return full;
        return Build(caseName, result, 10);
    }

    private static string Build(string caseName, BacktestResult result, int curveStep)
    {
        var sb = new StringBuilder();
        sb.Append("{\n");
        sb.Append("  \"case\": ").Append(Str(caseName)).Append(",\n");

        var m = result.Metrics;
        sb.Append("  \"metrics\": {\n");
        sb.Append("    \"totalSignals\": ").Append(m.TotalSignals).Append(",\n");
        sb.Append("    \"winningTrades\": ").Append(m.WinningTrades).Append(",\n");
        sb.Append("    \"winRate\": ").Append(Num(m.WinRate)).Append(",\n");
        sb.Append("    \"maxDrawdown\": ").Append(Num(m.MaxDrawdown)).Append(",\n");
        sb.Append("    \"totalPnL\": ").Append(Num(m.TotalPnL)).Append(",\n");
        sb.Append("    \"sharpeRatio\": ").Append(Num(m.SharpeRatio)).Append(",\n");
        sb.Append("    \"grossProfit\": ").Append(Num(m.GrossProfit)).Append(",\n");
        sb.Append("    \"grossLoss\": ").Append(Num(m.GrossLoss)).Append("\n");
        sb.Append("  },\n");

        double finalEquity = result.EquityCurve.Count > 0 ? result.EquityCurve[^1].EquityValue : 0.0;
        sb.Append("  \"result\": {\n");
        sb.Append("    \"warmupBars\": ").Append(result.WarmupBars).Append(",\n");
        sb.Append("    \"evaluatedBars\": ").Append(result.EvaluatedBars).Append(",\n");
        sb.Append("    \"averageR\": ").Append(Num(result.AverageR)).Append(",\n");
        sb.Append("    \"expectancy\": ").Append(Num(result.Expectancy)).Append(",\n");
        sb.Append("    \"profitFactor\": ").Append(Num(result.ProfitFactor)).Append(",\n");
        sb.Append("    \"averageBarsInTrade\": ").Append(Num(result.AverageBarsInTrade)).Append(",\n");
        sb.Append("    \"longestLosingStreak\": ").Append(result.LongestLosingStreak).Append(",\n");
        sb.Append("    \"finalEquity\": ").Append(Num(finalEquity)).Append("\n");
        sb.Append("  },\n");

        sb.Append("  \"speechSummary\": ").Append(Str(result.SpeechSummary)).Append(",\n");

        sb.Append("  \"trades\": [");
        if (result.Trades.Count > 0) sb.Append('\n');
        for (int i = 0; i < result.Trades.Count; i++)
        {
            var t = result.Trades[i];
            sb.Append("    {\n");
            sb.Append("      \"entryTime\": ").Append(Str(t.EntryTime.ToString("o", CultureInfo.InvariantCulture))).Append(",\n");
            sb.Append("      \"entryPrice\": ").Append(Num(t.EntryPrice)).Append(",\n");
            sb.Append("      \"side\": ").Append(Str(t.Side.ToString())).Append(",\n");
            sb.Append("      \"quantity\": ").Append(Num(t.Quantity)).Append(",\n");
            sb.Append("      \"exitTime\": ").Append(t.ExitTime.HasValue ? Str(t.ExitTime.Value.ToString("o", CultureInfo.InvariantCulture)) : "null").Append(",\n");
            sb.Append("      \"exitPrice\": ").Append(t.ExitPrice.HasValue ? Num(t.ExitPrice.Value) : "null").Append(",\n");
            sb.Append("      \"pnl\": ").Append(t.PnL.HasValue ? Num(t.PnL.Value) : "null").Append(",\n");
            sb.Append("      \"exitReason\": ").Append(Str(t.ExitReason)).Append(",\n");
            sb.Append("      \"stopPrice\": ").Append(t.StopPrice.HasValue ? Num(t.StopPrice.Value) : "null").Append(",\n");
            sb.Append("      \"barsInTrade\": ").Append(t.BarsInTrade).Append(",\n");
            sb.Append("      \"positionId\": ").Append(t.PositionId).Append(",\n");
            sb.Append("      \"featureSnapshot\": ");
            if (t.FeatureSnapshot == null) sb.Append("null");
            else
            {
                sb.Append("{");
                bool first = true;
                foreach (var kv in t.FeatureSnapshot.OrderBy(k => k.Key, StringComparer.Ordinal))
                {
                    if (!first) sb.Append(", ");
                    first = false;
                    sb.Append(Str(kv.Key)).Append(": ").Append(Num(kv.Value));
                }
                sb.Append("}");
            }
            sb.Append("\n    }");
            if (i < result.Trades.Count - 1) sb.Append(',');
            sb.Append('\n');
        }
        sb.Append("  ],\n");

        sb.Append("  \"equityCurve\": [");
        int count = result.EquityCurve.Count;
        var indices = new List<int>();
        for (int i = 0; i < count; i += curveStep) indices.Add(i);
        if (count > 0 && indices[^1] != count - 1) indices.Add(count - 1);
        if (indices.Count > 0) sb.Append('\n');
        for (int k = 0; k < indices.Count; k++)
        {
            var p = result.EquityCurve[indices[k]];
            sb.Append("    {\"date\": ").Append(Str(p.Date.ToString("o", CultureInfo.InvariantCulture)))
              .Append(", \"equity\": ").Append(Num(p.EquityValue)).Append("}");
            if (k < indices.Count - 1) sb.Append(',');
            sb.Append('\n');
        }
        sb.Append("  ]\n");
        sb.Append("}\n");
        return sb.ToString();
    }

    private static string Str(string? s) => JsonSerializer.Serialize(s ?? string.Empty);

    private static string Num(double v)
    {
        if (double.IsNaN(v)) return "\"NaN\"";
        if (double.IsPositiveInfinity(v)) return "\"Infinity\"";
        if (double.IsNegativeInfinity(v)) return "\"-Infinity\"";
        return v.ToString("R", CultureInfo.InvariantCulture);
    }

    // ── Comparison ───────────────────────────────────────────────────────────

    public static string? FirstDifference(string caseName, string expectedJson, string actualJson)
    {
        using var exp = JsonDocument.Parse(expectedJson);
        using var act = JsonDocument.Parse(actualJson);
        var e = exp.RootElement;
        var a = act.RootElement;

        string? diff = CompareString(caseName, "case", e.GetProperty("case"), a.GetProperty("case"));
        if (diff != null) return diff;

        diff = CompareObject(caseName, "metrics", e.GetProperty("metrics"), a.GetProperty("metrics"), new[]
        {
            ("totalSignals", FieldKind.Int), ("winningTrades", FieldKind.Int),
            ("winRate", FieldKind.Double), ("maxDrawdown", FieldKind.Double),
            ("totalPnL", FieldKind.Double), ("sharpeRatio", FieldKind.Double),
            ("grossProfit", FieldKind.Double), ("grossLoss", FieldKind.Double),
        });
        if (diff != null) return diff;

        diff = CompareObject(caseName, "result", e.GetProperty("result"), a.GetProperty("result"), new[]
        {
            ("warmupBars", FieldKind.Int), ("evaluatedBars", FieldKind.Int),
            ("averageR", FieldKind.Double), ("expectancy", FieldKind.Double),
            ("profitFactor", FieldKind.Double), ("averageBarsInTrade", FieldKind.Double),
            ("longestLosingStreak", FieldKind.Int), ("finalEquity", FieldKind.Double),
        });
        if (diff != null) return diff;

        diff = CompareString(caseName, "speechSummary", e.GetProperty("speechSummary"), a.GetProperty("speechSummary"));
        if (diff != null) return diff;

        var et = e.GetProperty("trades");
        var at = a.GetProperty("trades");
        if (et.GetArrayLength() != at.GetArrayLength())
            return $"case {caseName}: trade count expected {et.GetArrayLength()}, actual {at.GetArrayLength()}";
        for (int i = 0; i < et.GetArrayLength(); i++)
        {
            var ei = et[i];
            var ai = at[i];
            var fields = new (string Name, FieldKind Kind)[]
            {
                ("entryTime", FieldKind.String), ("entryPrice", FieldKind.Double),
                ("side", FieldKind.String), ("quantity", FieldKind.Double),
                ("exitTime", FieldKind.NullableString), ("exitPrice", FieldKind.NullableDouble),
                ("pnl", FieldKind.NullableDouble), ("exitReason", FieldKind.String),
                ("stopPrice", FieldKind.NullableDouble), ("barsInTrade", FieldKind.Int),
                ("positionId", FieldKind.Int),
            };
            foreach (var (name, kind) in fields)
            {
                string? d = CompareField(caseName, $"trade {i} field {name}", ei.GetProperty(name), ai.GetProperty(name), kind);
                if (d != null) return d;
            }
            string? snap = CompareSnapshot(caseName, i, ei.GetProperty("featureSnapshot"), ai.GetProperty("featureSnapshot"));
            if (snap != null) return snap;
        }

        var ec = e.GetProperty("equityCurve");
        var ac = a.GetProperty("equityCurve");
        if (ec.GetArrayLength() != ac.GetArrayLength())
            return $"case {caseName}: equity curve count expected {ec.GetArrayLength()}, actual {ac.GetArrayLength()}";
        for (int i = 0; i < ec.GetArrayLength(); i++)
        {
            var d1 = CompareField(caseName, $"equityCurve[{i}] field date", ec[i].GetProperty("date"), ac[i].GetProperty("date"), FieldKind.String);
            if (d1 != null) return d1;
            var d2 = CompareField(caseName, $"equityCurve[{i}] field equity", ec[i].GetProperty("equity"), ac[i].GetProperty("equity"), FieldKind.Double);
            if (d2 != null) return d2;
        }
        return null;
    }

    private enum FieldKind { String, NullableString, Int, Double, NullableDouble }

    private static string? CompareObject(string caseName, string objectName, JsonElement e, JsonElement a, (string Name, FieldKind Kind)[] fields)
    {
        foreach (var (name, kind) in fields)
        {
            string? d = CompareField(caseName, $"{objectName}.{name}", e.GetProperty(name), a.GetProperty(name), kind);
            if (d != null) return d;
        }
        return null;
    }

    private static string? CompareString(string caseName, string field, JsonElement e, JsonElement a) =>
        CompareField(caseName, field, e, a, FieldKind.String);

    private static string? CompareField(string caseName, string label, JsonElement e, JsonElement a, FieldKind kind)
    {
        switch (kind)
        {
            case FieldKind.String:
                if (e.GetString() != a.GetString())
                    return $"case {caseName}: {label} expected {e.GetRawText()} actual {a.GetRawText()}";
                return null;
            case FieldKind.NullableString:
            {
                bool en = e.ValueKind == JsonValueKind.Null;
                bool an = a.ValueKind == JsonValueKind.Null;
                if (en || an)
                {
                    if (en && an) return null;
                    return $"case {caseName}: {label} expected {e.GetRawText()} actual {a.GetRawText()}";
                }
                if (e.GetString() != a.GetString())
                    return $"case {caseName}: {label} expected {e.GetRawText()} actual {a.GetRawText()}";
                return null;
            }
            case FieldKind.Int:
            {
                if (e.ValueKind != JsonValueKind.Number || a.ValueKind != JsonValueKind.Number
                    || !e.TryGetInt64(out long ev) || !a.TryGetInt64(out long av) || ev != av)
                    return $"case {caseName}: {label} expected {e.GetRawText()} actual {a.GetRawText()}";
                return null;
            }
            case FieldKind.Double:
            case FieldKind.NullableDouble:
            {
                if (kind == FieldKind.NullableDouble)
                {
                    bool en = e.ValueKind == JsonValueKind.Null;
                    bool an = a.ValueKind == JsonValueKind.Null;
                    if (en || an)
                    {
                        if (en && an) return null;
                        return $"case {caseName}: {label} expected {e.GetRawText()} actual {a.GetRawText()}";
                    }
                }
                if (!TryDouble(e, out double ev) || !TryDouble(a, out double av))
                    return $"case {caseName}: {label} expected {e.GetRawText()} actual {a.GetRawText()}";
                if (double.IsNaN(ev) || double.IsNaN(av))
                {
                    if (double.IsNaN(ev) && double.IsNaN(av)) return null;
                    return $"case {caseName}: {label} expected {e.GetRawText()} actual {a.GetRawText()}";
                }
                if (ev == av) return null;
                if (double.IsInfinity(ev) || double.IsInfinity(av))
                    return $"case {caseName}: {label} expected {e.GetRawText()} actual {a.GetRawText()}";
                double diff = Math.Abs(ev - av);
                double tol = Math.Max(1e-9, 1e-9 * Math.Max(Math.Abs(ev), Math.Abs(av)));
                if (diff <= tol) return null;
                return $"case {caseName}: {label} expected {e.GetRawText()} actual {a.GetRawText()}";
            }
            default: return null;
        }
    }

    private static bool TryDouble(JsonElement e, out double v)
    {
        if (e.ValueKind == JsonValueKind.Number) return e.TryGetDouble(out v);
        v = double.NaN;
        if (e.ValueKind != JsonValueKind.String) return false;
        string? s = e.GetString();
        if (s == "NaN") { v = double.NaN; return true; }
        if (s == "Infinity") { v = double.PositiveInfinity; return true; }
        if (s == "-Infinity") { v = double.NegativeInfinity; return true; }
        return double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out v);
    }

    private static string? CompareSnapshot(string caseName, int tradeIndex, JsonElement e, JsonElement a)
    {
        bool en = e.ValueKind == JsonValueKind.Null;
        bool an = a.ValueKind == JsonValueKind.Null;
        if (en || an)
        {
            if (en && an) return null;
            return $"case {caseName}: trade {tradeIndex} field featureSnapshot expected {e.GetRawText()} actual {a.GetRawText()}";
        }
        var eProps = e.EnumerateObject().ToList();
        var aProps = a.EnumerateObject().ToList();
        if (eProps.Count != aProps.Count)
            return $"case {caseName}: trade {tradeIndex} field featureSnapshot expected {e.GetRawText()} actual {a.GetRawText()}";
        for (int i = 0; i < eProps.Count; i++)
        {
            if (eProps[i].Name != aProps[i].Name)
                return $"case {caseName}: trade {tradeIndex} field featureSnapshot expected key {eProps[i].Name} actual {aProps[i].Name}";
            string? d = CompareField(caseName, $"trade {tradeIndex} field featureSnapshot.{eProps[i].Name}",
                eProps[i].Value, aProps[i].Value, FieldKind.Double);
            if (d != null) return d;
        }
        return null;
    }
}
