using AccessibleTrader.Core.PineScript.Host;
using AccessibleTrader.Sdk.Strategies;
using Xunit;

namespace AccessibleTrader.Tests;

public class PineStrategyDeclarationTests
{
    private const string Minimal = "//@version=5\nstrategy(\"Test\")\nplot(close)\n";

    [Fact]
    public void Defaults_match_the_contract()
    {
        var r = PineStrategyDeclaration.Read(Minimal, 0.01);

        Assert.True(r.FoundDeclaration);
        Assert.Empty(r.Refusals);
        var p = r.Properties;
        Assert.Equal(1_000_000, p.Capital);
        Assert.Equal(SizeMode.FixedQuantity, p.SizeMode);
        Assert.Equal(1, p.SizeValue);
        Assert.Equal(1, p.PyramidingLimit);
        Assert.Equal(CommissionKind.Percent, p.CommissionKind);
        Assert.Equal(0, p.CommissionRate);
        Assert.Equal(SlippageUnit.PriceUnits, p.SlippageUnit);
        Assert.Equal(0, p.SlippagePercent);
        Assert.Equal(0, p.SpreadPercent);
        Assert.False(p.FillOnBarClose);
        Assert.Equal(FillRules.Terminal, p.FillRules);
    }

    // The tick the broker rounds to comes from the symbol: a positive finite mintick is kept, a
    // missing or nonsense one (NaN, zero, negative, infinity) means no tick (0).
    [Theory]
    [InlineData(0.5, 0.5)]
    [InlineData(0.01, 0.01)]
    [InlineData(double.NaN, 0.0)]
    [InlineData(0.0, 0.0)]
    [InlineData(-0.5, 0.0)]
    [InlineData(double.PositiveInfinity, 0.0)]
    public void The_mintick_given_becomes_the_strategy_mintick(double mintick, double expected)
    {
        var r = PineStrategyDeclaration.Read(Minimal, mintick, AccessibleTrader.Sdk.Strategies.FillRules.TradingView);
        Assert.Equal(expected, r.Properties.Mintick, 12);
    }

    [Fact]
    public void Version_6_defaults_follow_the_v6_reference()
    {
        var r = PineStrategyDeclaration.Read("//@version=6\nstrategy(\"Test\")\nplot(close)\n", 0.01);

        Assert.Empty(r.Refusals);
        Assert.Equal(100_000, r.Properties.Capital);
        Assert.Equal(SizeMode.PercentOfEquity, r.Properties.SizeMode);
        Assert.Equal(100, r.Properties.SizeValue);
    }

    [Fact]
    public void Version_6_explicit_fixed_size_is_kept()
    {
        var r = PineStrategyDeclaration.Read(
            "//@version=6\nstrategy(\"Test\", default_qty_type=strategy.fixed, default_qty_value=2)\nplot(close)\n", 0.01);

        Assert.Equal(SizeMode.FixedQuantity, r.Properties.SizeMode);
        Assert.Equal(2, r.Properties.SizeValue);
    }

    [Theory]
    [InlineData("initial_capital=25000", 25000.0)]
    [InlineData("initial_capital=25000.5", 25000.5)]
    [InlineData("initial_capital=10000+5000", 15000.0)]
    public void Capital_is_mapped(string arg, double expected)
    {
        var r = PineStrategyDeclaration.Read(Script(arg), 0.01);
        Assert.Empty(r.Refusals);
        Assert.Equal(expected, r.Properties.Capital);
    }

    [Theory]
    [InlineData("strategy.fixed", SizeMode.FixedQuantity, 2)]
    [InlineData("strategy.cash", SizeMode.FixedCash, 500)]
    [InlineData("strategy.percent_of_equity", SizeMode.PercentOfEquity, 15)]
    public void Size_mode_and_value_are_mapped(string mode, SizeMode expected, double value)
    {
        var r = PineStrategyDeclaration.Read(
            Script($"default_qty_type={mode}, default_qty_value={value}"), 0.01);
        Assert.Empty(r.Refusals);
        Assert.Equal(expected, r.Properties.SizeMode);
        Assert.Equal(value, r.Properties.SizeValue);
    }

    [Theory]
    [InlineData(0, 1)]
    [InlineData(1, 1)]
    [InlineData(3, 3)]
    public void Pyramiding_is_at_least_one(int input, int expected)
    {
        var r = PineStrategyDeclaration.Read(Script($"pyramiding={input}"), 0.01);
        Assert.Empty(r.Refusals);
        Assert.Equal(expected, r.Properties.PyramidingLimit);
    }

    [Theory]
    [InlineData("strategy.commission.percent", CommissionKind.Percent, 0.1, 0.001)]
    [InlineData("strategy.commission.percent", CommissionKind.Percent, 2, 0.02)]
    [InlineData("strategy.commission.cash_per_contract", CommissionKind.PerUnit, 1.5, 1.5)]
    [InlineData("strategy.commission.cash_per_order", CommissionKind.PerOrder, 3, 3)]
    public void Commission_is_mapped(string kind, CommissionKind expectedKind, double value, double expectedRate)
    {
        var r = PineStrategyDeclaration.Read(
            Script($"commission_type={kind}, commission_value={value}"), 0.01);
        Assert.Empty(r.Refusals);
        Assert.Equal(expectedKind, r.Properties.CommissionKind);
        Assert.Equal(expectedRate, r.Properties.CommissionRate, 12);
    }

    [Fact]
    public void Slippage_ticks_become_price_units_with_mintick()
    {
        var r = PineStrategyDeclaration.Read(Script("slippage=5"), 0.01);
        Assert.Empty(r.Refusals);
        Assert.Equal(SlippageUnit.PriceUnits, r.Properties.SlippageUnit);
        Assert.Equal(0.05, r.Properties.SlippagePercent, 12);
    }

    [Fact]
    public void Slippage_ticks_without_mintick_are_refused()
    {
        var r = PineStrategyDeclaration.Read(Script("slippage=5"), double.NaN);
        Assert.Contains(r.Refusals, x => x.Contains("slippage") && x.Contains("tick size"));
    }

    [Fact]
    public void Zero_slippage_needs_no_mintick()
    {
        var r = PineStrategyDeclaration.Read(Script("slippage=0"), double.NaN);
        Assert.Empty(r.Refusals);
    }

    [Fact]
    public void Process_orders_on_close_sets_fill_on_bar_close()
    {
        var r = PineStrategyDeclaration.Read(Script("process_orders_on_close=true"), 0.01);
        Assert.True(r.Properties.FillOnBarClose);
    }

    [Fact]
    public void Fill_rules_come_from_the_caller()
    {
        var r = PineStrategyDeclaration.Read(Minimal, 0.01, FillRules.TradingView);
        Assert.Equal(FillRules.TradingView, r.Properties.FillRules);
    }

    [Theory]
    [InlineData("calc_on_every_tick=true", "calc_on_every_tick")]
    [InlineData("calc_on_order_fills=true", "calc_on_order_fills")]
    [InlineData("use_bar_magnifier=true", "use_bar_magnifier")]
    [InlineData("backtest_fill_limits_assumption=2", "backtest_fill_limits_assumption")]
    [InlineData("margin_long=50", "margin_long")]
    [InlineData("margin_short=50", "margin_short")]
    public void Unsupported_settings_are_refused_by_name(string arg, string name)
    {
        var r = PineStrategyDeclaration.Read(Script(arg), 0.01);
        Assert.Contains(r.Refusals, x => x.Contains(name) && x.Contains("not available yet"));
    }

    [Theory]
    [InlineData("calc_on_every_tick=false")]
    [InlineData("calc_on_order_fills=false")]
    [InlineData("use_bar_magnifier=false")]
    [InlineData("close_entries_rule=\"FIFO\"")]
    [InlineData("close_entries_rule=\"ANY\"")]
    [InlineData("backtest_fill_limits_assumption=0")]
    [InlineData("margin_long=0")]
    [InlineData("margin_long=100")]
    [InlineData("margin_short=0")]
    [InlineData("margin_short=100")]
    public void Supported_defaults_are_not_refused(string arg)
    {
        var r = PineStrategyDeclaration.Read(Script(arg), 0.01);
        Assert.Empty(r.Refusals);
    }

    [Theory]
    [InlineData("", true)]
    [InlineData("close_entries_rule=\"FIFO\"", true)]
    [InlineData("close_entries_rule=\"any\"", false)]
    public void Close_entries_rule_sets_which_trades_close_first(string arg, bool oldestFirst)
    {
        var r = PineStrategyDeclaration.Read(arg.Length == 0 ? Minimal : Script(arg), 0.01);
        Assert.Equal(oldestFirst, r.Properties.CloseOldestFirst);
    }

    [Fact]
    public void An_unknown_close_entries_rule_is_refused()
    {
        var r = PineStrategyDeclaration.Read(Script("close_entries_rule=\"LIFO\""), 0.01);
        Assert.Contains(r.Refusals, x => x.Contains("close_entries_rule"));
    }

    [Fact]
    public void Display_arguments_are_ignored()
    {
        var r = PineStrategyDeclaration.Read(
            "//@version=5\nstrategy(\"T\", shorttitle=\"S\", overlay=true, format=format.price, precision=2, max_bars_back=500, currency=currency.USD, max_lines_count=100)\nplot(close)\n",
            0.01);
        Assert.Empty(r.Refusals);
    }

    [Fact]
    public void Const_variables_and_symbolic_constants_are_read()
    {
        var r = PineStrategyDeclaration.Read(
            "//@version=5\ncap = 12000\nstrategy(\"T\", initial_capital=cap, default_qty_type=strategy.percent_of_equity, default_qty_value=10)\nplot(close)\n",
            0.01);
        Assert.Empty(r.Refusals);
        Assert.Equal(12000, r.Properties.Capital);
        Assert.Equal(SizeMode.PercentOfEquity, r.Properties.SizeMode);
    }

    [Fact]
    public void A_script_without_a_strategy_declaration_is_refused()
    {
        var r = PineStrategyDeclaration.Read("//@version=5\nindicator(\"T\")\nplot(close)\n", 0.01);
        Assert.False(r.FoundDeclaration);
        Assert.NotEmpty(r.Refusals);
    }

    private static string Script(string args) =>
        $"//@version=5\nstrategy(\"T\", {args})\nplot(close)\n";
}
