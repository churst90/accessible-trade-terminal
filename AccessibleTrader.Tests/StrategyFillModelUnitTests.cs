using AccessibleTrader.Core.Strategies;
using AccessibleTrader.Sdk.Plugins;
using AccessibleTrader.Sdk.Strategies;
using Xunit;

namespace AccessibleTrader.Tests;

/// <summary>
/// The commission kinds and the slippage unit that <see cref="StrategyProperties"/> holds from the
/// start (decision 7 of docs/STRATEGY_DESIGN.md section 12). No strategy sets them yet, so the
/// golden cases never reach them; these pin what each one charges.
/// </summary>
public sealed class StrategyFillModelUnitTests
{
    private static readonly TerminalFillModel Model = new();

    [Fact]
    public void Percent_commission_is_a_share_of_the_traded_value()
    {
        var p = new StrategyProperties(CommissionRate: 0.001, CommissionKind: CommissionKind.Percent);
        Assert.Equal(2.0, Model.Commission(price: 200, quantity: 10, p), 9);
    }

    [Fact]
    public void Per_order_commission_is_the_same_whatever_the_size()
    {
        var p = new StrategyProperties(CommissionRate: 1.5, CommissionKind: CommissionKind.PerOrder);
        Assert.Equal(1.5, Model.Commission(price: 200, quantity: 10, p), 9);
        Assert.Equal(1.5, Model.Commission(price: 50, quantity: 0.01, p), 9);
    }

    [Fact]
    public void Per_unit_commission_is_charged_on_each_unit_not_on_the_price()
    {
        var p = new StrategyProperties(CommissionRate: 0.25, CommissionKind: CommissionKind.PerUnit);
        Assert.Equal(2.5, Model.Commission(price: 200, quantity: 10, p), 9);
    }

    [Fact]
    public void Slippage_in_price_units_is_added_as_a_price_not_as_a_share()
    {
        // 0.5 price units of slippage plus half of a 0.2% spread on a price of 100: 0.6 against the trader.
        var p = new StrategyProperties(SlippagePercent: 0.5, SpreadPercent: 0.002, SlippageUnit: SlippageUnit.PriceUnits);
        Assert.Equal(100.6, Model.MarketEntry(100, OrderSide.Buy, p), 9);
        Assert.Equal(99.4, Model.Exit(100, OrderSide.Buy, p), 9);
    }

    [Fact]
    public void Slippage_in_percent_is_a_share_of_the_price()
    {
        var p = new StrategyProperties(SlippagePercent: 0.005, SpreadPercent: 0.002, SlippageUnit: SlippageUnit.Percent);
        Assert.Equal(100.6, Model.MarketEntry(100, OrderSide.Buy, p), 9);
        Assert.Equal(99.4, Model.MarketEntry(100, OrderSide.Sell, p), 9);
    }
}
