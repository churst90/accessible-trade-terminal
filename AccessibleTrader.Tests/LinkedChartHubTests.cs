using AccessibleTrader.Core.Models;
using AccessibleTrader.Core.Services.Sharing;
using AccessibleTrader.Sdk.Enums;
using AccessibleTrader.Sdk.Models;
using AccessibleTrader.WebHost.Services.Sharing;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace AccessibleTrader.Tests;

/// <summary>
/// Shared charts piece 3: the server's two hubs. The owner alone changes a shared chart; only the
/// connected helper drives a remote session and only after Allow; everything passed on is the
/// server's own cleaned copy; IDs and links cannot be guessed or reused; the limits hold.
/// </summary>
public sealed class LinkedChartHubTests
{
    private const string Cody = "user-cody", Sam = "user-sam", Eve = "user-eve";

    private sealed class Clock : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = new(2026, 12, 29, 20, 0, 0, TimeSpan.Zero);
        public override DateTimeOffset GetUtcNow() => Now;
    }

    private static string Form(string symbol = "BTCUSDT", PriceChartStyle style = PriceChartStyle.Candles, params SeriesConfig[] series)
    {
        var form = new TabConfiguration { Provider = "Kraken", Symbol = symbol, Timeframe = "1h", ChartStyle = style };
        form.Series.Add(new SeriesConfig { Id = CoreSeriesIds.Candles, Name = "Candles", IndicatorCode = "CANDLES" });
        foreach (var s in series) form.Series.Add(s);
        return LinkedTabForm.Write(form);
    }

    private static TabConfiguration Read(string json)
    {
        Assert.True(LinkedTabForm.TryRead(json, out var form, out var why), why);
        return form;
    }

    // ── Shared charts ───────────────────────────────────────────────────────────────

    private static (SharedChartHub Hub, Clock Clock) Shared()
    {
        var clock = new Clock();
        return (new SharedChartHub(clock, NullLogger<SharedChartHub>.Instance, new MemorySharedChartStore()), clock);
    }

    [Fact]
    public void A_viewer_gets_the_chart_as_it_is_and_every_change_after_with_when_it_changed()
    {
        var (hub, clock) = Shared();
        string id = hub.Start(Cody, "Cody", Form(), out var why)!;
        Assert.Null(why);

        clock.Now = clock.Now.AddMinutes(5);
        var heard = new List<SharedChartUpdate>();
        using var follow = hub.Follow(id, heard.Add, _ => { }, out var current, out _);
        Assert.NotNull(follow);
        Assert.Equal("BTCUSDT", Read(current!.Json).Symbol);
        Assert.Equal("Cody", current.OwnerName);
        Assert.Equal(clock.Now.AddMinutes(-5), current.ChangedAt);

        Assert.True(hub.Publish(Cody, id, Form(style: PriceChartStyle.Line), out _));
        Assert.Equal(PriceChartStyle.Line, Read(heard.Single().Json).ChartStyle);
        Assert.Equal(clock.Now, heard.Single().ChangedAt);
    }

    [Fact]
    public void Nobody_but_the_owner_can_change_a_shared_chart()
    {
        var (hub, _) = Shared();
        string id = hub.Start(Cody, "Cody", Form(), out _)!;
        var heard = new List<SharedChartUpdate>();
        using var follow = hub.Follow(id, heard.Add, _ => { }, out _, out _);

        Assert.False(hub.Publish(Eve, id, Form("ETHUSDT"), out var why));
        Assert.Equal("This chart is not shared by you.", why);
        Assert.False(hub.Stop(Eve, id));
        Assert.Null(hub.NewLink(Eve, id, out _));
        Assert.Empty(heard);
        hub.Follow(id, _ => { }, _ => { }, out var current, out _)!.Dispose();
        Assert.Equal("BTCUSDT", Read(current!.Json).Symbol);
    }

    [Fact]
    public void What_a_viewer_receives_is_the_servers_cleaned_copy()
    {
        var (hub, _) = Shared();
        string id = hub.Start(Cody, "Cody", Form(), out _)!;
        var heard = new List<SharedChartUpdate>();
        using var follow = hub.Follow(id, heard.Add, _ => { }, out _, out _);

        hub.Publish(Cody, id, Form(series: new[]
        {
            new SeriesConfig { Id = "ema", FriendlyName = "EMA‮ 20", IndicatorCode = "Ema" },
            new SeriesConfig { Id = "pine", FriendlyName = "My script", IndicatorCode = "PINE_abc" },
            new SeriesConfig { Id = "mine", FriendlyName = "My data", IndicatorCode = "MYDATA_SR_x" },
        }), out _);

        var got = Read(heard.Single().Json);
        Assert.Equal(new[] { CoreSeriesIds.Candles, "ema" }, got.Series.Select(s => s.Id));
        Assert.DoesNotContain('‮', heard.Single().Json);
    }

    [Fact]
    public void A_form_that_is_not_a_chart_is_refused_and_not_passed_on()
    {
        var (hub, _) = Shared();
        Assert.Null(hub.Start(Cody, "Cody", "{\"Symbol\":", out var why));
        Assert.Equal("The chart was not readable.", why);

        string id = hub.Start(Cody, "Cody", Form(), out _)!;
        var heard = new List<SharedChartUpdate>();
        using var follow = hub.Follow(id, heard.Add, _ => { }, out _, out _);
        Assert.False(hub.Publish(Cody, id, new string('{', 100), out _));
        Assert.Empty(heard);
    }

    [Fact]
    public void Stopping_ends_the_link_for_everyone_and_a_new_link_retires_the_old()
    {
        var (hub, _) = Shared();
        string id = hub.Start(Cody, "Cody", Form(), out _)!;
        string? ended = null;
        var follow = hub.Follow(id, _ => { }, s => ended = s, out _, out _);

        string fresh = hub.NewLink(Cody, id, out _)!;

        Assert.NotEqual(id, fresh);
        Assert.Equal("Cody stopped sharing this chart.", ended);
        Assert.Null(hub.Follow(id, _ => { }, _ => { }, out _, out var why));
        Assert.Equal("This chart is no longer shared.", why);
        Assert.False(hub.Publish(Cody, id, Form("ETHUSDT"), out _));
        hub.Follow(fresh, _ => { }, _ => { }, out var current, out _)!.Dispose();
        Assert.Equal("BTCUSDT", Read(current!.Json).Symbol);

        Assert.True(hub.Stop(Cody, fresh));
        Assert.Null(hub.Follow(fresh, _ => { }, _ => { }, out _, out _));
        follow!.Dispose();
    }

    [Fact]
    public void A_viewer_who_leaves_hears_nothing_more()
    {
        var (hub, _) = Shared();
        string id = hub.Start(Cody, "Cody", Form(), out _)!;
        var heard = new List<SharedChartUpdate>();
        hub.Follow(id, heard.Add, _ => { }, out _, out _)!.Dispose();

        hub.Publish(Cody, id, Form("ETHUSDT"), out _);

        Assert.Empty(heard);
        Assert.Equal(0, hub.ViewerCount(Cody, id));
    }

    [Fact]
    public void One_broken_viewer_does_not_stop_the_others()
    {
        var (hub, _) = Shared();
        string id = hub.Start(Cody, "Cody", Form(), out _)!;
        var heard = new List<SharedChartUpdate>();
        using var bad = hub.Follow(id, _ => throw new InvalidOperationException("closed"), _ => { }, out _, out _);
        using var good = hub.Follow(id, heard.Add, _ => { }, out _, out _);

        Assert.True(hub.Publish(Cody, id, Form("ETHUSDT"), out _));
        Assert.Single(heard);
    }

    [Fact]
    public void An_owner_shares_at_most_twenty_charts_and_changes_are_rate_limited()
    {
        var (hub, clock) = Shared();
        var ids = Enumerable.Range(0, SharedChartHub.MaxSharesPerOwner)
            .Select(i => hub.Start(Cody, "Cody", Form(), out _)).ToList();
        Assert.All(ids, Assert.NotNull);
        Assert.Null(hub.Start(Cody, "Cody", Form(), out var why));
        Assert.Equal("You are already sharing 20 charts. Stop sharing one first.", why);
        Assert.NotNull(hub.Start(Sam, "Sam", Form(), out _));

        string id = ids[0]!;
        for (int i = 0; i < SharedChartHub.MaxChangesPerWindow; i++)
            Assert.True(hub.Publish(Cody, id, Form(i % 2 == 0 ? "ETHUSDT" : "BTCUSDT"), out _));
        Assert.False(hub.Publish(Cody, id, Form("SOLUSDT"), out why));
        Assert.Equal("Changes are coming too fast. The last one was not sent.", why);

        clock.Now += SharedChartHub.ChangeWindow;
        Assert.True(hub.Publish(Cody, id, Form("SOLUSDT"), out _));
    }

    [Fact]
    public void A_shared_chart_has_at_most_two_hundred_viewers_at_once()
    {
        var (hub, _) = Shared();
        string id = hub.Start(Cody, "Cody", Form(), out _)!;
        var follows = Enumerable.Range(0, SharedChartHub.MaxViewers)
            .Select(i => hub.Follow(id, _ => { }, _ => { }, out _, out _)).ToList();
        Assert.All(follows, Assert.NotNull);

        Assert.Null(hub.Follow(id, _ => { }, _ => { }, out _, out var why));
        Assert.Equal("Too many people are viewing this chart. Try again later.", why);
        follows[0]!.Dispose();
        Assert.NotNull(hub.Follow(id, _ => { }, _ => { }, out _, out _));
    }

    [Fact]
    public async Task Pages_starting_shares_at_once_cannot_pass_the_limit()
    {
        string form = Form();
        // A race shows only sometimes, so it is run many times over.
        for (int round = 0; round < 20; round++)
        {
            var (hub, _) = Shared();
            using var go = new ManualResetEventSlim();
            var starts = Enumerable.Range(0, 64).Select(i => Task.Run(() =>
            {
                go.Wait();
                return hub.Start(Cody, "Cody", form, out _);
            })).ToList();
            go.Set();
            var ids = await Task.WhenAll(starts);

            Assert.Equal(SharedChartHub.MaxSharesPerOwner, ids.Count(i => i != null));
            Assert.Equal(SharedChartHub.MaxSharesPerOwner, hub.SharesOf(Cody).Count);
        }
    }

    [Fact]
    public void A_link_is_long_and_random()
    {
        var links = Enumerable.Range(0, 200).Select(_ => SharedChartHub.NewLinkId()).ToList();
        Assert.Equal(200, links.Distinct().Count());
        Assert.All(links, l => Assert.Matches("^[A-Za-z0-9_-]{22}$", l));
    }

    // ── Remote assistance ───────────────────────────────────────────────────────────

    private sealed class Side : IRemoteAssistSide
    {
        public List<string> Said { get; } = new();
        public List<(string Json, string? Echo)> Forms { get; } = new();
        public List<int> Steps { get; } = new();
        public List<(IReadOnlyList<string> Names, int Front, int Answered)> TabLists { get; } = new();
        public List<(int Index, string Name, int Choice)> Choices { get; } = new();
        public void TabsArrived(IReadOnlyList<string> names, int front, int answered) => TabLists.Add((names, front, answered));
        public void TabGoAsked(int index, string name, int choice) => Choices.Add((index, name, choice));
        public List<DateTime> Cursors { get; } = new();
        public void AskedToAllow(string helperName) => Said.Add($"asked by {helperName}");
        public void Connected(string otherName) => Said.Add($"connected to {otherName}");
        public void FormArrived(string json, string? keyEcho) => Forms.Add((json, keyEcho));
        public void CursorArrived(DateTime barTimeUtc) => Cursors.Add(barTimeUtc);
        public void TabStepAsked(int delta) => Steps.Add(delta);
        public void Ended(string why) => Said.Add(why);
        public void Notice(string said) => Said.Add(said);
    }

    private static (RemoteAssistHub Hub, Clock Clock) Remote()
    {
        var clock = new Clock();
        return (new RemoteAssistHub(clock, NullLogger<RemoteAssistHub>.Instance), clock);
    }

    /// <summary>Sam asks, Cody joins with the ID as Sam reads it out, Sam allows.</summary>
    private static (RemoteAssistHub Hub, Clock Clock, string Id, Side Sam, Side Cody) Connected()
    {
        var (hub, clock) = Remote();
        var sam = new Side();
        var cody = new Side();
        string id = hub.Ask(Sam, "Sam", sam, out _)!;
        Assert.True(hub.Join(Cody, "Cody", RemoteAssistHub.Shown(id).ToLowerInvariant(), cody).Waiting);
        Assert.True(hub.Answer(Sam, id, allow: true));
        return (hub, clock, id, sam, cody);
    }

    /// <summary>Every log line, written out as it would reach the server's log.</summary>
    private sealed class Lines<T> : ILogger<T>
    {
        public List<string> All { get; } = new();
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel logLevel) => true;
        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception,
            Func<TState, Exception?, string> formatter) => All.Add(formatter(state, exception));
    }

    [Fact]
    public void The_log_never_holds_a_whole_link_or_id()
    {
        // Whoever reads the server's log could otherwise open a shared chart, or join a remote
        // session within its 10 minutes (piece 6). A short mark still finds it in the database.
        var shareLog = new Lines<SharedChartHub>();
        var shares = new SharedChartHub(new Clock(), shareLog, new MemorySharedChartStore());
        string link = shares.Start(Cody, "Cody", Form(), out _)!;
        string second = shares.Start(Cody, "Cody", Form(), out _)!;
        shares.Follow(link, _ => { }, _ => { }, out _, out _)!.Dispose();
        Assert.True(shares.Stop(Cody, link));
        Assert.True(shares.TakeDown(second));

        var remoteLog = new Lines<RemoteAssistHub>();
        var remote = new RemoteAssistHub(new Clock(), remoteLog);
        string id = remote.Ask(Sam, "Sam", new Side(), out _)!;
        Assert.True(remote.Join(Cody, "Cody", id, new Side()).Waiting);
        Assert.True(remote.Answer(Sam, id, allow: true));
        Assert.True(remote.End(Sam, id));

        Assert.True(shareLog.All.Count >= 4 && remoteLog.All.Count >= 3, "Nothing was logged; the check would pass on nothing.");
        Assert.Contains(shareLog.All, l => l.Contains(link[..6], StringComparison.Ordinal));
        Assert.Contains(remoteLog.All, l => l.Contains(id[..3], StringComparison.Ordinal));
        Assert.DoesNotContain(shareLog.All, l => l.Contains(link, StringComparison.Ordinal) || l.Contains(second, StringComparison.Ordinal));
        Assert.DoesNotContain(remoteLog.All, l => l.Contains(id, StringComparison.Ordinal) || l.Contains(id[..4], StringComparison.Ordinal));
    }

    [Fact]
    public void An_id_has_no_look_alikes_and_reads_in_two_groups()
    {
        var (hub, _) = Remote();
        for (int i = 0; i < 100; i++)
            Assert.Matches("^[ABCDEFGHJKMNPQRSTVWXYZ2-9]{8}$", hub.Ask(Sam, "Sam", new Side(), out _)!);
        string id = hub.Ask(Sam, "Sam", new Side(), out _)!;
        Assert.Equal(id, RemoteAssistHub.Normalize(" " + RemoteAssistHub.Shown(id).ToLowerInvariant() + " "));
        Assert.Equal("K 7 M 4, Q P 2 X", RemoteAssistHub.Spoken("K7M4QP2X"));
        Assert.Equal("K7M4-QP2X", RemoteAssistHub.Shown("K7M4QP2X"));
    }

    [Fact]
    public void Nothing_passes_until_sam_allows_and_sam_hears_the_helpers_name()
    {
        var (hub, _) = Remote();
        var sam = new Side();
        var cody = new Side();
        string id = hub.Ask(Sam, "Sam", sam, out _)!;

        var join = hub.Join(Cody, "Cody", id, cody);

        Assert.True(join.Waiting);
        Assert.Equal("Waiting for Sam (…-sam) to allow it.", join.Said);
        Assert.Equal(new[] { "asked by Cody (…cody)" }, sam.Said);
        Assert.False(hub.Send(Cody, id, Form("ETHUSDT"), "Ctrl+G", out _));
        Assert.False(hub.TabStep(Cody, id, 1));
        Assert.Empty(sam.Forms);
        Assert.Empty(sam.Steps);
        Assert.False(hub.Answer(Cody, id, allow: true));
        Assert.False(hub.IsConnected(Cody, id));
    }

    [Fact]
    public void Deny_ends_it_and_the_id_cannot_be_used_again()
    {
        var (hub, _) = Remote();
        var sam = new Side();
        var cody = new Side();
        string id = hub.Ask(Sam, "Sam", sam, out _)!;
        hub.Join(Cody, "Cody", id, cody);

        Assert.True(hub.Answer(Sam, id, allow: false));

        Assert.Contains("Sam said no.", cody.Said);
        Assert.False(hub.Join(Cody, "Cody", id, cody).Waiting);
        Assert.False(hub.Answer(Sam, id, allow: true));
    }

    [Fact]
    public void Once_connected_forms_pass_both_ways_cleaned_with_the_helpers_key_echo()
    {
        var (hub, _, id, sam, cody) = Connected();
        Assert.Contains("connected to Cody (…cody)", sam.Said);
        Assert.Contains("connected to Sam (…-sam)", cody.Said);

        Assert.True(hub.Send(Cody, id, Form(series: new[]
        {
            new SeriesConfig { Id = "rsi", FriendlyName = "RSI 14", IndicatorCode = "Rsi", Pane = "Pane_Rsi" },
            new SeriesConfig { Id = "pine", FriendlyName = "Script", IndicatorCode = "PINE_x" },
        }), "Alt+A, Add Indicator‮", out _));
        Assert.True(hub.Send(Sam, id, Form("ETHUSDT"), "ignored from Sam", out _));

        var (json, echo) = sam.Forms.Single();
        Assert.Equal(new[] { CoreSeriesIds.Candles, "rsi" }, Read(json).Series.Select(s => s.Id));
        Assert.Equal("Alt+A, Add Indicator", echo);
        Assert.Equal("ETHUSDT", Read(cody.Forms.Single().Json).Symbol);
        Assert.Null(cody.Forms.Single().Echo);
    }

    [Fact]
    public void A_stranger_who_knows_the_id_gets_nothing()
    {
        var (hub, _, id, sam, cody) = Connected();
        var eve = new Side();

        Assert.False(hub.Join(Eve, "Eve", id, eve).Waiting);
        Assert.False(hub.Send(Eve, id, Form("ETHUSDT"), null, out var why));
        Assert.Equal("There is no remote assistance session.", why);
        Assert.False(hub.TabStep(Eve, id, 1));
        Assert.False(hub.Cursor(Eve, id, DateTime.UtcNow));
        Assert.False(hub.End(Eve, id));
        Assert.Empty(sam.Forms);
        Assert.Empty(sam.Cursors);
        Assert.True(hub.IsConnected(Cody, id));
    }

    [Fact]
    public void Only_sam_sends_tab_names_and_only_the_helper_chooses_one()
    {
        var (hub, _, id, sam, cody) = Connected();
        Assert.True(hub.Tabs(Sam, id, new[] { "ETHUSDT 4h", "New\u0007 Tab " + new string('x', 100) }, 1, 0));
        var (names, front, answered) = Assert.Single(cody.TabLists);
        Assert.Equal("ETHUSDT 4h", names[0]);
        Assert.Equal(RemoteAssistHub.MaxTabName, names[1].Length);
        Assert.DoesNotContain('\u0007', names[1]);
        Assert.Equal((1, 0), (front, answered));

        Assert.False(hub.Tabs(Cody, id, new[] { "BTCUSDT 1h" }, 0, 0));                      // not the helper's
        Assert.False(hub.Tabs(Sam, id, new[] { "BTCUSDT 1h" }, 1, 0));                       // front past the end
        Assert.False(hub.Tabs(Sam, id, Array.Empty<string>(), 0, 0));
        Assert.False(hub.Tabs(Sam, id, Enumerable.Repeat("x", RemoteAssistHub.MaxTabs + 1).ToList(), 0, 0));
        Assert.Single(cody.TabLists);
        Assert.Empty(sam.TabLists);

        Assert.True(hub.TabGo(Cody, id, 2, "SOLUSDT 1d", 7));
        Assert.False(hub.TabGo(Sam, id, 0, "ETHUSDT 4h", 8));
        Assert.False(hub.TabGo(Cody, id, -1, "x", 9));
        Assert.False(hub.TabGo(Cody, id, RemoteAssistHub.MaxTabs, "x", 10));
        Assert.Equal(new[] { (2, "SOLUSDT 1d", 7) }, sam.Choices);
        Assert.Empty(cody.Choices);
    }

    [Fact]
    public void Only_the_helper_steps_through_sams_tabs()
    {
        var (hub, _, id, sam, cody) = Connected();
        Assert.True(hub.TabStep(Cody, id, 5));
        Assert.True(hub.TabStep(Cody, id, -1));
        Assert.False(hub.TabStep(Cody, id, 0));
        Assert.False(hub.TabStep(Sam, id, 1));
        Assert.Equal(new[] { 1, -1 }, sam.Steps);
        Assert.Empty(cody.Steps);
    }

    [Fact]
    public void Cursor_moves_pass_to_the_other_side()
    {
        var (hub, _, id, sam, cody) = Connected();
        var bar = new DateTime(2026, 12, 29, 19, 0, 0, DateTimeKind.Utc);
        Assert.True(hub.Cursor(Cody, id, bar));
        Assert.True(hub.Cursor(Sam, id, bar.AddHours(-1)));
        Assert.Equal(new[] { bar }, sam.Cursors);
        Assert.Equal(new[] { bar.AddHours(-1) }, cody.Cursors);
    }

    [Fact]
    public void Either_side_ends_it_and_the_other_hears_who()
    {
        var (hub, _, id, sam, cody) = Connected();
        Assert.True(hub.End(Cody, id));
        Assert.Contains("Cody ended remote assistance.", sam.Said);
        Assert.Contains("Remote assistance ended.", cody.Said);
        Assert.False(hub.Send(Cody, id, Form(), null, out _));

        (hub, _, id, sam, cody) = Connected();
        hub.EndAllOf(Sam);
        Assert.Contains("Sam ended remote assistance.", cody.Said);
        Assert.False(hub.IsConnected(Sam, id));
    }

    [Fact]
    public void Asking_for_help_ends_only_the_askers_own_earlier_request_not_the_people_they_help()
    {
        var (hub, _) = Remote();
        var helped = new Side();
        string id = hub.Ask("sam-two", "Sam Two", helped, out _)!;
        Assert.True(hub.Join(Cody, "Cody", id, new Side()).Waiting);
        Assert.True(hub.Answer("sam-two", id, allow: true));
        Assert.True(hub.IsConnected(Cody, id));
        var earlier = new Side();
        string mine = hub.Ask(Cody, "Cody", earlier, out _)!;

        string again = hub.Ask(Cody, "Cody", new Side(), out _)!;

        Assert.True(hub.IsConnected(Cody, id));                      // the person Cody helps is not dropped
        Assert.DoesNotContain(helped.Said, s => s.Contains("ended"));
        Assert.NotEqual(mine, again);
        Assert.Contains("Request for help cancelled.", earlier.Said);   // his own earlier request is
    }

    [Fact]
    public void You_cannot_help_yourself()
    {
        var (hub, _) = Remote();
        var sam = new Side();
        string id = hub.Ask(Sam, "Sam", sam, out _)!;
        var r = hub.Join(Sam, "Sam", id, sam);
        Assert.False(r.Waiting);
        Assert.Equal("That is your own ID. Give it to the person helping you.", r.Said);
    }

    [Fact]
    public void An_id_lasts_ten_minutes_and_an_unanswered_request_two()
    {
        var (hub, clock) = Remote();
        var sam = new Side();
        string id = hub.Ask(Sam, "Sam", sam, out _)!;
        clock.Now += RemoteAssistHub.IdLifetime + TimeSpan.FromSeconds(1);
        Assert.False(hub.Join(Cody, "Cody", id, new Side()).Waiting);
        Assert.Contains("Your assistance ID ran out. Press Ctrl+Alt+R to get a new one.", sam.Said);

        var cody = new Side();
        id = hub.Ask(Sam, "Sam", sam, out _)!;
        hub.Join(Cody, "Cody", id, cody);
        clock.Now += RemoteAssistHub.AllowLifetime + TimeSpan.FromSeconds(1);
        hub.Sweep();
        Assert.False(hub.Answer(Sam, id, allow: true));
        Assert.Equal("Request expired, no access was given.", cody.Said[^1]);
        Assert.Equal("Request expired, no access was given.", sam.Said[^1]);
    }

    [Fact]
    public void Allowing_too_late_tells_both_sides_no_access_was_given()
    {
        var (hub, clock) = Remote();
        var sam = new Side();
        var cody = new Side();
        string id = hub.Ask(Sam, "Sam", sam, out _)!;
        hub.Join(Cody, "Cody", id, cody);
        clock.Now += RemoteAssistHub.AllowLifetime + TimeSpan.FromSeconds(1);

        Assert.True(hub.Answer(Sam, id, allow: true));
        Assert.False(hub.IsConnected(Cody, id));
        Assert.Equal("Request expired, no access was given.", cody.Said.Single());
        Assert.Equal("Request expired, no access was given.", sam.Said[^1]);
        Assert.DoesNotContain(sam.Said, s => s.StartsWith("connected"));
    }

    [Fact]
    public void Names_carry_the_end_of_the_account_id_so_two_people_called_Sam_differ()
    {
        Assert.Equal("Sam (…4b2c)", RemoteAssistHub.Named("Sam", "0f9e8d7c-0000-4b2c"));
        Assert.Equal("Sam (…ab)", RemoteAssistHub.Named("Sam", "ab"));
    }

    [Fact]
    public void The_person_helped_is_warned_a_minute_before_a_quiet_session_ends_and_once()
    {
        var (hub, clock, id, sam, cody) = Connected();
        const string Warning = "Remote assistance ends in 1 minute. Nothing has come from Cody for 29 minutes.";
        clock.Now += TimeSpan.FromMinutes(28);
        hub.Sweep();
        Assert.DoesNotContain(Warning, sam.Said);

        clock.Now += TimeSpan.FromMinutes(1);
        hub.Sweep();
        hub.Sweep();
        Assert.Single(sam.Said, Warning);
        Assert.DoesNotContain(Warning, cody.Said);
        Assert.True(hub.IsConnected(Sam, id));

        // The helper does something: the clock and the warning start again.
        Assert.True(hub.Cursor(Cody, id, DateTime.UtcNow));
        clock.Now += TimeSpan.FromMinutes(29);
        hub.Sweep();
        Assert.Equal(2, sam.Said.Count(s => s == Warning));
        Assert.True(hub.IsConnected(Sam, id));
    }

    [Fact]
    public void Thirty_quiet_minutes_from_the_helper_end_the_session()
    {
        var (hub, clock, id, sam, cody) = Connected();
        clock.Now += TimeSpan.FromMinutes(29);
        Assert.True(hub.Send(Cody, id, Form("ETHUSDT"), null, out _));
        clock.Now += TimeSpan.FromMinutes(29);
        hub.Sweep();
        Assert.True(hub.IsConnected(Cody, id));

        clock.Now += TimeSpan.FromMinutes(1);
        hub.Sweep();
        Assert.False(hub.IsConnected(Cody, id));
        Assert.Contains("Remote assistance ended after 30 minutes with nothing from the helper.", sam.Said);
    }

    [Fact]
    public void Five_wrong_ids_a_minute_and_then_even_the_right_one_waits()
    {
        var (hub, clock) = Remote();
        string id = hub.Ask(Sam, "Sam", new Side(), out _)!;
        for (int i = 0; i < RemoteAssistHub.WrongIdsPerMinute; i++)
            Assert.Equal("That ID did not work. Check it with the person you are helping; an ID lasts 10 minutes.",
                hub.Join(Eve, "Eve", "AAAA-AAA" + i, new Side()).Said);

        var r = hub.Join(Eve, "Eve", id, new Side());
        Assert.False(r.Waiting);
        Assert.Equal("Too many IDs that did not work. Wait a minute and try again.", r.Said);

        clock.Now += TimeSpan.FromMinutes(1);
        Assert.True(hub.Join(Eve, "Eve", id, new Side()).Waiting);
    }

    [Fact]
    public void An_id_in_use_is_refused_in_the_same_words_as_a_wrong_one()
    {
        var (hub, _, id, _, _) = Connected();
        var used = hub.Join(Eve, "Eve", id, new Side());
        var wrong = hub.Join("user-other", "Other", "ZZZZZZZZ", new Side());
        Assert.Equal(wrong.Said, used.Said);
    }

    [Fact]
    public void A_new_request_ends_the_old_one()
    {
        var (hub, _, id, sam, cody) = Connected();
        string second = hub.Ask(Sam, "Sam", sam, out _)!;
        Assert.NotEqual(id, second);
        Assert.False(hub.IsConnected(Cody, id));
        Assert.Contains("Sam ended remote assistance.", cody.Said);
    }

    [Fact]
    public void Closing_one_page_ends_only_the_sessions_that_page_was_in()
    {
        var (hub, _, id, sam, cody) = Connected();
        var samsOtherPage = new Side();
        hub.EndSide(samsOtherPage);
        Assert.True(hub.IsConnected(Sam, id));

        hub.EndSide(sam);
        Assert.False(hub.IsConnected(Cody, id));
        Assert.Contains("Sam ended remote assistance.", cody.Said);
    }

    [Fact]
    public void Cursor_moves_and_tab_steps_too_fast_are_dropped()
    {
        var (hub, clock, id, sam, _) = Connected();
        var bar = new DateTime(2026, 12, 29, 19, 0, 0, DateTimeKind.Utc);
        for (int i = 0; i < RemoteAssistHub.MaxMovesPerWindow; i++)
            Assert.True(hub.Cursor(Cody, id, bar));
        Assert.False(hub.Cursor(Cody, id, bar));
        Assert.False(hub.TabStep(Cody, id, 1));
        Assert.Equal(RemoteAssistHub.MaxMovesPerWindow, sam.Cursors.Count);
        Assert.Empty(sam.Steps);

        clock.Now += RemoteAssistHub.SendWindow;
        Assert.True(hub.TabStep(Cody, id, 1));
    }

    [Fact]
    public void Forms_too_fast_are_refused()
    {
        var (hub, clock, id, sam, _) = Connected();
        for (int i = 0; i < RemoteAssistHub.MaxSendsPerWindow; i++)
            Assert.True(hub.Send(Cody, id, Form(), null, out _));
        Assert.False(hub.Send(Cody, id, Form(), null, out var why));
        Assert.Equal("Changes are coming too fast. The last one was not sent.", why);
        clock.Now += RemoteAssistHub.SendWindow;
        Assert.True(hub.Send(Cody, id, Form(), null, out _));
    }

    [Fact]
    public void Asking_for_help_and_helping_both_need_a_display_name()
    {
        var (hub, _) = Remote();
        var sam = new Side();
        Assert.Null(hub.Ask(Sam, "  ", sam, out var why));
        Assert.Equal("Choose a display name first, on your account page. Your helper is told it.", why);

        string id = hub.Ask(Sam, "Sam", sam, out _)!;
        var cody = new Side();
        var join = hub.Join(Cody, "\u202E", id, cody);
        Assert.False(join.Waiting);
        Assert.Equal("Choose a display name first, on your account page. The person you help is told it.", join.Said);
        Assert.Empty(sam.Said);

        // The ID was not used up by the refusal.
        Assert.True(hub.Join(Cody, "Cody", id, cody).Waiting);
    }
}
