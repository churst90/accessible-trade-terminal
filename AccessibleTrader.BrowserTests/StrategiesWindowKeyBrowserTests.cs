using Microsoft.Playwright;

namespace AccessibleTrader.BrowserTests;

/// <summary>
/// The Strategies window's list keys in a real Chromium (accessibility review, 2026-12-25).
///
/// <para>
/// keyboard.js lets Space through to Blazor as an activation key and never trapped PageUp,
/// PageDown, Home or End, so on a listbox option inside the outline or the saved list the browser
/// scrolled the dialog behind the row as well as Blazor moving the row. The first fix was only
/// pinned by a source scan. This runs the keys for real: the dialog's scroll position must not
/// move, and Blazor's own handler must still answer (Home and End move among the saved
/// strategies, Space on an outline line speaks its detail, PageDown leaves the line).
/// </para>
///
/// <para>
/// Nothing is heard here: Chromium is headless and the speech is read off the page's own log.
/// </para>
/// </summary>
[Collection("Terminal browser")]
public sealed class StrategiesWindowKeyBrowserTests
{
    private readonly TerminalBrowserFixture _fixture;
    public StrategiesWindowKeyBrowserTests(TerminalBrowserFixture fixture) => _fixture = fixture;

    // The sum of every ancestor's scrollTop, so it does not matter which one is the scroller.
    private const string ScrollSum =
        "() => { let n = document.activeElement, s = 0; while (n) { s += n.scrollTop || 0; n = n.parentElement; } return s; }";

    // Scrolls the nearest scrollable ancestor of the focused element a little; returns whether one existed.
    private const string ScrollSomeAncestor =
        "() => { let n = document.activeElement; while (n) { if (n.scrollHeight > n.clientHeight + 20) { n.scrollTop = 60; return n.scrollTop > 0; } n = n.parentElement; } return false; }";

    // Records every keydown anything cancels (see BarListKeyBrowserTests): the cancel is what stops the scroll.
    private static Task InstallKeydownProbe(TerminalPage t) => t.Page.EvaluateAsync(
        "() => { window.__cancelled = []; const orig = KeyboardEvent.prototype.preventDefault;" +
        "  KeyboardEvent.prototype.preventDefault = function () {" +
        "    if (this.type === 'keydown') window.__cancelled.push((this.altKey ? 'Alt+' : '') + this.key + ' on ' + (this.target && this.target.tagName)); return orig.call(this); }; }");

    private static Task<string[]> Cancelled(TerminalPage t) => t.Page.EvaluateAsync<string[]>("() => window.__cancelled");

    private static async Task<TerminalPage> OpenWindowWithTwoStrategiesAndALineAsync(TerminalBrowserFixture f, bool withLine = true)
    {
        var t = await f.NewPageAsync();
        await t.Page.SetViewportSizeAsync(1000, 420);
        await t.PressAsync("Alt+s");
        Assert.True(await t.WaitForFocusAsync("strategies-title"), "The Strategies window did not open on Alt+S.");
        await t.Page.Locator("#strategies-new").ClickAsync();
        Assert.True(await t.WaitForFocusAsync("outline-conditions-add"), "New strategy did not land on Add condition.");
        await t.Page.Locator("#strategies-new").ClickAsync();
        Assert.True(await t.WaitForFocusAsync("outline-conditions-add"));
        if (!withLine) return t;      // a line makes the editor dirty, and moving between strategies then asks first
        await t.Page.Locator("#outline-conditions-add").ClickAsync();
        await t.Page.Locator("#outline-form-apply").ClickAsync();
        await t.Page.Locator("#outline-opt-conditions-0").WaitForAsync();
        return t;
    }

    [BrowserFact]
    public async Task Space_PageDown_Home_and_End_on_a_saved_strategy_do_not_scroll_the_dialog_and_Home_and_End_still_move()
    {
        await using var t = await OpenWindowWithTwoStrategiesAndALineAsync(_fixture, withLine: false);
        var options = t.Page.Locator("#strategies-saved-list [role=option]");
        Assert.True(await options.CountAsync() >= 2);
        string first = (await options.First.GetAttributeAsync("id"))!;
        string last = (await options.Last.GetAttributeAsync("id"))!;

        await options.First.FocusAsync();
        Assert.True(await t.Page.EvaluateAsync<bool>(ScrollSomeAncestor), "The dialog cannot scroll here, so the test would prove nothing.");
        int before = await t.Page.EvaluateAsync<int>(ScrollSum);
        Assert.True(before > 0);
        await InstallKeydownProbe(t);

        foreach (var key in new[] { "Space", "PageDown", "End", "Home" })
        {
            await t.PressAsync(key);
            await Task.Delay(150);
            string name = key == "Space" ? " " : key;
            Assert.True((await Cancelled(t)).Contains(name + " on DIV"), $"{key} on a saved strategy was not cancelled, so the browser scrolls the dialog with it.");
            // Home and End move focus to a row that may be off screen, and focusing scrolls it into view;
            // only the keys that leave focus where it is are held to an unmoved dialog.
            if (key is "Space" or "PageDown")
            {
                int now = await t.Page.EvaluateAsync<int>(ScrollSum);
                Assert.True(now == before, $"{key} on a saved strategy scrolled the dialog (scroll {before} -> {now}).");
            }
            if (key == "End") Assert.True(await t.WaitForFocusAsync(last), $"End did not move to the last saved strategy; focus is on {(await t.ActiveElementAsync()).Describe()}.");
            if (key == "Home") Assert.True(await t.WaitForFocusAsync(first), $"Home did not move to the first saved strategy; focus is on {(await t.ActiveElementAsync()).Describe()}.");
        }
    }

    [BrowserFact]
    public async Task Space_PageDown_Home_and_End_on_an_outline_line_do_not_scroll_the_dialog_and_Space_still_speaks()
    {
        await using var t = await OpenWindowWithTwoStrategiesAndALineAsync(_fixture);
        await t.Page.Locator("#outline-opt-conditions-0").FocusAsync();
        Assert.True(await t.Page.EvaluateAsync<bool>(ScrollSomeAncestor), "The dialog cannot scroll here, so the test would prove nothing.");
        int before = await t.Page.EvaluateAsync<int>(ScrollSum);

        await InstallKeydownProbe(t);
        await t.ClearSpokenAsync();
        await t.PressAsync("Space");
        var said = await t.WaitForSpeechAsync(5_000);
        Assert.NotEmpty(said);
        Assert.Equal(before, await t.Page.EvaluateAsync<int>(ScrollSum));
        Assert.Contains(" on DIV", string.Join("|", await Cancelled(t)));

        foreach (var key in new[] { "Home", "End", "PageDown", "PageUp" })
        {
            await t.Page.Locator("#outline-opt-conditions-0").FocusAsync();
            await t.PressAsync(key);
            await Task.Delay(150);
            int now = await t.Page.EvaluateAsync<int>(ScrollSum);
            // PageUp and PageDown move focus to another section, which may scroll it into view; only
            // the keys that stay on the line are held to an unmoved dialog.
            Assert.True((await Cancelled(t)).Contains(key + " on DIV"), $"{key} on an outline line was not cancelled, so the browser scrolls the dialog with it.");
            if (key is "Home" or "End")
                Assert.True(now == before, $"{key} on an outline line scrolled the dialog (scroll {before} -> {now}).");
        }
    }

    [BrowserFact]
    public async Task Alt_Down_on_a_select_in_the_outline_form_is_not_cancelled()
    {
        await using var t = await OpenWindowWithTwoStrategiesAndALineAsync(_fixture);
        await t.Page.Locator("#outline-entries-add").ClickAsync();
        var select = t.Page.Locator("#outline-f-side");
        await select.WaitForAsync();
        await select.FocusAsync();
        await t.Page.EvaluateAsync(
            "() => { window.__cancelled = []; const orig = KeyboardEvent.prototype.preventDefault;" +
            "  KeyboardEvent.prototype.preventDefault = function () {" +
            "    if (this.type === 'keydown') window.__cancelled.push((this.altKey ? 'Alt+' : '') + this.key + ' on ' + (this.target && this.target.tagName)); return orig.call(this); }; }");

        await t.PressAsync("Alt+ArrowDown");
        await Task.Delay(300);
        var cancelled = await t.Page.EvaluateAsync<string[]>("() => window.__cancelled");
        Assert.DoesNotContain("Alt+ArrowDown on SELECT", cancelled);
    }
}
