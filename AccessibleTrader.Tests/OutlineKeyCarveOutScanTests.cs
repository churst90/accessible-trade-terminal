using System.Text.RegularExpressions;

namespace AccessibleTrader.Tests;

/// <summary>
/// keyboard.js cancels Alt+Up, Alt+Down and Ctrl+Z in its capture phase, so Blazor never sees
/// them. The Strategies outline needs all three (move a line, undo), so it is carved out by a
/// marker. A scan cannot prove a real key press reaches Blazor (no browser runs in this suite);
/// it pins that the carve-out exists, comes before the trap's preventDefault, and that the
/// outline wears the marker.
/// </summary>
public class OutlineKeyCarveOutScanTests
{
    private static string Root()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "AccessibleTrader.slnx"))) dir = dir.Parent;
        Assert.NotNull(dir);
        return dir!.FullName;
    }

    private static string Components() => Path.Combine(Root(), "AccessibleTrader.BlazorClient.Components");

    [Fact]
    public void KeyboardJs_releases_the_three_keys_inside_the_outline_before_it_cancels_anything()
    {
        string js = File.ReadAllText(Path.Combine(Components(), "wwwroot", "js", "keyboard.js"));
        int carve = js.IndexOf("closest('[data-owns-keys=\"outline\"]')", StringComparison.Ordinal);
        Assert.True(carve > 0, "keyboard.js has no carve-out for [data-owns-keys=\"outline\"].");
        string block = js.Substring(carve, 500);
        Assert.Contains("ArrowUp", block);
        Assert.Contains("ArrowDown", block);
        Assert.Matches(new Regex(@"k === 'z'"), block);
        Assert.Contains("return;", block);
        int firstCancel = js.IndexOf("e.preventDefault()", js.IndexOf("const isTrapped", StringComparison.Ordinal), StringComparison.Ordinal);
        Assert.True(firstCancel > carve, "the carve-out must come before the handler's first preventDefault.");
    }

    [Fact]
    public void The_outline_editor_wears_the_marker()
    {
        string razor = File.ReadAllText(Path.Combine(Components(), "StrategyOutlineEditor.razor"));
        Assert.Contains("data-owns-keys=\"outline\"", razor);
    }

    [Fact]
    public void KeyboardJs_stops_the_dialog_scrolling_under_an_option_in_the_outline_and_the_saved_list()
    {
        string js = File.ReadAllText(Path.Combine(Components(), "wwwroot", "js", "keyboard.js"));
        int at = js.IndexOf("e.target.closest('[role=\"option\"]')", StringComparison.Ordinal);
        Assert.True(at > 0, "keyboard.js has no scroll guard for options in the outline and the saved list.");
        string block = js.Substring(at, 600);
        Assert.Contains("#strategies-saved-list", block);
        Assert.Contains("#strategies-pine-list", block);
        Assert.Contains("data-owns-keys=\"outline\"", block);
        foreach (var key in new[] { "' '", "'PageUp'", "'PageDown'", "'Home'", "'End'" }) Assert.Contains(key, block);
        int cancel = block.IndexOf("e.preventDefault()", StringComparison.Ordinal);
        int ret = block.IndexOf("return;", StringComparison.Ordinal);
        Assert.True(cancel > 0 && ret > cancel, "the guard must cancel the key, then return so Blazor still sees it.");
        int isTrapped = js.IndexOf("const isTrapped", StringComparison.Ordinal);
        Assert.True(at < isTrapped, "the guard must come before the early returns for untrapped keys.");
        Assert.False(block.Substring(0, ret).Contains("stopImmediatePropagation"), "the guard must not hide the key from Blazor.");
    }
}
