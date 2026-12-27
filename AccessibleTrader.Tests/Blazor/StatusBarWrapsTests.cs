using System.Text.RegularExpressions;

namespace AccessibleTrader.Tests.Blazor;

/// <summary>
/// The status line wraps a long sentence instead of cutting it off (Cody, 2026-12-27: at 1280 wide
/// the first-visit greeting ended "Press F12 for Settings to"). The strip grows in the page's flow,
/// taking a line from the chart while the sentence shows, rather than covering it. A browser check
/// at 1280 and at phone width is recorded in CHANGES; this pins the rules that made it so.
/// </summary>
public class StatusBarWrapsTests
{
    private static string Css()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "AccessibleTrader.slnx")))
            dir = dir.Parent;
        Assert.NotNull(dir);
        string razor = File.ReadAllText(Path.Combine(dir!.FullName, "AccessibleTrader.BlazorClient.Components", "StatusBar.razor"));
        var style = Regex.Match(razor, @"<style>(.*?)</style>", RegexOptions.Singleline);
        Assert.True(style.Success, "StatusBar.razor has no <style> block");
        return style.Groups[1].Value;
    }

    /// <summary>The declarations of the rule whose selector list is exactly <paramref name="selector"/>.</summary>
    private static string Rule(string css, string selector)
    {
        foreach (Match m in Regex.Matches(css, @"([^{}]+)\{([^}]*)\}"))
            if (string.Join(",", m.Groups[1].Value.Split(',').Select(s => Regex.Replace(s.Trim(), @"\s+", " "))) == selector)
                return m.Groups[2].Value;
        Assert.Fail($"no rule for {selector}");
        return "";
    }

    private static bool Has(string rule, string property, string valuePattern) =>
        Regex.IsMatch(rule, $@"(^|[;\s]){Regex.Escape(property)}\s*:\s*{valuePattern}\s*(;|$)", RegexOptions.Multiline);

    [Fact]
    public void The_strip_grows_with_its_text_and_clips_nothing()
    {
        string bar = Rule(Css(), ".status-bar");
        Assert.False(Has(bar, "height", @"[^;]+"), "a fixed height cuts a second line off");
        Assert.False(Has(bar, "max-height", @"[^;]+"), "a maximum height cuts a long sentence off");
        Assert.False(Has(bar, "overflow", @"(hidden|clip)"), "overflow hidden hides the wrapped line");
        Assert.False(Has(bar, "white-space", "nowrap"), "nowrap keeps the sentence on one cut-off line");
        Assert.True(Has(bar, "min-height", @"\d+px"), "the strip keeps its height when empty");
        Assert.True(Has(bar, "flex-shrink", "0"), "the chart, not the strip, gives up the room");
    }

    [Fact]
    public void The_sentence_wraps_inside_the_room_it_has()
    {
        string css = Css();
        string content = Rule(css, ".status-content");
        Assert.True(Has(content, "min-width", "0"), "without min-width 0 a flex item will not shrink below its one-line width");
        Assert.False(Has(content, "white-space", "nowrap"));
        string text = Rule(css, ".status-text");
        Assert.True(Has(text, "overflow-wrap", "(anywhere|break-word)"), "a long symbol or link must still break");
        Assert.False(Has(text, "white-space", "nowrap"));
        Assert.False(Has(text, "overflow", @"(hidden|clip)"));
        Assert.False(Has(text, "text-overflow", @"[^;]+"));
    }
}
