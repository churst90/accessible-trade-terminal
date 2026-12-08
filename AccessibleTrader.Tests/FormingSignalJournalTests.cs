using AccessibleTrader.Core.Models;
using AccessibleTrader.Core.Services;
using AccessibleTrader.Core.Services.Accessibility;
using AccessibleTrader.WebHost;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.DependencyInjection;

namespace AccessibleTrader.Tests
{
    /// <summary>
    /// Cody, 2026-12-07: "make sure the speech announcement of forming markers is logged in the
    /// speech journal as well". A forming line, on the chart in front or on a background tab, is
    /// spoken on the Narration channel through the session's speech router; this is that router,
    /// as the WebHost composes it, and the Journal (Ctrl+Alt+Shift+J) it must reach.
    /// </summary>
    public class FormingSignalJournalTests
    {
        [Fact]
        public void A_forming_line_spoken_on_the_narration_channel_is_written_to_the_journal()
        {
            var services = new ServiceCollection();
            services.AddLogging();
            services.AddDataProtection();
            services.AddSingleton(new DemoPolicy(isDemo: false));
            services.AddAccessibleTraderWebHostServices();
            using var provider = services.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true });
            using var scope = provider.CreateScope();

            var journal = scope.ServiceProvider.GetRequiredService<IJournalService>();
            var router = scope.ServiceProvider.GetRequiredService<ISpeechFeedbackRouter>();
            const string line = "BTCUSDT 30m, Cipher B forming: Buy dot.";

            router.Speak(line, interrupt: false, channel: SpeechChannel.Narration);

            Assert.Contains(journal.Snapshot(), e => e.Kind == JournalEntryKind.Speech && e.Text == line);
        }
    }
}
