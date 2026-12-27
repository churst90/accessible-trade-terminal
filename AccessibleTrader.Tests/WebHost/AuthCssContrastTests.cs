using System.Globalization;
using System.Text.RegularExpressions;

namespace AccessibleTrader.Tests.WebHost;

/// <summary>
/// The account pages' own stylesheet (<c>wwwroot/auth.css</c>: sign in, register, your account, your
/// morning email): every link colour is at least 4.5:1 and every focus ring at least 3:1, against
/// both the card and the page, in the light and the dark theme.
///
/// <para>
/// Until 2026-12-27 the light theme's links and rings were the gold <c>#b48a30</c>, 3.17:1 on the
/// white card, and nothing measured it (the accessibility lead found the rings; the links shared the
/// colour). The ratios are worked out from the tokens as written, so changing a token, or pointing a
/// rule at another one, is checked the same way.
/// </para>
/// </summary>
public class AuthCssContrastTests
{
    private static string RepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "AccessibleTrader.slnx")))
            dir = dir.Parent;
        Assert.NotNull(dir);
        return dir!.FullName;
    }

    private static string Css() => Regex.Replace(
        File.ReadAllText(Path.Combine(RepoRoot(), "AccessibleTrader.WebHost", "wwwroot", "auth.css")), @"/\*.*?\*/", "", RegexOptions.Singleline);

    private static Dictionary<string, string> Tokens(string block) => Regex.Matches(block, @"(--[\w-]+)\s*:\s*([^;]+);")
        .ToDictionary(m => m.Groups[1].Value, m => m.Groups[2].Value.Trim());

    /// <summary>The light theme's tokens, and the dark theme's laid over them.</summary>
    private static (string Name, Dictionary<string, string> Tokens)[] Themes(string css)
    {
        var light = Tokens(Regex.Match(css, @"^:root\s*\{([^}]*)\}", RegexOptions.Multiline).Groups[1].Value);
        var dark = new Dictionary<string, string>(light);
        foreach (var (k, v) in Tokens(Regex.Match(css, @"prefers-color-scheme:\s*dark\)\s*\{\s*:root\s*\{([^}]*)\}").Groups[1].Value))
            dark[k] = v;
        Assert.True(light.Count > 5 && dark.Count > 5, "the theme blocks were not found");
        return new[] { ("light", light), ("dark", dark) };
    }

    private static string Resolve(string value, Dictionary<string, string> tokens)
    {
        for (int i = 0; i < 5 && Regex.Match(value, @"^var\((--[\w-]+)\)$") is { Success: true } m; i++)
            value = tokens[m.Groups[1].Value];
        Assert.Matches("^#[0-9a-fA-F]{6}$", value);
        return value;
    }

    private static double Luminance(string hex)
    {
        double Channel(int at)
        {
            double c = int.Parse(hex.AsSpan(at, 2), NumberStyles.HexNumber) / 255.0;
            return c <= 0.03928 ? c / 12.92 : Math.Pow((c + 0.055) / 1.055, 2.4);
        }
        return 0.2126 * Channel(1) + 0.7152 * Channel(3) + 0.0722 * Channel(5);
    }

    internal static double Ratio(string a, string b)
    {
        double x = Luminance(a), y = Luminance(b);
        return (Math.Max(x, y) + 0.05) / (Math.Min(x, y) + 0.05);
    }

    /// <summary>Each rule's selectors and its declarations, innermost braces only (so rules inside @media count too).</summary>
    private static IEnumerable<(string[] Selectors, string Body)> Rules(string css) =>
        Regex.Matches(css, @"([^{}]+)\{([^{}]*)\}").Select(m => (m.Groups[1].Value.Split(',').Select(s => s.Trim()).ToArray(), m.Groups[2].Value));

    [Fact]
    public void The_gold_that_was_used_is_under_the_ratio_and_the_navy_is_over_it()
    {
        // The arithmetic itself, against the published figures: gold on white 3.17:1, navy on white about 15:1.
        Assert.InRange(Ratio("#b48a30", "#ffffff"), 3.1, 3.2);
        Assert.True(Ratio("#0f2744", "#ffffff") > 14);
        Assert.Equal(21, Ratio("#000000", "#ffffff"), 3);
    }

    [Fact]
    public void Every_link_colour_is_at_least_4_5_to_1_on_the_card_and_the_page_in_both_themes()
    {
        string css = Css();
        var links = Rules(css)
            .Where(r => r.Selectors.Any(s => Regex.IsMatch(s, @"(^|[\s>])a(:[\w-]+)*$")))
            .Select(r => Regex.Match(r.Body, @"(?<![-\w])color\s*:\s*([^;]+);"))
            .Where(m => m.Success)
            .Select(m => m.Groups[1].Value.Trim())
            .ToList();
        Assert.True(links.Count >= 3, $"only {links.Count} link colours found");

        foreach (var (theme, tokens) in Themes(css))
            foreach (string link in links)
                foreach (string ground in new[] { "--surface", "--bg" })
                {
                    double r = Ratio(Resolve(link, tokens), Resolve(tokens[ground], tokens));
                    Assert.True(r >= 4.5, $"{theme}: link {link} on {ground} is {r:F2}:1");
                }
    }

    [Fact]
    public void Every_focus_ring_is_at_least_3_to_1_on_the_card_and_the_page_in_both_themes()
    {
        string css = Css();
        var rings = Regex.Matches(css, @"outline\s*:\s*\d+px\s+solid\s+([^;]+);").Select(m => m.Groups[1].Value.Trim()).ToList();
        Assert.True(rings.Count >= 4, $"only {rings.Count} focus rings found");

        foreach (var (theme, tokens) in Themes(css))
            foreach (string ring in rings)
                foreach (string ground in new[] { "--surface", "--bg" })
                {
                    double r = Ratio(Resolve(ring, tokens), Resolve(tokens[ground], tokens));
                    Assert.True(r >= 3, $"{theme}: ring {ring} on {ground} is {r:F2}:1");
                }
    }
}
