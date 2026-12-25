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
/// Settings, Updates (Cody, 2026-12-24; docs/UPDATER_DESIGN.md section 4): the version, the last
/// check, Check now, the known version with Download and install (asked first, and not while
/// settings are unsaved), Skip, and the automatic check staged with Save like every other setting.
/// The tab is only there in a copy that has the updater.
/// </summary>
public sealed class SettingsUpdatesTabTests : IDisposable
{
    private static readonly UpdateVersion Running = new(2, 18, 0);
    private static readonly UpdatePackage Server = new(UpdatePackage.KindWebHostWindows, "AccessibleTrader-WebHost-{version}-win-x64.zip");

    private readonly string _root = Path.Combine(Path.GetTempPath(), "att-updtab-" + Guid.NewGuid().ToString("N"));
    private readonly ECDsa _key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
    private readonly BlazorTestHarness _h = new();
    private readonly List<string> _said = new();

    public SettingsUpdatesTabTests()
    {
        Directory.CreateDirectory(P("copy", "app"));
        File.WriteAllText(P("copy", "Accessible Trader.exe"), "launcher");
        _h.EventBus.Subscribe<FeedbackRequestEvent>(e => { lock (_said) _said.Add(e.Message ?? ""); });
    }

    public void Dispose()
    {
        _h.Dispose();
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
        public TaskCompletionSource<string>? Hold;
        public void PlayChime() { }
        public bool Notify(string title, string body) => true;
        public void Speak(string sentence) { }
        public Task<string> HandOverAsync(UpdateRestartPlan plan) => Hold?.Task ?? Task.FromResult("The terminal could not be closed.");
    }

    private readonly Head _head = new();

    /// <summary>The website: 2.19.0, signed, when <paramref name="offers"/>; else 2.18.0, the running version.
    /// <paramref name="served"/> replaces the zip to damage it.</summary>
    private FakeUpdateFetcher Site(bool offers = true, byte[]? served = null,
        string asset = "AccessibleTrader-WebHost-2.19.0-win-x64.zip")
    {
        var f = new FakeUpdateFetcher();
        string v = offers ? "2.19.0" : "2.18.0";
        f.Files[UpdateChecker.LatestUri.ToString()] = Encoding.UTF8.GetBytes(
            $$"""{ "version": "{{v}}", "tag": "v{{v}}", "notes": "https://accessibletrader.com/notes/{{v}}" }""");
        if (!offers) return f;
        var ms = new MemoryStream();
        using (var z = new ZipArchive(ms, ZipArchiveMode.Create, leaveOpen: true))
            foreach (var (name, text) in new[]
            {
                ("AccessibleTrader-WebHost-2.19.0/app/server.exe", "v2"),
                ("AccessibleTrader-WebHost-2.19.0/app/update-package.json",
                    """{"kind":"webhost-windows","asset":"AccessibleTrader-WebHost-{version}-win-x64.zip"}"""),
            })
            {
                using var w = new StreamWriter(z.CreateEntry(name).Open());
                w.Write(text);
            }
        byte[] zip = ms.ToArray();
        byte[] m = Encoding.UTF8.GetBytes(
            $$"""{ "version": "2.19.0", "assets": { "{{asset}}": "{{Convert.ToHexStringLower(SHA256.HashData(zip))}}" } }""");
        f.Files[UpdateChecker.AssetUri("v2.19.0", UpdateManifest.FileName).ToString()] = m;
        f.Files[UpdateChecker.AssetUri("v2.19.0", UpdateManifest.SignatureFileName).ToString()] =
            _key.SignData(m, HashAlgorithmName.SHA256, DSASignatureFormat.Rfc3279DerSequence);
        f.Files[UpdateChecker.AssetUri("v2.19.0", asset).ToString()] = served ?? zip;
        return f;
    }

    /// <summary>The updater, registered; with 2.19.0 already found when <paramref name="check"/>.</summary>
    private UpdateService Updater(FakeUpdateFetcher? site = null, bool check = true, UpdatePackage? package = null)
    {
        site ??= Site();
        var s = new UpdateService(package ?? Server, Running,
            new UpdateChecker(site, new[] { Convert.ToBase64String(_key.ExportSubjectPublicKeyInfo()) }),
            new UpdateInstaller(site, new Version(10, 0, 16)), new UpdateStateStore(new Paths(P("data"))),
            new UpdateHub(_head), P("copy", "app"), P("downloads"),
            () => new DateTime(2026, 12, 24, 12, 0, 0, DateTimeKind.Utc));
        if (check) s.CheckNowAsync(CancellationToken.None).GetAwaiter().GetResult();
        s.LoadAsync().GetAwaiter().GetResult();
        _h.Ctx.Services.AddSingleton(s);
        return s;
    }

    /// <summary>Finds and clicks on the renderer's dispatcher (see SettingsPluginsTabTests.Click).</summary>
    private static void Click(IRenderedComponent<SettingsModal> cut, string selector) =>
        cut.InvokeAsync(() => cut.Find(selector).Click()).GetAwaiter().GetResult();

    /// <summary>Runs on the renderer's dispatcher.</summary>
    private static void On(IRenderedComponent<SettingsModal> cut, Action a) => cut.InvokeAsync(a).GetAwaiter().GetResult();

    private IRenderedComponent<SettingsModal> Open(string? tab = "Updates") =>
        _h.OpenModal<SettingsModal>(bus => bus.Publish(new OpenSettingsEvent(tab)));

    private int Focused(string id) => _h.FocusedElementIds.Count(i => i == id);

    private void WaitForFocusCount(string id, int n) =>
        Assert.True(SpinWait.SpinUntil(() => Focused(id) >= n, TimeSpan.FromSeconds(10)),
            $"focus went to {id} {Focused(id)} times, not {n}. Sent: {string.Join(", ", _h.FocusedElementIds)}");

    private bool Said(string text) { lock (_said) return _said.Contains(text); }

    // ── Where the tab is ─────────────────────────────────────────────────────

    [Fact]
    public void Without_the_updater_there_is_no_tab_and_search_does_not_offer_it()
    {
        var cut = Open(null);

        Assert.Empty(cut.FindAll("#tab-updates"));
        Assert.Empty(cut.FindAll("#tabpanel-updates"));
        cut.Find("input#s-search").Input("update");
        cut.WaitForAssertion(() => Assert.Empty(cut.FindAll("[data-control-id^='s-updates'], [data-control-id='tab-updates']")));
    }

    [Fact]
    public void With_the_updater_search_finds_the_tab_and_its_controls_and_each_one_renders()
    {
        Updater();
        var cut = Open(null);

        cut.Find("input#s-search").Input("update");
        cut.WaitForAssertion(() =>
        {
            var ids = cut.FindAll("[data-control-id]").Select(r => r.GetAttribute("data-control-id")!).ToList();
            foreach (var id in new[] { "tab-updates", "s-updates-check", "s-updates-auto" })
            {
                Assert.Contains(id, ids);
                Assert.Single(cut.FindAll("#" + id));
            }
        });
    }

    [Fact]
    public void On_the_demo_site_there_is_no_tab_even_with_an_updater()
    {
        _h.Ctx.Services.AddSingleton(new DemoPolicy(isDemo: true));
        Updater();
        var cut = Open(null);

        Assert.Empty(cut.FindAll("#tab-updates"));
        cut.Find("input#s-search").Input("update");
        cut.WaitForAssertion(() => Assert.Empty(cut.FindAll("[data-control-id^='s-updates'], [data-control-id='tab-updates']")));
    }

    // ── What it shows ────────────────────────────────────────────────────────

    [Fact]
    public void It_names_the_version_the_download_the_last_check_and_the_newer_version()
    {
        Updater();
        var cut = Open();

        var panel = cut.Find("#tabpanel-updates");
        Assert.Null(panel.GetAttribute("hidden"));
        Assert.Equal("tab-updates", panel.GetAttribute("aria-labelledby"));
        string text = panel.TextContent;
        Assert.Contains("2.18.0", text);
        Assert.Contains("Browser version for Windows", text);
        Assert.StartsWith("Last checked: December 24, 2026", cut.Find("#s-updates-last").TextContent.Trim());
        Assert.Contains("Accessible Trader 2.19.0.", text);
        Assert.Equal("Release notes for 2.19.0 (opens in browser)",
            cut.Find("a[href='https://accessibletrader.com/notes/2.19.0']").TextContent.Trim());
        Assert.Equal("Download and install", cut.Find("button#s-updates-install").TextContent.Trim());
        Assert.Equal("Skip version 2.19.0", cut.Find("#s-updates-skip").TextContent.Trim());
        Assert.Contains("IP address", text);
    }

    [Fact]
    public void Before_any_check_it_says_so_and_offers_nothing_to_install()
    {
        Updater(check: false);
        var cut = Open();

        Assert.Equal("Not checked yet.", cut.Find("#s-updates-last").TextContent.Trim());
        Assert.Contains("None known yet. Choose Check now to look.", cut.Find("#tabpanel-updates").TextContent);
        Assert.Empty(cut.FindAll("#s-updates-install"));
        Assert.Empty(cut.FindAll("#s-updates-skip"));
    }

    [Fact]
    public void The_Mac_app_gets_a_link_to_the_download_page_not_an_install_button()
    {
        Updater(Site(asset: "AccessibleTrader-2.19.0-mac.zip"),
            package: new UpdatePackage(UpdatePackage.KindMacOsApp, "AccessibleTrader-{version}-mac.zip"));
        var cut = Open();

        var link = cut.Find("a#s-updates-install");
        Assert.Equal(UpdateChecker.ReleasePage(new UpdateVersion(2, 19, 0)).ToString(), link.GetAttribute("href"));
        Assert.Contains("opens in browser", link.TextContent);
    }

    // ── Check now ────────────────────────────────────────────────────────────

    [Fact]
    public void Check_now_speaks_the_result_and_fills_in_the_last_check_and_the_version()
    {
        // The site has 2.19.0 ready, but says 2.18.0 until the check is made.
        var site = Site();
        string latest = UpdateChecker.LatestUri.ToString();
        byte[] offered = site.Files[latest];
        site.Files[latest] = Site(offers: false).Files[latest];
        var upd = Updater(site, check: false);
        var cut = Open();
        site.Files[latest] = offered;
        Click(cut, "#s-updates-check");

        Assert.True(Said("Checking for updates."));
        cut.WaitForAssertion(() => Assert.StartsWith("Last checked: December 24, 2026", cut.Find("#s-updates-last").TextContent.Trim()));
        cut.WaitForAssertion(() => Assert.Contains("Accessible Trader 2.19.0.", cut.Find("#tabpanel-updates").TextContent));
        Assert.Contains(upd.Status.State.LastResult!, cut.Find("#s-updates-last").TextContent);
        Assert.True(SpinWait.SpinUntil(() => _said.Count(s => s.Contains("2.19.0")) > 0, TimeSpan.FromSeconds(5)),
            "the result was not spoken: " + string.Join(" | ", _said));
        // Focus stays on the button: nothing on the tab took it.
        Assert.DoesNotContain(_h.FocusedElementIds, id => id.StartsWith("s-updates", StringComparison.Ordinal));
    }

    [Fact]
    public void With_the_newest_version_check_now_says_none()
    {
        Updater(Site(offers: false));
        var cut = Open();
        Assert.Contains("None. You have the newest version.", cut.Find("#tabpanel-updates").TextContent);
    }

    // ── Download and install ─────────────────────────────────────────────────

    [Fact]
    public void Download_and_install_asks_first_and_cancel_goes_back_to_the_button()
    {
        Updater();
        var cut = Open();

        Click(cut, "#s-updates-install");
        WaitForFocusCount("s-updates-confirm", 1);
        Assert.Equal(UpdateDialog.ConfirmSentence(new UpdateVersion(2, 19, 0)), cut.Find("#s-updates-confirm").TextContent.Trim());
        Assert.Equal("false", cut.Find("#s-updates-install-now").GetAttribute("aria-disabled"));
        Assert.Empty(cut.FindAll("#s-updates-unsaved"));

        Click(cut, "#s-updates-cancel-install");
        WaitForFocusCount("s-updates-install", 1);
        Assert.Empty(cut.FindAll("#s-updates-confirm"));
    }

    [Fact]
    public void Escape_backs_out_of_the_question_and_the_next_one_closes_settings()
    {
        Updater();
        var cut = Open();
        Click(cut, "#s-updates-install");
        WaitForFocusCount("s-updates-confirm", 1);

        On(cut, () => _h.EventBus.Publish(new CloseTopModalEvent("Settings")));
        WaitForFocusCount("s-updates-install", 1);
        Assert.Empty(cut.FindAll("#s-updates-confirm"));
        Assert.NotEmpty(cut.FindAll("#tabpanel-updates"));

        On(cut, () => _h.EventBus.Publish(new CloseTopModalEvent("Settings")));
        cut.WaitForAssertion(() => Assert.Empty(cut.FindAll("#tabpanel-updates")));
    }

    [Fact]
    public void With_unsaved_settings_install_now_waits_and_says_why()
    {
        var upd = Updater();
        var cut = Open();
        On(cut, () => cut.Find("#s-updates-auto").Input(false));

        Click(cut, "#s-updates-install");
        var now = cut.Find("#s-updates-install-now");
        Assert.Equal("true", now.GetAttribute("aria-disabled"));
        Assert.Equal("s-updates-unsaved", now.GetAttribute("aria-describedby"));
        Assert.Equal(SettingsModal.UnsavedBeforeInstall, cut.Find("#s-updates-unsaved").TextContent.Trim());

        Click(cut, "#s-updates-install-now");
        Assert.True(Said(SettingsModal.UnsavedBeforeInstall));
        Assert.Equal(UpdatePhase.Idle, upd.Status.Phase);
        Assert.False(Directory.Exists(P("downloads")) && Directory.EnumerateFileSystemEntries(P("downloads")).Any(),
            "a download started with settings unsaved");
        Assert.NotEmpty(cut.FindAll("#s-updates-confirm"));
    }

    [Fact]
    public void A_failed_install_shows_why_and_focus_returns_to_the_button()
    {
        Updater(Site(served: Encoding.UTF8.GetBytes("not the zip")));
        var cut = Open();

        Click(cut, "#s-updates-install");
        WaitForFocusCount("s-updates-confirm", 1);
        Click(cut, "#s-updates-install-now");

        WaitForFocusCount("s-updates-progress", 1);
        WaitForFocusCount("s-updates-install", 1);
        cut.WaitForAssertion(() => Assert.Contains("damaged", cut.Find("#s-updates-progress").TextContent));
        Assert.Equal("false", cut.Find("#s-updates-install").GetAttribute("aria-disabled"));
        Assert.Equal("s-updates-progress", cut.Find("#s-updates-install").GetAttribute("aria-describedby"));
    }

    [Fact]
    public void Before_a_failure_the_button_is_described_by_nothing()
    {
        Updater();
        var cut = Open();
        Assert.False(cut.Find("#s-updates-install").HasAttribute("aria-describedby"));
    }

    [Fact]
    public void Pressed_during_a_check_the_dimmed_buttons_say_why()
    {
        var site = Site();
        var u = Updater(site);
        var gate = new TaskCompletionSource();
        site.Gate = gate.Task;
        var cut = Open();

        Click(cut, "#s-updates-check");
        Assert.True(SpinWait.SpinUntil(() => u.Status.Phase == UpdatePhase.Checking, TimeSpan.FromSeconds(10)));
        cut.WaitForAssertion(() => Assert.Equal("true", cut.Find("#s-updates-check").GetAttribute("aria-disabled")));
        lock (_said) _said.Clear();

        Click(cut, "#s-updates-check");
        Click(cut, "#s-updates-install");

        lock (_said) Assert.Equal(new[] { "A check is already running.", "A check is already running." }, _said);
        Assert.Empty(cut.FindAll("#s-updates-confirm"));
        gate.SetResult();
        Assert.True(SpinWait.SpinUntil(() => u.Status.Phase == UpdatePhase.Idle, TimeSpan.FromSeconds(10)));
    }

    [Fact]
    public void Pressed_during_an_install_the_dimmed_buttons_say_why()
    {
        var u = Updater();
        _head.Hold = new TaskCompletionSource<string>();
        var cut = Open();

        Click(cut, "#s-updates-install");
        WaitForFocusCount("s-updates-confirm", 1);
        Click(cut, "#s-updates-install-now");
        Assert.True(SpinWait.SpinUntil(() => u.Status.Phase == UpdatePhase.Installing, TimeSpan.FromSeconds(10)), u.Status.Progress);
        cut.WaitForAssertion(() => Assert.Equal("true", cut.Find("#s-updates-install").GetAttribute("aria-disabled")));
        lock (_said) _said.Clear();

        Click(cut, "#s-updates-install");
        Click(cut, "#s-updates-check");

        lock (_said) Assert.Equal(new[] { "A download is already running.", "A download is already running." }, _said);
        Assert.Empty(cut.FindAll("#s-updates-confirm"));
        _head.Hold.SetResult(UpdateHandOver.DidNotClose);
    }

    // ── Skip ─────────────────────────────────────────────────────────────────

    [Fact]
    public void Skip_records_the_version_says_so_and_turns_into_stop_skipping()
    {
        var upd = Updater();
        var cut = Open();

        Click(cut, "#s-updates-skip");
        cut.WaitForAssertion(() => Assert.Equal("Stop skipping", cut.Find("#s-updates-skip").TextContent.Trim()));
        Assert.Equal("2.19.0", upd.Status.State.SkippedVersion);
        Assert.True(Said("Version 2.19.0 will not be offered again."));
        WaitForFocusCount("s-updates-skip", 1);

        Click(cut, "#s-updates-skip");
        cut.WaitForAssertion(() => Assert.Equal("Skip version 2.19.0", cut.Find("#s-updates-skip").TextContent.Trim()));
        Assert.Null(upd.Status.State.SkippedVersion);
        Assert.True(Said("Skipping stopped. New versions will be offered again."));
        WaitForFocusCount("s-updates-skip", 2);
    }

    // ── Seeing it counts as seeing the offer ────────────────────────────────

    [Fact]
    public void Showing_a_known_version_puts_off_the_update_window_for_this_run()
    {
        var upd = Updater();
        Assert.NotNull(upd.OfferAtStartup());

        var cut = Open(null);
        Assert.NotNull(upd.OfferAtStartup());   // General tab: not seen yet

        Click(cut, "#tab-updates");
        cut.WaitForAssertion(() => Assert.Null(upd.OfferAtStartup()));
    }

    // ── Check automatically: staged with Save ───────────────────────────────

    [Fact]
    public void The_automatic_check_is_staged_save_keeps_it_and_cancel_drops_it()
    {
        Updater();
        // The harness store is a substitute: what Save wrote is what it was handed.
        var written = new List<bool>();
        _h.SettingsManager.When(m => m.SetSetting(SettingsKeys.CheckForUpdatesAutomatically, Arg.Any<Newtonsoft.Json.Linq.JToken>()))
            .Do(c => written.Add(c.ArgAt<Newtonsoft.Json.Linq.JToken>(1).ToObject<bool>()));
        var cut = Open();
        Assert.NotNull(cut.Find("#s-updates-auto").GetAttribute("checked"));
        Assert.Equal("s-updates-auto-hint", cut.Find("#s-updates-auto").GetAttribute("aria-describedby"));

        On(cut, () => cut.Find("#s-updates-auto").Change(false));
        Assert.Empty(written);   // nothing written before Save
        Click(cut, "#settings-close");
        Assert.Empty(written);

        On(cut, () => _h.EventBus.Publish(new OpenSettingsEvent("Updates")));
        cut.WaitForAssertion(() => Assert.NotNull(cut.Find("#s-updates-auto").GetAttribute("checked")));
        On(cut, () => cut.Find("#s-updates-auto").Change(false));
        Click(cut, "#settings-save");
        Assert.Equal(new[] { false }, written);
    }
}
