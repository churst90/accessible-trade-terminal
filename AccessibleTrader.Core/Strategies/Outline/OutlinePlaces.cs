namespace AccessibleTrader.Core.Strategies.Outline;

/// <summary>
/// The label of each line of an outline. Check starts every problem with it and the sentences
/// start their lines with it, so what F8 says and what the line says name the same place.
/// </summary>
public static class OutlinePlaces
{
    public const string Entries = "Entries";

    public static string Condition(string name) => $"Condition {name}";

    public static string Condition(OutlineCondition condition) => Condition(condition.Name);

    public static string Entry(OutlineEntry entry) => $"Entry {entry.Number}";

    /// <summary>"Entry 1, exit 2". The exit number counts from 1 in the entry's own list.</summary>
    public static string Exit(OutlineEntry entry, int exitNumber) => $"Entry {entry.Number}, exit {exitNumber}";

    /// <summary>"Limit 3". The number counts from 1 in the outline's limit list.</summary>
    public static string Limit(int limitNumber) => $"Limit {limitNumber}";
}
