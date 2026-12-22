using AccessibleTrader.Core.Models;
using AccessibleTrader.Core.Services;
using AccessibleTrader.Core.Services.Accessibility;
using AccessibleTrader.Sdk.Interfaces;

namespace AccessibleTrader.Core.PineScript.Host;

/// <summary>
/// Collects script stops while a workspace is being restored so the user hears ONE combined
/// line rather than one per script. Normal adds and input changes are unaffected.
///
/// <para>
/// The batch rides on the restoring flow (AsyncLocal), and the orchestrator flushes it at the
/// end of the full recalculation. That recalculation may run on a flow the batch never reaches,
/// or throw before its flush, so the first stop in a batch also arms a short timer that flushes
/// it: a stop is never swallowed. A batch older than <see cref="Window"/> stops collecting, so a
/// later add on the same flow speaks its own line.
/// </para>
/// </summary>
public static class PineStopBatch
{
    internal static TimeSpan FlushDelay = TimeSpan.FromSeconds(2);
    internal static readonly TimeSpan Window = TimeSpan.FromSeconds(30);

    private sealed class Batch
    {
        public readonly object Gate = new();
        public readonly List<string> Names = new();
        public readonly List<string> Texts = new();
        public readonly DateTime Started = DateTime.UtcNow;
        public IEventBus? EventBus;
        public IJournalService? Journal;
        public bool TimerArmed;
        public int Flushed;
    }

    private static readonly AsyncLocal<Batch?> Current = new();

    internal static bool Active =>
        Current.Value is { } b && Volatile.Read(ref b.Flushed) == 0 && DateTime.UtcNow - b.Started < Window;

    public static void BeginRestore() => Current.Value = new Batch();

    internal static void Add(string name, string text, IEventBus? eventBus, IJournalService? journal)
    {
        var batch = Current.Value;
        if (batch is null) return;
        bool arm = false;
        lock (batch.Gate)
        {
            if (!batch.Names.Contains(name, StringComparer.Ordinal)) { batch.Names.Add(name); batch.Texts.Add(text); }
            batch.EventBus ??= eventBus;
            batch.Journal ??= journal;
            if (!batch.TimerArmed) { batch.TimerArmed = true; arm = true; }
        }
        if (arm)
            _ = Task.Delay(FlushDelay).ContinueWith(_ => FlushBatch(batch), TaskScheduler.Default);
    }

    public static void Flush()
    {
        var batch = Current.Value;
        if (batch is null) return;
        Current.Value = null;
        FlushBatch(batch);
    }

    private static void FlushBatch(Batch batch)
    {
        if (Interlocked.Exchange(ref batch.Flushed, 1) != 0) return;
        List<string> names;
        List<string> texts;
        IEventBus? bus;
        IJournalService? journal;
        lock (batch.Gate)
        {
            names = batch.Names.ToList();
            texts = batch.Texts.ToList();
            bus = batch.EventBus;
            journal = batch.Journal;
        }
        if (names.Count == 0 || bus is null) return;
        // One stop says its own full sentence (what stopped, where and why); several are named
        // together, each one's sentence being in the Journal and the indicator list.
        string text = names.Count == 1
            ? texts[0]
            : $"{names.Count} imported scripts stopped: {string.Join(", ", names)}. Details in the indicator list.";
        bus.Publish(new FeedbackRequestEvent(FeedbackType.Error, text, Interrupt: false,
            IsUserInitiated: false, Channel: SpeechChannel.Interface));
        // Each stop wrote its own sentence to the Journal already; only the combined line is new.
        if (names.Count > 1)
            journal?.Add(new JournalEntry(DateTime.UtcNow, JournalEntryKind.Error, "Pine Script", null, text));
    }
}
