using AccessibleTrader.Core.Services.Strategies;
using AccessibleTrader.Core.Strategies.Outline;
using AccessibleTrader.Sdk.Strategies;
using Xunit;

namespace AccessibleTrader.Tests.StrategyOutlineTests;

/// <summary>A signal is named from the catalog the way the strategy builder names it (SignalLineNames).</summary>
public sealed class OutlineSignalNamesTests
{
    private sealed class FakeCatalog : ISignalCatalog
    {
        public IReadOnlyList<SignalDescriptor> All { get; } = new[]
        {
            new SignalDescriptor("CANDLES.body", "CANDLES", "body", SignalKind.Line, "Candles — Body (close)"),
            new SignalDescriptor("CANDLES.upper_wick", "CANDLES", "upper_wick", SignalKind.Line, "Candles — Upper Wick (high)"),
            new SignalDescriptor("CANDLES.lower_wick", "CANDLES", "lower_wick", SignalKind.Line, "Candles — Lower Wick (low)"),
            new SignalDescriptor("PRICE.line", "PRICE", "line", SignalKind.Line, "Price line"),
            new SignalDescriptor("VOLUME.volume", "VOLUME", "volume", SignalKind.Line, "Volume bars"),
            new SignalDescriptor("Rsi.Value", "Rsi", "Value", SignalKind.Line, "RSI — Value"),
            new SignalDescriptor("Sma.Sma", "Sma", "Sma", SignalKind.Line, "SMA — Sma"),
            new SignalDescriptor("Macd.Line", "Macd", "Line", SignalKind.Line, "MACD — Line"),
            new SignalDescriptor("Macd.Signal", "Macd", "Signal", SignalKind.Line, "MACD — Signal"),
            new SignalDescriptor("Bands.Upper", "Bands", "Upper", SignalKind.Line, "Bands — Upper — outer"),
            new SignalDescriptor("Bands.Lower", "Bands", "Lower", SignalKind.Line, "Bands — Lower"),
            // Several lines but no dash in the label: the component name stands in.
            new SignalDescriptor("Plain.One", "Plain", "One", SignalKind.Line, "Plain"),
            new SignalDescriptor("Plain.Two", "Plain", "Two", SignalKind.Line, "Plain"),
        };
        public SignalDescriptor? GetById(string id) => All.FirstOrDefault(d => d.Id == id);
        public IReadOnlyList<SignalDescriptor> GetForIndicator(string code) =>
            All.Where(d => string.Equals(d.IndicatorCode, code, StringComparison.OrdinalIgnoreCase)).ToList();
        public void Refresh() { }
    }

    private static readonly FakeCatalog Cat = new();

    private static IReadOnlyDictionary<string, double> P(string key, double value) =>
        new Dictionary<string, double> { [key] = value };

    private static ConditionLeaf Leaf(
        string id, LeafOperator op = LeafOperator.GreaterThan, double value = 70, string? tf = null,
        string? second = null, IReadOnlyDictionary<string, double>? p = null,
        IReadOnlyDictionary<string, double>? p2 = null, string? tf2 = null) =>
        new("L", id, op, Value: value, Timeframe: tf, SecondSignalDescriptorId: second,
            Parameters: p, SecondParameters: p2, SecondTimeframe: tf2);

    private static string Words(ConditionLeaf leaf, ISignalCatalog? catalog = null) =>
        OutlineSentences.LeafWords(leaf, catalog ?? Cat);

    // ----- The Core helper ---------------------------------------------------------------------

    [Theory]
    [InlineData("CANDLES.body", "Price close")]
    [InlineData("CANDLES.upper_wick", "Price high")]
    [InlineData("CANDLES.lower_wick", "Price low")]
    [InlineData("PRICE.line", "Price")]
    [InlineData("VOLUME.volume", "Volume")]
    public void Price_and_volume_lines_are_named_by_what_they_are(string id, string expected) =>
        Assert.Equal(expected, SignalLineNames.Name(Cat, id, null));

    [Fact]
    public void Price_ignores_parameters_and_an_instance_name() =>
        Assert.Equal("Price close", SignalLineNames.Name(Cat, "CANDLES.body", P("x", 1), "Chart thing"));

    [Fact]
    public void One_line_indicator_is_named_without_its_component() =>
        Assert.Equal("RSI", SignalLineNames.Name(Cat, "Rsi.Value", null));

    [Fact]
    public void Several_line_indicator_adds_the_component() =>
        Assert.Equal("MACD Signal", SignalLineNames.Name(Cat, "Macd.Signal", null));

    [Fact]
    public void Several_lines_with_no_dash_in_the_label_use_the_component_name() =>
        Assert.Equal("Plain Two", SignalLineNames.Name(Cat, "Plain.Two", null));

    [Fact]
    public void Parameters_follow_the_indicator() =>
        Assert.Equal("MACD (fast 12, slow 26) Signal",
            SignalLineNames.Name(Cat, "Macd.Signal", new Dictionary<string, double> { ["slow"] = 26, ["fast"] = 12 }));

    [Fact]
    public void An_instance_name_replaces_the_indicator_and_its_parameters() =>
        Assert.Equal("Fast SMA", SignalLineNames.Name(Cat, "Sma.Sma", P("period", 5), "Fast SMA"));

    [Fact]
    public void Unknown_or_empty_ids_have_no_name()
    {
        Assert.Null(SignalLineNames.Name(Cat, "Nope.x", null));
        Assert.Null(SignalLineNames.Name(Cat, "", null));
        Assert.Null(SignalLineNames.Name(Cat, null, null));
        Assert.Null(SignalLineNames.Name(null, "Rsi.Value", null));
    }

    [Theory]
    [InlineData(null, "")]
    [InlineData("", "")]
    [InlineData("5m", "5-minute")]
    [InlineData("4h", "4-hour")]
    [InlineData("1d", "daily")]
    [InlineData("1w", "weekly")]
    [InlineData("2h", "2h")]
    public void Timeframes_are_said_as_words(string? tf, string expected) =>
        Assert.Equal(expected, SignalLineNames.TimeframeWord(tf));

    [Fact]
    public void Name_with_timeframe() =>
        Assert.Equal("SMA (period 50), weekly", SignalLineNames.NameWithTimeframe(Cat, "Sma.Sma", P("period", 50), "1w"));

    // ----- In sentences ------------------------------------------------------------------------

    [Fact]
    public void Without_a_catalog_the_id_is_said_as_saved() =>
        Assert.Equal("Rsi.Value is above 70", OutlineSentences.LeafWords(Leaf("Rsi.Value")));

    [Fact]
    public void A_one_line_indicator() =>
        Assert.Equal("RSI is above 70", Words(Leaf("Rsi.Value")));

    [Fact]
    public void Parameters_are_spoken() =>
        Assert.Equal("RSI (period 14) is above 70", Words(Leaf("Rsi.Value", p: P("period", 14))));

    [Fact]
    public void A_timeframe_reads_as_a_word() =>
        Assert.Equal("RSI is above 70 on the 4-hour chart", Words(Leaf("Rsi.Value", tf: "4h")));

    [Theory]
    [InlineData("1d", "daily")]
    [InlineData("1w", "weekly")]
    [InlineData("4h", "4-hour")]
    [InlineData("1h", "hourly")]
    public void A_non_chart_timeframe_always_adds_the_on_the_chart_suffix_with_or_without_a_catalog(string tf, string word)
    {
        string suffix = $" on the {word} chart";
        Assert.EndsWith(suffix, Words(Leaf("Rsi.Value", tf: tf)));
        Assert.EndsWith(suffix, OutlineSentences.LeafWords(Leaf("Rsi.Value", tf: tf)));
        Assert.DoesNotContain(" on 1", OutlineSentences.LeafWords(Leaf("Rsi.Value", tf: tf)));
        Assert.DoesNotContain(" chart", Words(Leaf("Rsi.Value")));
    }

    [Fact]
    public void A_second_line_is_named()
    {
        Assert.Equal("MACD Line crosses above MACD Signal",
            Words(Leaf("Macd.Line", LeafOperator.CrossesAboveLine, second: "Macd.Signal")));
        Assert.Equal("Price close crosses below SMA (period 50)",
            Words(Leaf("CANDLES.body", LeafOperator.CrossesBelowLine, second: "Sma.Sma", p2: P("period", 50))));
    }

    [Fact]
    public void A_second_line_on_another_timeframe_says_so()
    {
        Assert.Equal("Price close crosses above SMA (period 50), weekly on the daily chart",
            Words(Leaf("CANDLES.body", LeafOperator.CrossesAboveLine, tf: "1d", second: "Sma.Sma", p2: P("period", 50), tf2: "1w")));
        Assert.Equal("Price close crosses above SMA on the daily chart",
            Words(Leaf("CANDLES.body", LeafOperator.CrossesAboveLine, tf: "1d", second: "Sma.Sma", tf2: "1d")));
    }

    [Fact]
    public void An_unknown_id_reads_missing_like_a_missing_condition()
    {
        Assert.Equal("Nope.x, missing is above 70", Words(Leaf("Nope.x")));
        Assert.Equal("RSI crosses above Gone.y, missing",
            Words(Leaf("Rsi.Value", LeafOperator.CrossesAboveLine, second: "Gone.y")));
    }

    [Fact]
    public void No_em_dash_reaches_a_sentence()
    {
        string text = Words(Leaf("Bands.Upper"));
        Assert.Equal("Bands Upper outer is above 70", text);
        Assert.DoesNotContain("—", text);
    }

    [Fact]
    public void Condition_lines_and_details_use_the_catalog()
    {
        var condition = new OutlineCondition("Oversold", ConditionKind.AllOf, new[]
        {
            OutlineTestSupport.SignalMember(Leaf("Rsi.Value", LeafOperator.LessThan, 30, tf: "1d")),
            OutlineTestSupport.SignalMember(Leaf("Nope.x", LeafOperator.Fired))
        });
        var outline = OutlineTestSupport.Outline(new[] { condition }, entryCondition: "Oversold");

        Assert.Equal("Oversold: all of RSI is below 30 on the daily chart, Nope.x, missing fires.",
            OutlineSentences.ConditionSentence(outline, condition, Cat));
        var line = OutlineSentences.Lines(outline, null, Cat).Single(l => l.Place == "Condition Oversold");
        Assert.StartsWith("Oversold: all of RSI is below 30 on the daily chart", line.Sentence);
        Assert.StartsWith("Oversold: all of RSI is below 30 on the daily chart", line.Detail);
        Assert.StartsWith("Oversold: all of Rsi.Value is below 30 on the daily chart",
            OutlineSentences.Lines(outline).Single(l => l.Place == "Condition Oversold").Sentence);
    }
}
