using AccessibleTrader.Core.Models;
using AccessibleTrader.Core.Services;
using AccessibleTrader.Core.Services.Accessibility;
using AccessibleTrader.Sdk.Interfaces;

namespace AccessibleTrader.Core.PineScript.Host;

/// <summary>
/// Collects script stops while a workspace is being restored so the user hears ONE combined
/// line rather than one per script. Normal adds and input changes are unaffected.
/// </summary>
public static class PineStopBatch
{
    private sealed class Batch
    {
        public readonly object Gate = new();
        public readonly List<string> Names = new();
        public IEventBus? EventBus;
        public IJournalService? Journal;
    }

    private static readonly AsyncLocal<Batch?> Current = new();
    private static readonly AsyncLocal<bool> Announced = new();

    internal static bool Active => Current.Value is not null;

    public static void BeginRestore() => Current.Value = new Batch();

    internal static void Add(string name, IEventBus? eventBus, IJournalService? journal)
    {
        var batch = Current.Value;
        if (batch is null) return;
        lock (batch.Gate)
        {
            if (!batch.Names.Contains(name, StringComparer.Ordinal)) batch.Names.Add(name);
            batch.EventBus ??= eventBus;
            batch.Journal ??= journal;
        }
    }

    public static void Flush()
    {
        var batch = Current.Value;
        if (batch is null) return;
        Current.Value = null;
        List<string> names;
        IEventBus? bus;
        IJournalService? journal;
        lock (batch.Gate)
        {
            names = batch.Names.ToList();
            bus = batch.EventBus;
            journal = batch.Journal;
        }
        if (names.Count == 0 || Announced.Value || bus is null) return;
        Announced.Value = true;
        string word = names.Count == 1 ? "script" : "scripts";
        string text = $"{names.Count} imported {word} stopped: {string.Join(", ", names)}. Details in the indicator list.";
        bus.Publish(new FeedbackRequestEvent(FeedbackType.Error, text, Interrupt: false,
            IsUserInitiated: false, Channel: SpeechChannel.Interface));
        journal?.Add(new JournalEntry(DateTime.UtcNow, JournalEntryKind.Error, "Pine Script", null, text));
    }
}
