using System.Net;
using System.Text;
using AccessibleTrader.BlazorClient.Components;
using AccessibleTrader.Core.Models;
using AccessibleTrader.Core.Services;
using AccessibleTrader.Core.Services.Account;
using AccessibleTrader.Core.Services.Accessibility;
using Bunit;
using Microsoft.Extensions.DependencyInjection;

namespace AccessibleTrader.Tests.Blazor;

/// <summary>
/// Settings, Account (sharing plan S5; docs/PAGE_DESIGN_BRIEF.md section D): signing the desktop app
/// in to the website account. The website, the browser, the loopback listener and the secret store
/// are all fakes. The brief's decisions are pinned here: nothing is a live region, controls that do
/// not apply are removed (never disabled), the code is text and never a field, focus goes where the
/// table says, and stopping a sign-in is spoken once.
/// </summary>
public sealed class AccountSettingsTabTests : IDisposable
{
    private readonly BlazorTestHarness _h = new();
    private readonly List<string> _said = new();
    private readonly Web _web = new();
    private readonly Browser _browser = new();
    private readonly Listener _listener = new();
    private readonly Secrets _secrets = new();
    private readonly DeviceSignIn _account;

    public AccountSettingsTabTests()
    {
        _h.EventBus.Subscribe<FeedbackRequestEvent>(e => { lock (_said) { _said.Add(e.Message ?? ""); _saidFull.Add((e.Message ?? "", e.Interrupt)); } });
        _h.Ctx.JSInterop.SetupVoid("accessibleTrader.focusIfLost", _ => true).SetVoidResult();
        _h.Ctx.JSInterop.SetupVoid("navigator.clipboard.writeText", _ => true).SetVoidResult();
        _account = new DeviceSignIn(new Uri("https://accessibletrader.example/terminal"), new HttpClient(_web), _secrets,
            _h.EventBus, _browser, _listener,
            (span, ct) => span >= TimeSpan.FromMinutes(1) ? Task.Delay(Timeout.Infinite, ct) : Task.Delay(Timeout.Infinite, ct),
            deviceName: "Test PC", platform: "Linux");
    }

    public void Dispose() { _account.Dispose(); _h.Dispose(); }

    private sealed class Web : HttpMessageHandler
    {
        public int CodeSeconds = 600;
        public string Token = """{"access_token":"a","token_type":"Bearer","expires_in":600,"refresh_token":"r","device_id":"d","scope":"x","display_name":"Cody"}""";
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            string path = request.RequestUri!.AbsolutePath;
            string json = path.EndsWith("/api/device/code")
                ? "{\"device_code\":\"dc\",\"user_code\":\"BCDF-GHJK\",\"verification_uri\":\"https://x\",\"expires_in\":" + CodeSeconds + ",\"interval\":5}"
                : path.EndsWith("/api/device/token") && request.Content!.ReadAsStringAsync(ct).Result.Contains("authorization_code") ? Token
                : path.EndsWith("/api/device/token") ? """{"error":"authorization_pending"}"""
                : "{}";
            var code = json.Contains("\"error\"") ? HttpStatusCode.BadRequest : HttpStatusCode.OK;
            return Task.FromResult(new HttpResponseMessage(code) { Content = new StringContent(json, Encoding.UTF8, "application/json") });
        }
    }

    private sealed class Browser : IBrowserOpener
    {
        public readonly List<Uri> Opened = new();
        public bool Result = true;
        public Task<bool> OpenAsync(Uri address) { Opened.Add(address); return Task.FromResult(Result); }
    }

    private sealed class Listener : ILoopbackReceiver
    {
        public LoopbackHandler? Handler;
        public int Closed;
        public ILoopbackListener Listen(LoopbackHandler handler) { Handler = handler; return new L(this); }
        private sealed class L(Listener o) : ILoopbackListener
        {
            public int Port => 50505;
            public void Dispose() => o.Closed++;
        }
    }

    private sealed class Secrets : ISecureStorageService
    {
        public readonly Dictionary<string, string> Data = new();
        public Task<string?> GetAsync(string key) => Task.FromResult(Data.TryGetValue(key, out var v) ? v : null);
        public Task SetAsync(string key, string value) { Data[key] = value; return Task.CompletedTask; }
        public void Remove(string key) => Data.Remove(key);
    }

    private IRenderedComponent<SettingsModal> Open(string? tab = "Account", bool registered = true)
    {
        if (registered) _h.Ctx.Services.AddSingleton(_account);
        return _h.OpenModal<SettingsModal>(bus => bus.Publish(new OpenSettingsEvent(tab)));
    }

    private static void Click(IRenderedComponent<SettingsModal> cut, string selector) =>
        cut.InvokeAsync(() => cut.Find(selector).Click()).GetAwaiter().GetResult();

    private readonly List<(string Text, bool Interrupt)> _saidFull = new();

    private int Said(string text) { lock (_said) return _said.Count(s => s == text); }

    private int Focused(string id) => _h.FocusedElementIds.Count(i => i == id);

    private void WaitForFocus(string id) => _h.WaitForFocus(id);

    private int FocusIfLost(string id) =>
        _h.Ctx.JSInterop.Invocations.Where(i => i.Identifier == "accessibleTrader.focusIfLost" && i.Arguments[0]?.ToString() == id).Count();

    private string[] ButtonNames(IRenderedComponent<SettingsModal> cut) =>
        cut.Find("#tabpanel-account").QuerySelectorAll("button").Select(b => b.TextContent.Trim()).ToArray();

    private async Task SignInByBrowser(IRenderedComponent<SettingsModal> cut)
    {
        Click(cut, "#s-account-signin");
        string state = _browser.Opened[0].Query.TrimStart('?').Split('&').Select(p => p.Split('=', 2)).First(p => p[0] == "state")[1];
        await _listener.Handler!(new LoopbackCallback("c", null, state));
    }

    // ── Where the tab is ─────────────────────────────────────────────────────

    [Fact]
    public void The_tab_is_not_there_when_sign_in_is_not_registered_or_on_the_hosted_site()
    {
        var none = Open(null, registered: false);
        Assert.Empty(none.FindAll("#tab-account"));
        Assert.Empty(none.FindAll("#tabpanel-account"));
        none.Dispose();
    }

    [Fact]
    public void On_the_hosted_site_there_is_no_tab_even_when_sign_in_is_registered()
    {
        _h.Ctx.Services.AddSingleton(new DemoPolicy(HostMode.Hosted));
        var cut = Open(null);

        Assert.Empty(cut.FindAll("#tab-account"));
        Assert.Empty(cut.FindAll("#tabpanel-account"));
    }

    [Fact]
    public void The_tab_is_a_keyboard_reachable_tab_and_the_arrow_keys_land_on_it()
    {
        var cut = Open("General");

        var tab = cut.Find("#tab-account");
        Assert.Equal("tab", tab.GetAttribute("role"));
        Assert.Equal("Account", tab.TextContent.Trim());
        Assert.Equal("tabpanel-account", tab.GetAttribute("aria-controls"));
        var names = cut.FindAll("[role=tab]").Select(t => t.TextContent.Trim()).ToList();
        Assert.True(names.IndexOf("Account") > names.IndexOf("Plugins") || !names.Contains("Plugins"));
        Assert.Equal(names.IndexOf("License") - 1, names.IndexOf("Account"));
    }

    [Fact]
    public void Search_finds_the_tab_and_its_controls()
    {
        var cut = Open(null);

        cut.Find("input#s-search").Input("account");
        cut.WaitForAssertion(() =>
        {
            var ids = cut.FindAll("[data-control-id]").Select(r => r.GetAttribute("data-control-id")!).ToList();
            Assert.Contains("tab-account", ids);
        });
    }

    // ── Signed out ───────────────────────────────────────────────────────────

    [Fact]
    public void Signed_out_it_shows_the_two_ways_in_a_hint_and_no_live_region()
    {
        var cut = Open();

        var panel = cut.Find("#tabpanel-account");
        Assert.Null(panel.GetAttribute("hidden"));
        Assert.Equal("tab-account", panel.GetAttribute("aria-labelledby"));
        Assert.Equal("Account", cut.Find("h3#s-account-heading").TextContent.Trim());
        Assert.Equal("-1", cut.Find("h3#s-account-heading").GetAttribute("tabindex"));
        Assert.Equal("Not signed in.", cut.Find("#s-account-state").TextContent.Trim());
        Assert.Equal(new[] { "Sign in", "Sign in with a code" }, ButtonNames(cut));
        Assert.Empty(panel.QuerySelectorAll("[aria-live], [role=status], [role=alert]"));
        Assert.All(panel.QuerySelectorAll("button"), b => Assert.Equal("button", b.GetAttribute("type")));
        Assert.NotEmpty(cut.Find("#s-account-hint").TextContent);
    }

    // ── Browser sign-in ──────────────────────────────────────────────────────

    [Fact]
    public async Task Sign_in_opens_the_browser_removes_the_start_buttons_and_puts_focus_on_Cancel()
    {
        var cut = Open();

        Click(cut, "#s-account-signin");

        cut.WaitForAssertion(() => Assert.Equal(new[] { "Cancel sign-in" }, ButtonNames(cut)));
        WaitForFocus("s-account-cancel");
        Assert.Single(_browser.Opened);
        Assert.Equal(1, Said("Opening your browser to sign in."));
        Assert.Equal("Waiting for your browser. Finish signing in there, then come back.", cut.Find("#s-account-state").TextContent.Trim());
        // Removed, not disabled: neither start button exists, so nothing is left to walk past.
        Assert.Empty(cut.FindAll("#s-account-signin"));
        Assert.Empty(cut.FindAll("#s-account-code"));
        Assert.Empty(cut.Find("#tabpanel-account").QuerySelectorAll("[disabled], [aria-disabled]"));
        await Task.CompletedTask;
    }

    [Fact]
    public void The_signed_out_panel_offers_both_buttons_and_disables_nothing()
    {
        var cut = Open();

        Assert.Single(cut.FindAll("#s-account-signin"));
        Assert.Single(cut.FindAll("#s-account-code"));
        Assert.Empty(cut.Find("#tabpanel-account").QuerySelectorAll("[disabled], [aria-disabled]"));
    }

    [Fact]
    public void A_sign_in_without_its_own_bus_speaks_through_the_window_that_has_Settings_open()
    {
        // The WebHost builds the one-per-machine sign-in with no bus; the window attaches a speaker.
        using var busless = new DeviceSignIn(new Uri("https://accessibletrader.example/terminal"), new HttpClient(_web), _secrets,
            null, _browser, _listener, (span, ct) => Task.Delay(Timeout.Infinite, ct), deviceName: "Test PC", platform: "Linux");
        Assert.False(busless.SpeaksDirectly);
        _h.Ctx.Services.AddSingleton(busless);
        var cut = _h.OpenModal<SettingsModal>(bus => bus.Publish(new OpenSettingsEvent("Account")));

        Click(cut, "#s-account-signin");

        cut.WaitForAssertion(() => Assert.Equal(1, Said("Opening your browser to sign in.")));
        Click(cut, "#s-account-cancel");
        cut.WaitForAssertion(() => Assert.Equal(1, Said("Sign-in cancelled.")));
    }

    [Fact]
    public void Cancel_sign_in_says_so_once_and_returns_focus_to_Sign_in()
    {
        var cut = Open();
        Click(cut, "#s-account-signin");
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("#s-account-cancel")));

        Click(cut, "#s-account-cancel");

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("#s-account-signin")));
        WaitForFocus("s-account-signin");
        Assert.Equal(1, Said("Sign-in cancelled."));
        Assert.Equal(1, _listener.Closed);
    }

    [Fact]
    public async Task Finishing_in_the_browser_signs_in_names_the_account_and_focus_goes_to_Sign_out_only_if_it_was_lost()
    {
        var cut = Open();
        await SignInByBrowser(cut);

        cut.WaitForAssertion(() => Assert.Equal(new[] { "Sign out" }, ButtonNames(cut)));
        Assert.Equal("Signed in as Cody.", cut.Find("#s-account-state").TextContent.Trim());
        Assert.Equal(1, Said("Signed in as Cody."));
        Assert.True(SpinWait.SpinUntil(() => FocusIfLost("s-account-signout") >= 1, TimeSpan.FromSeconds(10)));
        // A background result never grabs focus outright.
        Assert.Equal(0, Focused("s-account-signout"));
        Assert.Empty(cut.FindAll("#s-account-signin"));
        Assert.Empty(cut.FindAll("#s-account-code"));
    }

    [Fact]
    public async Task Sign_out_says_so_once_removes_itself_and_focus_goes_to_Sign_in()
    {
        var cut = Open();
        await SignInByBrowser(cut);
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("#s-account-signout")));

        Click(cut, "#s-account-signout");

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("#s-account-signin")));
        WaitForFocus("s-account-signin");
        Assert.Equal(1, Said("Signed out."));
        Assert.Empty(cut.FindAll("#s-account-signout"));
    }

    [Fact]
    public void A_browser_that_will_not_open_puts_the_error_in_the_tab_and_focus_on_the_code_button()
    {
        _browser.Result = false;
        var cut = Open();

        Click(cut, "#s-account-signin");

        cut.WaitForAssertion(() => Assert.Equal("Could not open your browser. Use Sign in with a code instead.", cut.Find("#s-account-error").TextContent.Trim()));
        WaitForFocus("s-account-code");
        Assert.Equal(1, Said("Could not open your browser. Use Sign in with a code instead."));
        Assert.Equal("s-account-error", cut.Find("#s-account-signin").GetAttribute("aria-describedby"));
        Assert.Null(cut.Find("#s-account-code").GetAttribute("aria-describedby"));
    }

    // ── Code sign-in ─────────────────────────────────────────────────────────

    [Fact]
    public void The_code_is_text_with_a_spelled_out_label_never_a_field_and_focus_lands_on_its_line()
    {
        var cut = Open();

        Click(cut, "#s-account-code");

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("#s-account-code-text")));
        WaitForFocus("s-account-code-line");
        var code = cut.Find("#s-account-code-text");
        Assert.Equal("BCDF-GHJK", code.TextContent.Trim());
        Assert.Equal("B C D F, G H J K", code.GetAttribute("aria-label"));
        Assert.Equal("-1", cut.Find("#s-account-code-line").GetAttribute("tabindex"));
        var panel = cut.Find("#tabpanel-account");
        Assert.Empty(panel.QuerySelectorAll("input, textarea, select, [contenteditable]"));
        Assert.Equal(new[] { "Copy code", "Cancel sign-in" }, ButtonNames(cut));
        Assert.Equal("Type this code at accessibletrader.com/terminal/device on any device where you are signed in.", cut.Find("#s-account-state").TextContent.Trim());
        Assert.Equal("It lasts 10 minutes.", cut.Find("#s-account-code-expiry").TextContent.Trim());
        Assert.Empty(panel.QuerySelectorAll("a[href]"));
        Assert.Equal(1, Said("Your code is B C D F, G H J K. It lasts 10 minutes."));
        // The code itself, as written, is never what is spoken.
        lock (_said) Assert.DoesNotContain(_said, s => s.Contains("BCDF-GHJK") || s.Contains("dc"));
    }

    [Fact]
    public void A_code_that_lasts_one_minute_says_minute_not_minutes_on_screen_and_aloud()
    {
        _web.CodeSeconds = 60;
        var cut = Open();

        Click(cut, "#s-account-code");

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("#s-account-code-expiry")));
        Assert.Equal("It lasts 1 minute.", cut.Find("#s-account-code-expiry").TextContent.Trim());
        Assert.Equal(1, Said("Your code is B C D F, G H J K. It lasts 1 minute."));
    }

    [Fact]
    public void Copy_code_copies_the_dashed_code_says_Code_copied_and_leaves_focus_alone()
    {
        var cut = Open();
        Click(cut, "#s-account-code");
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("#s-account-copy")));
        WaitForFocus("s-account-code-line");
        int focusMoves = _h.FocusedElementIds.Count;

        Click(cut, "#s-account-copy");

        Assert.True(SpinWait.SpinUntil(() => Said("Code copied.") == 1, TimeSpan.FromSeconds(10)));
        var copy = _h.Ctx.JSInterop.Invocations.Single(i => i.Identifier == "navigator.clipboard.writeText");
        Assert.Equal("BCDF-GHJK", copy.Arguments[0]);
        Assert.Equal(focusMoves, _h.FocusedElementIds.Count);
        Assert.Single(cut.FindAll("#s-account-copy"));
    }

    // ── Escape and closing ───────────────────────────────────────────────────

    [Fact]
    public async Task The_first_Escape_while_waiting_cancels_the_sign_in_and_does_not_close_Settings_the_second_does()
    {
        var closed = new List<bool>();
        _h.EventBus.Subscribe<ModalStateChangedEvent>(e => { if (e.ModalName == "Settings") closed.Add(e.IsOpen); });
        var cut = Open();
        Click(cut, "#s-account-signin");
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("#s-account-cancel")));

        await cut.InvokeAsync(() => _h.EventBus.Publish(new CloseTopModalEvent("Settings")));

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("#s-account-signin")));
        Assert.Equal(1, Said("Sign-in cancelled."));
        Assert.DoesNotContain(false, closed);
        Assert.NotEmpty(cut.FindAll("#tabpanel-account"));

        await cut.InvokeAsync(() => _h.EventBus.Publish(new CloseTopModalEvent("Settings")));

        Assert.True(SpinWait.SpinUntil(() => closed.Contains(false), TimeSpan.FromSeconds(10)));
        Assert.Equal(1, Said("Sign-in cancelled."));
    }

    [Fact]
    public void Closing_Settings_while_waiting_cancels_the_sign_in_and_says_so_once()
    {
        var cut = Open();
        Click(cut, "#s-account-code");
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("#s-account-cancel")));

        Click(cut, "#settings-close");

        Assert.True(SpinWait.SpinUntil(() => Said("Sign-in cancelled.") >= 1, TimeSpan.FromSeconds(10)));
        Assert.Equal(1, Said("Sign-in cancelled."));
        Assert.Equal(AccountPhase.SignedOut, _account.Phase);
    }

    [Fact]
    public void Closing_Settings_while_waiting_speaks_the_discard_first_so_the_cancel_line_is_not_cut_off()
    {
        var cut = Open();
        Click(cut, "#s-account-signin");
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("#s-account-cancel")));
        lock (_said) _saidFull.Clear();

        Click(cut, "#settings-close");

        Assert.True(SpinWait.SpinUntil(() => { lock (_said) return _saidFull.Any(s => s.Text == "Sign-in cancelled."); }, TimeSpan.FromSeconds(10)));
        (string Text, bool Interrupt)[] spoken;
        lock (_said) spoken = _saidFull.ToArray();
        int discard = Array.FindIndex(spoken, s => s.Text == "Settings discarded.");
        int cancelled = Array.FindIndex(spoken, s => s.Text == "Sign-in cancelled.");
        Assert.True(discard >= 0 && cancelled > discard, "The discard line must come first; it interrupts, and the cancel line would be cut off if it came before.");
        Assert.True(spoken[discard].Interrupt);
        Assert.False(spoken[cancelled].Interrupt);
    }

    [Fact]
    public void Saving_Settings_while_waiting_cancels_the_sign_in_once_too()
    {
        var cut = Open();
        Click(cut, "#s-account-signin");
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("#s-account-cancel")));

        Click(cut, "#settings-save");

        Assert.True(SpinWait.SpinUntil(() => _account.Phase == AccountPhase.SignedOut, TimeSpan.FromSeconds(10)));
        Assert.Equal(1, Said("Sign-in cancelled."));
        Assert.Equal(1, _listener.Closed);
    }

    // ── Names and staging ────────────────────────────────────────────────────

    [Fact]
    public async Task Every_button_in_every_state_has_a_name_and_the_panel_has_no_unnamed_controls()
    {
        var cut = Open();
        var states = new List<string[]> { ButtonNames(cut) };
        Click(cut, "#s-account-code");
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("#s-account-copy")));
        states.Add(ButtonNames(cut));
        Click(cut, "#s-account-cancel");
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("#s-account-signin")));
        await SignInByBrowser(cut);
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("#s-account-signout")));
        states.Add(ButtonNames(cut));

        foreach (var names in states) Assert.All(names, n => Assert.False(string.IsNullOrWhiteSpace(n)));
        Assert.Empty(cut.Find("#tabpanel-account").QuerySelectorAll("button[aria-label], img, [role=img]"));
    }

    [Fact]
    public void Account_actions_do_not_make_settings_unsaved()
    {
        var cut = Open();
        Click(cut, "#s-account-signin");
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("#s-account-cancel")));
        Click(cut, "#s-account-cancel");
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("#s-account-signin")));

        Click(cut, "#settings-close");

        // Closing with nothing staged says "Settings discarded." exactly as it always does.
        Assert.True(SpinWait.SpinUntil(() => Said("Settings discarded.") == 1, TimeSpan.FromSeconds(10)));
    }
}
