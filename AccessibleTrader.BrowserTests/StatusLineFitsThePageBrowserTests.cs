namespace AccessibleTrader.BrowserTests;

/// <summary>
/// A long status line (the first-visit greeting) must not push the page past the window. The strip
/// wraps and grows (StatusBarWrapsTests), so the shell has to give the room back from the chart,
/// the flexible child, instead of running past the viewport. Measured on a phone and a desktop size.
/// </summary>
[Collection("Terminal browser")]
public sealed class StatusLineFitsThePageBrowserTests
{
    private readonly TerminalBrowserFixture _fixture;
    public StatusLineFitsThePageBrowserTests(TerminalBrowserFixture fixture) => _fixture = fixture;

    private const string Greeting =
        "Opened BTC USD on Bitstamp, daily chart. Press Alt+G for the Go bar to open another. " +
        "You are a guest: your setup is kept until you close the browser, or 2 hours after you leave. " +
        "Press F12 for Settings to sign in.";

    [BrowserTheory]
    [InlineData(390, 844)]
    [InlineData(1280, 800)]
    public async Task The_page_is_no_taller_than_the_window_with_the_greeting_showing(int width, int height)
    {
        await using var t = await _fixture.NewPageAsync();
        await t.Page.SetViewportSizeAsync(width, height);
        await t.LoadSeededChartAsync();
        // The WebHost's speech chooser sits above the app on a first visit; put it off, as the
        // screenshot tests do, so the page holds only the shell.
        var ask = t.Page.GetByRole(Microsoft.Playwright.AriaRole.Button, new() { Name = "Ask me next visit" });
        if (await ask.CountAsync() > 0 && await ask.First.IsVisibleAsync())
            await ask.First.ClickAsync();
        await t.Page.EvaluateAsync("g => { const s = document.querySelector('.status-text'); if (s) s.textContent = g; }", Greeting);
        await t.Page.WaitForTimeoutAsync(400);

        string json = await t.Page.EvaluateAsync<string>(@"() => JSON.stringify({
            scroll: document.documentElement.scrollHeight, inner: window.innerHeight,
            bodyScroll: document.body.scrollHeight,
            shellBottom: Math.ceil(document.querySelector('.app-container')?.getBoundingClientRect().bottom ?? 0),
            strip: document.querySelector('.status-bar')?.getBoundingClientRect().height,
            chart: document.querySelector('#chart-interact-zone')?.getBoundingClientRect().height })");
        var m = System.Text.Json.JsonDocument.Parse(json).RootElement;
        int scroll = m.GetProperty("scroll").GetInt32(), inner = m.GetProperty("inner").GetInt32();
        Assert.True(scroll <= inner,
            $"at {width}x{height} the page is {scroll}px tall in a {inner}px window; measured {json}");
        // documentElement.scrollHeight alone can hide an overshoot (html and body are overflow:hidden
        // and 100% high, and at 390 wide it read 844 with the shell 100 px past the window), so the
        // body and the shell's own bottom edge are held to the window too.
        Assert.True(m.GetProperty("bodyScroll").GetInt32() <= inner && m.GetProperty("shellBottom").GetInt32() <= inner,
            $"at {width}x{height} the body or the shell runs past the {inner}px window; measured {json}");
    }
}
