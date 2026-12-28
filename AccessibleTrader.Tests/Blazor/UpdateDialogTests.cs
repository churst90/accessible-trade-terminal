using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using AccessibleTrader.BlazorClient.Components;
using AccessibleTrader.Core.Models;
using AccessibleTrader.Core.Services;
using AccessibleTrader.Core.Services.Accessibility;
using AccessibleTrader.Core.Services.Input;
using AccessibleTrader.Core.Services.Updates;
using AccessibleTrader.Tests.Updates;
using Bunit;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;

namespace AccessibleTrader.Tests.Blazor;

/// <summary>
/// The update window (Cody, 2026-12-24: "if open, an update modal should appear ... the modal should
/// have a "download update" button"), with the accessibility review's rules: it waits while the user
/// is busy, ignores keys for 400 ms, asks before installing, and Escape steps back before it closes.
/// </summary>
[Collection(nameof(UpdateDialogTests))]
public sealed class UpdateDialogTests : IDisposable
{
    private static readonly UpdateVersion Running = new(2, 18, 0);
    private static readonly UpdateVersion V2 = new(2, 19, 0);
    private static readonly UpdatePackage Server = new(UpdatePackage.KindWebHostWindows, "AccessibleTrader-WebHost-{version}-win-x64.zip");

    private readonly string _root = TestTemp.NewPath("att-upddlg-");
    private readonly ECDsa _key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
    private readonly TestContext _ctx = new();
    private readonly EventBus _bus = new();
    private readonly List<object> _published = new();
    private readonly ModalStack _modals;
    private readonly IEarconService _earcons = Substitute.For<IEarconService>();
    private readonly Head _head = new();
    private readonly UpdateHub _hub;
    private readonly System.Collections.Concurrent.ConcurrentQueue<bool> _waits = new();
    private volatile string? _focus;

    public UpdateDialogTests()
    {
        UpdateDialog.KeyGuard = TimeSpan.Zero;
        Directory.CreateDirectory(P("copy", "app"));
        File.WriteAllText(P("copy", "Accessible Trader.exe"), "launcher");
        _bus.Subscribe<FeedbackRequestEvent>(_published.Add);
        _bus.Subscribe<ModalStateChangedEvent>(_published.Add);
        _modals = new ModalStack(_bus);
        _hub = new UpdateHub(_head);
        _ctx.Services.AddSingleton<IEventBus>(_bus);
        _ctx.Services.AddSingleton(_modals);
        _ctx.Services.AddSingleton(_earcons);
        _ctx.Services.AddSingleton(_hub);
        // Recorded as they are made: bUnit's own invocation list is not safe to read while the renderer writes it.
        _ctx.JSInterop.SetupVoid("accessibleTrader.focusElement", i => { _focus = i.Arguments[0]?.ToString(); return true; })
            .SetVoidResult();
        _ctx.JSInterop.SetupVoid("accessibleTrader.updateWait", i => { _waits.Enqueue((bool)i.Arguments[0]!); return true; })
            .SetVoidResult();
        _ctx.JSInterop.SetupVoid("accessibleTrader.updateUnwatch", _ => true).SetVoidResult();
        _ctx.JSInterop.Setup<bool>("accessibleTrader.updateWatch", _ => true).SetResult(true);
        _ctx.JSInterop.Setup<bool>("accessibleTrader.userIsBusy", _ => true).SetResult(false);
    }

    public void Dispose()
    {
        UpdateDialog.KeyGuard = TimeSpan.FromMilliseconds(400);
        UpdateDialog.ChartWaitLimit = TimeSpan.FromSeconds(15);
        _ctx.Dispose();
        _key.Dispose();
        try { Directory.Delete(_root, true); } catch (IOException) { }
    }

    private string P(params string[] parts) => Path.Combine(new[] { _root }.Concat(parts).ToArray());

    private sealed class Paths(string root) : IPlatformPathService
    {
        public string AppDataDirectory { get; } = root;
        public string CacheDirectory { get; } = root;
    }

    private sealed class Head : IUpdateHead
    {
        public readonly List<string> Log = new();
        public void PlayChime() => Log.Add("chime");
        public bool Notify(string title, string body) { Log.Add("notify"); return true; }
        public void Speak(string sentence) => Log.Add($"say {sentence}");
        public Task<string> HandOverAsync(UpdateRestartPlan plan) => Task.FromResult("The terminal could not be closed.");
    }

    /// <summary>The website offers 2.19.0, signed; <paramref name="served"/> replaces the zip to damage it.</summary>
    private FakeUpdateFetcher Site(byte[]? served = null)
    {
        var ms = new MemoryStream();
        using (var z = new ZipArchive(ms, ZipArchiveMode.Create, leaveOpen: true))
        using (var w = new StreamWriter(z.CreateEntry("AccessibleTrader-WebHost-2.19.0/app/server.exe").Open()))
            w.Write("v2");
        byte[] zip = ms.ToArray();
        var f = new FakeUpdateFetcher();
        f.Files[UpdateChecker.LatestUri.ToString()] = Encoding.UTF8.GetBytes(
            """{ "version": "2.19.0", "tag": "v2.19.0", "notes": "https://accessibletrader.com/notes/2.19.0" }""");
        const string asset = "AccessibleTrader-WebHost-2.19.0-win-x64.zip";
        byte[] m = Encoding.UTF8.GetBytes(
            $$"""{ "version": "2.19.0", "assets": { "{{asset}}": "{{Convert.ToHexStringLower(SHA256.HashData(zip))}}" } }""");
        f.Files[UpdateChecker.AssetUri("v2.19.0", UpdateManifest.FileName).ToString()] = m;
        f.Files[UpdateChecker.AssetUri("v2.19.0", UpdateManifest.SignatureFileName).ToString()] =
            _key.SignData(m, HashAlgorithmName.SHA256, DSASignatureFormat.Rfc3279DerSequence);
        f.Files[UpdateChecker.AssetUri("v2.19.0", asset).ToString()] = served ?? zip;
        return f;
    }

    /// <summary>The updater with 2.19.0 already found (by an earlier run, unless <paramref name="check"/> is
    /// false), loaded and registered.</summary>
    private async Task<UpdateService> Known(FakeUpdateFetcher? site = null, bool load = true, bool check = true)
    {
        site ??= Site();
        var s = new UpdateService(Server, Running,
            new UpdateChecker(site, new[] { Convert.ToBase64String(_key.ExportSubjectPublicKeyInfo()) }),
            new UpdateInstaller(site, new Version(10, 0, 16)), new UpdateStateStore(new Paths(P("data"))), _hub,
            P("copy", "app"), P("downloads"), () => new DateTime(2026, 12, 24, 12, 0, 0, DateTimeKind.Utc));
        if (check) await s.CheckNowAsync(CancellationToken.None);
        if (load) await s.LoadAsync();
        _ctx.Services.AddSingleton(s);
        return s;
    }

    private static UpdateOffer Offer(bool installsItself = true) =>
        new(V2, Running, new Uri("https://accessibletrader.com/notes/2.19.0"), installsItself);

    private IRenderedComponent<UpdateDialog> Render() => _ctx.RenderComponent<UpdateDialog>();

    private List<string> Said() => _published.OfType<FeedbackRequestEvent>().Select(e => e.Message ?? "").ToList();

    private string? LastFocus() => _focus;

    private void WaitForFocus(string id) =>
        Assert.True(SpinWait.SpinUntil(() => LastFocus() == id, TimeSpan.FromSeconds(5)), $"focus is on {LastFocus()}, not {id}");

    private void Open(IRenderedComponent<UpdateDialog> cut, UpdateOffer? offer = null) =>
        cut.InvokeAsync(() => _bus.Publish(new OpenUpdateWindowEvent(offer ?? Offer()))).GetAwaiter().GetResult();

    // ── Opening ──────────────────────────────────────────────────────────────

    [Fact]
    public async Task The_first_window_after_an_update_says_it_is_installed_once()
    {
        await new UpdateStateStore(new Paths(P("data"))).MutateAsync(s => UpdateRules.HandingOver(s, Running));
        await Known(check: false);

        Render();
        Assert.True(SpinWait.SpinUntil(() => Said().Contains("Accessible Trader 2.18.0 is installed."), TimeSpan.FromSeconds(5)));
        Render();
        Thread.Sleep(200);
        Assert.Single(Said(), x => x == "Accessible Trader 2.18.0 is installed.");
    }

    /// <summary>A chart that is still loading when the window first renders, as a restarted session's is.</summary>
    private System.Reactive.Subjects.BehaviorSubject<AccessibleTrader.Sdk.Models.WorkspaceState> LoadingChart()
    {
        var states = new System.Reactive.Subjects.BehaviorSubject<AccessibleTrader.Sdk.Models.WorkspaceState>(
            AccessibleTrader.Sdk.Models.WorkspaceState.Initial with { InitStatus = AccessibleTrader.Sdk.Models.InitializationStatus.Loading });
        var store = Substitute.For<IWorkspaceStore>();
        store.StateStream.Returns(states);
        _ctx.Services.AddSingleton(store);
        return states;
    }

    [Fact]
    public async Task The_installed_sentence_waits_for_the_reopened_chart_whose_Ready_interrupts()
    {
        // tools/update-e2e, 2026-12-28: "BTCUSD on Bitstamp, 1d. Ready." is said with interrupt
        // and came after the sentence, which was cut off before it was heard.
        await new UpdateStateStore(new Paths(P("data"))).MutateAsync(s => UpdateRules.HandingOver(s, Running));
        await Known(check: false);
        var chart = LoadingChart();

        var cut = Render();
        Thread.Sleep(300);
        Assert.DoesNotContain("Accessible Trader 2.18.0 is installed.", Said());

        chart.OnNext(chart.Value with { InitStatus = AccessibleTrader.Sdk.Models.InitializationStatus.Ready });
        Assert.True(SpinWait.SpinUntil(() => Said().Contains("Accessible Trader 2.18.0 is installed."), TimeSpan.FromSeconds(5)));
        chart.OnNext(chart.Value with { InitStatus = AccessibleTrader.Sdk.Models.InitializationStatus.Loading });
        chart.OnNext(chart.Value with { InitStatus = AccessibleTrader.Sdk.Models.InitializationStatus.Ready });
        Thread.Sleep(200);
        Assert.Single(Said(), x => x == "Accessible Trader 2.18.0 is installed.");
    }

    [Fact]
    public async Task The_installed_sentence_is_said_anyway_when_the_chart_never_finishes_loading()
    {
        UpdateDialog.ChartWaitLimit = TimeSpan.FromMilliseconds(300);
        await new UpdateStateStore(new Paths(P("data"))).MutateAsync(s => UpdateRules.HandingOver(s, Running));
        await Known(check: false);
        LoadingChart();

        Render();
        Assert.True(SpinWait.SpinUntil(() => Said().Contains("Accessible Trader 2.18.0 is installed."), TimeSpan.FromSeconds(5)));
    }

    [Fact]
    public async Task A_version_found_while_the_tab_is_still_attaching_opens_the_window_when_it_attaches()
    {
        // The 2026-12-24 e2e run where the window never opened (one run in five). The tab hears
        // the check START while it waits for its first JS call, so its startup offer runs with
        // nothing known yet; the check then finds 2.19.0 with no window attached, which only
        // notifies; and the tab, once attached, must still offer what is now known.
        var updates = await Known(check: false);
        var watch = _ctx.JSInterop.Setup<bool>("accessibleTrader.updateWatch", _ => true); // held open
        var cut = Render();

        using var cts = new CancellationTokenSource();
        var run = Task.Run(() => updates.RunAsync(() => true, cts.Token));
        Assert.True(SpinWait.SpinUntil(() => _head.Log.Contains("notify"), TimeSpan.FromSeconds(5)), "the check never announced");
        await cut.InvokeAsync(() => { });   // the tab has handled the Changed events from the check

        watch.SetResult(true);              // the tab attaches now

        WaitForFocus("update-title");
        Assert.Single(cut.FindAll("[role=dialog]"));
        cts.Cancel();
        await run;
    }

    [Fact]
    public void It_opens_on_its_heading_and_says_which_version()
    {
        var cut = Render();
        Open(cut);

        WaitForFocus("update-title");
        Assert.Equal("Update available", cut.Find("#update-title").TextContent);
        Assert.Equal("Accessible Trader 2.19.0 is available. You have version 2.18.0.", cut.Find("#update-desc").TextContent);
        var dialog = cut.Find("[role=dialog]");
        Assert.Equal("update-title", dialog.GetAttribute("aria-labelledby"));
        Assert.Equal("update-desc", dialog.GetAttribute("aria-describedby"));
        Assert.Equal("Release notes for 2.19.0 (opens in browser)", cut.Find("a[href='https://accessibletrader.com/notes/2.19.0']").TextContent);
        Assert.Equal(new[] { "Skip version 2.19.0", "Not now", "Download update" },
            cut.FindAll("button").Select(b => b.TextContent.Trim()));
        Assert.Equal("-1", cut.Find("#update-title").GetAttribute("tabindex"));
        Assert.False(cut.Find("#update-download").HasAttribute("aria-describedby"));
    }

    [Fact]
    public void Its_name_is_the_one_the_focus_return_matches_on()
    {
        var cut = Render();
        Open(cut);
        WaitForFocus("update-title");
        var opened = _published.OfType<ModalStateChangedEvent>().Single(e => e.IsOpen);
        Assert.Equal(ModalStack.UpdateWindow, opened.ModalName);
        Assert.Equal(ModalStack.UpdateWindow, cut.Find("[role=dialog]").GetAttribute("data-modal-name"));
    }

    [Fact]
    public void The_Mac_app_offers_the_download_page_instead()
    {
        var cut = Render();
        Open(cut, Offer(installsItself: false));
        WaitForFocus("update-title");
        var link = cut.Find("#update-download");
        Assert.Equal("A", link.TagName);
        Assert.Equal("https://github.com/churst90/accessible-trade-terminal/releases/tag/v2.19.0", link.GetAttribute("href"));
        Assert.Equal("Open download page (opens in browser)", link.TextContent);
    }

    // ── Not on top of work ───────────────────────────────────────────────────

    [Fact]
    public async Task While_the_user_is_typing_it_waits_says_so_once_and_opens_when_they_stop()
    {
        _ctx.JSInterop.Setup<bool>("accessibleTrader.userIsBusy", _ => true).SetResult(true);
        var cut = Render();
        Open(cut);
        Open(cut);   // the hourly check again: still one sentence

        Assert.Empty(cut.FindAll("[role=dialog]"));
        Assert.Equal(new[] { "Accessible Trader 2.19.0 is available. It will open when you finish typing." }, Said());
        Assert.Contains(true, _waits);

        _ctx.JSInterop.Setup<bool>("accessibleTrader.userIsBusy", _ => true).SetResult(false);
        await cut.InvokeAsync(() => cut.Instance.OnUserIdle());
        WaitForFocus("update-title");
        Assert.Single(cut.FindAll("[role=dialog]"));
    }

    [Fact]
    public async Task Over_another_dialog_it_waits_and_opens_when_that_dialog_closes()
    {
        var cut = Render();
        await cut.InvokeAsync(() => _bus.Publish(new ModalStateChangedEvent(true, "Settings")));
        Open(cut);

        Assert.Empty(cut.FindAll("[role=dialog]"));
        Assert.Equal("Accessible Trader 2.19.0 is available. It will open when you close this dialog.", Said().Single());

        await cut.InvokeAsync(() => _bus.Publish(new ModalStateChangedEvent(false, "Settings")));
        WaitForFocus("update-title");
        Assert.Single(cut.FindAll("[role=dialog]"));
    }

    [Fact]
    public void A_key_in_flight_when_it_opens_does_not_press_a_button()
    {
        UpdateDialog.KeyGuard = TimeSpan.FromMinutes(1);
        var cut = Render();
        Open(cut);
        WaitForFocus("update-title");

        cut.Find("#update-download").Click();
        cut.Find("#update-not-now").Click();

        Assert.Empty(cut.FindAll("#update-confirm"));
        Assert.Single(cut.FindAll("[role=dialog]"));
    }

    // ── The question before installing ───────────────────────────────────────

    [Fact]
    public void Download_update_asks_first_and_Cancel_goes_back_to_it()
    {
        var cut = Render();
        Open(cut);
        WaitForFocus("update-title");

        cut.Find("#update-download").Click();
        WaitForFocus("update-confirm");
        Assert.Equal("Install Accessible Trader 2.19.0? The terminal will close and open again. Your session and open orders are kept.",
            cut.Find("#update-confirm").TextContent);
        Assert.Equal("-1", cut.Find("#update-confirm").GetAttribute("tabindex"));
        Assert.Equal(new[] { "Cancel, do not install", "Install now" }, cut.FindAll("button").Select(b => b.TextContent.Trim()));

        cut.Find("#update-cancel-install").Click();
        WaitForFocus("update-download");
        Assert.Empty(cut.FindAll("#update-confirm"));
    }

    [Fact]
    public async Task Escape_steps_back_from_the_question_then_means_Not_now()
    {
        var s = await Known();
        var cut = Render();
        WaitForFocus("update-title");   // offered at startup
        cut.Find("#update-download").Click();
        WaitForFocus("update-confirm");

        await cut.InvokeAsync(() => _bus.Publish(new CloseTopModalEvent(ModalStack.UpdateWindow)));
        WaitForFocus("update-download");
        Assert.Single(cut.FindAll("[role=dialog]"));

        await cut.InvokeAsync(() => _bus.Publish(new CloseTopModalEvent(ModalStack.UpdateWindow)));
        Assert.Empty(cut.FindAll("[role=dialog]"));
        Assert.Null(s.OfferAtStartup());   // Not now: not again this run
        Assert.Null(s.Status.State.SkippedVersion);
    }

    [Fact]
    public async Task A_failed_install_says_why_in_the_window_and_goes_back_to_Download_update()
    {
        await Known(Site(served: Encoding.UTF8.GetBytes("not the zip")));
        var cut = Render();
        WaitForFocus("update-title");
        cut.Find("#update-download").Click();
        WaitForFocus("update-confirm");

        cut.Find("#update-install").Click();

        WaitForFocus("update-download");
        cut.WaitForAssertion(() => Assert.Contains("damaged", cut.Find("#update-failure").TextContent));
        Assert.Equal("update-failure", cut.Find("#update-download").GetAttribute("aria-describedby"));
        Assert.Contains(_head.Log.Concat(Said()), l => l.Contains("Downloading Accessible Trader 2.19.0."));
    }

    // ── Not now, Skip and other tabs ─────────────────────────────────────────

    [Fact]
    public async Task Skip_records_the_version_and_says_how_to_undo_it()
    {
        var s = await Known();
        var cut = Render();
        WaitForFocus("update-title");

        cut.Find("#update-skip").Click();

        cut.WaitForAssertion(() => Assert.Equal("2.19.0", s.Status.State.SkippedVersion));
        Assert.Empty(cut.FindAll("[role=dialog]"));
        Assert.Contains("Version 2.19.0 will not be offered again. Stop skipping is on the Updates tab in Settings.", Said());
    }

    [Fact]
    public async Task At_startup_a_known_version_opens_the_window_once_it_is_loaded()
    {
        var s = await Known(load: false);
        var cut = Render();
        Assert.Empty(cut.FindAll("[role=dialog]"));

        await s.LoadAsync();
        WaitForFocus("update-title");
        Assert.Single(cut.FindAll("[role=dialog]"));
    }

    [Fact]
    public async Task Not_now_in_another_tab_closes_this_one()
    {
        var s = await Known();
        var cut = Render();
        WaitForFocus("update-title");

        s.NotNow(V2);

        cut.WaitForAssertion(() => Assert.Empty(cut.FindAll("[role=dialog]")));
    }

    // ── As the hub's window ──────────────────────────────────────────────────

    [Fact]
    public async Task A_version_found_while_open_chimes_here_and_opens_the_window()
    {
        await Known(check: false);
        var cut = Render();
        Assert.True(SpinWait.SpinUntil(() => _hub.AttachedCount == 1, TimeSpan.FromSeconds(5)));

        await _hub.AnnounceAsync(Offer());

        WaitForFocus("update-title");
        _earcons.Received(1).PlayUpdate();
        Assert.Empty(_head.Log);
    }

    [Fact]
    public async Task A_hidden_page_leaves_the_chime_and_the_notification_to_the_head()
    {
        await Known(check: false);
        var cut = Render();
        Assert.True(SpinWait.SpinUntil(() => _hub.AttachedCount == 1, TimeSpan.FromSeconds(5)));
        cut.Instance.OnPageVisible(false);

        await _hub.AnnounceAsync(Offer());

        _earcons.DidNotReceive().PlayUpdate();
        Assert.Equal(new[] { "chime", "notify" }, _head.Log);
    }
}
