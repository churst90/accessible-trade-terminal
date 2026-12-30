using System.Runtime.CompilerServices;
using AccessibleTrader.Core.Models;
using AccessibleTrader.Core.Services.Accessibility;

namespace AccessibleTrader.Core.Services.Sharing
{
    /// <summary>
    /// Says why something did nothing on a linked tab: the whole sentence the first time, a short
    /// form for the same refusal again within <see cref="ShortFor"/>. The command dispatcher (a key)
    /// and the workspace store (a change that got past every caller's own check) both speak through
    /// this, on the Interface channel, which neither F2 nor Shift+F2 mutes. The memory is kept per
    /// event bus, so the two share it and one press is never said twice.
    /// </summary>
    public static class LinkedRefusalVoice
    {
        public static readonly TimeSpan ShortFor = TimeSpan.FromSeconds(10);

        private sealed class Memory
        {
            public string? Why;
            public DateTime AtUtc;
        }

        private static readonly ConditionalWeakTable<IEventBus, Memory> Memories = new();

        public static void Say(IEventBus bus, string why, DateTime nowUtc)
        {
            var memory = Memories.GetOrCreateValue(bus);
            string said;
            lock (memory)
            {
                bool repeat = why == memory.Why && nowUtc - memory.AtUtc < ShortFor;
                memory.Why = why;
                memory.AtUtc = nowUtc;
                said = !repeat ? why
                    : why.StartsWith("Read only", StringComparison.Ordinal) ? "Read only." : "Not on this tab.";
            }
            bus.Publish(new AnnouncementEvent(said, true, Channel: SpeechChannel.Interface));
        }
    }
}
