using Microsoft.Playwright;

namespace AccessibleTrader.BrowserTests;

/// <summary>
/// The "This tab has stopped" dialog, as a browser sees it. The harness runs the terminal in Full
/// mode with no accounts, so there are no guests and the server never stops a page; the dialog
/// markup is put in the page by hand, exactly as the framework would add it, and what the page's own
/// scripts (stopped.js, reconnect.js) do about it is what is checked here. The guest rule itself
/// (who is stopped, when) is covered by GuestLimitsTests and GuestCircuitClaimWiringTests.
/// </summary>
[Collection("Terminal browser")]
public sealed class StoppedTabBrowserTests
{
    private readonly TerminalBrowserFixture _fixture;
    public StoppedTabBrowserTests(TerminalBrowserFixture fixture) => _fixture = fixture;

    private const string Dialog = @"() => {
        const o = document.createElement('div');
        o.id = 'tab-stopped-overlay'; o.className = 'modal-overlay';
        o.innerHTML = '<div class=""modal-content"" id=""tab-stopped-dialog"" role=""alertdialog"" aria-modal=""true"" '
          + 'aria-labelledby=""tab-stopped-title"" aria-describedby=""tab-stopped-about"">'
          + '<h2 id=""tab-stopped-title"">This tab has stopped</h2><p id=""tab-stopped-about"">Stopped.</p>'
          + '<button type=""button"" id=""tab-stopped-reload"" data-stopped-reload>Reload this page</button></div>';
        document.body.appendChild(o);
    }";

    [BrowserFact]
    public async Task A_stopped_tab_ends_its_circuit_takes_focus_and_keeps_it()
    {
        await using var t = await _fixture.NewPageAsync();
        await t.LoadSeededChartAsync();

        var beacons = new List<string>();
        t.Page.Request += (_, r) => { if (r.Url.Contains("_blazor/disconnect", StringComparison.Ordinal)) beacons.Add(r.Url); };

        await t.Page.EvaluateAsync(Dialog);

        // The circuit is ended at once: the same beacon a closing page sends.
        for (int i = 0; i < 50 && beacons.Count == 0; i++) await Task.Delay(100);
        Assert.NotEmpty(beacons);

        Assert.True(await t.WaitForFocusAsync("tab-stopped-reload"), "focus did not go to the Reload button");

        // Leaving and coming back to the tab puts focus back on the button.
        await t.BlurActiveElementAsync();
        await t.Page.EvaluateAsync("() => window.dispatchEvent(new Event('focus'))");
        Assert.True(await t.WaitForFocusAsync("tab-stopped-reload"), "focus was not put back when the tab was returned to");

        // Escape and Tab change nothing: the dialog stays and focus stays on its only button.
        await t.PressAsync("Escape");
        await t.PressAsync("Tab");
        await t.PressAsync("Shift+Tab");
        Assert.True(await t.Page.Locator("#tab-stopped-dialog").IsVisibleAsync());
        Assert.Equal("tab-stopped-reload", (await t.ActiveElementAsync()).Id);
    }

    [BrowserFact]
    public async Task A_stopped_tab_says_nothing_about_the_lost_connection_and_does_not_reload_itself()
    {
        await using var t = await _fixture.NewPageAsync();
        await t.LoadSeededChartAsync();
        await t.Page.EvaluateAsync(Dialog);
        await t.WaitForFocusAsync("tab-stopped-reload");

        // The framework's reconnect states, driven by hand as the sibling tests do.
        await t.Page.EvaluateAsync(@"() => {
            const m = document.getElementById('components-reconnect-modal');
            m.className = 'components-reconnect-show';
            m.className = 'components-reconnect-rejected';
        }");
        await Task.Delay(500);
        var said = await t.Page.EvaluateAsync<string>(
            "() => (document.getElementById('reconnect-status').textContent || '') + (document.getElementById('reconnect-progress').textContent || '')");
        Assert.Equal("", said);
        Assert.True(await t.Page.Locator("#tab-stopped-dialog").IsVisibleAsync());
        Assert.False(await t.Page.Locator("#components-reconnect-modal").IsVisibleAsync(), "the reconnect overlay showed over the stopped dialog");
    }
}
