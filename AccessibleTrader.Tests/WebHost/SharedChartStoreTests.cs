using AccessibleTrader.Core.Models;
using AccessibleTrader.Core.Services.Sharing;
using AccessibleTrader.Sdk.Enums;
using AccessibleTrader.Sdk.Models;
using AccessibleTrader.WebHost.Account;
using AccessibleTrader.WebHost.Services.Sharing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace AccessibleTrader.Tests.WebHost
{
    /// <summary>
    /// Shared charts piece 4: shares kept in auth.db. A link outlives a server restart, a stopped
    /// or taken-down link stays dead, the limits count what is kept (not only what is in memory),
    /// sharing needs a display name and a confirmed email, and the update log lists every change
    /// and keeps only the newest lines.
    /// </summary>
    public sealed class SharedChartStoreTests : IDisposable
    {
        private const string Cody = "user-cody", Sam = "user-sam";
        private readonly string _dir = TestTemp.NewDir("att-shares-");
        private readonly ServiceProvider _services;
        private readonly AuthDbSharedChartStore _store;

        public SharedChartStoreTests()
        {
            string file = Path.Combine(_dir, "auth.db");
            _services = new ServiceCollection()
                .AddDbContext<AuthDbContext>(o => o.UseSqlite($"Data Source={file}"))
                .BuildServiceProvider();
            using (var scope = _services.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<AuthDbContext>();
                AuthDbSchema.BringUpToDate(db);
                db.Users.Add(new AppUser { Id = Cody, UserName = "cody@example.com", Email = "cody@example.com", EmailConfirmed = true });
                db.Users.Add(new AppUser { Id = Sam, UserName = "sam@example.com", Email = "sam@example.com", EmailConfirmed = false });
                db.SaveChanges();
            }
            _store = new AuthDbSharedChartStore(_services.GetRequiredService<IServiceScopeFactory>());
        }

        public void Dispose()
        {
            _services.Dispose();
            Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        }

        private sealed class Clock : TimeProvider
        {
            public DateTimeOffset Now { get; set; } = new(2026, 12, 29, 20, 0, 0, TimeSpan.Zero);
            public override DateTimeOffset GetUtcNow() => Now;
        }

        /// <summary>A server start: a new hub over the same database, nothing in memory.</summary>
        private SharedChartHub Restart(Clock clock) => new(clock, NullLogger<SharedChartHub>.Instance, _store);

        private static string Form(string symbol = "BTCUSDT", PriceChartStyle style = PriceChartStyle.Candles, params SeriesConfig[] series)
        {
            var form = new TabConfiguration { Provider = "Kraken", Symbol = symbol, Timeframe = "1h", ChartStyle = style };
            form.Series.Add(new SeriesConfig { Id = CoreSeriesIds.Candles, Name = "Candles", IndicatorCode = "CANDLES" });
            foreach (var s in series) form.Series.Add(s);
            return LinkedTabForm.Write(form);
        }

        private T Db<T>(Func<AuthDbContext, T> read)
        {
            using var scope = _services.CreateScope();
            return read(scope.ServiceProvider.GetRequiredService<AuthDbContext>());
        }

        [Fact]
        public void A_link_still_works_after_the_server_restarts_with_the_chart_and_when_it_last_changed()
        {
            var clock = new Clock();
            var before = Restart(clock);
            string id = before.Start(Cody, "Cody", Form(), out _)!;
            clock.Now = clock.Now.AddMinutes(3);
            Assert.True(before.Publish(Cody, id, Form("ETHUSDT"), out _));
            var changed = clock.Now;

            clock.Now = clock.Now.AddHours(2);
            var after = Restart(clock);
            using var follow = after.Follow(id, _ => { }, _ => { }, out var current, out var why);
            Assert.NotNull(follow);
            Assert.Null(why);
            Assert.True(LinkedTabForm.TryRead(current!.Json, out var form, out _));
            Assert.Equal("ETHUSDT", form.Symbol);
            Assert.Equal("Cody", current.OwnerName);
            Assert.Equal(changed, current.ChangedAt);

            // The owner can still change it after the restart; nobody else can.
            Assert.False(after.Publish(Sam, id, Form("SOLUSDT"), out _));
            Assert.True(after.Publish(Cody, id, Form("SOLUSDT"), out _));
            Assert.Equal(new[] { id }, after.SharesOf(Cody));
        }

        [Fact]
        public void A_stopped_link_stays_dead_after_a_restart_and_its_chart_and_log_are_not_kept()
        {
            var clock = new Clock();
            var hub = Restart(clock);
            string id = hub.Start(Cody, "Cody", Form(), out _)!;
            Assert.True(hub.Publish(Cody, id, Form("ETHUSDT"), out _));
            Assert.True(hub.Stop(Cody, id));

            var after = Restart(clock);
            Assert.Null(after.Follow(id, _ => { }, _ => { }, out _, out var why));
            Assert.Equal("This chart is no longer shared.", why);
            Assert.Empty(after.SharesOf(Cody));
            Assert.Empty(after.Log(id));
            Assert.Equal("", Db(db => db.SharedCharts.Single(s => s.Id == id).FormJson));
            Assert.Equal(0, Db(db => db.SharedChartChanges.Count(c => c.ShareId == id)));
        }

        [Fact]
        public void A_taken_down_link_tells_its_viewers_and_stays_dead()
        {
            var clock = new Clock();
            var hub = Restart(clock);
            string id = hub.Start(Cody, "Cody", Form(), out _)!;
            var ended = new List<string>();
            using var follow = hub.Follow(id, _ => { }, ended.Add, out _, out _);

            Assert.True(hub.TakeDown(id));
            Assert.Equal(new[] { "This chart was taken down." }, ended);
            Assert.True(Db(db => db.SharedCharts.Single(s => s.Id == id).TakenDown));

            var after = Restart(clock);
            Assert.Null(after.Follow(id, _ => { }, _ => { }, out _, out _));
            Assert.False(after.Publish(Cody, id, Form("ETHUSDT"), out _));
            Assert.False(after.TakeDown(id));
        }

        [Fact]
        public void A_chart_marked_taken_down_by_hand_in_the_database_is_not_served()
        {
            // Until there is an admin page, a takedown can be one UPDATE on auth.db.
            var clock = new Clock();
            string id = Restart(clock).Start(Cody, "Cody", Form(), out _)!;
            Db(db =>
            {
                db.SharedCharts.Single(s => s.Id == id).TakenDown = true;
                return db.SaveChanges();
            });

            var after = Restart(clock);
            Assert.Null(after.Follow(id, _ => { }, _ => { }, out _, out _));
            Assert.Empty(after.SharesOf(Cody));
        }

        [Fact]
        public void The_share_limit_counts_shares_kept_from_before_a_restart()
        {
            var clock = new Clock();
            var hub = Restart(clock);
            for (int i = 0; i < SharedChartHub.MaxSharesPerOwner; i++)
                Assert.NotNull(hub.Start(Cody, "Cody", Form(), out _));

            var after = Restart(clock);
            Assert.Null(after.Start(Cody, "Cody", Form(), out var why));
            Assert.Equal($"You are already sharing {SharedChartHub.MaxSharesPerOwner} charts. Stop sharing one first.", why);

            // Stopping one makes room again.
            Assert.True(after.Stop(Cody, after.SharesOf(Cody)[0]));
            Assert.NotNull(after.Start(Cody, "Cody", Form(), out _));
        }

        [Fact]
        public void Sharing_needs_a_confirmed_email_address()
        {
            var hub = Restart(new Clock());
            Assert.Null(hub.Start(Sam, "Sam", Form(), out var why));
            Assert.Equal("Confirm your email address first. Your account page sends the link.", why);
            Assert.Equal(0, Db(db => db.SharedCharts.Count()));

            Db(db =>
            {
                db.Users.Single(u => u.Id == Sam).EmailConfirmed = true;
                return db.SaveChanges();
            });
            Assert.NotNull(hub.Start(Sam, "Sam", Form(), out _));
        }

        [Theory]
        [InlineData("")]
        [InlineData("   ")]
        [InlineData("‮⁦")]
        public void Sharing_needs_a_display_name(string name)
        {
            var hub = Restart(new Clock());
            Assert.Null(hub.Start(Cody, name, Form(), out var why));
            Assert.Equal("Choose a display name first, on your account page. It is shown on every chart you share.", why);
        }

        [Fact]
        public void The_update_log_lists_every_change_even_when_the_spoken_sentence_counts_them()
        {
            var clock = new Clock();
            var hub = Restart(clock);
            string id = hub.Start(Cody, "Cody", Form(), out _)!;
            var heard = new List<SharedChartUpdate>();
            using var follow = hub.Follow(id, heard.Add, _ => { }, out _, out _);

            Assert.True(hub.Publish(Cody, id, Form(style: PriceChartStyle.Line,
                series: new[]
                {
                    new SeriesConfig { Id = "ema", FriendlyName = "EMA 20", IndicatorCode = "Ema" },
                    new SeriesConfig { Id = "sma", FriendlyName = "SMA 50", IndicatorCode = "Sma" },
                    new SeriesConfig { Id = "rsi", FriendlyName = "RSI 14", IndicatorCode = "Rsi", Pane = "Pane_Rsi" },
                }), out _));

            var update = Assert.Single(heard);
            Assert.Matches(@"^Cody made \d+ changes\. The update log has them all\.$", update.Sentence);
            var log = hub.Log(id);
            Assert.Equal(2, log.Count);
            Assert.Equal("Cody started sharing this chart.", log[0].Sentence);
            foreach (var name in new[] { "EMA 20", "SMA 50", "RSI 14" })
                Assert.Contains(name, log[1].Sentence);
            Assert.Equal(clock.Now, log[1].At);
        }

        [Fact]
        public void A_change_is_logged_and_said_to_viewers()
        {
            var hub = Restart(new Clock());
            string id = hub.Start(Cody, "Cody", Form(), out _)!;
            var heard = new List<SharedChartUpdate>();
            using var follow = hub.Follow(id, heard.Add, _ => { }, out _, out _);

            Assert.True(hub.Publish(Cody, id, Form("ETHUSDT"), out _));
            Assert.Equal(2, hub.Log(id).Count);
            Assert.NotNull(heard.Single().Sentence);
        }

        [Fact]
        public void The_update_log_keeps_only_the_newest_lines()
        {
            var at = new DateTimeOffset(2026, 12, 29, 20, 0, 0, TimeSpan.Zero);
            _store.Started(new StoredShare("abc", Cody, "Cody", Form(), at));
            int total = SharedChartHub.LogLinesKept + 7;
            for (int i = 0; i < total; i++)
                _store.Changed("abc", Form(), at.AddSeconds(i), $"line {i}");

            var log = _store.Log("abc", int.MaxValue);
            Assert.Equal(SharedChartHub.LogLinesKept, log.Count);
            Assert.Equal("line 7", log[0].Sentence);
            Assert.Equal($"line {total - 1}", log[^1].Sentence);
            Assert.Equal(SharedChartHub.LogLinesKept, Db(db => db.SharedChartChanges.Count()));
        }

        [Fact]
        public void A_long_log_line_fits_its_column()
        {
            var many = Enumerable.Range(0, 60).Select(i => $"added a series with a long name number {i}").ToList();
            string line = SharedChartHub.LogLine("Cody", many)!;
            Assert.True(line.Length <= SharedChartHub.MaxLogLine);
            Assert.StartsWith("Cody added a series", line);
            Assert.Null(SharedChartHub.LogLine("Cody", Array.Empty<string>()));
        }
    }
}
