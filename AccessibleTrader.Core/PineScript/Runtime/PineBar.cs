namespace AccessibleTrader.Core.PineScript.Runtime;

// Time is the bar's open time in Unix milliseconds, as Pine's own time values are.
public readonly record struct PineBar(
    long Time,
    double Open,
    double High,
    double Low,
    double Close,
    double Volume);
