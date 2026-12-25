namespace AccessibleTrader.BrowserTests;

/// <summary>
/// Home and End on a dialog's tab row move to the first and last tab, and the browser does not
/// also scroll the dialog (accessibility lead, 2026-12-25, note B4).
///
/// <para>
/// None of the tab rows' own handlers cancel the key; they rely on keyboard.js, which cancels
/// arrows, Home, End, PageUp and PageDown on a composite widget (ARROW_WIDGET_SELECTOR) under a
/// dialog. The review read the handlers and said Home and End were not cancelled. This runs the
/// keys in Chromium on Settings, the longest tab row, and checks the cancel and the move.
/// </para>
/// </summary>
[Collection("Terminal browser")]
public sealed class TabRowHomeEndBrowserTests
{
    private readonly TerminalBrowserFixture _fixture;
    public TabRowHomeEndBrowserTests(TerminalBrowserFixture fixture) => _fixture = fixture;

    [BrowserFact]
    public async Task Home_and_End_on_the_Settings_tab_row_are_cancelled_and_move_to_the_ends()
    {
        await using var t = await _fixture.NewPageAsync();
        await t.PressAsync("F12");
        Assert.True(await t.WaitForFocusAsync("settings-title"), "Settings did not open on F12.");

        var tabs = t.Page.Locator("[role=dialog] [role=tablist] [role=tab]");
        Assert.True(await tabs.CountAsync() >= 3, "Settings has fewer than three tabs, so Home and End prove little.");
        string first = (await tabs.First.GetAttributeAsync("id"))!;
        string last = (await tabs.Last.GetAttributeAsync("id"))!;

        await tabs.First.FocusAsync();
        await t.Page.EvaluateAsync(
            "() => { window.__cancelled = []; const orig = KeyboardEvent.prototype.preventDefault;" +
            "  KeyboardEvent.prototype.preventDefault = function () {" +
            "    if (this.type === 'keydown') window.__cancelled.push(this.key + ' on ' + (this.target && this.target.getAttribute('role'))); return orig.call(this); }; }");

        await t.PressAsync("End");
        Assert.True(await t.WaitForFocusAsync(last), $"End did not move to the last tab; focus is on {(await t.ActiveElementAsync()).Describe()}.");
        Assert.Equal("true", await t.Page.Locator("#" + last).GetAttributeAsync("aria-selected"));

        await t.PressAsync("Home");
        Assert.True(await t.WaitForFocusAsync(first), $"Home did not move to the first tab; focus is on {(await t.ActiveElementAsync()).Describe()}.");
        Assert.Equal("true", await t.Page.Locator("#" + first).GetAttributeAsync("aria-selected"));

        var cancelled = await t.Page.EvaluateAsync<string[]>("() => window.__cancelled");
        Assert.Contains("End on tab", cancelled);
        Assert.Contains("Home on tab", cancelled);
    }
}
