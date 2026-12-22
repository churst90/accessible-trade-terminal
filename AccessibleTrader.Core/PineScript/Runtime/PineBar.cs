namespace AccessibleTrader.Core.PineScript.Runtime;

public readonly record struct PineBar(
    long Time,
    double Open,
    double High,
    double Low,
    double Close,
    double Volume);
